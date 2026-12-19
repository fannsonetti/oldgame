using System.Collections.Generic;
using System.Linq;
using System.Text;
using Primal.UI;
using UnityEngine;
using UnityEngine.UI;
using Suggestion = Primal.Gameplay.ConsoleCommands.Suggestion;

namespace Primal.Gameplay
{
    /// <summary>
    /// Developer console across the top of the screen, enabled in Settings › Gameplay. ` (or /) opens it, Esc closes.
    /// Tab completes like Minecraft: it fills in the highlighted suggestion, and each further Tab moves to the next.
    /// </summary>
    // after PauseMenu (-200), so the Esc that closes the console does not also open the pause menu
    [DefaultExecutionOrder(1000)]
    public sealed class GameConsole : MonoBehaviour
    {
        const float FontSize = 30, Line = 30, Pad = 16;
        const int Rows = 10, Kept = 200;

        /// <summary>Someone a command can land on.</summary>
        struct Target { public string name; public Vector3 position; public float yaw; public PlayerMotor motor; public GameObject body; public int slot, animal; }

        LocalPlayerInput input; AnatomicalHealth health; PlayerMotor motor; GameplaySession session;
        GameObject root; InputField field; Text log, list; RectTransform bar, prompt, entry, listBox; float charWidth;
        readonly List<string> lines = new List<string>(), history = new List<string>();
        List<Suggestion> matches = new List<Suggestion>();
        int tokenStart, selected, scroll, recall;
        bool listWanted, cycling, caretToEnd;
        public bool Open => root && root.activeSelf;
        static int Shown => Mathf.Clamp(GameSettings.Data.consoleLines, 0, GameSettingsData.MaxConsoleLines);

        public void Bind(LocalPlayerInput localInput)
        {
            input = localInput; health = input.GetComponent<AnatomicalHealth>(); motor = input.GetComponent<PlayerMotor>();
            var font = Resources.Load<Font>("Fonts/VT323-Regular"); if (!font) font = Theme.Sans;
            var green = new Color32(120, 255, 130, 255);
            var black = new Color(0, 0, 0, .86f);

            root = UIFactory.Stretch(transform, "Console").gameObject;
            root.AddComponent<Canvas>(); root.AddComponent<GraphicRaycaster>(); // its own layer, over the vitals and hotbar
            var back = UIFactory.Image(root.transform, "Bar", black); back.raycastTarget = true; bar = back.rectTransform;
            log = Terminal(bar, "Log", font, new Color32(200, 215, 200, 255), TextAnchor.LowerLeft); log.supportRichText = false;
            var mark = Terminal(bar, "Prompt", font, green, TextAnchor.MiddleLeft); prompt = mark.rectTransform;
            mark.text = new string('0', 20); charWidth = mark.preferredWidth / 20; mark.text = ">"; // the font is monospaced

            var area = UIFactory.Image(bar, "Input", Color.clear); area.raycastTarget = true; entry = area.rectTransform;
            var typed = Terminal(entry, "Text", font, green, TextAnchor.MiddleLeft);
            UIFactory.StretchLabel(typed.rectTransform); typed.supportRichText = false; typed.horizontalOverflow = HorizontalWrapMode.Wrap;
            field = entry.gameObject.AddComponent<InputField>(); field.textComponent = typed; field.transition = Selectable.Transition.None;
            field.navigation = new Navigation { mode = Navigation.Mode.None };
            field.customCaretColor = true; field.caretColor = green; field.caretWidth = (int)charWidth; field.selectionColor = new Color(.3f, .6f, .35f, .5f);
            field.characterLimit = 120; field.onValidateInput = (text, at, c) => c == '`' ? '\0' : c;
            field.onValueChanged.AddListener(_ => { listWanted = field.text.Length > 0; Suggest(); });

            var box = UIFactory.Image(root.transform, "Suggestions", Color.black); listBox = box.rectTransform; // opaque: it can lie over the log
            listBox.anchorMin = listBox.anchorMax = listBox.pivot = Vector2.up;
            list = Terminal(listBox, "Text", font, new Color32(170, 170, 170, 255), TextAnchor.UpperLeft);
            UIFactory.StretchLabel(list.rectTransform); list.rectTransform.offsetMin = new Vector2(6, 0);

            Print("PRIMAL TERMINAL. Type help, press Tab to complete.");
            root.SetActive(false);
        }

        static Text Terminal(Transform parent, string name, Font font, Color color, TextAnchor align)
        {
            var t = UIFactory.Label(parent, "", font, FontSize, color, align); t.name = name; return t;
        }

        /// <summary>Full-width strip hanging <paramref name="top"/> below the parent's top edge.</summary>
        static void Strip(RectTransform r, float top, float height, float left = Pad, float right = Pad)
        {
            r.anchorMin = Vector2.up; r.anchorMax = Vector2.one; r.pivot = new Vector2(.5f, 1);
            r.offsetMin = new Vector2(left, -top - height); r.offsetMax = new Vector2(-right, -top);
        }

        float BarHeight => (Shown + 1) * Line + Pad * 2;

        void Layout()
        {
            float logHeight = Shown * Line;
            Strip(bar, 0, BarHeight, 0, 0);
            Strip(log.rectTransform, Pad, logHeight);
            Strip(prompt, Pad + logHeight, Line);
            Strip(entry, Pad + logHeight, Line, Pad + charWidth * 2);
            log.text = string.Join("\n", lines.Skip(Mathf.Max(0, lines.Count - Shown)));
            Draw();
        }

        void Update()
        {
            if (!input) return;
            if (!Open)
            {
                bool slash = Input.GetKeyDown(KeyCode.Slash);
                if ((slash || Input.GetKeyDown(KeyCode.BackQuote)) && GameSettings.Data.console && motor.controlsReady && !input.UiOpen && !input.DebugOpen && !health.IsDead)
                    SetOpen(true, slash ? "/" : "");
                return;
            }
            if (health.IsDead) { SetOpen(false); Cursor.lockState = CursorLockMode.None; Cursor.visible = true; return; } // the death screen needs the cursor
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.BackQuote)) { SetOpen(false); return; }

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) { Submit(); return; }
            if (Input.GetKeyDown(KeyCode.Tab)) Complete(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? -1 : 1);
            int arrow = Input.GetKeyDown(KeyCode.DownArrow) ? 1 : Input.GetKeyDown(KeyCode.UpArrow) ? -1 : 0;
            if (arrow != 0)
            {
                if (listWanted && matches.Count > 0) { Select(selected + arrow); if (cycling) Apply(); }
                else if (history.Count > 0)
                {
                    recall = Mathf.Clamp(recall + arrow, 0, history.Count);
                    Write(recall < history.Count ? history[recall] : "");
                }
                caretToEnd = true; // the field also moves its caret on up and down
            }
            if (!field.isFocused) { field.ActivateInputField(); caretToEnd = true; } // a click elsewhere must not drop typing
        }

        void LateUpdate()
        {
            if (!Open || !caretToEnd || !field.isFocused) return;
            field.MoveTextEnd(false); caretToEnd = false;
        }

        void SetOpen(bool open, string text = "")
        {
            root.SetActive(open); input.UiOpen = open;
            Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked; Cursor.visible = open;
            if (!open) { field.DeactivateInputField(); return; }
            var layer = root.GetComponent<Canvas>(); layer.overrideSorting = true; layer.sortingOrder = 20; // only sticks while active
            var swallowed = new Event(); while (Event.PopEvent(swallowed)) { } // the opening key must not be typed
            recall = history.Count; Write(text); listWanted = text.Length > 0; Layout(); Suggest();
            field.ActivateInputField(); caretToEnd = true;
        }

        /// <summary>Changes the line without restarting the suggestions.</summary>
        void Write(string text) { field.SetTextWithoutNotify(text); caretToEnd = true; }

        // ---------- completion ----------

        void Suggest()
        {
            matches = ConsoleCommands.Match(field.text, Players().Select(p => p.name).ToList(), out tokenStart);
            cycling = false; scroll = selected = 0; Draw();
        }

        void Complete(int step)
        {
            if (!listWanted) { listWanted = true; Suggest(); }
            if (matches.Count == 0 || matches[selected].value == "[number]") return;
            if (cycling) Select(selected + step);
            cycling = true; Apply();
        }

        void Apply() { Write(field.text.Substring(0, tokenStart) + matches[selected].value); Draw(); }

        void Select(int index)
        {
            selected = (index % matches.Count + matches.Count) % matches.Count;
            scroll = Mathf.Clamp(scroll, Mathf.Max(0, selected - Rows + 1), selected);
            Draw();
        }

        void Draw()
        {
            bool show = listWanted && matches.Count > 0;
            listBox.gameObject.SetActive(show); if (!show) return;
            int name = matches.Max(m => m.value.Length), hint = matches.Max(m => m.hint.Length), count = Mathf.Min(Rows, matches.Count);
            var text = new StringBuilder();
            for (int i = scroll; i < scroll + count; i++)
            {
                var m = matches[i];
                if (i == selected) text.Append("<color=#ffff55>").Append(m.value).Append("</color>"); else text.Append(m.value);
                text.Append(' ', name - m.value.Length + 3 + hint - m.hint.Length).Append("<color=#666666>").Append(m.hint).Append("</color>\n");
            }
            list.text = text.ToString();
            // under the word being completed; above the input line when a tall log leaves no room below
            var screen = ((RectTransform)root.transform).rect.size;
            var size = new Vector2((name + hint + 3) * charWidth + 12, count * Line + 6);
            float top = BarHeight + 2;
            if (top + size.y > screen.y) top = Mathf.Max(0, Pad + Shown * Line - size.y);
            listBox.sizeDelta = size;
            listBox.anchoredPosition = new Vector2(Mathf.Clamp(Pad + charWidth * (2 + tokenStart) - 6, 0, Mathf.Max(0, screen.x - size.x)), -top);
        }

        // ---------- running ----------

        void Submit()
        {
            string line = field.text.Trim();
            Write(""); listWanted = false; Suggest(); field.ActivateInputField();
            if (line.Length == 0) return;
            history.Add(line); recall = history.Count;
            Print("> " + line);
            Run(ConsoleCommands.Tokens(line));
        }

        void Print(string text)
        {
            lines.AddRange(text.Split('\n'));
            if (lines.Count > Kept) lines.RemoveRange(0, lines.Count - Kept);
            if (Open) Layout();
        }

        readonly Dictionary<int, string> bots = new Dictionary<int, string>();

        void Run(List<string> words)
        {
            if (words.Count == 0) return;
            string selector = "@s";
            if (!ConsoleCommands.IsCommand(words[0]) && words.Count > 1 && ConsoleCommands.IsCommand(words[1])) { selector = words[0]; words.RemoveAt(0); }
            if (!ConsoleCommands.TryParse(words, out var order, out var error)) { Print(error); return; }
            if (order.verb == "help") { Print(string.Join("\n", ConsoleCommands.Help)); return; }
            if (order.verb == "clear") { lines.Clear(); Layout(); return; }
            if (order.verb == "addbot" || order.verb == "kickbot") { Print(Bot(order)); return; }
            if (order.verb == "revealmap")
            {
                var map = FindObjectOfType<MapPanel>();
                if (!map) { Print("No map here."); return; }
                map.RevealRegion((int)order.amount); // this screen's own map: exploration is per player
                Print(order.amount < 0 ? "Revealed the whole map." : $"Revealed {WorldRegions.Name((int)order.amount)}.");
                return;
            }
            if (order.verb == "freecam" || order.verb == "tide" || order.verb == "settime" || order.verb == "settimescale" || order.verb == "weather" || order.verb == "setweather") { Print(World(order)); return; }

            var targets = Resolve(selector);
            if (targets.Count == 0) { Print($"No player or selector: {selector}"); return; }
            if (order.verb == "coords")
            {
                foreach (var t in targets) Print($"{t.name}: x {t.position.x:0.##}, y {t.position.y:0.##}, z {t.position.z:0.##}");
                return;
            }
            var shared = FindObjectOfType<SharedWorld>();
            if (order.verb == "spawn" || order.verb == "summon")
            {
                if (shared && !shared.IsHost) { Print("Only the host can add to the world."); return; }
                foreach (var t in targets) Print(Place(order, t));
                return;
            }
            if (order.verb == "spawnmushrooms")
            {
                if (shared && !shared.IsHost) { Print("Only the host can add to the world."); return; }
                var scatter = FindObjectOfType<WorldScatter>();
                foreach (var t in targets) Print(scatter ? scatter.SpawnMushroomCluster(t.position) : "Mushrooms cannot be spawned here.");
                return;
            }
            if (order.verb == "gamemode" && shared && !shared.IsHost) { Print("Only the host can change game mode."); return; }
            // only the host reaches into other people's games
            if (shared && !shared.IsHost && targets.Any(t => t.motor != motor)) { Print("Only the host can affect others."); return; }
            string line = string.Join(" ", words.Select(w => w.Contains(' ') ? $"\"{w}\"" : w));
            foreach (var t in targets)
            {
                if (order.verb == "status") Print(Status(t));
                else if (t.animal >= 0)
                {
                    var field = session.Animals; var animal = field.Find(t.animal);
                    if (!animal || order.verb != "kill" && order.verb != "damage") continue;
                    if (order.verb == "kill") field.Kill(t.animal);
                    else foreach (var part in order.parts)
                        field.Strike(new AnimalField.Blow { id = t.animal, hitbox = animal.HitboxFor(part == BodyPart.Head ? AnimalRegionKind.Head : part == BodyPart.Torso ? AnimalRegionKind.Torso : AnimalRegionKind.Mobility), damage = order.amount });
                    Print(animal.dead ? $"Killed {t.name}." : $"Damaged {t.name}.");
                }
                else if (t.motor && t.motor != motor && shared && order.verb == "research")
                    Print(shared.ResearchCommand(t.slot, order.word) ?? $"{t.name} is gone."); // the host owns every survivor's knowledge
                else if (t.motor && t.motor != motor && shared)
                {
                    // the host's copy remembers the mode too: it decides what this guest's blows and builds do
                    if (order.verb == "gamemode") t.body.GetComponent<AnatomicalHealth>().creative = order.amount > 0;
                    Print(shared.SendCommand(t.slot, line) ? $"Sent to {t.name}: {line}" : $"{t.name} is gone.");
                }
                else Print(ConsoleCommands.Apply(order, t.body, t.name, session, t.slot));
            }
        }

        string Bot(ConsoleCommands.Order order)
        {
            if (FindObjectOfType<SharedWorld>()) return "Bots can only be used in a solo world.";
            if (!session) session = FindObjectOfType<GameplaySession>();
            if (!session || !session.Ready) return "No world here.";
            if (order.verb == "kickbot")
            {
                var match = bots.Where(b => order.botName == null || string.Equals(b.Value, order.botName, System.StringComparison.OrdinalIgnoreCase)).OrderBy(b => b.Key).ToArray();
                if (match.Length == 0) return "No matching bot.";
                session.RemovePlayer(match[0].Key); bots.Remove(match[0].Key);
                return $"Kicked {match[0].Value}.";
            }
            int slot = -1;
            for (int i = 0; i < GameplaySession.MaximumPlayers; i++) if (!session.Players.ContainsKey(i)) { slot = i; break; }
            if (slot < 0) return "No free player slots.";
            string name = order.botName;
            if (name == null)
            {
                int number = 1;
                while (Players().Any(p => string.Equals(p.name, "bot" + number, System.StringComparison.OrdinalIgnoreCase))) number++;
                name = "bot" + number;
            }
            if (Players().Any(p => ConsoleCommands.Bare(p.name) == ConsoleCommands.Bare(name))) return "A player with that name already exists.";
            var bot = session.SpawnPlayer(slot, CharacterKind.Caveman, false, true);
            if (!bot) return "Could not add bot.";
            bots.Add(slot, name);
            var shown = bot.GetComponentInChildren<CharacterPresentation>(); if (shown) shown.playerName = name;
            var markers = FindObjectOfType<WorldMarkers>();
            if (markers)
            {
                var head = bot.transform;
                foreach (var bone in head.GetComponentsInChildren<Transform>()) if (bone.name == "Head") { head = bone; break; }
                markers.Name(head, name);
            }
            return $"Added {name}.";
        }
        /// <summary>Commands about this screen or the whole world rather than a target.</summary>
        string World(ConsoleCommands.Order order)
        {
            var shared = FindObjectOfType<SharedWorld>();
            if (order.verb == "freecam")
            {
                if (!input.view) return "No camera to free.";
                input.view.Free = !input.view.Free;
                return input.view.Free ? "Free camera on. Close the console to fly: move keys, jump up, crouch down, sprint faster." : "Free camera off.";
            }
            if (order.verb == "tide")
            {
                if (!(Primal.World.Current is Planet.PlanetaryWorld land) || !session) return "Only planets have tides.";
                if (order.amount >= 0)
                {
                    if (shared && !shared.IsHost) return "Only the host can change the tide.";
                    session.clock.Tide = Mathf.RoundToInt(order.amount);
                }
                var here = motor ? motor.transform.position : Vector3.zero; var tides = land.Planet.Tides; var frame = land.Planet.RegionAt(here)?.Frame; if (frame == null) return "No sea here.";
                var place = frame.Plane(here); return $"Tide {session.clock.Tide}%: {tides.At(place.x, place.z):+0.00;-0.00} m here now, up to +{tides.High:0.00} m at spring tide.";
            }
            if (order.verb == "settimescale")
            {
                if (shared && shared.IsMultiplayer) return "Time scale can only change in a solo world.";
                PauseMenu.TimeScale = Time.timeScale = order.amount;
                return $"Time scale {order.amount:0.##}.";
            }
            if (order.verb == "weather" || order.verb == "setweather")
            {
                if (!session) session = FindObjectOfType<GameplaySession>();
                if (!session || !session.Weather) return "No weather here.";
                var here = Camera.main ? Camera.main.transform.position : Vector3.zero;
                if (motor && !(input && input.view && input.view.Free)) here = motor.transform.position;
                var words = string.IsNullOrEmpty(order.word) ? new List<string>() : order.word.Split(' ').ToList();
                return order.verb == "setweather" ? session.Weather.SetWeather(words, here, !shared || shared.IsHost)
                    : session.Weather.Command(words, here, !shared || shared.IsHost);
            }
            if (shared && !shared.IsHost) return "Only the host can set the time.";
            if (!session) session = FindObjectOfType<GameplaySession>();
            if (!session || !session.Ready) return "No world clock here.";
            session.SetHour(order.amount);
            return $"Time set to {order.amount:0.##}h.";
        }

        /// <summary>spawn and summon: the target only says where ~ and ^ are measured from.</summary>
        string Place(ConsoleCommands.Order order, Target t)
        {
            var view = Quaternion.Euler(0, t.motor ? t.motor.transform.eulerAngles.y : t.yaw, 0);
            if (t.motor == motor && Camera.main) view = Camera.main.transform.rotation; // own ^ follows the look, pitch included
            var at = ConsoleCommands.Locate(order, t.position, view);
            if (order.verb == "spawn")
            {
                var items = session.ResourceNodes; if (!items) return "Items cannot be spawned here.";
                for (int i = 0; i < order.count; i++)
                {
                    var spread = i == 0 ? Vector3.zero : Quaternion.Euler(0, i * 137.5f, 0) * Vector3.forward * (.2f * Mathf.Sqrt(i));
                    items.DropStack(ConsoleCommands.Stack(order), at + spread, view.eulerAngles.y + i * 47);
                }
                return $"Spawned {order.count} x {Items.Get(order.item).name} at {at.x:0.#} {at.y:0.#} {at.z:0.#}.";
            }
            var animals = session.Animals; var kind = animals ? animals.Species(order.animal) : null;
            if (!kind) return $"{order.animal} cannot be summoned here.";
            for (int i = 0; i < order.count; i++)
            {
                var p = at + (i == 0 ? Vector3.zero : Quaternion.Euler(0, i * 137.5f, 0) * Vector3.forward * (1.2f * Mathf.Sqrt(i)));
                p.y = session.environment.GroundHeight(p.x, p.z); // animals walk the ground
                animals.Spawn(kind, p, view.eulerAngles.y + 180);
            }
            return $"Summoned {order.count} x {order.animal} at {at.x:0.#} {session.environment.GroundHeight(at.x, at.z):0.#} {at.z:0.#}.";
        }

        /// <summary>A guest's end of a command the host aimed at them.</summary>
        public void FromHost(string line)
        {
            if (line == null || line.Length > 200 || !ConsoleCommands.TryParse(ConsoleCommands.Tokens(line), out var order, out _)) return;
            var me = Players().FirstOrDefault(p => p.motor == motor);
            if (me.motor) Print("[host] " + ConsoleCommands.Apply(order, me.body, me.name, session, me.slot));
        }

        // ---------- targets ----------

        List<Target> Players()
        {
            var found = new List<Target>();
            if (!session) session = FindObjectOfType<GameplaySession>();
            if (!session) return found;
            var net = NetworkLobbyService.Instance;
            foreach (var pair in session.Players.OrderBy(p => p.Key))
            {
                if (!pair.Value) continue;
                var member = net && net.Party != null && pair.Key < net.Party.Length ? net.Find(net.Party[pair.Key]) : pair.Value == motor && net ? net.Local : null;
                string name = bots.TryGetValue(pair.Key, out var botName) ? botName : !string.IsNullOrEmpty(member?.username) ? member.username : "Player" + (pair.Key + 1);
                found.Add(new Target { name = name, position = pair.Value.transform.position, motor = pair.Value, body = pair.Value.gameObject, slot = pair.Key, animal = -1 });
            }
            return found;
        }

        List<Target> Entities()
        {
            var found = Players();
            var brute = FindObjectOfType<BruiserBody>();
            if (brute) found.Add(new Target { name = "Bruiser", position = brute.transform.position, body = brute.gameObject, slot = -1, animal = -1 });
            if (session && session.Animals)
                foreach (var a in session.Animals.animals)
                    if (a && !a.dead) found.Add(new Target { name = a.species.displayName + " " + a.id, position = a.transform.position, yaw = a.heading, slot = -1, animal = a.id });
            return found;
        }

        List<Target> Resolve(string selector)
        {
            var from = motor.transform.position;
            List<Target> Nearest(List<Target> among) => among.OrderBy(t => (t.position - from).sqrMagnitude).Take(1).ToList();
            switch (selector.ToLowerInvariant())
            {
                case "@s": return Players().Where(p => p.motor == motor).ToList();
                case "@p": return Nearest(Players());
                case "@a": return Players();
                case "@r": var all = Players(); return all.Count > 0 ? new List<Target> { all[Random.Range(0, all.Count)] } : all;
                case "@e": return Entities();
                case "@n": return Nearest(Entities());
                default: return Players().Where(p => ConsoleCommands.Bare(p.name) == ConsoleCommands.Bare(selector)).ToList();
            }
        }

        string Status(Target t)
        {
            if (!t.body)
            {
                var a = session && session.Animals ? session.Animals.Find(t.animal) : null;
                return a ? $"{t.name}: {a.anatomy}" : $"{t.name}: gone";
            }
            var body = t.body.GetComponent<AnatomicalHealth>();
            var text = new StringBuilder(t.name).Append(':');
            foreach (BodyPart part in System.Enum.GetValues(typeof(BodyPart)))
                text.Append($" {part.ToString().ToLowerInvariant()} {body.GetNormalized(part) * 100:0}{(body.Bleeding(part) > 0 ? "(bleeding)" : "")}");
            // another player's hunger and thirst live on their machine; the host keeps what they last reported
            if (t.body.TryGetComponent(out PlayerSurvival own)) text.Append($"\n  hunger {own.hunger * 100:0}  thirst {own.thirst * 100:0}  stamina {t.body.GetComponent<PlayerStamina>().Normalized * 100:0}");
            else
            {
                var net = NetworkLobbyService.Instance;
                var record = net && net.Party != null && t.slot >= 0 && t.slot < net.Party.Length ? SaveSystem.Current?.Find(net.Party[t.slot]) : null;
                if (record != null) text.Append($"\n  hunger {record.hunger * 100:0}  thirst {record.thirst * 100:0}");
            }
            return text.ToString();
        }
    }
}

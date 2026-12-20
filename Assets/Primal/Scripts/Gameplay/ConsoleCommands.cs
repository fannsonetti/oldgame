using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// What the console understands: "[target] command arguments". Parsing and completion need no scene; <see cref="Apply"/>
    /// runs on the machine that owns the target.
    /// </summary>
    public static class ConsoleCommands
    {
        public struct Suggestion
        {
            public string value, hint;
            public Suggestion(string value, string hint) { this.value = value; this.hint = hint; }
        }

        // no angle brackets in hints: the list is rich text, and a stray <tag> makes Unity print every colour tag raw
        public static readonly Suggestion[] Commands =
        {
            S("addbot", "[name]"), S("kickbot", "[name]"), S("bandage", "[parts]"), S("bleed", "[parts]"), S("break", "[parts] bone, 1 crushes"), S("infect", "[parts] [0-100]"), S("clear", "wipe the log"), S("coords", "show coordinates"), S("damage", "[parts] [amount]"),
            S("feed", "fill food and water"), S("give", "[item] [count]"), S("heal", "[parts] [amount]"), S("health", "[parts] [0-100]"),
            S("help", "list commands"), S("hunger", "[0-100]"), S("kill", "die"), S("respawn", "back to spawn, healed"),
            S("sever", "[limbs]"), S("spawn", "[item] [x y z] [count]"), S("spawnmushrooms", "a random cluster at your feet"),S("stab", "[parts]"), S("stamina", "[0-100]"), S("status", "show vitals"),
            S("summon", "[animal] [x y z] [count]"), S("thirst", "[0-100]"), S("tp", "[x] [z]"),
            S("freecam", "fly the camera, again to return"), S("gamemode", "[creative|survival]"), S("settime", "[hour 0-24 or HH:mm]"),
            S("settimescale", "[0.05-10]"), S("tide", "[0-300] percent of the usual tide"), S("setmovespeed", "[number]"), S("setjumpforce", "[number]"),
            S("fly", "toggle flying"), S("flyspeed", "[0-500]"), S("showdive", "toggle what the jump button sees of the water ahead"),
            S("revealmap", "[biome]"), S("research", "[all|reset|engram|discovery]"),
            S("weather", "[set kind secs|next|pause|auto|cover|thickness|rain|wind|quality]"),
            S("setweather", "[kind] [local] [secs] | auto | info"),
        };

        static readonly Suggestion[] WeatherKinds =
        {
            S("clear", "blue sky"), S("cloudy", "scattered clouds"), S("overcast", "grey, no rain"), S("rain", "light rain in drifting cells"),
            S("heavyrain", "downpours in cells"), S("storm", "thunderstorm cells, lightning"), S("fog", "low cloud and mist"), S("snow", "cold, snowfall"),
            S("auto", "back to natural weather"), S("info", "what the weather is doing here"),
        };

        static readonly int[] MapRegions = { Biomes.Grassland, Biomes.Savanna, Biomes.Woodland, Biomes.Rainforest, Biomes.Swamp, Biomes.Tundra,
            Biomes.Snow, Biomes.Volcanic, Biomes.Taiga, Biomes.Badlands, Biomes.Desert, WorldRegions.Archipelago };

        static string RegionWord(int region) => WorldRegions.Name(region).ToLowerInvariant().Replace(' ', '_');

        /// <summary>A biome by its name or any part of it that only one biome has ("woodland", "desert").</summary>
        static bool TryRegion(string word, out int region)
        {
            string wanted = Bare(word);
            var found = MapRegions.Where(r => Bare(WorldRegions.Name(r)) == wanted).ToArray();
            if (found.Length == 0) found = MapRegions.Where(r => Bare(WorldRegions.Name(r)).Contains(wanted)).ToArray();
            region = found.Length == 1 ? found[0] : -1;
            return found.Length == 1;
        }

        /// <summary>Minecraft's selectors.</summary>
        public static readonly Suggestion[] Selectors =
        {
            S("@s", "yourself"), S("@p", "nearest player"), S("@a", "all players"), S("@r", "random player"), S("@e", "all entities"), S("@n", "nearest entity"),
        };

        public static readonly string[] Help =
        {
            "[target] command    targets: @s @p @a @r @e @n or a player name",
            "addbot [name]    kickbot [name]    give item|weapons [count]    tp x z    coords    respawn    kill    status",
            "damage parts [amount]    heal [parts] [amount]    health parts 0-100",
            "bleed parts    stab parts    sever limbs    bandage [parts]    break parts [0-1]    infect parts [0-100]",
            "spawn item[props] [x y z] [count]    summon animal [x y z] [count]    spawnmushrooms",
            "research all|reset|engram|discovery    learn everything, forget everything, or learn one",
            "props: log[diameter:0.4, length:2] (metres)    carcass[type:rabbit]",
            "give twin_mushroom[effect:Radioactive,Bigfoot]    a mushroom with those effects (give or spawn)",
            "x y z: world numbers, ~ from the target, or ^ left up forward of its view",
            "hunger 0-100    thirst 0-100    stamina 0-100    feed    clear",
            "parts: all, or a list like head,torso,leftarm,rightarm,leftleg,rightleg",
            "gamemode creative|survival    setmovespeed 1    setjumpforce 1    (1 is normal)",
            "freecam    settime 0-24    settimescale 1",
            "fly    flyspeed 0-500 (metres a second; jump up, crouch down)",
            "revealmap [biome]    (no biome: the whole map)",
            "weather    weather set clear|partlycloudy|overcast|lightrain|heavyrain|thunderstorm|fog|snow [seconds]",
            "weather next|pause|auto    weather cover|thickness|rain 0-1|auto    weather wind degrees m/s|auto    weather quality 0-2|auto",
            "setweather clear|cloudy|overcast|rain|heavyrain|storm|fog|snow [seconds]    the island's weather, held until setweather auto",
            "setweather kind local [seconds]    that weather in a cell around you that drifts with the wind    setweather auto|info",
        };

        static Suggestion S(string value, string hint) => new Suggestion(value, hint);
        public static bool IsCommand(string word) => Commands.Any(c => string.Equals(c.value, word, StringComparison.OrdinalIgnoreCase));
        static bool TakesParts(string verb) => verb == "break" || verb == "infect" || verb == "damage" || verb == "heal" || verb == "health" || verb == "bleed" || verb == "stab" || verb == "sever" || verb == "bandage";

        public sealed class Order
        {
            public string verb;
            public BodyPart[] parts = new BodyPart[0];
            public float amount = -1, x, z;
            public ItemId item; public bool weapons; public int count = 1;
            public float diameter = .22f, length = 1.8f; public string species; // spawn props: a log's size, a carcass's kind
            public string animal, botName;
            public MushroomProperty[] effects; // give/spawn mushroom[effect:...]
            public string word; // research: all, reset or a technology
            public Coord[] at = { new Coord { mode = '~' }, new Coord { mode = '~' }, new Coord { mode = '~' } };
        }

        /// <summary>One coordinate: a world value (mode 0), '~' off the target, or '^' along its view.</summary>
        public struct Coord { public char mode; public float value; }

        public const int MaxSpawned = 64, MaxSummoned = 20;

        static bool TryCoord(string s, out Coord c)
        {
            c = new Coord();
            if (s.Length > 0 && (s[0] == '~' || s[0] == '^')) { c.mode = s[0]; s = s.Substring(1); if (s.Length == 0) return true; }
            return Number(s, out c.value) && Mathf.Abs(c.value) <= 100000;
        }

        /// <summary>The point an order names, seen from someone standing at <paramref name="origin"/> and looking along <paramref name="view"/>.</summary>
        public static Vector3 Locate(Order order, Vector3 origin, Quaternion view)
        {
            var c = order.at;
            if (c[0].mode == '^') return origin + view * new Vector3(-c[0].value, c[1].value, c[2].value);
            Vector3 p = default;
            for (int i = 0; i < 3; i++) p[i] = c[i].value + (c[i].mode == '~' ? origin[i] : 0);
            return p;
        }

        static string AnimalWord(AnimalSpecies s) => s.displayName.ToLowerInvariant().Replace(' ', '_');
        static IEnumerable<AnimalSpecies> AllAnimals() => Resources.LoadAll<AnimalSpecies>("Wildlife").Where(s => s && s.prefab);

        /// <summary>"item-or-animal [x y z] [count]", the arguments of spawn and summon.</summary>
        static bool TryPlacing(Order o, List<string> args, string usage, out string error)
        {
            error = null;
            if (args.Count != 1 && args.Count != 2 && args.Count != 4 && args.Count != 5) { error = usage; return false; }
            if (o.verb == "spawn")
            {
                string word = SplitProperties(args[0], out var props, out error);
                if (word == null) return false;
                if (!TryItem(word, out o.item)) { error = $"Unknown item: {word}"; return false; }
                if (!ApplyProperties(o, props, out error)) return false;
            }
            else
            {
                o.animal = AllAnimals().FirstOrDefault(s => Bare(s.displayName) == Bare(args[0]))?.displayName;
                if (o.animal == null) { error = $"Unknown animal: {args[0]}"; return false; }
            }
            if (args.Count >= 4)
            {
                for (int i = 0; i < 3; i++) if (!TryCoord(args[i + 1], out o.at[i])) { error = $"Bad coordinate: {args[i + 1]}"; return false; }
                int facing = o.at.Count(c => c.mode == '^');
                if (facing != 0 && facing != 3) { error = "Use ^ on all three coordinates or none."; return false; }
            }
            int max = o.verb == "spawn" ? MaxSpawned : MaxSummoned;
            if ((args.Count == 2 || args.Count == 5) && (!int.TryParse(args[args.Count - 1], out o.count) || o.count < 1 || o.count > max)) { error = $"Count is a whole number from 1 to {max}."; return false; }
            return true;
        }

        /// <summary>"log[diameter:0.4, length:2]" gives "log" and its key:value properties. Null with an error when they are malformed.</summary>
        static string SplitProperties(string word, out Dictionary<string, string> props, out string error)
        {
            props = new Dictionary<string, string>(); error = null;
            int open = word.IndexOf('[');
            if (open < 0) return word;
            if (!word.EndsWith("]")) { error = "Properties go in brackets at the end: name[key:value, key:value]"; return null; }
            foreach (var pair in word.Substring(open + 1, word.Length - open - 2).Split(','))
            {
                var kv = pair.Split(new[] { ':' }, 2);
                if (kv.Length == 1 && pair.Trim().Length > 0 && props.ContainsKey("effect")) { props["effect"] += "," + pair.Trim(); continue; } // effect:a,b,c
                string key = kv[0].Trim().ToLowerInvariant();
                if (kv.Length != 2 || key.Length == 0 || kv[1].Trim().Length == 0 || props.ContainsKey(key)) { error = $"Bad property: {pair.Trim()}"; return null; }
                props[key] = kv[1].Trim();
            }
            return word.Substring(0, open);
        }

        /// <summary>What a spawned item is made of. Sizes are metres; a log without props is the standard trunk.</summary>
        static bool ApplyProperties(Order o, Dictionary<string, string> props, out string error)
        {
            error = null;
            string[] allowed = o.item == ItemId.Log ? new[] { "diameter", "length" } : o.item == ItemId.Carcass ? new[] { "type" }
                : Array.IndexOf(ForageArt.Mushrooms, o.item) >= 0 ? new[] { "effect" } : new string[0];
            foreach (var key in props.Keys)
                if (!allowed.Contains(key)) { error = allowed.Length == 0 ? $"{ItemWord(o.item)} takes no properties." : $"{ItemWord(o.item)} takes {string.Join(" and ", allowed)}."; return false; }
            if (props.TryGetValue("diameter", out var d) && (!Number(d, out o.diameter) || o.diameter < .02f || o.diameter > 2)) { error = "Diameter is 0.02 to 2 metres."; return false; }
            if (props.TryGetValue("length", out var l) && (!Number(l, out o.length) || o.length < .1f || o.length > 3.6f)) { error = "Length is 0.1 to 3.6 metres."; return false; }
            if (props.TryGetValue("type", out var type))
            {
                var kind = AllAnimals().FirstOrDefault(s => s.carcass.Valid && Bare(s.displayName) == Bare(type));
                if (kind == null) { error = $"No {type} carcass. Types: {string.Join(", ", AllAnimals().Where(s => s.carcass.Valid).Select(s => s.displayName.ToLowerInvariant()))}."; return false; }
                o.species = kind.displayName;
            }
            if (props.TryGetValue("effect", out var list))
            {
                var every = ((MushroomProperty[])Enum.GetValues(typeof(MushroomProperty))).Where(MushroomProperties.IsActive).ToArray();
                var chosen = new List<MushroomProperty>();
                foreach (var word in list.Split(','))
                {
                    var match = every.Where(p => Bare(MushroomProperties.Get(p).GameId) == Bare(word.Trim())).ToArray();
                    if (match.Length == 0) { error = $"Unknown effect: {word.Trim()}. Effects: {string.Join(", ", every.Select(p => MushroomProperties.Get(p).GameId))}."; return false; }
                    if (!chosen.Contains(match[0])) chosen.Add(match[0]);
                }
                o.effects = chosen.ToArray();
            }
            return true;
        }

        /// <summary>A fresh stack for one spawned item, so every copy owns its own timber or carcass.</summary>
        public static ItemStack Stack(Order o) => new ItemStack
        {
            item = o.item, count = 1,
            timber = o.item == ItemId.Log ? new TimberData { r0 = o.diameter / 2, r1 = o.diameter / 2, height = o.length, y1 = o.length } : null,
            food = o.species != null ? FoodData.Carcass(o.species) : null,
            mushroom = o.effects != null ? MushroomStrains.Custom(o.item, o.effects) : null,
        };

        // ---------- parsing ----------

        // Debug commands keep the asset names even when the survivor-facing tooltip is unidentified.
        static string ItemWord(ItemId id) => (ForageArt.Get(id)?.name ?? Items.Get(id).name).ToLowerInvariant().Replace(' ', '_');
        public static string Bare(string s) => s.Replace("_", "").Replace(" ", "").ToLowerInvariant();

        /// <summary>An item by its shown name or its code name; case, spaces and underscores are ignored.</summary>
        public static bool TryItem(string word, out ItemId item)
        {
            string wanted = Bare(word);
            foreach (ItemId id in Enum.GetValues(typeof(ItemId)))
                if (id != ItemId.None && Items.Known(id) && (Bare(ItemWord(id)) == wanted || Bare(Items.Get(id).name) == wanted || Bare(id.ToString()) == wanted)) { item = id; return true; }
            item = ItemId.None; return false;
        }

        /// <summary>Words of a command; "quoted words" stay together and a leading slash is optional.</summary>
        public static List<string> Tokens(string line)
        {
            var words = new List<string>(); var word = new StringBuilder(); bool quoted = false; int brackets = 0;
            foreach (char c in line.Trim().TrimStart('/'))
            {
                if (c == '"') quoted = !quoted;
                else if (c == ' ' && !quoted && brackets == 0) { if (word.Length > 0) words.Add(word.ToString()); word.Clear(); }
                else
                {
                    if (c == '[') brackets++; else if (c == ']' && brackets > 0) brackets--; // [key:value, key:value] stays one word
                    word.Append(c);
                }
            }
            if (word.Length > 0) words.Add(word.ToString());
            return words;
        }

        static bool Number(string s, out float v) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>A command without its target. False with a message for the player when it makes no sense.</summary>
        public static bool TryParse(List<string> words, out Order order, out string error)
        {
            order = null; error = null;
            if (words.Count == 0 || !IsCommand(words[0])) { error = words.Count == 0 ? "No command." : $"Unknown command: {words[0]}"; return false; }
            var o = new Order { verb = words[0].ToLowerInvariant() };
            var args = words.Skip(1).ToList();
            string usage = $"Usage: {o.verb} {Commands.First(c => c.value == o.verb).hint}";
            if (o.verb == "addbot" || o.verb == "kickbot")
            {
                if (args.Count > 1 || (args.Count == 1 && string.IsNullOrWhiteSpace(args[0]))) { error = usage; return false; }
                o.botName = args.Count == 1 ? args[0] : null;
            }
            else if (TakesParts(o.verb))
            {
                bool amounted = o.verb == "damage" || o.verb == "heal" || o.verb == "health" || o.verb == "break" || o.verb == "infect";
                if (amounted && args.Count > 0 && Number(args[args.Count - 1], out float amount))
                {
                    if (amount < 0 || (o.verb == "health" ? amount > 100 : amount == 0)) { error = o.verb == "health" ? "Health is 0 to 100." : "Amount must be above zero."; return false; }
                    o.amount = amount; args.RemoveAt(args.Count - 1);
                }
                if (!TryParts(string.Join(",", args), o.verb == "sever", out o.parts, out error)) return false;
                // heal and bandage alone mean everything; the rest must say where
                if (o.parts.Length == 0 && !(o.verb == "bandage" || (o.verb == "heal" && o.amount < 0))) { error = usage; return false; }
                if (o.verb == "health" && o.amount < 0) { error = usage; return false; }
                if (o.verb == "damage" && o.amount < 0) o.amount = 10;
                if (o.verb == "break" && o.amount < 0) o.amount = .5f;
                if (o.verb == "infect" && o.amount < 0) o.amount = 60;
            }
            else if (o.verb == "hunger" || o.verb == "thirst" || o.verb == "stamina")
            {
                if (args.Count != 1 || !Number(args[0], out o.amount) || o.amount < 0 || o.amount > 100) { error = usage; return false; }
            }
            else if (o.verb == "settime" || o.verb == "settimescale" || o.verb == "setmovespeed" || o.verb == "setjumpforce")
            {
                if (o.verb == "settime" && args.Count == 1 && args[0].Contains(":"))
                {
                    var parts = args[0].Split(':');
                    if (parts.Length != 2 || parts[0].Length > 2 || parts[1].Length != 2 ||
                        !int.TryParse(parts[0],NumberStyles.None,CultureInfo.InvariantCulture,out int hh) ||
                        !int.TryParse(parts[1],NumberStyles.None,CultureInfo.InvariantCulture,out int mm) ||
                        hh > 24 || mm > 59 || (hh == 24 && mm != 0)) { error = usage; return false; }
                    args[0] = (hh+mm/60f).ToString(CultureInfo.InvariantCulture);
                }
                float min = o.verb == "settimescale" ? .05f : 0, max = o.verb == "settime" ? 24 : 10;
                if (args.Count != 1 || !Number(args[0], out o.amount) || o.amount < min || o.amount > max) { error = usage; return false; }
            }
            else if (o.verb == "tide")
            {
                if (args.Count > 1 || args.Count == 1 && (!Number(args[0], out o.amount) || o.amount < 0 || o.amount > Planet.Tides.Most)) { error = usage; return false; }
                if (args.Count == 0) o.amount = -1;
            }
            else if (o.verb == "flyspeed")
            {
                if (args.Count != 1 || !Number(args[0], out o.amount) || o.amount < 0 || o.amount > 500) { error = usage; return false; }
            }
            else if (o.verb == "revealmap")
            {
                int region = -1;
                if (args.Count > 0 && !TryRegion(string.Join("", args), out region)) { error = $"Unknown biome. Biomes: {string.Join(", ", MapRegions.Select(RegionWord))}."; return false; }
                o.amount = region;
            }
            else if (o.verb == "weather" || o.verb == "setweather") o.word = string.Join(" ", args); // WeatherSystem.Command parses the rest
            else if (o.verb == "research")
            {
                if (args.Count != 1) { error = usage; return false; }
                o.word = args[0];
            }
            else if (o.verb == "gamemode")
            {
                string mode = args.Count == 1 ? args[0].ToLowerInvariant() : "";
                if (mode != "creative" && mode != "survival") { error = usage; return false; }
                o.amount = mode == "creative" ? 1 : 0;
            }
            else if (o.verb == "give")
            {
                if (args.Count < 1 || args.Count > 2) { error = usage; return false; }
                string word = SplitProperties(args[0], out var props, out error);
                if (word == null) return false;
                o.weapons = Bare(word) == "weapons";
                if (!o.weapons && !TryItem(word, out o.item)) { error = $"Unknown item: {word}"; return false; }
                if (props.Count > 0 && (props.Count > 1 || !props.ContainsKey("effect"))) { error = "give only takes mushroom[effect:a,b]."; return false; }
                if (!ApplyProperties(o, props, out error)) return false;
                if (args.Count == 2 && (o.weapons || !int.TryParse(args[1], out o.count) || o.count < 1)) { error = o.weapons ? "give weapons takes no count." : "Count must be a whole number above zero."; return false; }
            }
            else if (o.verb == "spawn" || o.verb == "summon")
            {
                if (!TryPlacing(o, args, usage, out error)) return false;
            }
            else if (o.verb == "tp")
            {
                if (args.Count != 2 || !Number(args[0], out o.x) || !Number(args[1], out o.z)) { error = usage; return false; }
            }
            else if (args.Count > 0 && o.verb != "help") { error = $"{o.verb} takes no arguments."; return false; }
            order = o; return true;
        }

        static bool TryParts(string list, bool limbsOnly, out BodyPart[] parts, out string error)
        {
            error = null;
            var chosen = new HashSet<BodyPart>();
            var every = ((BodyPart[])Enum.GetValues(typeof(BodyPart))).Where(p => !limbsOnly || AnatomicalHealth.IsLimb(p)).ToArray();
            foreach (var word in list.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (Bare(word) == "all") { chosen.UnionWith(every); continue; }
                var match = every.Where(p => Bare(p.ToString()) == Bare(word)).ToArray();
                if (match.Length == 0) { parts = new BodyPart[0]; error = $"Unknown {(limbsOnly ? "limb" : "body part")}: {word}"; return false; }
                chosen.Add(match[0]);
            }
            // head last: a fatal torso or head blow must not stop the limbs being hit
            parts = chosen.OrderByDescending(p => (int)p).ToArray(); return true;
        }

        // ---------- completion ----------

        /// <summary>What could finish the word being typed; <paramref name="start"/> is where that word begins.</summary>
        public static List<Suggestion> Match(string line, IList<string> names, out int start)
        {
            start = line.StartsWith("/") ? 1 : 0;
            bool quoted = false; int brackets = 0;
            for (int i = start; i < line.Length; i++)
            {
                if (line[i] == '"') quoted = !quoted;
                else if (line[i] == '[') brackets++;
                else if (line[i] == ']' && brackets > 0) brackets--;
                else if (line[i] == ' ' && !quoted && brackets == 0) start = i + 1;
            }
            var before = Tokens(line.Substring(0, start));
            bool targeted = before.Count > 0 && !IsCommand(before[0]);
            if (targeted) before.RemoveAt(0);
            string verb = before.Count > 0 ? before[0].ToLowerInvariant() : null;

            IEnumerable<Suggestion> options = Enumerable.Empty<Suggestion>();
            if (verb == null)
            {
                options = Commands;
                if (!targeted) options = options.Concat(Selectors).Concat(names.Select(n => S(n.Contains(' ') ? $"\"{n}\"" : n, "player")));
            }
            else if (verb == "help" && before.Count == 1) options = Commands;
            else if ((verb == "give" || verb == "spawn") && before.Count == 1 && line.IndexOf('[', start) >= 0)
            {
                // inside mushroom[effect:a,b]: first the key, then each effect of the list by itself
                int open = line.IndexOf('[', start);
                if (line.IndexOf(']', open) < 0 && TryItem(line.Substring(start, open - start).Trim('"'), out var held) && Array.IndexOf(ForageArt.Mushrooms, held) >= 0)
                {
                    string inside = line.Substring(open + 1);
                    bool listing = inside.TrimStart().StartsWith("effect:", StringComparison.OrdinalIgnoreCase);
                    start = open + 1;
                    if (listing) start = Mathf.Max(line.LastIndexOf(':'), line.LastIndexOf(',')) + 1;
                    while (start < line.Length && line[start] == ' ') start++;
                    var taken = inside.Split(':', ',').Select(Bare).ToArray();
                    options = !listing ? new[] { S("effect:", "choose what it does") }
                        : ((MushroomProperty[])Enum.GetValues(typeof(MushroomProperty))).Where(MushroomProperties.IsActive)
                            .Select(p => MushroomProperties.Get(p))
                            .Where(p => !taken.Take(taken.Length - 1).Contains(Bare(p.GameId)))
                            .Select(p => S(p.GameId, p.Name));
                }
            }
            else if ((verb == "give" || verb == "spawn") && before.Count == 1)
                options = Enum.GetValues(typeof(ItemId)).Cast<ItemId>().Where(id => id != ItemId.None && Items.Known(id))
                    .Select(id => S(ItemWord(id), "[" + (Items.Get(id).kind ?? "Item").ToLowerInvariant() + "]"))
                    .Concat(verb == "give" ? new[] { S("weapons", "[every one]") } : new Suggestion[0]).OrderBy(s => s.value, StringComparer.Ordinal);
            else if (TakesParts(verb) && (before.Count == 1 || before[before.Count - 1].EndsWith(",")))
            {
                start = Mathf.Max(start, line.LastIndexOf(',') + 1); // each entry of a comma list completes by itself
                options = new[] { S("all", "everything") }.Concat(((BodyPart[])Enum.GetValues(typeof(BodyPart)))
                    .Where(p => verb != "sever" || AnatomicalHealth.IsLimb(p)).Select(p => S(p.ToString().ToLowerInvariant(), "[part]")));
            }
            else if (verb == "summon" && before.Count == 1) options = AllAnimals().Select(s => S(AnimalWord(s), "[animal]")).OrderBy(s => s.value, StringComparer.Ordinal);
            else if ((verb == "spawn" || verb == "summon") && before.Count >= 2 && before.Count <= 4)
                options = new[] { S("~", "from the target"), S("^", "along its view") };
            else if (verb == "revealmap" && before.Count == 1) options = MapRegions.Select(r => S(RegionWord(r), "[biome]"));
            else if (verb == "research" && before.Count == 1)
                options = new[] { S("all", "learn everything"), S("reset", "forget everything") }
                    .Concat(KnowledgeCatalog.Engrams.Select(g => S(g.id, "[engram]"))).Concat(KnowledgeCatalog.Discoveries.Select(d => S(d.id, "[" + d.kind + "]")));
            else if (verb == "gamemode" && before.Count == 1) options = new[] { S("creative", "unlimited"), S("survival", "normal") };
            else if ((verb == "hunger" || verb == "thirst" || verb == "stamina") && before.Count == 1)
                options = new[] { S("0", "empty"), S("50", "half"), S("100", "full") };
            else if (verb == "setweather" && before.Count == 1) options = WeatherKinds;
            else if (verb == "setweather" && before.Count == 2 && WeatherKinds.Take(8).Any(k => k.value == before[1].ToLowerInvariant()))
                options = new[] { S("local", "only around you, drifts with the wind"), S("[number]", "seconds to change") };
            else if (verb == "setweather" && before.Count == 3 && before[2].ToLowerInvariant() == "local") options = new[] { S("[number]", "seconds to build") };

            if (before.Count == 1 && (verb == "setmovespeed" || verb == "setjumpforce" || verb == "settime" || verb == "settimescale"))
                options = new[] { S("[number]", "") };

            string typed = Word(line.Substring(start));
            // like Minecraft, "axe" also finds "stone_axe"
            return options.Where(o => o.value == "[number]" || Word(o.value).StartsWith(typed) || Word(o.value).Contains("_" + typed))
                .OrderBy(o => Word(o.value).StartsWith(typed) ? 0 : 1).ToList();
        }

        static string Word(string s) => s.Trim('"').ToLowerInvariant().Replace(' ', '_');

        // ---------- effects ----------

        /// <summary>Carries an order out on an entity this machine owns and says what happened.</summary>
        public static string Apply(Order order, GameObject target, string name, GameplaySession session, int slot)
        {
            var health = target.GetComponent<AnatomicalHealth>();
            if (!health || !health.hasStateAuthority) return $"{name} cannot be changed from here.";
            bool full = order.verb == "heal" && order.parts.Length == 0;
            if (health.IsDead && !full && order.verb != "respawn" && order.verb != "tp") return $"{name} is dead.";
            var energy = target.GetComponent<PlayerStamina>();
            float scale = Mathf.Max(.01f, health.damageScale); // commands deal exactly what they say, whatever the difficulty
            string where = string.Join(", ", order.parts.Select(p => p.ToString().ToLowerInvariant()));
            if (health.creative && (order.verb == "damage" || order.verb == "break" || order.verb == "infect" || order.verb == "bleed" || order.verb == "stab" || order.verb == "sever")) return $"{name} is in creative and cannot be hurt.";
            switch (order.verb)
            {
                case "gamemode":
                    if (!target.GetComponent<PlayerMotor>() || slot < 0) return $"{name} has no game mode.";
                    if (order.amount > 0) health.ResetHealth();
                    health.creative = order.amount > 0;
                    return $"{name}: {(health.creative ? "creative" : "survival")} mode.";
                case "setmovespeed": case "setjumpforce":
                    if (!target.TryGetComponent(out PlayerMotor body)) return $"{name} cannot move.";
                    if (order.verb == "setmovespeed") body.speedScale = order.amount; else body.jumpScale = order.amount;
                    return $"{name}: {(order.verb == "setmovespeed" ? "move speed" : "jump force")} x{order.amount:0.##}.";
                case "fly":
                    if (!target.TryGetComponent(out PlayerMotor flier)) return $"{name} cannot fly.";
                    flier.flying = !flier.flying; flier.flyVelocity = Vector3.zero;
                    return $"{name}: {(flier.flying ? "flying" : "walking")}.";
                case "showdive":
                    if (!target.GetComponent<PlayerMotor>()) return $"{name} cannot dive.";
                    var shown = target.GetComponent<DiveDebug>(); if (shown) UnityEngine.Object.Destroy(shown); else target.gameObject.AddComponent<DiveDebug>();
                    return $"{name}: dive view {(shown ? "off" : "on")}.";
                case "flyspeed":
                    if (!target.TryGetComponent(out PlayerMotor flyer)) return $"{name} cannot fly.";
                    flyer.flySpeed = order.amount;
                    return $"{name}: fly speed {order.amount:0.#} m/s.";
                case "damage":
                    foreach (var part in order.parts) health.ApplyDamage(part, order.amount / scale);
                    return $"Damaged {name}: {where} by {order.amount:0.#}.";
                case "health":
                    foreach (var part in order.parts)
                    {
                        float want = health.GetRegion(part).maximum * order.amount / 100, have = health.GetHealth(part);
                        if (have > want) health.ApplyDamage(part, want <= 0 ? 100000 : (have - want) / scale); else health.Heal(part, want - have);
                    }
                    return $"Set {name}: {where} to {order.amount:0}%.";
                case "heal":
                    if (full) { health.ResetHealth(); if (energy) energy.SetValue(10000); return $"Healed {name} completely."; }
                    foreach (var part in order.parts) { if (order.amount < 0) { health.Bandage(part); health.Mend(part); } health.Heal(part, order.amount < 0 ? 100000 : order.amount); }
                    return $"Healed {name}: {where}.";
                case "break":
                    foreach (var part in order.parts) health.BreakBone(part, Mathf.Min(1, order.amount));
                    return $"Broke {name}'s bone: {where}.";
                case "infect":
                    foreach (var part in order.parts) health.Infect(part, Mathf.Min(100, order.amount) / 100);
                    return $"Infected {name}: {where}.";
                case "bleed":
                    foreach (var part in order.parts) health.Cut(part);
                    return $"{name} is bleeding: {where}.";
                case "stab":
                    var figure = target.GetComponentInChildren<CharacterPresentation>();
                    foreach (var part in order.parts) if (figure) figure.StabRandom(part); else health.Stab(part, -1);
                    return $"Stabbed {name}: {where}.";
                case "sever":
                    foreach (var part in order.parts) health.Sever(part);
                    return $"Severed from {name}: {where}.";
                case "bandage":
                    foreach (var part in order.parts.Length > 0 ? order.parts : (BodyPart[])Enum.GetValues(typeof(BodyPart))) health.Bandage(part);
                    return $"Bandaged {name}.";
                case "kill":
                    bool creative = health.creative; health.creative = false; health.ApplyDamage(BodyPart.Torso, 100000); health.creative = creative;
                    return $"Killed {name}.";
                case "stamina":
                    if (!energy) return $"{name} has no stamina.";
                    energy.SetValue(energy.Maximum * order.amount / 100); return $"{name}: stamina {order.amount:0}%.";
                case "hunger": case "thirst": case "feed":
                    if (!target.TryGetComponent(out PlayerSurvival survival)) return $"{name} does not eat.";
                    if (order.verb == "hunger") survival.hunger = order.amount / 100;
                    else if (order.verb == "thirst") survival.thirst = order.amount / 100;
                    else survival.hunger = survival.thirst = 1;
                    return order.verb == "feed" ? $"Fed and watered {name}." : $"{name}: {order.verb} {order.amount:0}%.";
                case "give": return Give(order, target.GetComponent<Inventory>(), name);
                case "research":
                    if (!target.TryGetComponent(out PlayerKnowledge mind)) return $"{name} has no knowledge to change here.";

                    return mind.Command(order.word);
                case "respawn":
                    if (slot < 0 || !session) return $"{name} cannot respawn.";
                    session.ResetPlayer(slot); return $"Respawned {name}.";
                case "tp":
                    if (!target.TryGetComponent(out PlayerMotor motor)) return $"{name} cannot be moved.";
                    if (!Physics.Raycast(new Vector3(order.x, 5000, order.z), Vector3.down, out var ground, 10000, 1, QueryTriggerInteraction.Ignore)) return "No ground there.";
                    motor.Teleport(ground.point + Vector3.up * .04f, motor.transform.rotation);
                    return $"Teleported {name} to {order.x:0.#} {ground.point.y:0.#} {order.z:0.#}.";
                default: return $"{order.verb} does nothing to {name}.";
            }
        }

        static string Give(Order order, Inventory pack, string name)
        {
            if (!pack) return $"{name} carries nothing.";
            if (order.weapons)
            {
                foreach (ItemId id in Enum.GetValues(typeof(ItemId)))
                    if (ItemModels.IsTool(id) && pack.Count(id) == 0) pack.Add(id, 1);
                if (pack.Count(ItemId.Arrow) == 0) pack.Add(ItemId.Arrow, 20);
                if (pack.Count(ItemId.Stone) == 0) pack.Add(ItemId.Stone, 20);
                return $"Gave {name} every weapon that fits.";
            }
            int left = order.count;
            if (order.effects == null) left = pack.Add(order.item, order.count);
            else while (left > 0 && pack.Add(Stack(order))) left--;
            return $"Gave {name} {order.count - left} x {Items.Get(order.item).name}" + (left > 0 ? $" ({left} did not fit)" : "") + ".";
        }

#if UNITY_EDITOR
        [UnityEditor.MenuItem("PRIMAL/Checks/Console parsing")]
        static void Check()
        {
            void Require(bool ok, string what) { if (!ok) throw new Exception("Console check failed: " + what); }
            var names = new[] { "Grok", "Old Ana" };
            List<Suggestion> M(string line, out int start) => Match(line, names, out start);
            Order P(string line) => TryParse(Tokens(line), out var o, out _) ? o : null;

            Require(M("", out int at).Count == Commands.Length + Selectors.Length + names.Length && at == 0, "empty line offers commands and targets");
            Require(Commands.Concat(Selectors).All(c => c.hint.IndexOf('<') < 0), "hints are safe inside rich text");
            Require(M("/gi", out at)[0].value == "give" && at == 1, "command completes after a slash");
            Require(M("@", out at).Count == Selectors.Length, "selectors complete");
            Require(M("@a da", out at).Single().value == "damage" && at == 3, "command completes after a target");
            Require(M("old", out at).Single().value == "\"Old Ana\"", "names with spaces are quoted");
            Require(M("/give ", out at).Any(m => m.value == "stone_axe"), "an empty give argument lists items with hidden tooltip categories");
            Require(M("/give bun", out at).Single().value == "bun_mushroom" &&
                P("/give bun_mushroom 2")?.item == ItemId.MushroomBun && P("/give mushroom")?.item == ItemId.Mushroom,
                "mushroom debug aliases stay distinct from the generic inventory name");
            Require(M("/spawn bun", out at).Single().hint == "[item]", "spawn lists mushrooms with a generic hint");
            Require(M("give axe", out at).Any(m => m.value == "stone_axe"), "matches after an underscore");
            Require(M("@p give \"stone a", out at).Single().value == "stone_axe" && at == 8, "completes inside quotes");
            Require(M("damage head,lefta", out at).Single().value == "leftarm" && at == 12, "completes inside a comma list");
            Require(M("sever ", out at).Count == 5, "sever offers limbs and all");
            Require(M("give wood 3", out at).Count == 0, "a count has no suggestions");
            Require(M("setmovespeed ", out at).Any(s => s.value == "[number]"), "number hint survives a space");
            Require(M("give twin_mushroom[", out at).Single().value == "effect:" && at == 19, "a mushroom offers its effect property");
            Require(M("give twin_mushroom[effect:radio", out at).Single().value == "Radioactive" && at == 26, "effects complete with their game IDs");
            const string twoEffects = "give twin_mushroom[effect:Radioactive, big";
            Require(M(twoEffects, out at).Single().value == "Bigfoot" && at == twoEffects.IndexOf("big", StringComparison.Ordinal), "each effect of the list completes");
            Require(M("give twin_mushroom[effect:Radioactive,", out at).All(s => s.value != "Radioactive") && M("give wood[", out at).Count == 0, "no repeats, mushrooms only");
            var mushroom = Stack(P("give twin_mushroom[effect:Noodle Arms,Toxic]")).mushroom;
            Require(mushroom.id.EndsWith(":Noodle Arms+Toxic", StringComparison.Ordinal)
                && MushroomStrains.FromCustomId(mushroom.id, mushroom.shape)?.secondary.property == MushroomProperty.Toxic,
                "display names, including spaces, round-trip as custom mushroom effect IDs");

            Require(Tokens("/give \"Spiked club\"  2").SequenceEqual(new[] { "give", "Spiked club", "2" }), "quoted words");

            var hit = P("damage head,leftarm, leftleg,rightarm 25");
            Require(hit != null && hit.parts.Length == 4 && hit.amount == 25 && hit.parts.Last() == BodyPart.Head, "part list, head last");
            Require(P("damage all").parts.Length == 6 && P("damage all").amount == 10, "all, default amount");
            Require(P("sever all").parts.Length == 4 && P("sever head") == null, "only limbs sever");
            Require(P("heal") != null && P("heal 5") == null && P("damage") == null && P("damage tail 3") == null && P("damage head -1") == null, "bad parts and amounts");
            Require(P("health all 0") != null && P("health all 101") == null && P("health all") == null, "health range");
            Require(P("thirst 40").amount == 40 && P("hunger 200") == null && P("hunger") == null, "vitals range");
            Require(P("give weapons").weapons && P("give wood 0") == null && P("give bogus") == null && P("tp a b") == null && P("kill now") == null, "other arguments");
            Vector3 L(string line) => Locate(P(line), new Vector3(10, 2, 20), Quaternion.Euler(0, 90, 0));
            Require(P("spawn wood").count == 1 && P("spawn wood 5").count == 5 && L("spawn wood") == new Vector3(10, 2, 20), "spawn defaults to the target");
            Require(L("spawn wood 1 2 3") == new Vector3(1, 2, 3) && L("spawn wood ~ ~1 ~-2 4") == new Vector3(10, 3, 18), "world and ~ coordinates");
            Require(Vector3.Distance(L("spawn wood ^1 ^ ^5"), new Vector3(15, 2, 21)) < .001f, "^ is left, up, forward");
            Require(P("spawn wood ^ ~ ^") == null && P("spawn wood 1 2") == null && P("spawn wood a b c") == null && P("spawn bogus") == null && P("spawn wood 65") == null, "bad spawns");
            Require(P("summon bogus") == null && P("summon") == null, "bad summons");
            Require(Tokens("spawn log[diameter:0.4, length:2] 1 2 3").SequenceEqual(new[] { "spawn", "log[diameter:0.4, length:2]", "1", "2", "3" }), "brackets keep their spaces");
            var log = P("spawn log[diameter:0.4, length:2]");
            Require(log != null && Mathf.Abs(Stack(log).timber.Diameter - .4f) < .001f && Mathf.Abs(Stack(log).timber.Length - 2) < .001f && Stack(log).timber.Valid, "log size");
            Require(P("spawn log") != null && P("spawn log[diameter:5]") == null && P("spawn log[length:0.01]") == null && P("spawn log[weight:3]") == null, "log properties");
            Require(P("spawn carcass[type:rabbit]")?.species == "Rabbit" && Stack(P("spawn carcass[type:rabbit]")).food.species == "Rabbit", "carcass type");
            Require(P("spawn carcass[type:human]") == null && P("spawn wood[diameter:1]") == null && P("spawn log[diameter:0.4") == null, "bad properties");
            Require(P("gamemode creative").amount == 1 && P("gamemode survival").amount == 0 && P("gamemode") == null && P("gamemode god") == null, "game modes");
            Require(P("freecam") != null && P("freecam 1") == null && P("settime 13.5").amount == 13.5f && P("settime 25") == null && P("settime 06:30").amount == 6.5f && P("settime 12:60") == null, "freecam and time");
            Require(P("settimescale 2") != null && P("settimescale 0") == null && P("setmovespeed 0") != null && P("setjumpforce 10") != null && P("setjumpforce 10.1") == null && P("setmovespeed") == null, "scales");
            Require(P("revealmap").amount == -1 && P("revealmap grassland").amount == Biomes.Grassland && P("revealmap temperate_woodland").amount == Biomes.Woodland
                && P("revealmap desert").amount == Biomes.Desert && P("revealmap land") == null && P("revealmap bogus") == null, "revealmap biomes");
            foreach (var s in AllAnimals()) Require(P("summon " + AnimalWord(s) + " ~ ~ ~3 2")?.animal == s.displayName, "animal word resolves: " + s.displayName);
            foreach (ItemId id in Enum.GetValues(typeof(ItemId)))
                if (id != ItemId.None && Items.Known(id)) Require(TryItem(ItemWord(id), out var found) && found == id, "item word resolves: " + id);
            Debug.Log("[Primal] Console parsing checks passed.");
        }
#endif
    }
}

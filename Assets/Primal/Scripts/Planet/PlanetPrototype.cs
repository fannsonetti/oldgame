using System;
using System.IO;
using Primal.Gameplay;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>
    /// The looping planet on its own, outside the game: opens a world and lets one walk it, or runs a trial named on the command line
    /// (-planet walk|group|perf|look|host|guest) or by the editor menus. WASD and mouse, Shift sprints, Space jumps, hold F for speed,
    /// E fells the nearest tree, B places a block, G rolls a ball, 1-5 travel to the start, the poles, a fold and the far side.
    /// A world made as a looping planet in the game's menu opens here too, alone or shared; T then travels to the next player.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class PlanetPrototype : MonoBehaviour
    {
        public Material groundMaterial, waterMaterial, objectMaterial; public GameObject playerPrefab; public Camera eye;
        public int seed = 1, sizeKm2 = 16;
        public PlanetWorld World { get; private set; }
        public PlanetSession Session;
        public bool Scripted { get; private set; }
        public float Yaw, Pitch = 18; Vector3 pivot; bool snap = true; public Vector3 Pivot => pivot;
        /// <summary>True in a world entered from the menu.</summary>
        public bool Played { get; private set; }
        PauseMenu pause; int visit; PlanetaryWorld entered;
        public static string Folder = "Temp/PrimalValidation/Planet";

        /// <summary>The value after a command line switch, or of the same name set by an editor menu.</summary>
        public static string Option(string name, string otherwise = null)
        {
            var args = Environment.GetCommandLineArgs(); int i = Array.IndexOf(args, "-" + name); if (i >= 0 && i + 1 < args.Length) return args[i + 1];
#if UNITY_EDITOR
            string set = UnityEditor.SessionState.GetString("Planet." + name, ""); if (set != "") return set;
#endif
            return otherwise;
        }
        static int Number(string name, int otherwise) => int.TryParse(Option(name), out int v) ? v : otherwise;

        void Start()
        {
            Application.runInBackground = true;
            if (SaveSystem.Current != null && SaveSystem.Current.IsPlanet)
            {
                Played = true; Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; Session = gameObject.AddComponent<PlanetSession>(); Session.Play(this, SaveSystem.Current); return;
            }
            Folder = Option("out", Folder); Directory.CreateDirectory(Folder); seed = Number("seed", seed); sizeKm2 = Number("size", sizeKm2); string trial = Option("planet"); Scripted = trial != null;
            if (trial == "host" || trial == "guest") { Session = gameObject.AddComponent<PlanetSession>(); Session.Begin(this, trial == "host"); return; }
            Open(WorldGenerator.Build(seed, Settings())); Arrive("local", null);
            if (Scripted) gameObject.AddComponent<PlanetTrials>().Begin(this, trial); else { Cursor.lockState = CursorLockMode.Locked; Application.targetFrameRate = 120; }
        }

        /// <summary>Settings of a world made without the menu: the looping planet's, or with "-world procedural" a Procedural planet's.</summary>
        public WorldSettings Settings() { var s = Option("world") == "procedural" ? WorldSettings.ProceduralPlanet() : WorldSettings.Planet(); s.sizeKm2 = sizeKm2; return s; }

        public PlanetWorld Open(WorldPlan plan)
        {
            World = new GameObject("Planet").AddComponent<PlanetWorld>(); World.groundMaterial = groundMaterial; World.waterMaterial = waterMaterial; World.objectMaterial = objectMaterial; World.playerPrefab = playerPrefab; World.Open(plan); Primal.World.Enter(entered = new PlanetaryWorld(World));
            World.Shifted += (region, by) => { if (World.Local != null && World.Local.Region == region) { pivot += by; eye.transform.position += by; } }; return World;
        }

        /// <summary>Adds the player of this machine, at a given place or at the world's start.</summary>
        public PlanetPlayer Arrive(string id, Place? at)
        {
            var c = World.Plan.Centre(World.Plan.start); var p = World.Add(id, true, at ?? new Place { x = c.x, z = c.z, y = World.HeightAt(c.x, c.z) + .1f }); p.Motor.jumpHeight = 1.1f; snap = true;
            if (Played)
            {
                var ui = new GameObject("Pause menu", typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler)); ui.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = ui.GetComponent<UnityEngine.UI.CanvasScaler>(); scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
                pause = ui.AddComponent<PauseMenu>(); pause.Bind(p.Body.GetComponent<LocalPlayerInput>());
            }
            return p;
        }

        void OnDestroy() { if (entered != null && Primal.World.Current == entered) Primal.World.Enter(null); if (Played) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; } }

        void Update()
        {
            if (Scripted || World == null || World.Local == null) return; var me = World.Local;
            if (pause && pause.Open) { me.Motor.Simulate(default, Time.deltaTime); return; }
            if (!pause && Input.GetKeyDown(KeyCode.Escape)) Cursor.lockState = CursorLockMode.None; if (Input.GetMouseButtonDown(0)) Cursor.lockState = CursorLockMode.Locked;
            Yaw = Mathf.Repeat(Yaw + Input.GetAxisRaw("Mouse X") * 2.5f, 360); Pitch = Mathf.Clamp(Pitch - Input.GetAxisRaw("Mouse Y") * 2.5f, -60, 80); me.Motor.speedScale = Input.GetKey(KeyCode.F) ? 8 : 1;
            me.Motor.Simulate(new PlayerCommand { move = new Vector2((Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0), (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0)), cameraYaw = Yaw, sprint = Input.GetKey(KeyCode.LeftShift), jump = Input.GetKeyDown(KeyCode.Space) }, Time.deltaTime);
            var ahead = me.At + Quaternion.Euler(0, Yaw, 0) * Vector3.forward * 2;
            if (Input.GetKeyDown(KeyCode.E)) { int tree = me.Region.NearestTree(me.At, out var trunk); if (tree >= 0) { if (!Session) World.Fell(tree); else if ((trunk - me.At).magnitude < 6) Session.AskFell(tree); } }
            if (Input.GetKeyDown(KeyCode.B)) Set(ThingKind.Block, me.Region.Frame.Canonical(ahead + Vector3.up * .5f, Yaw), default);
            if (Input.GetKeyDown(KeyCode.G)) Set(ThingKind.Ball, me.Region.Frame.Canonical(ahead + Vector3.up, Yaw), me.Region.Frame.ToCanonical(Quaternion.Euler(-15, Yaw, 0) * Vector3.forward * 9, ahead));
            if (Played && Input.GetKeyDown(KeyCode.T)) Visit();
            double t = World.Surface.Period, h = t / 2; var start = World.Plan.Centre(World.Plan.start);
            if (Input.GetKeyDown(KeyCode.Alpha1)) World.Send(me, start.x, start.z); if (Input.GetKeyDown(KeyCode.Alpha2)) World.Send(me, t / 4, h); if (Input.GetKeyDown(KeyCode.Alpha3)) World.Send(me, t / 4, 0);
            if (Input.GetKeyDown(KeyCode.Alpha4)) World.Send(me, h, h); if (Input.GetKeyDown(KeyCode.Alpha5)) World.Send(me, start.x + h, start.z);
            if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Alpha5)) snap = true;
        }

        void Set(ThingKind kind, Place at, Vector3 velocity) { if (Session) Session.AskPut(kind, at, velocity); else World.Put(kind, at).Velocity = velocity; }

        /// <summary>Travels to just beside the next of the other players, in turn.</summary>
        public void Visit()
        {
            var others = World.Players.FindAll(p => !p.Local); if (others.Count == 0) return; var to = others[visit++ % others.Count].Place; World.Send(World.Local, to.x + 2, to.z); snap = true;
        }

        void LateUpdate()
        {
            if (World == null || World.Local == null || !eye) return; var want = World.Local.At + Vector3.up * 1.6f; pivot = snap || (want - pivot).sqrMagnitude > 400 ? want : Vector3.Lerp(pivot, want, 1 - Mathf.Exp(-20 * Time.deltaTime)); snap = false;
            var turn = Quaternion.Euler(Pitch, Yaw, 0); float back = Physics.SphereCast(pivot, .25f, turn * Vector3.back, out var hit, 5, 1) ? hit.distance : 5; eye.transform.SetPositionAndRotation(pivot + turn * Vector3.back * back, turn);
        }

        GUIStyle style;
        void Note(Rect at, string text, TextAnchor align = TextAnchor.UpperLeft)
        {
            style.alignment = align; style.normal.textColor = new Color(0, 0, 0, .8f); GUI.Label(new Rect(at.x + 1, at.y + 1, at.width, at.height), text, style); style.normal.textColor = Color.white; GUI.Label(at, text, style);
        }

        /// <summary>In a world entered from the menu: the keys, who is here and how far away, and a name over everyone in sight.</summary>
        void Guide()
        {
            style ??= new GUIStyle(GUI.skin.label) { fontSize = 16 }; string problem = Session.Problem;
            if (problem != null || World == null || World.Local == null)
            {
                var all = new Rect(0, 0, Screen.width, Screen.height); GUI.color = new Color(.035f, .025f, .02f); GUI.DrawTexture(all, Texture2D.whiteTexture); GUI.color = Color.white;
                Note(all, problem == null ? "Making the planet..." : problem + "\nPress Enter to return to the menu.", TextAnchor.MiddleCenter);
                if (problem != null && Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter)) { if (NetworkLobbyService.Instance) NetworkLobbyService.Instance.Leave(); UnityEngine.SceneManagement.SceneManager.LoadScene(0); }
                return;
            }
            if (pause && pause.Open) return; var me = World.Local;
            Note(new Rect(12, 8, 900, 90), "WASD and mouse: move    Shift: run    hold F: 8 times faster    Space: jump\nE: fell a tree within reach    B: place a block    G: roll a ball    T: go to another player\n1: start    2, 3: poles    4: fold    5: far side    Esc: menu");
            var here = new System.Text.StringBuilder(); foreach (var p in World.Players) here.Append(Session.NameOf(p.Id)).AppendLine(p.Local ? " (you)" : $"  {World.Surface.Distance(p.Place.x, p.Place.z, me.Place.x, me.Place.z):0} m"); Note(new Rect(Screen.width - 332, 8, 320, 140), here.ToString(), TextAnchor.UpperRight);
            foreach (var p in World.Players)
            {
                if (p.Local || p.Region != me.Region || !p.Body || !eye) continue; var at = eye.WorldToScreenPoint(p.At + Vector3.up * 2.2f); if (at.z > 0 && at.z < PlanetWorld.ShownWithin) Note(new Rect(at.x - 150, Screen.height - at.y - 24, 300, 24), Session.NameOf(p.Id), TextAnchor.MiddleCenter);
            }
        }

        void OnGUI()
        {
            if (Played) { Guide(); return; }
            if (Scripted || World == null || World.Local == null) return; style ??= new GUIStyle(GUI.skin.label) { fontSize = 16, normal = { textColor = Color.white } }; var p = World.Local.Place; var d = World.Surface.Direction(p.x, p.z);
            GUI.Label(new Rect(12, 8, 900, 120), $"Planet {World.Plan.Seed}, {World.Plan.Settings.sizeKm2} km2: {World.Surface.Period} m around\nplace {p.x:0.0}, {p.z:0.0}  heading {p.yaw:0}  latitude {Mathf.Asin((float)d.z) * Mathf.Rad2Deg:0.0}  longitude {Mathf.Atan2((float)d.y, (float)d.x) * Mathf.Rad2Deg:0.0}\nlocal {World.Local.At.x:0.0}, {World.Local.At.z:0.0}  globe scale {World.Surface.GroundScale(p.x, p.z):0.00}  origin moves {World.Shifts}  patches {World.Local.Region.Patches}  {1 / Mathf.Max(.0001f, Time.smoothDeltaTime):0} fps", style);
        }
    }
}

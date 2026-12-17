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
            Application.runInBackground = true; Folder = Option("out", Folder); Directory.CreateDirectory(Folder); seed = Number("seed", seed); sizeKm2 = Number("size", sizeKm2); string trial = Option("planet"); Scripted = trial != null;
            if (trial == "host" || trial == "guest") { Session = gameObject.AddComponent<PlanetSession>(); Session.Begin(this, trial == "host"); return; }
            Open(WorldGenerator.Build(seed, Settings())); Arrive("local", null);
            if (Scripted) gameObject.AddComponent<PlanetTrials>().Begin(this, trial); else { Cursor.lockState = CursorLockMode.Locked; Application.targetFrameRate = 120; }
        }

        public WorldSettings Settings() { var s = WorldSettings.Procedural(); s.sizeKm2 = sizeKm2; return s; }

        public PlanetWorld Open(WorldPlan plan)
        {
            World = new GameObject("Planet").AddComponent<PlanetWorld>(); World.groundMaterial = groundMaterial; World.waterMaterial = waterMaterial; World.objectMaterial = objectMaterial; World.playerPrefab = playerPrefab; World.Open(plan);
            World.Shifted += (region, by) => { if (World.Local != null && World.Local.Region == region) { pivot += by; eye.transform.position += by; } }; return World;
        }

        /// <summary>Adds the player of this machine, at a given place or at the world's start.</summary>
        public PlanetPlayer Arrive(string id, Place? at)
        {
            var c = World.Plan.Centre(World.Plan.start); var p = World.Add(id, true, at ?? new Place { x = c.x, z = c.z, y = World.HeightAt(c.x, c.z) + .1f }); p.Motor.jumpHeight = 1.1f; snap = true; return p;
        }

        void Update()
        {
            if (Scripted || World == null || World.Local == null) return; var me = World.Local;
            if (Input.GetKeyDown(KeyCode.Escape)) Cursor.lockState = CursorLockMode.None; if (Input.GetMouseButtonDown(0)) Cursor.lockState = CursorLockMode.Locked;
            Yaw = Mathf.Repeat(Yaw + Input.GetAxisRaw("Mouse X") * 2.5f, 360); Pitch = Mathf.Clamp(Pitch - Input.GetAxisRaw("Mouse Y") * 2.5f, -60, 80); me.Motor.speedScale = Input.GetKey(KeyCode.F) ? 8 : 1;
            me.Motor.Simulate(new PlayerCommand { move = new Vector2((Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0), (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0)), cameraYaw = Yaw, sprint = Input.GetKey(KeyCode.LeftShift), jump = Input.GetKeyDown(KeyCode.Space) }, Time.deltaTime);
            var ahead = me.At + Quaternion.Euler(0, Yaw, 0) * Vector3.forward * 2;
            if (Input.GetKeyDown(KeyCode.E)) { int tree = me.Region.Under(me.At)?.Nearest(me.At, out _) ?? -1; if (tree >= 0) World.Fell(tree); }
            if (Input.GetKeyDown(KeyCode.B)) World.Put(ThingKind.Block, me.Region.Frame.Canonical(ahead + Vector3.up * .5f, Yaw));
            if (Input.GetKeyDown(KeyCode.G)) { var ball = World.Put(ThingKind.Ball, me.Region.Frame.Canonical(ahead + Vector3.up, Yaw)); ball.Velocity = me.Region.Frame.ToCanonical(Quaternion.Euler(-15, Yaw, 0) * Vector3.forward * 9, ahead); }
            double t = World.Surface.Period, h = t / 2; var start = World.Plan.Centre(World.Plan.start);
            if (Input.GetKeyDown(KeyCode.Alpha1)) World.Send(me, start.x, start.z); if (Input.GetKeyDown(KeyCode.Alpha2)) World.Send(me, t / 4, h); if (Input.GetKeyDown(KeyCode.Alpha3)) World.Send(me, t / 4, 0);
            if (Input.GetKeyDown(KeyCode.Alpha4)) World.Send(me, h, h); if (Input.GetKeyDown(KeyCode.Alpha5)) World.Send(me, start.x + h, start.z);
            if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Alpha5)) snap = true;
        }

        void LateUpdate()
        {
            if (World == null || World.Local == null || !eye) return; var want = World.Local.At + Vector3.up * 1.6f; pivot = snap || (want - pivot).sqrMagnitude > 400 ? want : Vector3.Lerp(pivot, want, 1 - Mathf.Exp(-20 * Time.deltaTime)); snap = false;
            var turn = Quaternion.Euler(Pitch, Yaw, 0); float back = Physics.SphereCast(pivot, .25f, turn * Vector3.back, out var hit, 5, 1) ? hit.distance : 5; eye.transform.SetPositionAndRotation(pivot + turn * Vector3.back * back, turn);
        }

        GUIStyle style;
        void OnGUI()
        {
            if (Scripted || World == null || World.Local == null) return; style ??= new GUIStyle(GUI.skin.label) { fontSize = 16, normal = { textColor = Color.white } }; var p = World.Local.Place; var d = World.Surface.Direction(p.x, p.z);
            GUI.Label(new Rect(12, 8, 900, 120), $"Planet {World.Plan.Seed}, {World.Plan.Settings.sizeKm2} km2: {World.Surface.Period} m around\nplace {p.x:0.0}, {p.z:0.0}  heading {p.yaw:0}  latitude {Mathf.Asin((float)d.z) * Mathf.Rad2Deg:0.0}  longitude {Mathf.Atan2((float)d.y, (float)d.x) * Mathf.Rad2Deg:0.0}\nlocal {World.Local.At.x:0.0}, {World.Local.At.z:0.0}  globe scale {World.Surface.GroundScale(p.x, p.z):0.00}  origin moves {World.Shifts}  patches {World.Local.Region.Patches}  {1 / Mathf.Max(.0001f, Time.smoothDeltaTime):0} fps", style);
        }
    }
}

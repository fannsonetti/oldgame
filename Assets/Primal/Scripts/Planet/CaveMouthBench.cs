using System.Threading.Tasks;
using Primal.Caves;
using Primal.Gameplay;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>
    /// Test scene for cave mouths (Assets/Scenes/CaveMouthTest.unity). Makes a small planet in the background, finds one of
    /// its caves, shows that cave under the planet's own ground and puts the walker before the mouth. The game does not use
    /// it, and nothing it builds is saved.
    /// </summary>
    public sealed class CaveMouthBench : MonoBehaviour
    {
        [Tooltip("The planet. The same seed and size always give the same caves.")]
        public int seed = 2;
        [Min(4)] public int sizeKm2 = 16;
        [Tooltip("Which of the planet's caves, in the order they are found.")]
        [Min(0)] public int cave;
        public CaveStone stone = CaveStone.GreyStone;
        [Tooltip("The planet's own terrain material.")]
        public Material terrainMaterial;
        public CaveWalker walker;

        static readonly string[] StoneNames = { "Grey stone", "Sandstone", "Basalt", "Limestone", "Coal shale", "Tuff" };

        Task<CaveSiteView> work;
        CaveSiteView view;
        Transform root;
        string seedText, message = "";
        float nextBlow;
        int blows;

        public CaveSiteView View => view;

        void Start() => Begin();
        void OnDestroy() { Clear(); }

        void Begin()
        {
            if (work != null) return;
            seedText = seed.ToString();
            message = "Making the planet and looking for the cave...";
            int planet = seed, size = sizeKm2, number = cave;
            work = Task.Run(() => Prepare(planet, size, number));
        }

        /// <summary>The planet's cave of that number, or null when it has fewer. Safe on any thread.</summary>
        public static CaveSiteView Prepare(int seed, int sizeKm2, int number)
        {
            var settings = WorldSettings.ProceduralPlanet();
            settings.sizeKm2 = sizeKm2;
            var ground = new PlanetGround(WorldGenerator.Build(seed, settings));
            var sites = new CaveSites(new PlanetCaveGround(ground), seed);
            for (int cell = 0; cell < sites.Cells; cell++)
            {
                var site = sites.Find(cell);
                if (site != null && number-- == 0) return new CaveSiteView(site, ground);
            }
            return null;
        }

        void Update()
        {
            Dig();
            if (work == null || !work.IsCompleted) return;
            var done = work;
            work = null;
            if (done.IsFaulted) { message = "Failed: " + done.Exception.GetBaseException().Message; Debug.LogException(done.Exception); return; }
            if (done.Result == null) { message = "This planet has no cave number " + cave + "."; return; }
            Show(done.Result);
        }

        /// <summary>The left button digs where one looks and the right one fills a dig again, as the pick and the hoe do in the game.</summary>
        void Dig()
        {
            if (view == null || walker == null || Cursor.lockState != CursorLockMode.Locked || Time.time < nextBlow) return;
            bool fill = Input.GetMouseButton(1);
            if (!fill && !Input.GetMouseButton(0)) return;
            var eye = walker.eye.transform;
            if (Strike(view, new Ray(eye.position, eye.forward), fill)) blows++;
            nextBlow = Time.time + 0.3f;
        }

        /// <summary>One blow at whatever a view meets within reach, with the game's own measures.</summary>
        public static bool Strike(CaveSiteView view, Ray ray, bool fill)
        {
            if (!Physics.Raycast(ray, out var hit, GroundRules.Reach) || hit.collider is CharacterController) return false;
            return fill ? view.Strike(hit.point, GroundRules.FillRadius, true) : view.Dig(hit.point, ray.direction, out _);
        }

        void Show(CaveSiteView next)
        {
            Clear();
            blows = 0;
            view = next;
            root = new GameObject("Cave site") { hideFlags = HideFlags.DontSave }.transform;
            root.SetParent(transform, false);
            view.Raise(root, terrainMaterial, stone);
            var site = view.Site;
            var report = site.Cave.Report;
            message = site.Cave.Size.Name + " cave in cell " + site.Cell + ": " + report.Chambers + " chambers, " + report.Loops + " loops\n"
                + "mouth " + site.MouthHeight.ToString("0") + " m above the sea, least rock above " + site.LeastCover.ToString("0.0") + " m";
            // The sun shines at the mouth, whichever way it faces.
            if (RenderSettings.sun != null) RenderSettings.sun.transform.rotation = Quaternion.Euler(42f, (float)site.Facing + 215f, 0f);
            if (walker == null) return;
            var start = site.Mouth + CaveVec2.FromHeading(site.Facing) * 5.0;
            var feet = view.At(start, site.MouthHeight);
            if (Physics.Raycast(feet + Vector3.up * 20f, Vector3.down, out var hit, 40f)) feet = hit.point;
            walker.Place(feet + Vector3.up * 0.1f, (float)site.Facing + 180f);
        }

        void Clear()
        {
            if (root != null) Destroy(root.gameObject);
            view?.Dispose();
            root = null;
            view = null;
        }

        void OnGUI()
        {
            GUILayout.BeginArea(new Rect(12, 12, 340, 235), GUI.skin.box);
            GUI.enabled = work == null;
            GUILayout.BeginHorizontal();
            GUILayout.Label("Planet", GUILayout.Width(45));
            seedText = GUILayout.TextField(seedText ?? "", GUILayout.Width(80));
            if (GUILayout.Button("Go") && int.TryParse(seedText, out int typed)) { seed = typed; cave = 0; Begin(); }
            GUILayout.Label("Cave " + (cave + 1), GUILayout.Width(55));
            if (GUILayout.Button("<") && cave > 0) { cave--; Begin(); }
            if (GUILayout.Button(">")) { cave++; Begin(); }
            GUILayout.EndHorizontal();
            GUI.enabled = true;
            var picked = (CaveStone)GUILayout.SelectionGrid((int)stone, StoneNames, 3);
            if (picked != stone) { stone = picked; view?.SetStone(stone); }
            GUILayout.Label(message);
            GUILayout.Label("WASD: walk   Shift: run   Space: jump   F: torch\nLeft mouse: dig   Right mouse: fill   (" + blows + " blows)\nTab: free the mouse   R: back to the mouth");
            GUILayout.EndArea();
            GUI.Label(new Rect(Screen.width / 2 - 4, Screen.height / 2 - 11, 20, 22), "+");
        }
    }
}

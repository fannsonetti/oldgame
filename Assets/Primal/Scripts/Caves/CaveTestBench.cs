using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Primal.Caves
{
    /// <summary>
    /// Standalone bench for the cave generator (Assets/Scenes/CaveTest.unity). Change the seed, size or view in the
    /// Inspector, or in the panel while playing. Nothing it builds is saved with the scene.
    /// Cave plan (x, y) becomes local (x, 0, y).
    /// </summary>
    [ExecuteAlways]
    public sealed class CaveTestBench : MonoBehaviour
    {
        public enum SizePreset { Small, Medium, Large, Custom }
        public enum Walls { Rock, Blockout }

        [Header("Cave")]
        [Tooltip("World seed. The same seed, cave number and size always give the same cave.")]
        public int seed = 1;
        [Tooltip("Which of the world's caves to build.")]
        [Min(0)] public int caveIndex;
        public SizePreset size = SizePreset.Medium;
        [Tooltip("Used when Size is Custom.")]
        public CaveSizeSettings custom = CaveSizeSettings.Medium();

        [Header("View")]
        [Tooltip("Rock walls, or flat walls coloured by kind of module.")]
        public Walls walls = Walls.Rock;
        public Material rock;
        public bool showCeiling;
        public bool showBoundaries = true;
        public bool showSockets = true;
        public bool showConnections = true;

        [Header("Result")]
        [TextArea(3, 8)] public string report = "";

        /// <summary>Just over the floor, so the drawings line up with the rooms from every angle. They are drawn over everything.</summary>
        const float DrawingHeight = 0.05f;

        static readonly Color[] KindColours =
        {
            new Color(0.45f, 0.40f, 0.33f), new Color(0.62f, 0.54f, 0.38f), new Color(0.36f, 0.45f, 0.55f), new Color(0.48f, 0.30f, 0.28f),
        };

        readonly List<Object> built = new List<Object>();
        Transform root;
        bool dirty;
        string seedText;

        public CaveGenerationResult Result { get; private set; }

        /// <summary>Holds the built modules. Their colliders are the walls, floor and ceiling as shown.</summary>
        public Transform Root => root;

        void OnEnable() { dirty = true; }
        void OnValidate() { dirty = true; }
        void OnDisable() { Clear(); }

        void Update()
        {
            if (dirty) Regenerate();
        }

        [ContextMenu("Regenerate")]
        public void Regenerate()
        {
            dirty = false;
            Clear();
            seedText = seed.ToString();
            var settings = Settings();
            Result = CaveGenerator.Generate(seed, settings, caveIndex);
            report = Describe(Result);

            root = new GameObject("Generated cave") { hideFlags = HideFlags.DontSave }.transform;
            root.SetParent(transform, false);
            if (Result.Ok) Build(Result.Layout);
        }

        [ContextMenu("Next Seed")]
        public void NextSeed() { seed++; Regenerate(); }

        [ContextMenu("Previous Seed")]
        public void PreviousSeed() { seed--; Regenerate(); }

        CaveSizeSettings Settings()
        {
            switch (size)
            {
                case SizePreset.Small: return CaveSizeSettings.Small();
                case SizePreset.Medium: return CaveSizeSettings.Medium();
                case SizePreset.Large: return CaveSizeSettings.Large();
                default: return custom;
            }
        }

        static string Describe(CaveGenerationResult r)
        {
            if (!r.Ok) return "No valid cave in " + r.Attempts + " attempts. Last problem: " + (r.Failures.Count > 0 ? r.Failures[r.Failures.Count - 1] : "none");
            var p = r.Report;
            return p.Modules + " modules: " + p.Chambers + " chambers, " + p.Junctions + " junctions, " + p.DeadEnds + " dead ends, " + p.Passages + " passages\n"
                + p.Loops + " loops, " + p.Pillars + " pillars, longest passage run " + p.LongestPassageRun + "\n"
                + "floors from " + p.Lowest.ToString("0.0") + " to " + p.Highest.ToString("0.0") + " m, steepest " + p.SteepestSlope.ToString("0") + " degrees\n"
                + "Valid on attempt " + r.Attempts + ", fingerprint " + CaveGenerator.Fingerprint(r.Layout).ToString("x16");
        }

        void Build(CaveLayout layout)
        {
            var materials = new Material[KindColours.Length];
            for (int i = 0; i < materials.Length; i++) materials[i] = Keep(new Material(Shader.Find("Standard")) { color = KindColours[i] });

            bool rocky = walls == Walls.Rock && rock != null;
            foreach (var module in layout.Modules)
            {
                var go = Child(module.Index + " " + module.Def.Id);
                var r = go.AddComponent<MeshRenderer>();
                Mesh shown, solid;
                if (rocky)
                {
                    var shape = CaveRock.Build(layout, module.Index, showCeiling);
                    shown = shape.ToMesh();
                    solid = showCeiling ? shown : CaveRock.Build(layout, module.Index).ToMesh();
                    r.sharedMaterial = rock;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    var shade = Child(go.name + " shadow");
                    shade.AddComponent<MeshFilter>().sharedMesh = Keep(shape.ToShadowMesh());
                    var s = shade.AddComponent<MeshRenderer>();
                    s.sharedMaterial = rock;
                    s.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                }
                else
                {
                    shown = CaveBlockoutMesh.Build(layout, module.Index, showCeiling);
                    solid = CaveBlockoutMesh.Build(layout, module.Index, true);
                    r.sharedMaterial = materials[(int)module.Def.Kind];
                }
                go.AddComponent<MeshFilter>().sharedMesh = Keep(shown);
                // The ceiling is always solid, shown or not.
                go.AddComponent<MeshCollider>().sharedMesh = Keep(solid);
            }

            // Drawn over everything, so the structure shows through the ceiling as well.
            var ink = Keep(new Material(Shader.Find("Hidden/Internal-Colored")) { renderQueue = 4000 });
            ink.SetInt("_ZTest", (int)CompareFunction.Always);
            ink.SetInt("_ZWrite", 0);
            ink.SetInt("_Cull", (int)CullMode.Off);
            if (showBoundaries) Draw(CaveDebugMesh.Boundaries(layout, DrawingHeight), ink, 0);
            if (showConnections) Draw(CaveDebugMesh.Connections(layout, DrawingHeight), ink, 1);
            if (showSockets) Draw(CaveDebugMesh.Sockets(layout, DrawingHeight), ink, 2);
        }

        void Draw(Mesh mesh, Material material, int order)
        {
            var go = Child(mesh.name);
            go.AddComponent<MeshFilter>().sharedMesh = Keep(mesh);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.sortingOrder = order;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        GameObject Child(string name)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(root, false);
            return go;
        }

        T Keep<T>(T item) where T : Object
        {
            item.hideFlags = HideFlags.DontSave;
            built.Add(item);
            return item;
        }

        void Clear()
        {
            if (root != null) Remove(root.gameObject);
            foreach (var item in built) if (item != null) Remove(item);
            built.Clear();
            root = null;
        }

        static void Remove(Object item)
        {
            if (Application.isPlaying) Destroy(item);
            else DestroyImmediate(item);
        }

        void OnGUI()
        {
            if (!Application.isPlaying) return;
            GUILayout.BeginArea(new Rect(12, 12, 330, 395), GUI.skin.box);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Seed", GUILayout.Width(40));
            seedText = GUILayout.TextField(seedText ?? "", GUILayout.Width(100));
            if (GUILayout.Button("Go") && int.TryParse(seedText, out int typed)) { seed = typed; dirty = true; }
            if (GUILayout.Button("<")) { seed--; dirty = true; }
            if (GUILayout.Button(">")) { seed++; dirty = true; }
            GUILayout.EndHorizontal();

            var picked = (SizePreset)GUILayout.Toolbar((int)size, new[] { "Small", "Medium", "Large", "Custom" });
            if (picked != size) { size = picked; dirty = true; }
            if (size == SizePreset.Custom)
            {
                custom.Chambers = Slider("Chambers", custom.Chambers, 2, 16);
                custom.Junctions = Slider("Junctions", custom.Junctions, 1, 12);
                custom.Loops = Slider("Loops", custom.Loops, 0, 7);
                custom.DeadEnds = Slider("Dead ends", custom.DeadEnds, 0, 10);
                custom.MaxSlope = Slider("Steepest slope", (int)custom.MaxSlope, 0, 35);
            }
            var shown = (Walls)GUILayout.Toolbar((int)walls, new[] { "Rock", "Blockout" });
            if (shown != walls) { walls = shown; dirty = true; }
            Toggle(ref showCeiling, "Ceiling");
            Toggle(ref showBoundaries, "Module boundaries");
            Toggle(ref showSockets, "Sockets");
            Toggle(ref showConnections, "Connections (loop closers in magenta)");
            GUILayout.Label(report);
            GUILayout.Label("Right mouse: look   WASD, Q, E: fly   Shift: faster   F: torch");
            GUILayout.EndArea();
        }

        int Slider(string label, int value, int low, int high)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label + " " + value, GUILayout.Width(120));
            int now = Mathf.RoundToInt(GUILayout.HorizontalSlider(value, low, high));
            GUILayout.EndHorizontal();
            if (now != value) dirty = true;
            return now;
        }

        void Toggle(ref bool value, string label)
        {
            bool now = GUILayout.Toggle(value, label);
            if (now != value) { value = now; dirty = true; }
        }
    }
}

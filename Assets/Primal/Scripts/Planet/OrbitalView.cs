using System.Collections.Generic;
using System.Text;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>
    /// PROTOTYPE, developer only. The whole planet as one mesh whose vertices slide from flat ground to a sphere as a free-flight camera rises
    /// (F9 toggles it). Every vertex is one canonical place of the plan, so its height, colour and coast come from the same data as the playable
    /// ground. Its flat position is that place's copy nearest the camera; its sphere position is <see cref="WorldGen.PlanetSurface.Direction"/>.
    /// The sphere is placed so that the point under the camera stays on the flat ground, and the blend is <see cref="OrbitalAltitude.BlendAt"/>.
    /// Near the focus the sphere is shrunk by the ground's local scale (<see cref="WorldGen.PlanetSurface.GroundScale"/>), so that metres on it match
    /// metres walked there; the shrink fades out as the blend reaches 1. Physics stays flat: the real tiles keep their colliders and are only hidden.
    /// </summary>
    public sealed class OrbitalView : MonoBehaviour
    {
        [Header("Provisional, to be set by looking at it")]
        public OrbitalAltitude altitude = OrbitalAltitude.Default;
        [Tooltip("Longitude columns of the planet mesh; rows are half as many. Fewer columns if the world is small.")] public int maxColumns = 512;
        [Tooltip("From this blend on the real ground, sea and far ground are hidden and this mesh is drawn instead.")] public float hideTilesAtBlend = .02f;
        public float rebuildMetres = 256, minScale = .4f, maxScale = 1.6f;
        public KeyCode toggleKey = KeyCode.F9;
        public bool showHud = true;

        PlanetWorld world; Mesh mesh; Material material; MeshRenderer drawing; Camera cam, main;
        int cols, rows; float step;
        // one entry per grid node, in node order (column, then row)
        Vector4[] dirs; Color32[] colours; Vector3[] canon; Vector2[] places; double[] heights;
        PlanetFrame builtFrame; int builtX, builtZ; bool builtTurned; Vector3 builtAt;
        readonly List<Vector3> verts = new List<Vector3>(), normals = new List<Vector3>(); readonly List<Vector4> uvs = new List<Vector4>(); readonly List<Color32> cols32 = new List<Color32>(); readonly List<int> faces = new List<int>();
        bool shifted; MonoBehaviour playerInput; float yawLook, pitchLook;
        public bool Flying { get; private set; }
        public float Blend { get; private set; }
        public float Height { get; private set; }
        public float Scale { get; private set; }
        string status = "";

        public void Open(PlanetWorld planet, OrbitalAltitude set) { world = planet; altitude = set; world.Shifted += (r, by) => shifted = true; }

        // ------------------------------------------------------------------ the mesh
        void Build()
        {
            var surface = world.Surface; cols = Mathf.Clamp(surface.Period / WorldPlan.Cell / 2 * 2, 16, maxColumns); rows = cols / 2; step = surface.Period / (float)cols;
            int n = cols * (rows + 1); dirs = new Vector4[n]; colours = new Color32[n]; canon = new Vector3[n]; places = new Vector2[n]; heights = new double[n];
            for (int j = 0; j <= rows; j++)
                for (int i = 0; i < cols; i++)
                {
                    int k = Node(i, j); double x = i * (double)step, z = j * (double)step;
                    double h = world.Ground.Height(x, z, out double water), raw = h; bool sea = h < 0 && double.IsNaN(water); if (sea) h = 0; heights[k] = h;
                    var d = surface.Direction(x, z); dirs[k] = new Vector4((float)d.x, (float)d.y, (float)d.z, (float)h); places[k] = new Vector2((float)x, (float)z);
                    Color c; if (sea) { c = Color.Lerp(new Color(.16f, .38f, .55f), new Color(.04f, .12f, .3f), Mathf.Clamp01((float)(-raw / 60))); }
                    else c = Biomes.All[world.Ground.Paint(x, z, h, water)].color;
                    colours[k] = c;
                }
            for (int j = 0; j <= rows; j++)
                for (int i = 0; i < cols; i++)
                {
                    double dx = heights[Node(i + 1, j)] - heights[Node(i - 1, j)], dz = heights[Node(i, Mathf.Min(j + 1, rows))] - heights[Node(i, Mathf.Max(j - 1, 0))];
                    canon[Node(i, j)] = new Vector3((float)(-dx / (2 * step)), 1, (float)(-dz / (2 * step) * (j == 0 || j == rows ? 2 : 1))).normalized;
                }
            mesh = new Mesh { name = "Orbital planet", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; mesh.MarkDynamic();
            material = new Material(Shader.Find("Primal/Orbital Surface"));
            var go = new GameObject("Orbital Planet"); go.transform.SetParent(transform, false); go.AddComponent<MeshFilter>().sharedMesh = mesh;
            drawing = go.AddComponent<MeshRenderer>(); drawing.sharedMaterial = material; drawing.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; drawing.receiveShadows = false;
            Debug.Log($"[Primal] Orbital view: {cols}x{rows} cells of {step:0.0} m, {n} nodes.");
        }

        int Node(int i, int j) => (j * cols) + ((i % cols) + cols) % cols;

        /// <summary>Puts every node at its flat place nearest the camera, and cuts tears: a triangle that would reach across the planet gets its own corners.</summary>
        void Layout(PlanetFrame frame, Vector3 near)
        {
            int n = dirs.Length; verts.Clear(); normals.Clear(); uvs.Clear(); cols32.Clear(); faces.Clear();
            for (int k = 0; k < n; k++) { Flat(frame, k, near, out var p, out var nm); verts.Add(p); normals.Add(nm); uvs.Add(dirs[k]); cols32.Add(colours[k]); }
            float tear = step * 3;
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < cols; i++)
                {
                    int a = Node(i, j), b = Node(i + 1, j), c = Node(i, j + 1), d = Node(i + 1, j + 1);
                    Add(frame, a, c, b, tear); Add(frame, b, c, d, tear);
                }
            mesh.Clear(); mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32; mesh.SetVertices(verts); mesh.SetNormals(normals); mesh.SetUVs(0, uvs); mesh.SetColors(cols32); mesh.SetTriangles(faces, 0, false);
            mesh.bounds = new Bounds(near, Vector3.one * 1e6f);
            builtFrame = frame; builtX = frame.TileX; builtZ = frame.TileZ; builtTurned = frame.Turned; builtAt = near; shifted = false;
        }

        void Flat(PlanetFrame frame, int k, Vector3 near, out Vector3 p, out Vector3 n)
        {
            p = frame.Local(new Place { x = places[k].x, z = places[k].y, y = (float)(heights[k] + WorldPlan.SeaLevel) }, near, out float yaw);
            var c = canon[k]; n = Mathf.Abs(Mathf.DeltaAngle(yaw, 0)) > 90 ? new Vector3(-c.x, c.y, -c.z) : c;
        }

        void Add(PlanetFrame frame, int a, int b, int c, float tear)
        {
            Vector3 pa = verts[a], pb = verts[b], pc = verts[c];
            if (Mathf.Abs(pa.x - pb.x) < tear && Mathf.Abs(pa.z - pb.z) < tear && Mathf.Abs(pa.x - pc.x) < tear && Mathf.Abs(pa.z - pc.z) < tear) { faces.Add(a); faces.Add(b); faces.Add(c); return; }
            // a tear: copy the corners that lie far from the first, taking the copy of the ground that lies nearest to it
            int Own(int k, Vector3 first) { if (Mathf.Abs(verts[k].x - first.x) < tear && Mathf.Abs(verts[k].z - first.z) < tear) return k; Flat(frame, k, first, out var p, out var nm); verts.Add(p); normals.Add(nm); uvs.Add(dirs[k]); cols32.Add(colours[k]); return verts.Count - 1; }
            faces.Add(a); faces.Add(Own(b, pa)); faces.Add(Own(c, pa));
        }

        // ------------------------------------------------------------------ each frame
        void Update()
        {
            if (world == null || world.Local == null) return;
            if (Input.GetKeyDown(toggleKey)) Toggle();
            if (Flying) Fly();
        }

        public Camera Camera => cam;
        public void Toggle() { if (Flying) Leave(); else Enter(); }
        void Enter()
        {
            main = Camera.main; if (!main) return; if (mesh == null) Build();
            var go = new GameObject("Orbital Camera"); cam = go.AddComponent<Camera>(); cam.CopyFrom(main); cam.depth = main.depth + 10; go.transform.SetPositionAndRotation(main.transform.position, main.transform.rotation);
            var look = go.transform.eulerAngles; yawLook = look.y; pitchLook = look.x > 180 ? look.x - 360 : look.x;
            main.enabled = false; Flying = true; drawing.enabled = true;
            playerInput = world.Local.Motor ? world.Local.Motor.GetComponent<Gameplay.LocalPlayerInput>() : null; if (playerInput) playerInput.enabled = false;
            Debug.Log("[Primal] Orbital view on. WASD fly, Space up, Ctrl down, Shift fast, mouse looks, F9 returns.");
        }

        void Leave()
        {
            Flying = false; world.Hidden = false; if (drawing) drawing.enabled = false; if (main) main.enabled = true; if (cam) Destroy(cam.gameObject); if (playerInput) playerInput.enabled = true;
        }

        void OnDestroy() { if (Flying) Leave(); if (mesh) Destroy(mesh); if (material) Destroy(material); }

        void Fly()
        {
            var frame = world.Local.Region.Frame; var t = cam.transform;
            yawLook += Input.GetAxis("Mouse X") * 2.2f; pitchLook = Mathf.Clamp(pitchLook - Input.GetAxis("Mouse Y") * 2.2f, -89, 89); t.rotation = Quaternion.Euler(pitchLook, yawLook, 0);
            // speed grows with height, so that the way up and down takes a few seconds at any world size
            float speed = Mathf.Max(8, Height * .6f) * (Input.GetKey(KeyCode.LeftShift) ? 4 : 1);
            var move = t.forward * Input.GetAxisRaw("Vertical") + t.right * Input.GetAxisRaw("Horizontal") + Vector3.up * ((Input.GetKey(KeyCode.Space) ? 1 : 0) - (Input.GetKey(KeyCode.LeftControl) ? 1 : 0));
            var at = t.position + move * (speed * Time.deltaTime);
            var plane = frame.Plane(at); double ground = Mathf.Max(0, (float)world.Ground.Height(plane.x, plane.z, out _)) + WorldPlan.SeaLevel;
            at.y = Mathf.Max(at.y, (float)ground + 2); t.position = at;
            Drive(frame, at, plane, ground);
        }

        /// <summary>Sets the morph for a camera at a local point: the blend, the sphere's size and its turn to the local axes.</summary>
        void Drive(PlanetFrame frame, Vector3 at, (double x, double z) plane, double ground)
        {
            var surface = world.Surface; Height = (float)(at.y - ground); Blend = altitude.BlendAt(Height, surface);
            cam.farClipPlane = Mathf.Max(main.farClipPlane, (Height + 2.2f * (float)surface.Radius) * 1.05f); cam.nearClipPlane = Mathf.Max(main.nearClipPlane, Height * .005f); // the camera copied the player's, which sees a few hundred metres
            if (shifted || frame != builtFrame || frame.TileX != builtX || frame.TileZ != builtZ || frame.Turned != builtTurned || Flat2(at - builtAt) > rebuildMetres) Layout(frame, at);
            // the sphere's east, up and north where the camera is; the map is conformal, so the two ground directions are square to each other
            const double e = 2; var up = Norm(surface.Direction(plane.x, plane.z));
            var east = Norm(Sub(surface.Direction(plane.x + e, plane.z), surface.Direction(plane.x - e, plane.z))); var north = Norm(Sub(surface.Direction(plane.x, plane.z + e), surface.Direction(plane.x, plane.z - e)));
            double sign = frame.Turned ? -1 : 1; Scale = Mathf.Clamp((float)surface.GroundScale(plane.x, plane.z), minScale, maxScale);
            float radius = (float)surface.Radius * Mathf.Lerp(Scale, 1, Blend);
            material.SetVector("_AxisE", V(east, sign)); material.SetVector("_AxisU", V(up, 1)); material.SetVector("_AxisN", V(north, sign));
            material.SetVector("_Focus", new Vector4(at.x, (float)ground, at.z, (float)(ground - WorldPlan.SeaLevel)));
            bool tiles = Blend < hideTilesAtBlend; material.SetVector("_Morph", new Vector4(Blend, radius, 0, 0));
            world.Hidden = !tiles; drawing.enabled = !tiles; // below the threshold the real game is drawn as it always is
            double hand = (east.x * north.y - east.y * north.x) * up.z + (east.y * north.z - east.z * north.y) * up.x + (east.z * north.x - east.x * north.z) * up.y;
            status = $"height {Height:0} m = {Height / (2 * surface.Radius):0.00} diameters   blend {Blend:0.00}   ground scale {Scale:0.00}   sphere radius {radius:0} m   handedness {(hand > 0 ? "+" : "-")}";
        }

        static float Flat2(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);
        static (double x, double y, double z) Sub((double x, double y, double z) a, (double x, double y, double z) b) => (a.x - b.x, a.y - b.y, a.z - b.z);
        static (double x, double y, double z) Norm((double x, double y, double z) a) { double l = System.Math.Sqrt(a.x * a.x + a.y * a.y + a.z * a.z); return (a.x / l, a.y / l, a.z / l); }
        static Vector4 V((double x, double y, double z) a, double s) => new Vector4((float)(a.x * s), (float)(a.y * s), (float)(a.z * s), 0);

        void OnGUI() { if (Flying && showHud) GUI.Label(new Rect(12, 8, 1000, 24), status, new GUIStyle(GUI.skin.label) { fontSize = 16, normal = { textColor = Color.yellow } }); }

        // ------------------------------------------------------------------ measuring the ground against the sphere
        /// <summary>How far the flat ground is from the sphere: the ground scale by latitude, and the walk along lines of the plane against the great circle it follows.</summary>
        public static string Measure(PlanetSurface surface)
        {
            var text = new StringBuilder($"Period {surface.Period} m, radius {surface.Radius:0.0} m, equator of the sphere {2 * System.Math.PI * surface.Radius:0} m, period / equator {surface.Period / (2 * System.Math.PI * surface.Radius):0.000}\n");
            const int bins = 9, n = 256; var low = new double[bins]; var high = new double[bins]; var sum = new double[bins]; var count = new int[bins];
            for (int b = 0; b < bins; b++) { low[b] = 1e9; high[b] = 0; }
            for (int j = 0; j < n / 2; j++)
                for (int i = 0; i < n; i++)
                {
                    double x = (i + .5) / n * surface.Period, z = (j + .5) / n * surface.Period, s = surface.GroundScale(x, z), lat = System.Math.Abs(System.Math.Asin(surface.Direction(x, z).z)) * 180 / System.Math.PI;
                    int b = System.Math.Min(bins - 1, (int)(lat / 10)); low[b] = System.Math.Min(low[b], s); high[b] = System.Math.Max(high[b], s); sum[b] += s; count[b]++;
                }
            for (int b = 0; b < bins; b++) text.AppendLine($"|latitude| {b * 10}-{b * 10 + 10}: ground scale min {low[b]:0.000} mean {sum[b] / System.Math.Max(1, count[b]):0.000} max {high[b]:0.000}");
            foreach (double f in new[] { .125, .25, .375, .5 })
            {
                double length = 0; var last = surface.Direction(0, f * surface.Period); const int m = 4096;
                for (int i = 1; i <= m; i++) { var d = surface.Direction(i / (double)m * surface.Period, f * surface.Period); double dot = System.Math.Max(-1, System.Math.Min(1, last.x * d.x + last.y * d.y + last.z * d.z)); length += System.Math.Acos(dot) * surface.Radius; last = d; }
                text.AppendLine($"walk along z = {f:0.000} of the period: flat {surface.Period} m, the same line on the sphere {length:0} m, ratio {surface.Period / length:0.000}");
            }
            return text.ToString();
        }
    }

}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Primal
{
    /// <summary>
    /// The hand-placed layout of the central grasslands: landmarks (tors, cliffs, arches, caves, ancient trees, fallen trees,
    /// burrows, carcasses...) and zones that steer the scatter and wildlife (groves, thickets, flower meadows, deposits, warrens,
    /// dens, open land kept for settlements). Baked by PrimalWorldGenerator.GrasslandPass into Resources/World/GrasslandFeatures.json,
    /// so every machine in a shared world reads the same plan.
    /// </summary>
    [System.Serializable]
    public sealed class GrasslandPlan
    {
        /// <summary>x2/z2: the far end of linear features (cliffs, fallen trees, stepping stones). y: a fixed top height (0 = on the ground).</summary>
        [System.Serializable] public struct Landmark { public string kind, name; public float x, z, x2, z2, y, yaw, size; public int seed; }
        /// <summary>Kinds: open, clearing, clear, copse, thicket, flowers, mushrooms, tallgrass, flint, stone, sticks, bones, warren, den,
        /// and by the water reeds, damp (ferns, rank grass) and bankstones. Landmark kind "falls": x/z the edge, x2/z2 the foot, y the lip.
        /// The river environment pass adds reedbed (reeds, cattails, sedge), sedge, lilies (y: the water surface), gravel (stones,
        /// flint, cobbles), driftwood, riverbush and watertrees, and marks for later systems that grow nothing: drink, fishing, clay.</summary>
        [System.Serializable] public struct Zone { public string kind; public float x, z, r, y; }

        public Landmark[] landmarks = new Landmark[0];
        public Zone[] zones = new Zone[0];

        /// <summary>The current world's plan.</summary>
        public static GrasslandPlan Current => World.Current.Features;
        public static void Reload() => World.Current.Reload();

        /// <summary>Indices of the zones that reach into a rectangle.</summary>
        public void Overlapping(float x0, float z0, float x1, float z1, List<int> into)
        {
            into.Clear();
            for (int i = 0; i < zones.Length; i++) { var z = zones[i]; if (z.x + z.r >= x0 && z.x - z.r <= x1 && z.z + z.r >= z0 && z.z - z.r <= z1) into.Add(i); }
        }
    }

    /// <summary>
    /// Builds each named landmark with mesh colliders on the stone and capsules on
    /// trunks and logs. Everything is low-poly, flat-shaded and coloured per vertex like the rest of the world.
    /// </summary>
    public sealed class GrasslandFeatures : MonoBehaviour
    {
        sealed class Parts { public readonly MeshBuilder rock = new MeshBuilder(), bark = new MeshBuilder(), leaves = new MeshBuilder(), plain = new MeshBuilder(); public Transform root; }

        CampsiteEnvironment env; Terrain terrain; Material plain;
        List<Vector2> hollows; // caves and shelters: cliffs leave room for them
        public int Landmarks { get; private set; }

        static readonly Color Granite = new Color(.96f, .94f, .9f), RedStone = new Color(1, .84f, .7f), WetStone = new Color(.82f, .86f, .88f),
            Bark = new Color(.92f, .86f, .8f), Leaf = new Color(.78f, .9f, .68f), Bone = new Color(.86f, .83f, .74f), Earth = new Color(.66f, .52f, .38f);

        public void Begin(CampsiteEnvironment environment, Terrain world)
        {
            env = environment; terrain = world; var plan = GrasslandPlan.Current;
            if (plan == null || !terrain || !env) return;
            plain = PlainMaterial(env);
            hollows = new List<Vector2>();
            foreach (var l in plan.landmarks) if (l.kind == "cave" || l.kind == "shelter") hollows.Add(new Vector2(l.x, l.z));
            foreach (var l in plan.landmarks)
            {
                var root = new GameObject(string.IsNullOrEmpty(l.name) ? l.kind : l.name).transform;
                root.SetParent(transform, false);
                var parts = new Parts { root = root };
                Build(l, parts, new System.Random(l.seed)); Landmarks++;
                Emit(root, "Stone", parts.rock, env.RockMaterial, true);
                Emit(root, "Wood", parts.bark, env.BarkMaterial, false);
                Emit(root, "Foliage", parts.leaves, env.LeavesMaterial, false);
                Emit(root, "Details", parts.plain, plain, false);

                var origin = new Vector3(l.x, Ground(l.x, l.z), l.z);
                foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
                {
                    var mesh = filter.sharedMesh;
                    var vertices = mesh.vertices;
                    for (int i = 0; i < vertices.Length; i++) vertices[i] -= origin;
                    mesh.vertices = vertices;
                    mesh.RecalculateBounds();
                    var collider = filter.GetComponent<MeshCollider>();
                    if (collider) { collider.sharedMesh = null; collider.sharedMesh = mesh; }
                }
                foreach (Transform child in root)
                    if (!child.GetComponent<MeshFilter>()) child.localPosition -= origin;
                root.position = origin;
            }
            Physics.SyncTransforms();
        }

        public static Material PlainMaterial(CampsiteEnvironment env)
        {
            var m = new Material(env.litShader) { name = "Untextured" };
            m.SetFloat("_Wind", 0); m.SetFloat("_Cutoff", 0); m.SetFloat("_FogScale", 1); m.SetFloat("_Cull", (float)CullMode.Back);
            return m;
        }

        static void Emit(Transform parent, string name, MeshBuilder b, Material m, bool solid)
        {
            if (b.VertexCount == 0) return;
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)); go.transform.SetParent(parent, false);
            var mesh = b.ToMesh(name); go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            if (solid) go.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        // Planet formations are built around a local origin in canonical orientation, then turned as a whole.
        System.Func<float, float, float> sampleGround;
        internal Mesh Formation(string kind, float size, float yaw, int seed, System.Func<float, float, float> sample)
        {
            sampleGround = sample;
            try
            {
                var parts = new Parts();
                Build(new GrasslandPlan.Landmark { kind = kind, size = size, yaw = yaw }, parts, new System.Random(seed));
                return parts.rock.ToMesh(kind);
            }
            finally { sampleGround = null; }
        }

        float Ground(float x, float z) => sampleGround != null ? sampleGround(x, z) : terrain.SampleHeight(new Vector3(x, 0, z)) + terrain.transform.position.y;
        float LowGround(Vector3 c, float r)
        {
            float g = Ground(c.x, c.z);
            for (int k = 0; k < 8; k++) { float a = k * Mathf.PI / 4; g = Mathf.Min(g, Ground(c.x + Mathf.Cos(a) * r, c.z + Mathf.Sin(a) * r)); }
            return g;
        }
        float Wet(float x, float z)
        {
            var d = terrain.terrainData; var o = terrain.transform.position;
            int i = Mathf.Clamp((int)((x - o.x) / d.size.x * d.alphamapWidth), 0, d.alphamapWidth - 1), j = Mathf.Clamp((int)((z - o.z) / d.size.z * d.alphamapHeight), 0, d.alphamapHeight - 1);
            return d.GetAlphamaps(i, j, 1, 1)[0, 0, Biomes.Riverbed];
        }

        static float R(System.Random rng) => (float)rng.NextDouble() * 2 - 1;
        static float U(System.Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);
        static Vector3 Flat(float yaw) => Quaternion.Euler(0, yaw, 0) * Vector3.forward;

        // ================================================================ primitives
        /// <summary>A weathered stone block: a jittered box, narrower at the top, faceted. Faces wind outward whatever the corner jitter.</summary>
        /// <param name="hollow">For caves and shelters: faces turned toward this point are in shadow.</param>
        public static void Block(MeshBuilder b, Vector3 c, Vector3 half, Quaternion rot, System.Random rng, Color col, float jitter = .16f, Vector3? hollow = null)
        {
            var p = new Vector3[8]; float j = jitter * Mathf.Min(half.x, Mathf.Min(half.y, half.z)) * 2;
            for (int k = 0; k < 8; k++)
            {
                float sx = (k & 1) == 0 ? -1 : 1, sy = (k & 2) == 0 ? -1 : 1, sz = (k & 4) == 0 ? -1 : 1, top = sy > 0 ? .8f : 1;
                p[k] = c + rot * new Vector3(sx * half.x * top + R(rng) * j, sy * half.y + R(rng) * j * .5f, sz * half.z * top + R(rng) * j);
            }
            int[] f = { 0, 2, 6, 4, 1, 3, 7, 5, 0, 1, 5, 4, 2, 3, 7, 6, 0, 1, 3, 2, 4, 5, 7, 6 };
            for (int q = 0; q < f.Length; q += 4)
            {
                float shade = .86f + .24f * (float)rng.NextDouble();
                if (hollow.HasValue)
                {
                    var mid = (p[f[q]] + p[f[q + 1]] + p[f[q + 2]] + p[f[q + 3]]) / 4;
                    if (Vector3.Dot(mid - c, hollow.Value - mid) > 0) shade *= .32f;
                }
                Face(b, p[f[q]], p[f[q + 1]], p[f[q + 2]], p[f[q + 3]], c, new Color(col.r * shade, col.g * shade, col.b * shade, 0));
            }
        }

        /// <summary>A quad wound to face away from <paramref name="inside"/>, with world-projected texture coordinates.</summary>
        static void Face(MeshBuilder b, Vector3 a, Vector3 bb, Vector3 c, Vector3 d, Vector3 inside, Color col)
        {
            var mid = (a + bb + c + d) / 4;
            if (Vector3.Dot(Vector3.Cross(bb - a, c - a), mid - inside) < 0) { var t = bb; bb = d; d = t; }
            Vector2 Uv(Vector3 v) => new Vector2(v.x + v.z, v.y) * .25f;
            b.Quad(a, bb, c, d, Uv(a), Uv(bb), Uv(c), Uv(d), col, col, col, col);
        }

        static void Capsule(Transform parent, Vector3 from, Vector3 to, float radius)
        {
            var go = new GameObject("Collider"); go.transform.SetParent(parent, false);
            go.transform.position = (from + to) / 2; go.transform.rotation = Quaternion.FromToRotation(Vector3.up, to - from);
            var c = go.AddComponent<CapsuleCollider>(); c.radius = radius; c.height = Vector3.Distance(from, to) + radius * 2; c.direction = 1;
        }

        // ================================================================ landmarks
        void Build(GrasslandPlan.Landmark l, Parts p, System.Random rng)
        {
            var c = new Vector3(l.x, 0, l.z); float s = Mathf.Max(.2f, l.size);
            switch (l.kind)
            {
                case "tor": Tor(p.rock, c, s, rng); break;
                case "cliff": Cliff(p.rock, c, new Vector3(l.x2, 0, l.z2), s, rng, l.name != null && l.name.Contains("Falls") ? WetStone : RedStone); break;
                case "arch": Arch(p.rock, c, l.yaw, s, rng); break;
                case "cave": Cave(p.rock, c, l.yaw, s, rng); break;
                case "shelter": Shelter(p.rock, c, l.yaw, s, rng); break;
                case "split": Split(p.rock, c, l.yaw, s, rng); break;
                case "erratics": Erratics(p.rock, c, s, rng); break;
                case "boulder": { float g = LowGround(c, 1.5f * s); Block(p.rock, new Vector3(c.x, g + .6f * s, c.z), new Vector3(1.6f, 1.2f, 1.4f) * s, Quaternion.Euler(R(rng) * 8, l.yaw, R(rng) * 8), rng, Granite); break; }
                case "oak": Oak(p, c, s, rng); break;
                case "snag": Snag(p, c, s, rng); break;
                case "fallen": Fallen(p, c, new Vector3(l.x2, 0, l.z2), l.y, s, rng); break;
                case "stones": Stones(p.rock, c, new Vector3(l.x2, 0, l.z2), l.y, rng); break;
                case "burrow": Burrow(p, c, l.yaw, s, rng); break;
                case "carcass": Carcass(p.plain, c, l.yaw, s, rng); break;
            }
        }

        /// <summary>A granite tor: stacked, slightly tumbled blocks with a skirt of fallen ones.</summary>
        void Tor(MeshBuilder b, Vector3 c, float s, System.Random rng)
        {
            float g = LowGround(c, 6 * s) - .8f * s;
            // a broad, half-buried base, then three weathered stacks of pillow blocks, the tallest in the middle
            for (int k = 0; k < 5; k++)
            {
                float a = k / 5f * Mathf.PI * 2 + (float)rng.NextDouble(); var at = c + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * U(rng, 2.5f, 4.5f) * s;
                var half = new Vector3(U(rng, 2.6f, 3.4f), U(rng, 1.2f, 1.7f), U(rng, 2.4f, 3.2f)) * s; at.y = g + half.y;
                Block(b, at, half, Quaternion.Euler(R(rng) * 4, (float)rng.NextDouble() * 360, R(rng) * 4), rng, Granite);
            }
            for (int stack = 0; stack < 3; stack++)
            {
                float a = stack * 2.1f + (float)rng.NextDouble() * .6f, height = stack == 0 ? 6 : 4;
                var foot = stack == 0 ? c : c + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * U(rng, 3.4f, 4.6f) * s;
                float y = g + 2.4f * s, width = (stack == 0 ? 2.4f : 2f) * s; var lean = new Vector3(R(rng), 0, R(rng)) * .25f * s;
                for (int n = 0; n < height; n++)
                {
                    float shrink = 1 - n * .1f; var half = new Vector3(width * shrink * U(rng, .9f, 1.15f), U(rng, .8f, 1.15f) * s, width * shrink * U(rng, .85f, 1.1f));
                    var at = foot + lean * n + new Vector3(R(rng), 0, R(rng)) * .35f * s; at.y = y + half.y;
                    Block(b, at, half, Quaternion.Euler(R(rng) * 6, (float)rng.NextDouble() * 360, R(rng) * 6), rng, Granite, .2f);
                    y += half.y * 1.85f;
                }
            }
            for (int k = 0; k < 9; k++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2, d = U(rng, 6, 12) * s; var at = c + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * d;
                var half = new Vector3(U(rng, .6f, 1.4f), U(rng, .5f, 1f), U(rng, .6f, 1.3f)) * s; at.y = Ground(at.x, at.z) + half.y * .4f;
                Block(b, at, half, Quaternion.Euler(R(rng) * 15, (float)rng.NextDouble() * 360, R(rng) * 15), rng, Granite);
            }
        }

        /// <summary>An exposed rock face along a slope: tall blocks from the foot to just over the top, leaving room for caves,
        /// shelters and the stream it may be cut by; a talus of fallen blocks at the foot.</summary>
        void Cliff(MeshBuilder b, Vector3 a, Vector3 e, float s, System.Random rng, Color col)
        {
            var along = e - a; float length = along.magnitude; along /= Mathf.Max(length, .01f);
            var side = new Vector3(-along.z, 0, along.x);
            for (float t = 0; t <= length; t += U(rng, 2.2f, 4.4f) * s)
            {
                var at = a + along * t; at.y = 0;
                if (hollows.Exists(h => Vector2.Distance(h, new Vector2(at.x, at.z)) < 8.5f) || Wet(at.x, at.z) > .2f) continue;
                var high = Ground(at.x + side.x * 6, at.z + side.z * 6) > Ground(at.x - side.x * 6, at.z - side.z * 6) ? side : -side;
                float foot = Ground(at.x - high.x * 3, at.z - high.z * 3), top = Ground(at.x + high.x * 5, at.z + high.z * 5);
                if (top - foot < 1.2f || (t > 10 && t < length - 10 && rng.NextDouble() < .1)) continue; // the odd grassy gully
                // buttresses, recesses, tall pillars and low steps: never a tidy wall
                float bottom = foot - 1.2f, crest = top + U(rng, -.6f, 1.4f) + (rng.NextDouble() < .2 ? U(rng, 1.5f, 3.2f) : 0), end = Mathf.Min(1, Mathf.Min(t, length - t) / 8 + .35f);
                crest = bottom + Mathf.Max(1.5f, crest - bottom) * end;
                var half = new Vector3(U(rng, 1.1f, 2.6f) * s, (crest - bottom) / 2, U(rng, 1.3f, 2.2f) * s);
                var centre = at + high * U(rng, -.3f, 1.6f) + along * R(rng) * .6f; centre.y = (bottom + crest) / 2;
                Block(b, centre, half, Quaternion.LookRotation(high) * Quaternion.Euler(R(rng) * 8 - 4, R(rng) * 14, R(rng) * 6), rng, col, .16f);
                if (rng.NextDouble() < .35) // a weathered cap set back on the crest
                {
                    var cap = centre + high * U(rng, 1, 2.2f) + along * R(rng); var ch = new Vector3(U(rng, .8f, 1.6f), U(rng, .5f, 1.1f), U(rng, .8f, 1.4f)) * s;
                    cap.y = Mathf.Min(crest, Ground(cap.x, cap.z)) + ch.y * .4f;
                    Block(b, cap, ch, Quaternion.Euler(R(rng) * 10, (float)rng.NextDouble() * 360, R(rng) * 10), rng, col);
                }
                if (rng.NextDouble() < .45)
                {
                    var rubble = at - high * U(rng, 2.5f, 5) + along * R(rng) * 2; var rh = new Vector3(U(rng, .4f, 1.1f), U(rng, .35f, .8f), U(rng, .4f, 1f)) * s;
                    rubble.y = Ground(rubble.x, rubble.z) + rh.y * .3f;
                    Block(b, rubble, rh, Quaternion.Euler(R(rng) * 20, (float)rng.NextDouble() * 360, R(rng) * 20), rng, col);
                }
            }
        }

        /// <summary>A natural arch: an elliptical span of chunky blocks, thicker at its feet, standing across <paramref name="yaw"/>.</summary>
        void Arch(MeshBuilder b, Vector3 c, float yaw, float s, System.Random rng)
        {
            var right = Quaternion.Euler(0, yaw, 0) * Vector3.right; var depth = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            float span = 16 * s, height = 14 * s, g = Mathf.Min(LowGround(c + right * span / 2, 2), LowGround(c - right * span / 2, 2)) - 1;
            const int N = 17;
            for (int k = 0; k <= N; k++)
            {
                float th = k / (float)N * Mathf.PI, foot = Mathf.Pow(1 - Mathf.Sin(th), 2);
                var radial = (right * Mathf.Cos(th) * height + Vector3.up * Mathf.Sin(th) * span / 2).normalized;
                var at = c + right * Mathf.Cos(th) * span / 2; at.y = g + Mathf.Sin(th) * height;
                var half = new Vector3(U(rng, 1.6f, 2f) * s, (.85f + 1.1f * foot) * s, (1.2f + 1f * foot) * s * U(rng, .9f, 1.1f));
                Block(b, at, half, Quaternion.LookRotation(depth, radial) * Quaternion.Euler(R(rng) * 5, R(rng) * 5, 0), rng, RedStone, .12f);
            }
            foreach (float sgn in new[] { -1f, 1 }) // buttressed feet
                for (int k = 0; k < 3; k++)
                {
                    var at = c + right * sgn * (span / 2 + U(rng, .5f, 3)) + depth * R(rng) * 2.5f; var half = new Vector3(U(rng, 1.2f, 2), U(rng, .8f, 1.6f), U(rng, 1.2f, 2)) * s;
                    at.y = Ground(at.x, at.z) + half.y * .3f;
                    Block(b, at, half, Quaternion.Euler(R(rng) * 10, (float)rng.NextDouble() * 360, R(rng) * 10), rng, RedStone);
                }
        }

        /// <summary>A small cave: a horseshoe of wall blocks roofed with slabs and buried in rubble, its mouth toward <paramref name="yaw"/>.</summary>
        void Cave(MeshBuilder b, Vector3 c, float yaw, float s, System.Random rng)
        {
            float R0 = 5 * s, g = Ground(c.x, c.z) - .8f, open = 95;
            int count = Mathf.CeilToInt(2 * Mathf.PI * R0 / 2.7f);
            float wall = 0;
            for (int k = 0; k < count; k++)
            {
                float a = yaw + open / 2 + k / (float)(count - 1) * (360 - open);
                var dir = Flat(a); var half = new Vector3(U(rng, 1.5f, 1.9f) * s, U(rng, 1.9f, 2.3f) * s, U(rng, 1.2f, 1.6f) * s);
                var at = c + dir * R0; at.y = g + half.y; wall = Mathf.Max(wall, half.y * 2);
                Block(b, at, half, Quaternion.LookRotation(dir) * Quaternion.Euler(R(rng) * 4, 0, R(rng) * 4), rng, RedStone, .12f, c + Vector3.up * (g + 1.6f * s - c.y));
            }
            var fwd = Flat(yaw);
            for (int k = -1; k <= 1; k++)
            {
                var at = c + fwd * k * R0 * .5f; at.y = g + wall * .92f + .55f * s;
                Block(b, at, new Vector3(R0 * .95f, .7f * s, R0 * .42f), Quaternion.LookRotation(fwd) * Quaternion.Euler(R(rng) * 4 + (k > 0 ? 6 : 0), R(rng) * 6, R(rng) * 4), rng, RedStone, .1f, new Vector3(c.x, g + 1.6f * s, c.z));
            }
            for (int k = 0; k < 10; k++) // the hill over it
            {
                float a = yaw + 100 + (float)rng.NextDouble() * 160; var dir = Flat(a);
                var at = c + dir * U(rng, R0 * .6f, R0 + 2.5f * s); var half = new Vector3(U(rng, 1.2f, 2.4f), U(rng, .8f, 1.5f), U(rng, 1.2f, 2.2f)) * s;
                float r = Vector3.Distance(new Vector3(at.x, 0, at.z), new Vector3(c.x, 0, c.z));
                at.y = r < R0 ? g + wall + .9f * s + half.y * .4f : Ground(at.x, at.z) + half.y * .3f; // on the roof, or seated on the hill behind
                Block(b, at, half, Quaternion.Euler(R(rng) * 14, (float)rng.NextDouble() * 360, R(rng) * 14), rng, RedStone);
            }
        }

        /// <summary>A rock shelter: two upright stones and a back stone under one great leaning slab.</summary>
        void Shelter(MeshBuilder b, Vector3 c, float yaw, float s, System.Random rng)
        {
            var fwd = Flat(yaw); var right = Flat(yaw + 90); float g = Ground(c.x, c.z) - .6f; var turn = Quaternion.LookRotation(fwd); var under = new Vector3(c.x, g + 1.4f * s, c.z);
            foreach (float sgn in new[] { -1f, 1 })
            {
                var at = c + right * sgn * 2.7f * s; at.y = g + 1.5f * s;
                Block(b, at, new Vector3(.9f, 1.5f, 1.7f) * s, turn * Quaternion.Euler(R(rng) * 4, R(rng) * 8, sgn * 3), rng, Granite, .16f, under);
            }
            var back = c - fwd * 1.9f * s; back.y = g + 1.3f * s;
            Block(b, back, new Vector3(3, 1.3f, .8f) * s, turn * Quaternion.Euler(0, R(rng) * 5, 0), rng, Granite, .16f, under);
            var roof = c + fwd * .5f * s; roof.y = g + 3.3f * s;
            Block(b, roof, new Vector3(3.7f, .55f, 3f) * s, turn * Quaternion.Euler(-11, R(rng) * 6, R(rng) * 3), rng, Granite, .1f, under);
        }

        /// <summary>One great boulder split down the middle, the halves leaning apart.</summary>
        void Split(MeshBuilder b, Vector3 c, float yaw, float s, System.Random rng)
        {
            var right = Flat(yaw + 90); float g = LowGround(c, 3 * s) - .8f;
            foreach (float sgn in new[] { -1f, 1 })
            {
                var at = c + right * sgn * 1.75f * s; at.y = g + 3 * s;
                Block(b, at, new Vector3(1.45f, 3, 2.6f) * s, Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(0, 0, -sgn * 7), rng, Granite, .1f);
            }
            for (int k = 0; k < 5; k++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2; var at = c + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * U(rng, 4.5f, 8) * s;
                var half = new Vector3(U(rng, .4f, .9f), U(rng, .3f, .6f), U(rng, .4f, .8f)) * s; at.y = Ground(at.x, at.z) + half.y * .3f;
                Block(b, at, half, Quaternion.Euler(R(rng) * 20, (float)rng.NextDouble() * 360, R(rng) * 20), rng, Granite);
            }
        }

        /// <summary>A family of rounded glacial erratics.</summary>
        void Erratics(MeshBuilder b, Vector3 c, float s, System.Random rng)
        {
            int count = 4 + rng.Next(3);
            for (int k = 0; k < count; k++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2; var at = c + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (k == 0 ? 0 : U(rng, 5, 13)) * s;
                var size = new Vector3(U(rng, 1.6f, 2.8f), U(rng, 1.3f, 2.3f), U(rng, 1.6f, 2.8f)) * s * (k == 0 ? 1.4f : 1);
                at.y = sampleGround != null ? LowGround(at, size.x * .7f) + size.y * .1f : Ground(at.x, at.z) + size.y * .45f; // on a planet they lie buried to their widest part, so that no underside shows
                b.Blob(at, size, rng, Granite, .22f);
            }
        }

        /// <summary>An ancient broadleaf: a massive flared bole, heavy spreading limbs and a broad, layered crown.</summary>
        void Oak(Parts p, Vector3 c, float s, System.Random rng)
        {
            var bark = p.bark; c.y = LowGround(c, 1.5f * s);
            var bole = Quaternion.Euler(R(rng) * 3, 0, R(rng) * 3);
            bark.Frustum(c - Vector3.up * .6f, bole, 1.75f * s, 1.05f * s, 6.6f * s, 9, 1, Bark);
            for (int k = 0; k < 8; k++)
            {
                var dir = Flat(k * 45 + U(rng, -12, 12));
                bark.Frustum(c + Vector3.up * 1.5f * s, Quaternion.FromToRotation(Vector3.up, (dir - Vector3.up * .62f).normalized), .62f * s, .08f * s, 3 * s, 5, 1, Bark);
            }
            var top = c + bole * Vector3.up * 5.8f * s;
            int limbs = 6 + rng.Next(2);
            for (int k = 0; k < limbs; k++)
            {
                var dir = Flat(k * 360f / limbs + U(rng, -15, 15)); float elev = U(rng, 22, 50) * Mathf.Deg2Rad, length = U(rng, 5.2f, 7.5f) * s;
                var axis = (dir * Mathf.Cos(elev) + Vector3.up * Mathf.Sin(elev)).normalized;
                bark.Frustum(top, Quaternion.FromToRotation(Vector3.up, axis), .62f * s, .3f * s, length, 6, 1, Bark);
                var end = top + axis * length;
                var twig = (axis + Flat(k * 360f / limbs + 60) * .6f + Vector3.up * .4f).normalized;
                bark.Frustum(end - axis * .4f, Quaternion.FromToRotation(Vector3.up, twig), .26f * s, .08f * s, 2.8f * s, 4, 1, Bark);
                p.leaves.Blob(end + Vector3.up * 1.1f * s, new Vector3(U(rng, 3.4f, 4.6f), U(rng, 2, 2.8f), U(rng, 3.4f, 4.6f)) * s, rng, Leaf, .25f, .12f);
                p.leaves.Blob(end + twig * 2.4f * s + Vector3.up * .6f * s, new Vector3(2.6f, 1.8f, 2.6f) * s, rng, Leaf * .94f, .25f, .15f);
            }
            p.leaves.Blob(top + Vector3.up * 4.2f * s, new Vector3(5.2f, 3, 5.2f) * s, rng, Leaf * 1.04f, .2f, .1f);
            Capsule(p.root, c, c + Vector3.up * 6 * s, 1.45f * s);
        }

        /// <summary>A giant dead tree, struck and stripped: a pale bole, a broken crown and bare limbs.</summary>
        void Snag(Parts p, Vector3 c, float s, System.Random rng)
        {
            var bark = p.bark; c.y = LowGround(c, 1.2f * s); var pale = new Color(.72f, .66f, .6f);
            bark.Frustum(c - Vector3.up * .5f, Quaternion.Euler(R(rng) * 3, 0, R(rng) * 3), 1.25f * s, .55f * s, 10.5f * s, 7, 1, pale);
            // the crown split by lightning: two jagged leaders, one snapped short, with a charred scar down the bole
            bark.Frustum(c + Vector3.up * 10 * s, Quaternion.Euler(18, U(rng, 0, 360), 0), .55f * s, .08f * s, 4.2f * s, 5, 1, pale * .85f);
            bark.Frustum(c + Vector3.up * 10 * s, Quaternion.Euler(-22, U(rng, 0, 360), 0), .45f * s, .25f * s, 1.6f * s, 5, 1, new Color(.25f, .22f, .2f));
            var scar = Flat(U(rng, 0, 360));
            bark.Frustum(c + scar * .95f * s, Quaternion.Euler(R(rng) * 2, 0, R(rng) * 2), .32f * s, .12f * s, 9 * s, 3, 1, new Color(.2f, .18f, .17f));
            for (int k = 0; k < 7; k++)
            {
                var dir = Flat(k * 51 + U(rng, -20, 20)); var axis = (dir + Vector3.up * U(rng, .25f, .9f)).normalized;
                var at = c + Vector3.up * U(rng, 4.5f, 9.5f) * s; float length = U(rng, 4, 6.5f) * s;
                bark.Frustum(at, Quaternion.FromToRotation(Vector3.up, axis), .42f * s, .12f * s, length, 5, 1, pale);
                var tip = at + axis * length; var fork = (axis + Flat(k * 51 + 70) * .7f + Vector3.up * .5f).normalized;
                bark.Frustum(tip - axis * .3f, Quaternion.FromToRotation(Vector3.up, fork), .14f * s, .03f * s, U(rng, 1.8f, 3) * s, 4, 1, pale);
                bark.Frustum(tip - axis * .3f, Quaternion.FromToRotation(Vector3.up, (axis + Vector3.up * .8f).normalized), .12f * s, .02f * s, U(rng, 1.4f, 2.4f) * s, 4, 1, pale);
            }
            for (int k = 0; k < 6; k++)
            {
                var dir = Flat(k * 60 + 30);
                bark.Frustum(c + Vector3.up * 1.2f * s, Quaternion.FromToRotation(Vector3.up, (dir - Vector3.up * .6f).normalized), .45f * s, .06f * s, 2.4f * s, 4, 1, pale);
            }
            Capsule(p.root, c, c + Vector3.up * 9 * s, 1.1f * s);
        }

        /// <summary>A fallen trunk from its torn-up root plate at <paramref name="a"/> to its broken top at <paramref name="e"/>;
        /// with a fixed <paramref name="level"/> it lies level across a stream as a bridge.</summary>
        void Fallen(Parts p, Vector3 a, Vector3 e, float level, float s, System.Random rng)
        {
            float r0 = .55f * s, r1 = .28f * s;
            a.y = level != 0 ? level - r0 * .6f : Ground(a.x, a.z) + r0 * .7f; e.y = level != 0 ? level - r0 * .6f : Ground(e.x, e.z) + r1 * .7f;
            var axis = e - a; float length = axis.magnitude; var turn = Quaternion.FromToRotation(Vector3.up, axis);
            p.bark.Frustum(a, turn, r0, r1, length, 7, 1, Bark * .95f);
            p.bark.Frustum(e, turn, r1, .02f, .25f, 7, 1, new Color(1.1f, .95f, .75f)); // the broken end
            var back = Quaternion.FromToRotation(Vector3.up, -axis);
            p.bark.Frustum(a + axis.normalized * .2f, back, r0 * 3.2f, r0 * 2.6f, .55f, 8, 1, Earth); // root plate, earth still on it
            for (int k = 0; k < 6; k++)
            {
                var dir = (Quaternion.FromToRotation(Vector3.forward, -axis) * Quaternion.Euler(0, 0, k * 60 + U(rng, -10, 10)) * Vector3.right + -axis.normalized * .5f).normalized;
                p.bark.Frustum(a, Quaternion.FromToRotation(Vector3.up, dir), r0 * .45f, .03f, r0 * U(rng, 3.4f, 4.6f), 4, 1, Bark * .85f);
            }
            for (int k = 0; k < 4; k++)
            {
                var at = Vector3.Lerp(a, e, U(rng, .3f, .9f)); var dir = (Vector3.Cross(axis, Vector3.up).normalized * (k % 2 == 0 ? 1 : -1) + Vector3.up * U(rng, .2f, 1)).normalized;
                p.bark.Frustum(at, Quaternion.FromToRotation(Vector3.up, dir), .13f * s, .03f, U(rng, .8f, 2) * s, 4, 1, Bark);
            }
            Capsule(p.root, a + axis.normalized * r0, e - axis.normalized * r1, (r0 + r1) / 2);
        }

        /// <summary>Flat-topped stones across a stream, their tops just above <paramref name="level"/>.</summary>
        void Stones(MeshBuilder b, Vector3 a, Vector3 e, float level, System.Random rng)
        {
            var axis = e - a; float length = axis.magnitude; var side = Vector3.Cross(axis.normalized, Vector3.up);
            for (float t = 0; t <= length; t += U(rng, .9f, 1.15f))
            {
                var at = a + axis.normalized * t + side * R(rng) * .25f; float top = (level != 0 ? level : Ground(at.x, at.z)) + U(rng, .1f, .2f);
                var half = new Vector3(U(rng, .35f, .48f), .35f, U(rng, .32f, .42f)); at.y = top - half.y;
                Block(b, at, half, Quaternion.Euler(R(rng) * 3, (float)rng.NextDouble() * 360, R(rng) * 3), rng, WetStone, .1f);
            }
        }

        /// <summary>An animal burrow: a low spoil mound with a dark entrance and kicked-out earth.</summary>
        void Burrow(Parts p, Vector3 c, float yaw, float s, System.Random rng)
        {
            c.y = Ground(c.x, c.z); var fwd = Flat(yaw);
            p.rock.Blob(c + Vector3.up * .05f, new Vector3(1.3f, .42f, 1.1f) * s, rng, Earth, .25f);
            for (int k = 0; k < 3; k++) { var at = c + fwd * U(rng, 1.2f, 2) * s + Flat(yaw + 90) * R(rng) * .7f; at.y = Ground(at.x, at.z); p.rock.Blob(at, new Vector3(.35f, .12f, .3f) * s, rng, Earth * .95f, .3f); }
            var mouth = c + fwd * .95f * s + Vector3.up * .22f * s; var up = (fwd + Vector3.up * .9f).normalized;
            var right = Vector3.Cross(up, fwd).normalized; var dark = new Color(.07f, .05f, .04f);
            for (int k = 0; k < 8; k++)
            {
                float a0 = k / 8f * Mathf.PI * 2, a1 = (k + 1) / 8f * Mathf.PI * 2;
                Vector3 e0 = mouth + (right * Mathf.Cos(a0) * .32f + Vector3.Cross(fwd, right).normalized * Mathf.Sin(a0) * .22f) * s;
                Vector3 e1 = mouth + (right * Mathf.Cos(a1) * .32f + Vector3.Cross(fwd, right).normalized * Mathf.Sin(a1) * .22f) * s;
                if (Vector3.Dot(Vector3.Cross(e0 - mouth, e1 - mouth), fwd) < 0) p.plain.Tri(mouth, e0, e1, Vector2.zero, Vector2.zero, Vector2.zero, dark, dark, dark);
                else p.plain.Tri(mouth, e1, e0, Vector2.zero, Vector2.zero, Vector2.zero, dark, dark, dark);
            }
        }

        /// <summary>What the scavengers left of a large animal: a spine, a ribcage, a skull and a scatter of long bones.</summary>
        void Carcass(MeshBuilder b, Vector3 c, float yaw, float s, System.Random rng)
        {
            var fwd = Flat(yaw); var side = Flat(yaw + 90); c.y = Ground(c.x, c.z);
            var tail = c - fwd * 1.1f * s + Vector3.up * .12f;
            b.Frustum(tail, Quaternion.FromToRotation(Vector3.up, fwd), .09f * s, .07f * s, 2.2f * s, 4, 1, Bone);
            for (int k = 0; k < 7; k++)
            {
                var at = tail + fwd * (.55f + k * .2f) * s;
                foreach (float sgn in new[] { -1f, 1 })
                {
                    if (rng.NextDouble() < .15) continue; // gnawed off
                    var d1 = (side * sgn * .55f + Vector3.up * .8f).normalized; var mid = at + d1 * .5f * s;
                    b.Frustum(at, Quaternion.FromToRotation(Vector3.up, d1), .045f * s, .04f * s, .5f * s, 3, 1, Bone);
                    var d2 = (side * sgn * .55f - Vector3.up * .85f + fwd * .1f).normalized;
                    b.Frustum(mid, Quaternion.FromToRotation(Vector3.up, d2), .04f * s, .025f * s, (.45f + .04f * (3 - Mathf.Abs(k - 3))) * s, 3, 1, Bone);
                }
            }
            var head = c + fwd * 1.5f * s + side * R(rng) * .3f; head.y = Ground(head.x, head.z) + .16f * s;
            b.Blob(head, new Vector3(.24f, .17f, .34f) * s, rng, Bone, .15f);
            if (rng.NextDouble() < .5) foreach (float sgn in new[] { -1f, 1 }) b.Frustum(head + side * sgn * .15f * s + Vector3.up * .1f, Quaternion.FromToRotation(Vector3.up, (side * sgn + Vector3.up * .6f - fwd * .4f).normalized), .05f * s, .01f, .55f * s, 4, 1, Bone * .92f);
            for (int k = 0; k < 4; k++)
            {
                var at = c + Flat(U(rng, 0, 360)) * U(rng, .8f, 2.6f) * s; at.y = Ground(at.x, at.z) + .05f;
                b.Frustum(at, Quaternion.FromToRotation(Vector3.up, Flat(U(rng, 0, 360)) + Vector3.up * .05f), .045f * s, .035f * s, U(rng, .5f, .8f) * s, 4, 1, Bone);
            }
        }

        // ================================================================ scatter prototypes (WorldScatter)
        /// <summary>A waist-high clump of curved leaves and seed heads.</summary>
        public static GameObject TallGrass(float height)
        {
            var root = new GameObject("Tall grass");
            var model = Instantiate(Resources.Load<GameObject>("Vegetation/Seeding Meadow Grass"), root.transform, false);
            model.transform.localScale *= height;
            model.GetComponentInChildren<MeshRenderer>().sharedMaterial = Resources.Load<Material>("Vegetation/Meadow Grass");
            return root;
        }

        /// <summary>An old cut-off or snapped stump with flaring roots and a pale top.</summary>
        public static GameObject Stump(Material bark, float s)
        {
            var go = TimberProp("Stump", "Weathered Rootstock", bark, s);
            var c = go.AddComponent<CapsuleCollider>();
            c.radius = .32f * s;
            c.height = .88f * s;
            c.center = Vector3.up * .22f * s;
            return go;
        }

        /// <summary>A fallen branch or short log, lying along x.</summary>
        public static GameObject Log(Material bark, float s)
        {
            var go = TimberProp("Log", "Weathered Branch", bark, s);
            var c = go.AddComponent<CapsuleCollider>();
            c.direction = 0;
            c.radius = .15f * s;
            c.height = 2.24f * s;
            c.center = new Vector3(0, .12f * s, 0);
            return go;
        }

        static GameObject TimberProp(string name, string modelName, Material bark, float size)
        {
            var root = new GameObject(name);
            var model = Instantiate(Resources.Load<GameObject>("Vegetation/" + modelName), root.transform, false);
            model.transform.localScale *= size;
            var renderer = model.GetComponentInChildren<MeshRenderer>();
            var materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
                materials[i] = materials[i].name == "Landmark SplitWood" ? Gameplay.ResourceField.WoodMaterial(bark) : bark;
            renderer.sharedMaterials = materials;
            return root;
        }
    }
}

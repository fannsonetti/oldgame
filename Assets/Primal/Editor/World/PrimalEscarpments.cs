using System.Collections.Generic;
using System.IO;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Primal.EditorTools
{
    /// <summary>
    /// The grassland escarpments (Falls Cliff, Red Ridge), rebuilt 2026-12-04 so they sit in the land rather than on it.
    /// The terrain carries the step itself (upland flat to the edge, a drop at the face line, lowland in front); the rock is a skin
    /// laid over that step whose every edge is buried (apron in front, cap behind, both ends), so nothing floats and no underside
    /// shows. Caves and overhangs cut their mouths through the skin. Everything the landmark bake does to the ground (heights,
    /// paint, holes, the authored scatter on it) starts from a kept copy, so a rebake gives the same result.
    /// </summary>
    public static partial class PrimalWorldGenerator
    {
        const string LandmarkGroundKeep = "Backups/landmark_ground_keep.bin";
        /// <summary>Set by the grassland pass: it has just rewritten the ground, so that ground becomes the kept base.</summary>
        static bool landmarkGroundFresh;

        // ---------------------------------------------------------------- the face line shared by the terrain and the rock
        struct Scarp { public GrasslandPlan.Landmark mark; public Vector3 start, along, face; public float length; }

        static Scarp ScarpOf(GrasslandPlan.Landmark m)
        {
            var start = new Vector3(m.x, 0, m.z); var delta = new Vector3(m.x2 - m.x, 0, m.z2 - m.z);
            var along = delta.normalized;
            return new Scarp { mark = m, start = start, along = along, face = Vector3.Cross(Vector3.up, along), length = delta.magnitude };
        }

        /// <summary>The face's wander in and out of the authored line (metres, + toward the lowland).</summary>
        static float FaceLine(Scarp s, float t) => (Mathf.PerlinNoise(t / 14f + .37f, s.mark.seed * .0013f) - .5f) * 2.4f;

        static Vector3 ScarpPoint(Scarp s, float t, float q) => s.start + s.along * t + s.face * (q + FaceLine(s, t));

        const float ScarpBeyond = 35, ScarpBack = 22, ScarpFront = 18;

        /// <summary>Within half + 3 m of a falls' water (its run from upstream, its drop and its pool) the pass's own gorge stands.</summary>
        static float FallsCorridor(List<GrasslandPlan.Landmark> marks, float x, float z)
        {
            float keep = 1;
            foreach (var m in marks)
            {
                if (m.kind != "falls") continue;
                var dir = new Vector2(Mathf.Sin(m.yaw * Mathf.Deg2Rad), Mathf.Cos(m.yaw * Mathf.Deg2Rad));
                var a = new Vector2(m.x, m.z) - dir * 22; var b = new Vector2(m.x2, m.z2) + dir * 14;
                float d = DistanceToSegment(new Vector2(x, z), a, b);
                keep = Mathf.Min(keep, S(m.size + 3, m.size + 7, d));
            }
            return keep;
        }

        // ---------------------------------------------------------------- the kept ground
        sealed class GroundRect { public int i0, j0, w, h, a0, b0, aw, ah; public float[,] heights; public float[,,] alpha; }

        static List<GroundRect> LandmarkGroundRects(Terrain terrain, List<GrasslandPlan.Landmark> marks)
        {
            var data = terrain.terrainData; var origin = terrain.transform.position;
            float cell = data.size.x / (data.heightmapResolution - 1), acell = data.size.x / data.alphamapResolution;
            var rects = new List<GroundRect>();
            void Add(Bounds b)
            {
                var r = new GroundRect();
                r.i0 = Mathf.Max(0, Mathf.FloorToInt((b.min.x - origin.x) / cell)); r.j0 = Mathf.Max(0, Mathf.FloorToInt((b.min.z - origin.z) / cell));
                r.w = Mathf.Min(data.heightmapResolution - 1, Mathf.CeilToInt((b.max.x - origin.x) / cell)) - r.i0 + 1;
                r.h = Mathf.Min(data.heightmapResolution - 1, Mathf.CeilToInt((b.max.z - origin.z) / cell)) - r.j0 + 1;
                r.a0 = Mathf.Max(0, Mathf.FloorToInt((b.min.x - origin.x) / acell)); r.b0 = Mathf.Max(0, Mathf.FloorToInt((b.min.z - origin.z) / acell));
                r.aw = Mathf.Min(data.alphamapResolution - 1, Mathf.CeilToInt((b.max.x - origin.x) / acell)) - r.a0 + 1;
                r.ah = Mathf.Min(data.alphamapResolution - 1, Mathf.CeilToInt((b.max.z - origin.z) / acell)) - r.b0 + 1;
                rects.Add(r);
            }
            foreach (var m in marks)
            {
                if (m.kind == "cliff")
                {
                    var s = ScarpOf(m); var b = new Bounds(ScarpPoint(s, 0, 0), Vector3.zero);
                    foreach (float t in new[] { -ScarpBeyond, s.length + ScarpBeyond }) foreach (float q in new[] { -ScarpBack, ScarpFront }) b.Encapsulate(s.start + s.along * t + s.face * q);
                    Add(b);
                }
                else if (m.kind == "cave" || m.kind == "shelter") Add(new Bounds(new Vector3(m.x, 0, m.z), new Vector3(44, 0, 44) * Mathf.Max(1, m.size)));
                else if (m.kind == "falls") { var b = new Bounds(new Vector3(m.x, 0, m.z), new Vector3(60, 0, 60)); b.Encapsulate(new Vector3(m.x2, 0, m.z2)); Add(b); }
            }
            return rects;
        }

        /// <summary>Restores the kept ground under the landmarks (or keeps the current ground, when the pass has just made it),
        /// fills the holes there and wakes the scatter an earlier bake put to sleep under rock. Returns the scatter's offsets from
        /// the ground it stood on, to re-seat it once the bake has fitted the ground.</summary>
        static (List<GroundRect> rects, List<(ScatterAuthoringItem item, float offset)> scatter) PrepareLandmarkGround(Terrain terrain, List<GrasslandPlan.Landmark> marks)
        {
            var data = terrain.terrainData; int layers = data.alphamapLayers;
            var rects = LandmarkGroundRects(terrain, marks);
            var asleep = new HashSet<int>();
            bool restore = !landmarkGroundFresh && File.Exists(LandmarkGroundKeep);
            if (restore)
            {
                using (var r = new BinaryReader(File.OpenRead(LandmarkGroundKeep)))
                {
                    if (r.ReadInt32() != rects.Count || r.ReadInt32() != layers) restore = false;
                    else
                        foreach (var g in rects)
                        {
                            if (r.ReadInt32() != g.i0 || r.ReadInt32() != g.j0 || r.ReadInt32() != g.w || r.ReadInt32() != g.h || r.ReadInt32() != g.a0 || r.ReadInt32() != g.b0
                                || r.ReadInt32() != g.aw || r.ReadInt32() != g.ah) { restore = false; break; }
                            g.heights = new float[g.h, g.w]; for (int j = 0; j < g.h; j++) for (int i = 0; i < g.w; i++) g.heights[j, i] = r.ReadSingle();
                            g.alpha = new float[g.ah, g.aw, layers]; for (int j = 0; j < g.ah; j++) for (int i = 0; i < g.aw; i++) for (int l = 0; l < layers; l++) g.alpha[j, i, l] = r.ReadSingle();
                        }
                    if (restore) for (int n = r.ReadInt32(); n > 0; n--) asleep.Add(r.ReadInt32());
                }
                if (!restore) Debug.LogWarning("[Primal] The kept landmark ground no longer matches the landmarks: keeping the current ground as the new base.");
            }
            // the scatter's offsets are taken against the ground it stands on now, before anything moves
            var scatter = new List<(ScatterAuthoringItem item, float offset)>();
            var origin = terrain.transform.position; float cell = data.size.x / (data.heightmapResolution - 1);
            bool InRects(Vector3 p)
            {
                foreach (var g in rects)
                    if (p.x >= origin.x + g.i0 * cell && p.x <= origin.x + (g.i0 + g.w - 1) * cell && p.z >= origin.z + g.j0 * cell && p.z <= origin.z + (g.j0 + g.h - 1) * cell) return true;
                return false;
            }
            foreach (var item in Object.FindObjectsOfType<ScatterAuthoringItem>(true))
            {
                if (!InRects(item.transform.position)) continue;
                if (asleep.Contains(item.id) && !item.gameObject.activeSelf) item.gameObject.SetActive(true);
                if (!item.gameObject.activeSelf) continue;
                scatter.Add((item, item.transform.position.y - (terrain.SampleHeight(item.transform.position) + origin.y)));
            }
            if (restore)
                foreach (var g in rects) { data.SetHeightsDelayLOD(g.i0, g.j0, g.heights); data.SetAlphamaps(g.a0, g.b0, g.alpha); }
            else
            {
                foreach (var g in rects) { g.heights = data.GetHeights(g.i0, g.j0, g.w, g.h); g.alpha = data.GetAlphamaps(g.a0, g.b0, g.aw, g.ah); }
                Directory.CreateDirectory(Path.GetDirectoryName(LandmarkGroundKeep));
                WriteGroundKeep(rects, layers, new int[0]);
            }
            float hcell = data.size.x / data.holesResolution;
            foreach (var g in rects)
            {
                int x0 = Mathf.FloorToInt(g.i0 * cell / hcell), z0 = Mathf.FloorToInt(g.j0 * cell / hcell);
                int w = Mathf.Min(data.holesResolution - x0, Mathf.CeilToInt(g.w * cell / hcell)), h = Mathf.Min(data.holesResolution - z0, Mathf.CeilToInt(g.h * cell / hcell));
                var solid = new bool[h, w]; for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) solid[j, i] = true;
                data.SetHoles(x0, z0, solid);
            }
            data.SyncHeightmap();
            return (rects, scatter);
        }

        static void WriteGroundKeep(List<GroundRect> rects, int layers, IEnumerable<int> asleep)
        {
            using (var w = new BinaryWriter(File.Create(LandmarkGroundKeep)))
            {
                w.Write(rects.Count); w.Write(layers);
                foreach (var g in rects)
                {
                    w.Write(g.i0); w.Write(g.j0); w.Write(g.w); w.Write(g.h); w.Write(g.a0); w.Write(g.b0); w.Write(g.aw); w.Write(g.ah);
                    for (int j = 0; j < g.h; j++) for (int i = 0; i < g.w; i++) w.Write(g.heights[j, i]);
                    for (int j = 0; j < g.ah; j++) for (int i = 0; i < g.aw; i++) for (int l = 0; l < layers; l++) w.Write(g.alpha[j, i, l]);
                }
                var ids = new List<int>(asleep); w.Write(ids.Count); foreach (int id in ids) w.Write(id);
            }
        }

        /// <summary>Re-seats the scatter on the fitted ground; what now lies under rock is put to sleep (and woken by the next bake).</summary>
        static int SettleLandmarkScatter(Terrain terrain, List<GroundRect> rects, List<(ScatterAuthoringItem item, float offset)> scatter, List<Collider> rocks)
        {
            var origin = terrain.transform.position; var asleep = new List<int>();
            foreach (var (item, offset) in scatter)
            {
                var p = item.transform.position; bool atOrigin = item.hasOriginalPosition && (item.originalPosition - p).sqrMagnitude < .0001f;
                p.y = terrain.SampleHeight(p) + origin.y + offset; item.transform.position = p;
                if (atOrigin) item.originalPosition = p;
                var ray = new Ray(p + Vector3.up * 40, Vector3.down); bool covered = false;
                foreach (var rock in rocks) if (rock.bounds.SqrDistance(p) < 2500 && rock.Raycast(ray, out _, 40 - .3f)) { covered = true; break; }
                if (covered)
                {
                    item.gameObject.SetActive(false); asleep.Add(item.id); // a tree or bush the rock now covers
                }
                EditorUtility.SetDirty(item);
            }
            WriteGroundKeep(rects, terrain.terrainData.alphamapLayers, asleep);
            return asleep.Count;
        }

        // ---------------------------------------------------------------- the terrain step
        /// <summary>Sharpens a bank into an escarpment along its face line: the upland is raised flat to the edge, the ground in front
        /// lowered to the lowland, so the drop happens within a cell of the line, where the rock skin covers it. Fades out where the
        /// bank is low, at the ends, and around a falls' gorge.</summary>
        static void SharpenScarp(Terrain terrain, Scarp s, List<GrasslandPlan.Landmark> marks)
        {
            var data = terrain.terrainData; var origin = terrain.transform.position;
            float cell = data.size.x / (data.heightmapResolution - 1), range = data.size.y;
            int n = Mathf.CeilToInt(s.length + 2 * ScarpBeyond) + 1;
            var up = new float[n]; var low = new float[n];
            for (int k = 0; k < n; k++)
            {
                float t = k - ScarpBeyond; up[k] = float.MinValue; low[k] = float.MaxValue;
                for (float q = -10; q <= -2; q += .5f) up[k] = Mathf.Max(up[k], Ground(terrain, ScarpPoint(s, t, q)));
                for (float q = 2; q <= 10; q += .5f) low[k] = Mathf.Min(low[k], Ground(terrain, ScarpPoint(s, t, q)));
            }
            Smooth(up, 4); Smooth(low, 4);
            var b = new Bounds(s.start, Vector3.zero);
            foreach (float t in new[] { -ScarpBeyond, s.length + ScarpBeyond }) foreach (float q in new[] { -ScarpBack, ScarpFront }) b.Encapsulate(s.start + s.along * t + s.face * q);
            int i0 = Mathf.FloorToInt((b.min.x - origin.x) / cell), j0 = Mathf.FloorToInt((b.min.z - origin.z) / cell);
            int w = Mathf.CeilToInt((b.max.x - origin.x) / cell) - i0 + 1, h = Mathf.CeilToInt((b.max.z - origin.z) / cell) - j0 + 1;
            var heights = data.GetHeights(i0, j0, w, h);
            for (int j = 0; j < h; j++)
            for (int i = 0; i < w; i++)
            {
                float x = origin.x + (i0 + i) * cell, z = origin.z + (j0 + j) * cell;
                var v = new Vector3(x, 0, z) - s.start; float t = Vector3.Dot(v, s.along), o = Vector3.Dot(v, s.face);
                if (t < -ScarpBeyond || t > s.length + ScarpBeyond || o < -ScarpBack || o > ScarpFront) continue;
                int k = Mathf.Clamp(Mathf.RoundToInt(t + ScarpBeyond), 0, n - 1);
                float u = up[k], d = low[k], q = o - FaceLine(s, t);
                float e = S(-14, 4, t) * S(s.length + 14, s.length - 4, t) * S(1, 3, u - d) * FallsCorridor(marks, x, z);
                if (e <= 0) continue;
                float y = heights[j, i] * range + origin.y;
                float target = q < 0 ? Mathf.Max(y, Mathf.Lerp(y, u, S(-9, -1.2f, q))) : Mathf.Min(y, Mathf.Lerp(d, y, S(.8f, 8, q)));
                heights[j, i] = Mathf.Clamp01((Mathf.Lerp(y, target, e) - origin.y) / range);
            }
            data.SetHeightsDelayLOD(i0, j0, heights);
            data.SyncHeightmap();
        }

        // ---------------------------------------------------------------- the rock skin
        /// <summary>A cave's or overhang's open space (its interior surface), for keeping the skin and the ground out of it.</summary>
        sealed class RockHollow
        {
            public Vector3[] v; public int[] t; public Bounds bounds;
            public RockHollow(MeshFilter model, int submesh)
            {
                var src = model.sharedMesh.vertices; v = new Vector3[src.Length];
                for (int i = 0; i < src.Length; i++) v[i] = model.transform.TransformPoint(src[i]);
                t = model.sharedMesh.GetTriangles(submesh);
                bounds = new Bounds(v[t[0]], Vector3.zero); foreach (int i in t) bounds.Encapsulate(v[i]);
            }
            /// <summary>Floor and roof of the hollow above a point's xz (floor &gt; roof where there is none).</summary>
            public (float floor, float roof) Span(Vector3 p)
            {
                float floor = float.PositiveInfinity, roof = float.NegativeInfinity;
                for (int i = 0; i < t.Length; i += 3)
                {
                    var a = v[t[i]]; var u = v[t[i + 1]] - a; var w = v[t[i + 2]] - a;
                    float det = u.x * w.z - w.x * u.z; if (Mathf.Abs(det) < .001f) continue;
                    float x = p.x - a.x, z = p.z - a.z, s = (x * w.z - z * w.x) / det, r = (u.x * z - u.z * x) / det;
                    if (s < 0 || r < 0 || s + r > 1) continue;
                    float y = a.y + u.y * s + w.y * r;
                    if (det < 0) floor = Mathf.Min(floor, y); else roof = Mathf.Max(roof, y);
                }
                return (floor, roof);
            }
            public bool Inside(Vector3 p, float pad)
            {
                if (p.x < bounds.min.x - pad || p.x > bounds.max.x + pad || p.z < bounds.min.z - pad || p.z > bounds.max.z + pad) return false;
                var (floor, roof) = Span(p);
                return floor < roof && p.y >= floor - pad && p.y <= roof + pad;
            }
        }

        // the skin's rows across the face, from the buried apron to the buried cap; strata: ledges (+ out) and tints per face row
        const int FaceRows = 8;
        static readonly float[] Ledge = { .1f, .42f, -.08f, .38f, .02f, .46f, -.04f, .3f };
        static readonly float[] Tint = { .84f, .92f, .80f, 1f, .90f, .81f, 1f, .94f };

        /// <summary>Lays the rock over an escarpment the terrain already carries. Per column (about 2.3 m apart along the line) the
        /// profile is read from the ground: foot, face, crest. The face stands just proud of the terrain's drop at every height, the
        /// cap rolls back over the upland edge and dives under it, the apron dives under the lowland, and where the drop fades
        /// every row sinks below ground, so the formation ends in the land instead of stopping in the air. Openings for caves and
        /// overhangs are left where their hollows are.</summary>
        static void MakeEscarpment(Terrain terrain, Transform parent, GameObject talus, Mesh[] talusSizes, Scarp s,
            List<RockHollow> hollows, List<GrasslandPlan.Landmark> marks, Material material)
        {
            var mark = s.mark;
            var cliff = new GameObject(mark.name).transform;
            cliff.SetParent(parent, false);
            cliff.position = s.start + Vector3.up * Ground(terrain, s.start);
            var random = new System.Random(mark.seed);
            float Rand(float lo, float hi) => Mathf.Lerp(lo, hi, (float)random.NextDouble());
            var builder = new MeshBuilder();
            void Tri(Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc)
            {
                var n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-5f) return;
                n.Normalize();
                if (Vector3.Dot(n, s.face + Vector3.up * .38f) < 0) { (b, c) = (c, b); (cb, cc) = (cc, cb); n = -n; }
                var u = Vector3.Cross(Vector3.up, n).normalized; if (u.sqrMagnitude < .1f) u = s.along;
                var v = Vector3.Cross(n, u);
                Vector2 Tex(Vector3 p) => new Vector2(Vector3.Dot(p, u), Vector3.Dot(p, v)) * .38f;
                builder.Tri(a - cliff.position, b - cliff.position, c - cliff.position, Tex(a), Tex(b), Tex(c), ca, cb, cc);
            }
            float G(float t, float q) => Ground(terrain, ScarpPoint(s, t, q));
            int rows = FaceRows + 6;
            var columns = new List<(Vector3[] p, Color[] c, float presence, float t)>();
            int count = Mathf.CeilToInt((s.length + 2 * ScarpBeyond) / 2.3f);
            for (int i = 0; i <= count; i++)
            {
                float t = -ScarpBeyond + i * (s.length + 2 * ScarpBeyond) / count + (i > 0 && i < count ? Rand(-.5f, .5f) : 0);
                float crest = G(t, -1.6f), foot = float.MaxValue;
                for (float q = .8f; q <= 3; q += .25f) foot = Mathf.Min(foot, G(t, q));
                float presence = S(.7f, 2.2f, crest - foot);
                // the frontmost point of the ground at each height: the face must stand in front of it
                var profile = new List<(float q, float y)>(); for (float q = -6; q <= 3.01f; q += .25f) profile.Add((q, G(t, q)));
                float Front(float y) { float best = -6; foreach (var (q, gy) in profile) if (gy >= y) best = q; return best; }
                var p = new Vector3[rows]; var c = new Color[rows];
                var rowQ = new float[rows]; var rowY = new float[rows]; var tone = new float[rows];
                rowQ[0] = 3.0f; rowY[0] = G(t, 3.0f) - .8f; tone[0] = .82f;
                rowQ[1] = 2.0f; rowY[1] = G(t, 2.0f) - .12f; tone[1] = .86f;
                // buttresses and bays a few metres wide, and the odd knob standing on the edge
                // (all of it in proportion to the face: a low end gets no ledges to overhang its few rows)
                float relief = S(1.5f, 5f, crest - foot);
                float jut = (Mathf.PerlinNoise(t / 7.5f + 3.1f, mark.seed * .0021f) - .5f) * 2.2f * relief;
                float knob = Mathf.Max(0, Mathf.PerlinNoise(t / 5f + 7.7f, mark.seed * .0017f) - .58f) * 3.2f * relief;
                for (int f = 0; f < FaceRows; f++)
                {
                    float hh = f / (FaceRows - 1f);
                    float y = Mathf.Lerp(foot - .05f, crest + .35f + knob * .5f, hh) + (Mathf.Sin(t * .09f + f * .7f) * .18f + Rand(-.12f, .12f)) * Mathf.Sin(hh * Mathf.PI) * relief;
                    float q = 1.25f + jut * Mathf.Lerp(.6f, 1, hh) + (Ledge[f] - .7f * hh + Rand(-.18f, .18f)) * relief;
                    rowQ[2 + f] = Mathf.Max(q, Front(y) + .3f); rowY[2 + f] = y; tone[2 + f] = Tint[f];
                }
                // the apron always lies in front of the face's foot, so the skin never folds back under itself
                rowQ[1] = Mathf.Max(2.0f, rowQ[2] + .45f); rowY[1] = G(t, rowQ[1]) - .12f;
                rowQ[0] = rowQ[1] + 1.0f; rowY[0] = G(t, rowQ[0]) - .8f;
                int lip = 2 + FaceRows;
                rowQ[lip] = Mathf.Min(-.3f, rowQ[lip - 1] - .5f); rowY[lip] = Mathf.Max(crest, G(t, rowQ[lip])) + .42f + knob; tone[lip] = .97f;
                rowQ[lip + 1] = -1.4f; rowY[lip + 1] = Mathf.Max(G(t, -1.4f), crest) + .28f + knob * .45f; tone[lip + 1] = .9f;
                rowQ[lip + 2] = -2.6f; rowY[lip + 2] = G(t, -2.6f) + .12f; tone[lip + 2] = .86f;
                rowQ[lip + 3] = -3.8f; rowY[lip + 3] = G(t, -3.8f) - .55f; tone[lip + 3] = .8f;
                for (int r = 0; r < rows; r++)
                {
                    var at = ScarpPoint(s, t, rowQ[r]) + s.along * (r >= 2 && r < lip ? Rand(-.25f, .25f) : 0);
                    float buried = Ground(terrain, at) - .5f;
                    at.y = Mathf.Lerp(Mathf.Min(buried, rowY[r]), rowY[r], presence);
                    p[r] = at; float k = tone[r] * Rand(.93f, 1.05f); c[r] = new Color(k, k, k, 0);
                }
                columns.Add((p, c, presence, t));
            }
            for (int i = 1; i < columns.Count; i++)
            {
                var a = columns[i - 1]; var b = columns[i];
                if (a.presence <= 0 && b.presence <= 0) continue; // both ends of this span lie under ground already
                for (int r = 0; r < rows - 1; r++)
                {
                    Vector3 p00 = a.p[r], p01 = a.p[r + 1], p10 = b.p[r], p11 = b.p[r + 1];
                    var centre = (p00 + p01 + p10 + p11) / 4; bool open = false;
                    foreach (var hollow in hollows)
                        if (hollow.Inside(centre, .4f) || hollow.Inside(centre - s.face * 1.3f, .4f) || hollow.Inside(centre + s.face * 1.3f, .2f)) { open = true; break; }
                    if (open) continue; // a cave's or overhang's mouth
                    if ((i + r) % 3 == 0)
                    {
                        Tri(p00, p10, p01, a.c[r], b.c[r], a.c[r + 1]);
                        Tri(p10, p11, p01, b.c[r], b.c[r + 1], a.c[r + 1]);
                    }
                    else
                    {
                        Tri(p00, p10, p11, a.c[r], b.c[r], b.c[r + 1]);
                        Tri(p00, p11, p01, a.c[r], b.c[r + 1], a.c[r + 1]);
                    }
                }
            }
            LandmarkMesh(cliff, "Layered escarpment", SaveFittedMesh(mark.name, builder.ToMesh(mark.name)), material, true);
            Physics.SyncTransforms();

            // fallen blocks on the apron, seated in the ground (never on a steep bank, never in a mouth)
            foreach (var col in columns)
            {
                if (col.presence < .6f || random.NextDouble() > .42) continue;
                for (int k = 0, n = random.Next(1, 4); k < n; k++)
                {
                    float q = Rand(2.6f, 7.5f); var at = ScarpPoint(s, col.t + Rand(-1.1f, 1.1f), q); at.y = Ground(terrain, at);
                    float slope = Mathf.Abs(Ground(terrain, at + s.face) - Ground(terrain, at - s.face)) * .5f;
                    bool mouth = false; foreach (var hollow in hollows) if (hollow.bounds.SqrDistance(at) < 9) mouth = true;
                    if (slope > .55f || mouth || FallsCorridor(marks, at.x, at.z) < 1) continue;
                    var chip = PlaceTalus(talus, talusSizes, cliff, "Talus", at, Quaternion.Euler(Rand(-10, 10), random.Next(360), Rand(-10, 10)), Rand(.36f, 1.25f));
                    chip.GetComponent<MeshRenderer>().sharedMaterial = material;
                    var stone = chip.transform; while (stone.parent != cliff) stone = stone.parent;
                    SeatInGround(terrain, stone, chip.GetComponent<Renderer>(), .22f);
                }
            }
        }

        /// <summary>Sinks a placed stone until its lowest point is the given share of its height under the lowest ground beneath it.</summary>
        static void SeatInGround(Terrain terrain, Transform stone, Renderer shape, float sink)
        {
            Physics.SyncTransforms();
            var b = shape.bounds; float ground = float.MaxValue;
            for (int c = 0; c < 4; c++) ground = Mathf.Min(ground, Ground(terrain, new Vector3((c & 1) == 0 ? b.min.x : b.max.x, 0, (c & 2) == 0 ? b.min.z : b.max.z)));
            ground = Mathf.Min(ground, Ground(terrain, b.center));
            stone.position += Vector3.up * (ground - sink * b.size.y - b.min.y);
        }

        // ---------------------------------------------------------------- the ground around a formation
        /// <summary>Bare rock where the skin meets the upland and on the face's own ground, scree and raw soil on the apron, wet
        /// gravel round a falls' gorge and pool. Painted over the kept paint, so a rebake paints the same.</summary>
        static void PaintScarp(Terrain terrain, Scarp s, List<GrasslandPlan.Landmark> marks)
        {
            var data = terrain.terrainData; var origin = terrain.transform.position; int layers = data.alphamapLayers;
            float acell = data.size.x / data.alphamapResolution;
            var b = new Bounds(s.start, Vector3.zero);
            foreach (float t in new[] { -ScarpBeyond, s.length + ScarpBeyond }) foreach (float q in new[] { -ScarpBack, ScarpFront }) b.Encapsulate(s.start + s.along * t + s.face * q);
            int a0 = Mathf.FloorToInt((b.min.x - origin.x) / acell), b0 = Mathf.FloorToInt((b.min.z - origin.z) / acell);
            int aw = Mathf.CeilToInt((b.max.x - origin.x) / acell) - a0 + 1, ah = Mathf.CeilToInt((b.max.z - origin.z) / acell) - b0 + 1;
            var alpha = data.GetAlphamaps(a0, b0, aw, ah); var cur = new float[layers];
            for (int j = 0; j < ah; j++)
            for (int i = 0; i < aw; i++)
            {
                float x = origin.x + (a0 + i + .5f) * acell, z = origin.z + (b0 + j + .5f) * acell;
                var v = new Vector3(x, 0, z) - s.start; float t = Vector3.Dot(v, s.along), o = Vector3.Dot(v, s.face);
                if (t < -ScarpBeyond || t > s.length + ScarpBeyond || o < -ScarpBack || o > ScarpFront) continue;
                float q = o - FaceLine(s, t);
                float crest = Ground(terrain, ScarpPoint(s, t, -1.6f)), foot = Mathf.Min(Ground(terrain, ScarpPoint(s, t, 1.5f)), Ground(terrain, ScarpPoint(s, t, 3)));
                float presence = S(.7f, 2.2f, crest - foot), corridor = FallsCorridor(marks, x, z);
                float patch = Fbm(x, z, 1 / 9f, 2, 931), patch2 = Fbm(x, z, 1 / 5f, 2, 932);
                float rock = presence * S(-7.5f, -3.5f, q + (patch - .5f) * 4) * S(4.5f, 2.2f, q);           // the face's own ground and the bare edge behind
                float scree = presence * S(1.2f, 3, q) * S(10 + patch * 5, 5, q) * Mathf.Lerp(.35f, .8f, patch2); // fallen stone on the apron
                float soil = presence * S(1, 2.5f, q) * S(13, 7, q + (patch2 - .5f) * 5) * .45f;
                float wet = 1 - corridor;
                if (rock + scree + soil + wet <= .01f) continue;
                for (int l = 0; l < layers; l++) cur[l] = alpha[j, i, l];
                Blend(cur, Biomes.DrySoil, soil);
                Blend(cur, Biomes.MountainRock, scree);
                Blend(cur, Biomes.Cliff, rock * .92f);
                Blend(cur, Biomes.Riverbed, wet * .75f * (1 - rock));
                Blend(cur, Biomes.Cliff, wet * rock);
                float total = 0; for (int l = 0; l < layers; l++) total += cur[l];
                for (int l = 0; l < layers; l++) alpha[j, i, l] = cur[l] / Mathf.Max(total, 1e-4f);
            }
            data.SetAlphamaps(a0, b0, alpha);
        }
    }
}

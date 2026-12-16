using System.Collections.Generic;
using System.IO;
using System.Linq;
using Primal.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Environment detail pass (2026-12-09) for the playable grassland. Works on the current authored map, never regenerates it:
    /// subtle hollows/knolls (a few decimetres to a metre, kept off water, landmarks, settlement land and every authored object),
    /// dirt, gravel, bedrock and moss paint, a ragged woodland edge, bank paint, and a few hundred extra scatter objects
    /// (rock outcrops, fallen trees, bank stones, woodland fringe, tree-base ferns) in their own id range.
    /// Repeatable: each run first restores the grassland rect kept before the first run (DetailKeep) and removes its own ids.
    /// Nothing else is moved. Rerunning the Grassland Environment Pass afterwards discards this pass; rerun this one.
    /// </summary>
    public static partial class PrimalWorldGenerator
    {
        const string DetailKeep = "Backups/pre_environment_detail_2026-12-09/rect.bin", DetailSceneBackup = "Backups/pre_environment_detail_2026-12-09/Game.unity";
        const int DetailFirstId = 1410000000, DetailLastId = 1410049999;

        [MenuItem("PRIMAL/World/Environment Detail Pass")]
        static void EnvironmentDetailMenu()
        {
            if (EditorUtility.DisplayDialog("Environment detail", "Add terrain detail, paint and scatter to the playable grassland? Each run starts again from the grassland kept in " + DetailKeep + ".", "Run", "Cancel")) Debug.Log(EnvironmentDetail());
        }

        public static string EnvironmentDetail()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Exit Play Mode first.";
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath);
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(DataPath);
            var terrainGo = GameObject.Find("Primal World/World Terrain");
            if (!data || !terrainGo || data.heightmapResolution != WorldRes || data.alphamapLayers != Biomes.Count) return "Needs the 6 km, 20-layer terrain.";
            var regions = WorldRegions.Map; if (regions == null) return "Needs Resources/World/Regions.bytes.";
            if (!File.Exists(DetailSceneBackup))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(DetailSceneBackup));
                File.Copy(ScenePath, DetailSceneBackup);
            }
            return OnWorldGrid(() => Detail(data, terrainGo.GetComponent<Terrain>(), regions, scene, clock));
        }

        struct DItem { public ScatterAuthoringItem.ResourceKind kind; public float x, z, s; public int id; }
        struct DSite { public float x, z, r, yaw; }

        static bool DTree(ScatterAuthoringItem.ResourceKind k) => k == ScatterAuthoringItem.ResourceKind.Pine || k == ScatterAuthoringItem.ResourceKind.Broadleaf
            || k == ScatterAuthoringItem.ResourceKind.Dead || k == ScatterAuthoringItem.ResourceKind.Acacia || k == ScatterAuthoringItem.ResourceKind.Tall;

        static string Detail(TerrainData data, Terrain terrain, byte[] regions, UnityEngine.SceneManagement.Scene scene, System.Diagnostics.Stopwatch clock)
        {
            var log = new System.Text.StringBuilder();
            var rng = new System.Random(1209);
            float Rnd(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());
            float range = Range * HeightScale, floor = Floor * HeightScale;
            var hr = new Rect2 { i0 = Index1(GX0), j0 = Index1(GZ0) }; hr.w = Index1(GX1) - hr.i0 + 1; hr.h = Index1(GZ1) - hr.j0 + 1; hr.x0 = X(hr.i0); hr.z0 = X(hr.j0); hr.cell = Cell;
            int n = data.alphamapResolution; float acell = 2 * Half / n;
            var ar = new Rect2 { i0 = (int)((GX0 + Half) / acell), j0 = (int)((GZ0 + Half) / acell), cell = acell };
            ar.w = (int)((GX1 + Half) / acell) - ar.i0 + 1; ar.h = (int)((GZ1 + Half) / acell) - ar.j0 + 1; ar.x0 = -Half + (ar.i0 + .5f) * acell; ar.z0 = -Half + (ar.j0 + .5f) * acell;
            int layers = data.alphamapLayers;

            // ---- start from the grassland as it was before the first run of this pass
            float[,] raw; float[,,] alpha;
            if (File.Exists(DetailKeep))
            {
                using (var r = new BinaryReader(File.OpenRead(DetailKeep)))
                {
                    if (r.ReadInt32() != hr.w || r.ReadInt32() != hr.h || r.ReadInt32() != ar.w || r.ReadInt32() != ar.h || r.ReadInt32() != layers) return "The kept grassland does not match this terrain.";
                    raw = new float[hr.h, hr.w]; for (int j = 0; j < hr.h; j++) for (int i = 0; i < hr.w; i++) raw[j, i] = r.ReadSingle();
                    alpha = new float[ar.h, ar.w, layers]; for (int j = 0; j < ar.h; j++) for (int i = 0; i < ar.w; i++) for (int l = 0; l < layers; l++) alpha[j, i, l] = r.ReadSingle();
                }
                log.Append("Started from the kept grassland. ");
            }
            else
            {
                raw = data.GetHeights(hr.i0, hr.j0, hr.w, hr.h); alpha = data.GetAlphamaps(ar.i0, ar.j0, ar.w, ar.h);
                using (var w = new BinaryWriter(File.Create(DetailKeep)))
                {
                    w.Write(hr.w); w.Write(hr.h); w.Write(ar.w); w.Write(ar.h); w.Write(layers);
                    for (int j = 0; j < hr.h; j++) for (int i = 0; i < hr.w; i++) w.Write(raw[j, i]);
                    for (int j = 0; j < ar.h; j++) for (int i = 0; i < ar.w; i++) for (int l = 0; l < layers; l++) w.Write(alpha[j, i, l]);
                }
                log.Append("Kept the grassland in " + DetailKeep + ". ");
            }
            // heights in metres, as the grassland pass reads them
            var h = new float[hr.w * hr.h]; for (int j = 0; j < hr.h; j++) for (int i = 0; i < hr.w; i++) h[j * hr.w + i] = raw[j, i] * range - floor;
            var before = (float[])h.Clone();

            // ---- authored objects: drop our own earlier ones, keep a list of the rest
            var world = GameObject.Find("Primal World").transform;
            var existing = new List<DItem>();
            foreach (var item in Object.FindObjectsOfType<ScatterAuthoringItem>())
            {
                if (item.id >= DetailFirstId && item.id <= DetailLastId) { Object.DestroyImmediate(item.gameObject); continue; }
                var p = item.transform.position;
                if (p.x < GX0 - 20 || p.x > GX1 + 20 || p.z < GZ0 - 20 || p.z > GZ1 + 20) continue;
                existing.Add(new DItem { kind = item.kind, x = p.x, z = p.z, s = item.transform.lossyScale.x, id = item.id });
            }

            // ---- where the grassland is, and the water beside it
            const int N = WorldRegions.Res; float rc = 2 * Half / N; var edge = new float[N * N];
            for (int k = 0; k < edge.Length; k++) edge[k] = regions[k] == Biomes.Grassland ? 1e6f : 0;
            Chamfer(edge, N);
            float ToEdge(float x, float z)
            {
                float gx = Mathf.Clamp((x + Half) / rc - .5f, 0, N - 1.001f), gz = Mathf.Clamp((z + Half) / rc - .5f, 0, N - 1.001f);
                int i = (int)gx, j = (int)gz; float u = gx - i, v = gz - j; int k = j * N + i;
                return rc * Mathf.Lerp(Mathf.Lerp(edge[k], edge[k + 1], u), Mathf.Lerp(edge[k + N], edge[k + N + 1], u), v);
            }
            var bed = new float[ar.w * ar.h]; for (int j = 0; j < ar.h; j++) for (int i = 0; i < ar.w; i++) bed[j * ar.w + i] = alpha[j, i, Biomes.Riverbed];
            var wet = (float[])bed.Clone(); Blur(wet, ar.w, ar.h, 6); Blur(wet, ar.w, ar.h, 6);
            var wood = new float[ar.w * ar.h]; for (int j = 0; j < ar.h; j++) for (int i = 0; i < ar.w; i++) wood[j * ar.w + i] = alpha[j, i, Biomes.Woodland];
            Blur(wood, ar.w, ar.h, 3); Blur(wood, ar.w, ar.h, 3);

            // ---- keep-out: landmarks, settlement land, dens; and the neighbourhood of every authored object (relief only)
            var ex = new float[hr.w * hr.h];
            void Circle(float cx, float cz, float full, float fade) => ForGrid(hr, cx, cz, full + fade, (k, d) => ex[k] = Mathf.Max(ex[k], 1 - S(full, full + fade, d)));
            var plan = File.Exists(GrassPlanPath) ? JsonUtility.FromJson<GrasslandPlan>(File.ReadAllText(GrassPlanPath)) : new GrasslandPlan();
            foreach (var l in GrassLandmarks.Concat(plan.landmarks))
            {
                float full = 10 + 10 * Mathf.Max(l.size, .6f);
                if (l.x2 == 0 && l.z2 == 0) { Circle(l.x, l.z, full, 10); continue; }
                float len = Vector2.Distance(P(l.x, l.z), P(l.x2, l.z2));
                for (float t = 0; t <= len; t += 5) { var q = Vector2.Lerp(P(l.x, l.z), P(l.x2, l.z2), len > 0 ? t / len : 0); Circle(q.x, q.y, full, 10); }
            }
            foreach (var z in plan.zones.Concat(GrassZones))
            {
                if (z.kind == "open") Circle(z.x, z.z, z.r, 30);
                else if (z.kind == "clearing") Circle(z.x, z.z, z.r, 10);
                else if (z.kind == "warren" || z.kind == "den") Circle(z.x, z.z, z.r + 10, 10);
            }
            var block = new float[hr.w * hr.h];
            foreach (var it in existing) ForGrid(hr, it.x, it.z, 6.5f, (k, d) => block[k] = Mathf.Max(block[k], 1 - S(1.5f, 6.5f, d)));

            float Mask(float x, float z) => S(35, 110, ToEdge(x, z)) * (1 - S(.02f, .2f, Grid(wet, ar, x, z))) * (1 - Grid(ex, hr, x, z)) * (1 - Grid(block, hr, x, z));
            bool Land(float x, float z) => ToEdge(x, z) > 40 && Grid(ex, hr, x, z) < .05f && Grid(wet, ar, x, z) < .12f;

            // ---- sites: outcrops, fallen trees, hollows and knolls, placed apart from each other on open, dry, unclaimed ground
            var outcrops = new List<DSite>(); var fallen = new List<DSite>(); var hollows = new List<DSite>(); var knolls = new List<DSite>();
            var all = new List<DSite>();
            bool Site(List<DSite> list, int want, float spacing, float apart, float r0, float r1, bool needFlat)
            {
                for (int tries = 0; tries < 40000 && list.Count < want; tries++)
                {
                    float x = Rnd(GX0, GX1), z = Rnd(GZ0, GZ1);
                    if (Mask(x, z) < .85f || !Land(x, z)) continue;
                    if (needFlat && data.GetSteepness((x + Half) / (2 * Half), (z + Half) / (2 * Half)) > 24) continue;
                    if (list.Any(s => (s.x - x) * (s.x - x) + (s.z - z) * (s.z - z) < spacing * spacing)) continue;
                    if (all.Any(s => (s.x - x) * (s.x - x) + (s.z - z) * (s.z - z) < apart * apart)) continue;
                    var site = new DSite { x = x, z = z, r = Rnd(r0, r1), yaw = Rnd(0, 360) };
                    list.Add(site); all.Add(site);
                }
                return list.Count >= want;
            }
            Site(outcrops, 70, 140, 40, 7, 11, true); Site(fallen, 70, 60, 20, 3, 3.5f, true);
            Site(knolls, 140, 60, 30, 6, 12, false); Site(hollows, 260, 45, 30, 7, 16, false);

            // ---- relief: a faint undulation everywhere it is allowed, plus the sites' hollows and knolls
            var delta = new float[h.Length];
            void Bump(DSite s, float amp, int seed)
            {
                float R = s.r * 1.45f;
                ForGrid(hr, s.x, s.z, R, (k, d) =>
                {
                    float x = hr.x0 + k % hr.w * hr.cell, z = hr.z0 + k / hr.w * hr.cell;
                    float u = d / (s.r * (.75f + .5f * Fbm(x, z, 1 / 9f, 2, seed)));
                    delta[k] += amp * Bell(u);
                });
            }
            foreach (var s in hollows) Bump(s, -Rnd(.35f, .8f), 931);
            foreach (var s in knolls) Bump(s, Rnd(.5f, 1.2f), 932);
            foreach (var s in outcrops) Bump(s, Rnd(.5f, .9f), 933);
            float most = 0; int changed = 0;
            System.Threading.Tasks.Parallel.For(0, hr.h, j =>
            {
                int local = 0; float localMost = 0;
                for (int i = 0; i < hr.w; i++)
                {
                    int k = j * hr.w + i; float x = hr.x0 + i * hr.cell, z = hr.z0 + j * hr.cell;
                    float m = Mask(x, z); if (m <= 0) continue;
                    float add = (delta[k] + .55f * (Fbm(x, z, 1 / 60f, 2, 921) - .5f) + .24f * (Fbm(x, z, 1 / 17f, 1, 922) - .5f)) * m;
                    // never sink below the boundary river's level beside the land (every stream must still run downhill into it)
                    float river = z > -340 ? Mathf.Lerp(33.3f, 35.8f, Mathf.InverseLerp(-340, 976, z)) : Mathf.Lerp(29.6f, 33.3f, Mathf.InverseLerp(-778, -340, z));
                    float old = h[k], now = Mathf.Max(old + add, Mathf.Min(old, river + .9f));
                    if (Mathf.Abs(now - old) < .005f) continue;
                    h[k] = now; local++; localMost = Mathf.Max(localMost, Mathf.Abs(now - old));
                }
                lock (log) { changed += local; most = Mathf.Max(most, localMost); }
            });
            for (int j = 0; j < hr.h; j++) for (int i = 0; i < hr.w; i++) raw[j, i] += (h[j * hr.w + i] - before[j * hr.w + i]) / range;
            data.SetHeights(hr.i0, hr.j0, raw);
            terrain.Flush();

            // ---- objects, on the finished ground
            var newItems = new List<DItem>();
            var taken = new Dictionary<long, List<Vector3>>(); // 8 m cells: x, z, tree (1) or not (0)
            long Key(float x, float z) => ((long)Mathf.FloorToInt(z / 8) << 32) ^ (uint)Mathf.FloorToInt(x / 8);
            void Take(float x, float z, bool tree) { long key = Key(x, z); if (!taken.TryGetValue(key, out var list)) taken[key] = list = new List<Vector3>(); list.Add(new Vector3(x, z, tree ? 1 : 0)); }
            foreach (var it in existing) Take(it.x, it.z, DTree(it.kind));
            var regionByChunk = new Dictionary<Vector2Int, ScatterAuthoringRegion>();
            foreach (var region in Object.FindObjectsOfType<ScatterAuthoringRegion>()) regionByChunk[new Vector2Int(region.chunkX, region.chunkZ)] = region;
            var origin = terrain.transform.position; int nextId = DetailFirstId;
            Transform Category(Vector3 position, string name)
            {
                var key = new Vector2Int(Mathf.FloorToInt((position.x - origin.x) / WorldScatter.Chunk), Mathf.FloorToInt((position.z - origin.z) / WorldScatter.Chunk));
                if (!regionByChunk.TryGetValue(key, out var region))
                {
                    var go = new GameObject(WorldScatter.ScatterRegionName(terrain, key.x, key.y));
                    go.transform.SetParent(WorldScatter.ScatterRegionParent(world, key.x, key.y), false);
                    region = go.AddComponent<ScatterAuthoringRegion>();
                    region.chunkX = key.x; region.chunkZ = key.y; region.environmentOnly = true;
                    regionByChunk[key] = region;
                }
                var category = region.transform.Find(name);
                if (!category) { category = new GameObject(name).transform; category.SetParent(region.transform, false); }
                return category;
            }
            Vector2 Disc(float radius) { float a = Rnd(0, Mathf.PI * 2), d = radius * Mathf.Sqrt((float)rng.NextDouble()); return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d; }
            // bank = true allows ground right beside the water (never in it)
            bool Place(string kind, int variants, Vector2 at, float scale, float clearance, bool bank = false, float yaw = -1, float sink = 0, float tilt = 0)
            {
                if (ToEdge(at.x, at.y) < 30 || Grid(ex, hr, at.x, at.y) > .05f) return false;
                float wetHere = Grid(wet, ar, at.x, at.y); if (wetHere > (bank ? .3f : .12f) || Grid(bed, ar, at.x, at.y) > .08f) return false;
                var pos = new Vector3(at.x, 0, at.y); pos.y = terrain.SampleHeight(pos) + origin.y;
                if (WaterMap.Depth(pos) > -.15f) return false;
                if (data.GetSteepness((at.x + Half) / (2 * Half), (at.y + Half) / (2 * Half)) > 32) return false;
                var cell = new Vector2Int(Mathf.FloorToInt(at.x / 8), Mathf.FloorToInt(at.y / 8));
                for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                    if (taken.TryGetValue(((long)(cell.y + dz) << 32) ^ (uint)(cell.x + dx), out var near))
                        foreach (var t in near) if ((new Vector2(t.x, t.y) - at).magnitude < (t.z > 0 ? clearance : Mathf.Min(clearance, 1.6f))) return false;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Primal/World/ScatterPrefabs/{kind}_{rng.Next(variants)}.prefab");
                if (!prefab) { Debug.LogError("Missing scatter prefab for " + kind); return false; }
                string category = kind == "Rock" ? "Rocks" : kind == "Bush" || kind == "Berry" ? "Bushes" : kind == "Fern" ? "Ferns" : kind == "Log" ? "Logs" : "Stumps";
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, Category(pos, category));
                go.name = kind == "Berry" ? "Berry Bush" : kind; go.SetActive(true);
                pos.y -= sink * scale;
                var rot = Quaternion.Euler(Rnd(-tilt, tilt), yaw >= 0 ? yaw : Rnd(0, 360), Rnd(-tilt, tilt));
                go.transform.SetPositionAndRotation(pos, rot); go.transform.localScale = Vector3.one * scale;
                var identity = go.GetComponent<ScatterAuthoringItem>(); identity.id = nextId++; identity.hasOriginalPosition = false;
                if (PrefabUtility.IsPartOfPrefabInstance(identity)) PrefabUtility.RecordPrefabInstancePropertyModifications(identity);
                Take(at.x, at.y, false);
                newItems.Add(new DItem { kind = identity.kind, x = at.x, z = at.y, s = scale, id = identity.id });
                return true;
            }

            foreach (var s in outcrops) // one big stone breaking the turf, smaller ones around it, ferns and a bush in its lee
            {
                var c = P(s.x, s.z);
                Place("Rock", 5, c, Rnd(1.1f, 1.9f), 2.5f, false, -1, .18f, 6);
                for (int k = 0, count = 3 + rng.Next(3); k < count; k++) Place("Rock", 5, c + Disc(s.r * .75f), Rnd(.55f, .95f), 1.5f, false, -1, .2f, 8);
                for (int k = 0; k < 2 + rng.Next(3); k++) Place("Fern", 3, c + Disc(s.r * 1.1f), Rnd(.9f, 1.1f), 1.2f);
                for (int k = 0; k < 1 + rng.Next(2); k++) Place(rng.Next(3) == 0 ? "Berry" : "Bush", 3, c + Disc(s.r * 1.3f), Rnd(.9f, 1.1f), 1.8f);
            }
            foreach (var s in fallen) // a rotting log, sometimes its stump, ferns in the damp beside it
            {
                var c = P(s.x, s.z);
                if (!Place("Log", 2, c, Rnd(.95f, 1.25f), 2.5f, false, s.yaw, .05f)) continue;
                if (rng.Next(100) < 55) Place("Stump", 2, c + Disc(4) + Vector2.one * 2, Rnd(.9f, 1.2f), 2);
                for (int k = 0; k < 2 + rng.Next(2); k++) Place("Fern", 3, c + Disc(3), Rnd(.9f, 1.1f), 1.2f);
                if (rng.Next(3) == 0) Place("Bush", 3, c + Disc(4), Rnd(.9f, 1.1f), 1.8f);
            }
            // banks: stones half in the ground and ferns where the turf meets the water's edge
            for (int tries = 0, placed = 0; tries < 60000 && placed < 220; tries++)
            {
                float x = Rnd(GX0, GX1), z = Rnd(GZ0, GZ1), w = Grid(wet, ar, x, z);
                if (w < .06f || w > .3f || ToEdge(x, z) < 30) continue;
                var at = P(x, z); bool any = false;
                for (int k = 0, count = 1 + rng.Next(2); k < count; k++) any |= Place("Rock", 5, at + Disc(3), Rnd(.5f, 1f), 1.5f, true, -1, .25f, 8);
                for (int k = 0; k < 1 + rng.Next(2); k++) any |= Place("Fern", 3, at + Disc(4), Rnd(.9f, 1.1f), 1.2f, true);
                if (rng.Next(4) == 0) any |= Place("Bush", 3, at + Disc(4), Rnd(.9f, 1.1f), 1.8f, true);
                if (any) placed++;
            }
            // woodland fringe: undergrowth thinning out from the copses into the open grass
            for (int tries = 0, placed = 0; tries < 80000 && placed < 260; tries++)
            {
                float x = Rnd(GX0, GX1), z = Rnd(GZ0, GZ1), w = Grid(wood, ar, x, z);
                if (w < .1f || w > .5f || ToEdge(x, z) < 30) continue;
                var at = P(x, z); bool any = false;
                for (int k = 0, count = 1 + rng.Next(3); k < count; k++)
                {
                    int roll = rng.Next(100);
                    any |= roll < 45 ? Place("Fern", 3, at + Disc(4), Rnd(.9f, 1.1f), 1.2f) : roll < 80 ? Place("Bush", 3, at + Disc(4), Rnd(.9f, 1.1f), 1.8f)
                        : roll < 92 ? Place("Berry", 3, at + Disc(4), Rnd(.9f, 1.1f), 1.8f) : Place("Stump", 2, at + Disc(4), Rnd(.8f, 1.1f), 2);
                }
                if (any) placed++;
            }
            // a fern at the foot of some trees
            int baseFerns = 0;
            foreach (var it in existing)
            {
                if (baseFerns >= 700) break;
                if (!DTree(it.kind) || it.kind == ScatterAuthoringItem.ResourceKind.Dead || (it.id * 2654435761u >> 7) % 100 >= 6) continue;
                float a = Rnd(0, Mathf.PI * 2), d = Rnd(2.2f, 3.5f);
                if (Place("Fern", 3, P(it.x + Mathf.Cos(a) * d, it.z + Mathf.Sin(a) * d), Rnd(.9f, 1.1f), 1.2f)) baseFerns++;
            }

            // ---- paint: woodland edge, moss, dirt, gravel, bedrock; stamps first for what stands on the ground
            var mossS = new float[ar.w * ar.h]; var bareS = new float[ar.w * ar.h]; var dirtS = new float[ar.w * ar.h]; var gravS = new float[ar.w * ar.h];
            void Stamp(float[] a, float x, float z, float r, float amount) => ForGrid(ar, x, z, r, (k, d) => a[k] = Mathf.Max(a[k], amount * S(r, r * .35f, d)));
            foreach (var it in existing.Concat(newItems))
            {
                bool hash = (it.id * 2654435761u >> 11) % 100 < 65;
                if (DTree(it.kind)) { if (hash) Stamp(mossS, it.x, it.z, 3.4f, .55f); }
                else if (it.kind == ScatterAuthoringItem.ResourceKind.Log || it.kind == ScatterAuthoringItem.ResourceKind.Stump) Stamp(mossS, it.x, it.z, 3f, .6f);
                else if (it.kind == ScatterAuthoringItem.ResourceKind.Rock && it.s >= .9f) { Stamp(bareS, it.x, it.z, 1.6f * it.s, .45f); if (hash) Stamp(mossS, it.x, it.z, 3.2f * it.s, .4f); }
            }
            foreach (var s in outcrops) { Stamp(bareS, s.x, s.z, s.r * .85f, .9f); Stamp(gravS, s.x, s.z, s.r * 1.5f, .5f); Stamp(mossS, s.x + s.r * .6f, s.z - s.r * .7f, s.r * .9f, .55f); }
            foreach (var s in fallen) { Stamp(mossS, s.x, s.z, 4, .7f); Stamp(dirtS, s.x, s.z, 1.8f, .4f); }

            int painted = 0;
            System.Threading.Tasks.Parallel.For(0, ar.h, j =>
            {
                var cur = new float[layers]; int mine = 0;
                for (int i = 0; i < ar.w; i++)
                {
                    int k = j * ar.w + i; float x = ar.x0 + i * ar.cell, z = ar.z0 + j * ar.cell;
                    float land = S(15, 60, ToEdge(x, z)); if (land <= 0) continue;
                    float G = alpha[j, i, Biomes.Grassland] + alpha[j, i, Biomes.Woodland];
                    if (G < .6f || alpha[j, i, Biomes.Swamp] > .05f || alpha[j, i, Biomes.Sand] > .3f) continue;
                    for (int l = 0; l < layers; l++) cur[l] = alpha[j, i, l];
                    float wetV = wet[k], bedV = bed[k];
                    float dx = (Grid(h, hr, x + 2, z) - Grid(h, hr, x - 2, z)) * .25f, dz = (Grid(h, hr, x, z + 2) - Grid(h, hr, x, z - 2)) * .25f, slope = Mathf.Sqrt(dx * dx + dz * dz);
                    float curv = (Grid(h, hr, x + 6, z) + Grid(h, hr, x - 6, z) + Grid(h, hr, x, z + 6) + Grid(h, hr, x, z - 6)) * .25f - Grid(h, hr, x, z); // > 0 in a hollow
                    float n1 = Fbm(x, z, 1 / 22f, 3, 911), n2 = Fbm(x, z, 1 / 7f, 2, 912), n3 = Fbm(x, z, 1 / 17f, 2, 913);
                    float settle = 1 - .5f * Grid(ex, hr, x, z); // settlement land gets fewer bare patches

                    // woodland edge: ragged, with a dappled fringe; the copses themselves never shrink by more than a fifth
                    float w0 = cur[Biomes.Woodland], blurred = wood[k];
                    if (w0 > .01f || blurred > .04f)
                    {
                        float noisy = blurred + (Fbm(x, z, 1 / 9f, 2, 915) - .5f) * .55f;
                        float core = S(.4f, .6f, noisy), halo = S(.08f, .4f, noisy) * .35f * S(.4f, .65f, Fbm(x, z, 1 / 6f, 2, 916));
                        float target = Mathf.Max(Mathf.Max(core, halo), w0 / G * .8f) * land + w0 / G * (1 - land);
                        cur[Biomes.Woodland] = target * G; cur[Biomes.Grassland] = G - target * G;
                    }
                    float notWater = 1 - S(.04f, .25f, bedV);
                    float band = S(.03f, .1f, wetV) * (1 - S(.3f, .5f, wetV)) * (1 - S(.1f, .3f, bedV));
                    float moss = Mathf.Max(S(.03f, .14f, curv) * S(.3f, .6f, Fbm(x, z, 1 / 13f, 2, 914)) * .65f, S(.1f, .3f, wetV) * (1 - S(.4f, .6f, wetV)) * S(.45f, .7f, Fbm(x, z, 1 / 10f, 2, 919)) * .45f, mossS[k]) * notWater;
                    float dirt = Mathf.Max(Mathf.Max(S(.66f, .78f, n1 + .1f * (n2 - .5f)) * .65f, S(.12f, .26f, slope) * S(.35f, .6f, n2) * .5f), Mathf.Max(band * S(.45f, .7f, Fbm(x, z, 1 / 12f, 2, 918)) * .45f, dirtS[k])) * settle * notWater;
                    float gravel = Mathf.Min(.5f, Mathf.Max(Mathf.Max(band * S(.3f, .6f, Fbm(x, z, 1 / 8f, 2, 917)) * .7f, S(.78f, .88f, n3) * .4f * settle), gravS[k]));
                    float bedrock = Mathf.Max(S(.28f, .5f, slope) * S(.3f, .55f, n2) * .8f, bareS[k]);
                    // dry patches (2026-12-10): a light veil of Dry Soil on knoll tops and slopes facing the low south-east sun, in
                    // broken drifts; light enough that it reads as parched, thinner grass rather than bare earth
                    float sunFace = S(.04f, .16f, -dx * .64f + dz * .77f), knollTop = S(.03f, .15f, -curv);
                    float parched = (Mathf.Max(knollTop * .8f, sunFace) * S(.45f, .7f, Fbm(x, z, 1 / 35f, 2, 925)) * .32f + S(.6f, .8f, Fbm(x, z, 1 / 70f, 2, 926)) * .16f)
                        * notWater * (1 - S(.02f, .12f, wetV)) * (cur[Biomes.Grassland] / Mathf.Max(G, 1e-4f));
                    Blend(cur, Biomes.DrySoil, parched * land);
                    Blend(cur, Biomes.Rainforest, moss * land);
                    Blend(cur, Biomes.DrySoil, dirt * land);
                    Blend(cur, Biomes.Limestone, gravel * .75f * land); Blend(cur, Biomes.MountainRock, gravel * .2f * land);
                    Blend(cur, Biomes.MountainRock, bedrock * land);
                    float total = 0; for (int l = 0; l < layers; l++) total += cur[l];
                    for (int l = 0; l < layers; l++) alpha[j, i, l] = cur[l] / Mathf.Max(total, 1e-4f);
                    mine++;
                }
                System.Threading.Interlocked.Add(ref painted, mine);
            });
            data.SetAlphamaps(ar.i0, ar.j0, alpha);
            terrain.Flush();

            ScatterIdentityChecks.Check();
            EditorUtility.SetDirty(data); AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            log.AppendFormat("\n[Primal] Environment detail in {0:0}s: {1} height cells moved (most {2:0.00} m); {3} texels repainted; sites: {4} outcrops, {5} fallen trees, {6} hollows, {7} knolls; {8} objects added (ids {9}-{10}).",
                clock.Elapsed.TotalSeconds, changed, most, painted, outcrops.Count, fallen.Count, hollows.Count, knolls.Count, newItems.Count, DetailFirstId, nextId - 1);
            return log.ToString();
        }
    }
}

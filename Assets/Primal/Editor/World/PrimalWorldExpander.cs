using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Grows the 2 km base world (Assets/Primal/World/Base) into the 6 x 6 km world: x and z times 3, elevation above and
    /// below the sea times 1.5, then new mid-scale relief (the stretched land would otherwise be flat), re-steepened coastal
    /// cliffs, erosion, rivers re-cut at a believable width and a repaint. The geography is the base's own; nothing is
    /// re-rolled. Re-runnable: it always starts from the base, so it discards hand edits to the 6 km terrain.
    /// </summary>
    public static partial class PrimalWorldGenerator
    {
        public const float WorldScale = 3, HeightScale = 1.5f;
        /// <summary>The sea drops 1.5x further below the camp, so the camp, spawns and props stay at y ~ 0.</summary>
        public const float WorldHalf = BaseHalf * WorldScale, WorldSeaY = BaseSeaY * HeightScale;
        const string BaseFolder = Folder + "/Base", BaseData = BaseFolder + "/PrimalWorldBase.asset";
        const int BaseRes = 2049, WorldRes = 4097, WorldSplatRes = 2048;

        static void SaveBase()
        {
            Directory.CreateDirectory(BaseFolder);
            foreach (var (from, to) in new[] { (DataPath, BaseData), (Folder + "/Water/Rivers.asset", BaseFolder + "/Rivers.asset"), (Folder + "/Water/Lakes.asset", BaseFolder + "/Lakes.asset") })
            {
                AssetDatabase.DeleteAsset(to);
                if (!AssetDatabase.CopyAsset(from, to)) throw new IOException("Could not copy " + from);
            }
        }

        [MenuItem("PRIMAL/World/Expand World To 6 km (discards 6 km terrain edits)")]
        static void ExpandMenu()
        {
            if (EditorUtility.DisplayDialog("Expand world", "Rebuild the 6 km terrain from the 2 km base? Hand edits to the 6 km terrain are lost.", "Rebuild", "Cancel")) Debug.Log(Expand());
        }

        public static string Expand()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Exit Play Mode first.";
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath);
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(DataPath);
            var terrainGo = GameObject.Find("Primal World/World Terrain");
            if (!data || !terrainGo) return "Build the world terrain first.";
            if (!File.Exists(BaseData))
            {
                if (data.size.x > 2 * BaseHalf + 1) return "The terrain is already expanded and the 2 km base is missing: restore it from Backups.";
                SaveBase();
            }
            var source = AssetDatabase.LoadAssetAtPath<TerrainData>(BaseData);
            var raw = source.GetHeights(0, 0, BaseRes, BaseRes);
            var old = new float[BaseRes * BaseRes]; // metres above the sea, base scale
            for (int j = 0; j < BaseRes; j++) for (int i = 0; i < BaseRes; i++) old[j * BaseRes + i] = raw[j, i] * Range - Floor;

            Half = WorldHalf; SeaY = WorldSeaY; Res = WorldRes;
            try
            {
                var lakes = NewLakes();
                var rivers = ReadRivers(AssetDatabase.LoadAssetAtPath<Mesh>(BaseFolder + "/Rivers.asset"));
                var lakeVerts = AssetDatabase.LoadAssetAtPath<Mesh>(BaseFolder + "/Lakes.asset").vertices;
                foreach (var lake in lakes)
                {
                    var best = lakeVerts[0]; foreach (var q in lakeVerts) if ((P(q.x, q.z) - lake.c).sqrMagnitude < (P(best.x, best.z) - lake.c).sqrMagnitude) best = q;
                    lake.level = (best.y - BaseSeaY + .15f) * HeightScale; // metres above the sea at world scale
                }
                var seeds = new List<Vector2>(); var seedRiver = new List<RiverPoint>();
                foreach (var r in rivers) foreach (var p in r) { seeds.Add(p.at); seedRiver.Add(p); }
                var near = NearestSeed(seeds);

                // 1 = free to reshape; 0 at rivers, lakes and the camp, whose forms come from the base or are cut afterwards
                var free = new float[Res * Res];
                Parallel.For(0, Res, j =>
                {
                    for (int i = 0; i < Res; i++)
                    {
                        int k = j * Res + i; float x = X(i), z = X(j);
                        float river = near[k] < 0 ? 999 : Vector2.Distance(P(x, z), seeds[near[k]]) - seedRiver[near[k]].oldHalf;
                        float v = S(8, 90, river) * S(30, 150, Mathf.Sqrt(x * x + z * z));
                        foreach (var lake in lakes) v *= S(1.25f, 1.9f, Q(lake, P(x, z) / WorldScale));
                        foreach (var s in Settlements) v *= .15f + .85f * S(s.z * 1.2f, s.z * 2.4f, Vector2.Distance(P(x, z), P(s.x, s.y) * WorldScale));
                        free[k] = v;
                    }
                });

                // stretch: bicubic resample, domain-warped so coasts and ridge lines gain detail at the new scale
                var h = new float[Res * Res];
                Parallel.For(0, Res, j =>
                {
                    for (int i = 0; i < Res; i++)
                    {
                        int k = j * Res + i; float x = X(i), z = X(j), w = free[k];
                        float wx = x + w * ((Fbm(x, z, 1 / 170f, 3, 101) - .5f) * 46 + (Noise(x / 34 + 7, z / 34) - .5f) * 9);
                        float wz = z + w * ((Fbm(x, z, 1 / 170f, 3, 102) - .5f) * 46 + (Noise(x / 34, z / 34 + 7) - .5f) * 9);
                        h[k] = Bicubic(old, wx / WorldScale, wz / WorldScale) * HeightScale;
                    }
                });

                var wide = (float[])h.Clone(); BoxBlur(wide, 24); BoxBlur(wide, 24);
                var stretched = (float[])h.Clone();
                Parallel.For(0, Res, j =>
                {
                    for (int i = 0; i < Res; i++)
                    {
                        int k = j * Res + i; float x = X(i), z = X(j), v = h[k], w = free[k];
                        if (v <= 0) continue;
                        float inland = S(1, 14, v);
                        float mountain = S(55, 190, v);
                        // crests sharpen and hollows deepen: gives back the relief the 3x stretch spread out
                        v += (v - wide[k]) * .55f * S(25, 120, v) * w;
                        float wx = x + (Fbm(x, z, 1 / 300f, 2, 103) - .5f) * 120, wz = z + (Fbm(x, z, 1 / 300f, 2, 104) - .5f) * 120;
                        v += mountain * w * ((Ridged(wx, wz, 1 / 260f, 4, 105) - .55f) * 46 + (Ridged(wx, wz, 1 / 75f, 3, 106) - .55f) * 11);
                        // foothills and rolling lowland
                        v += inland * w * (1 - .7f * mountain) * ((Fbm(x, z, 1 / 190f, 3, 107) - .5f) * Mathf.Lerp(7, 22, S(18, 60, h[k])) + (Fbm(x, z, 1 / 55f, 2, 108) - .5f) * 2.6f);
                        // the camp surroundings: gentle swells beyond the level ground
                        float r = Mathf.Sqrt(x * x + z * z);
                        v += (Noise(x / 85 + 31, z / 85 + 11) - .5f) * 5 * S(45, 110, r) * (1 - S(200, 320, r));
                        h[k] = h[k] > .45f ? Mathf.Max(v, .45f) : v; // detail never opens inland seas
                    }
                });

                SteepenCoasts(h, wide, free);

                var before = (float[])h.Clone();
                Erode(h, 2049, 1500000, 3, 17u);
                Erode(h, 4097, 900000, 3, 23u);
                Thermal(h, 20, 50);
                for (int k = 0; k < h.Length; k++) h[k] = Mathf.Lerp(before[k], h[k], Mathf.Clamp01(free[k] * 1.5f));
                SettleWorldCamp(h);

                SettleRiverLevels(h, rivers, lakes);
                seedRiver.Clear(); foreach (var r in rivers) seedRiver.AddRange(r);
                var riverEdge = CutRivers(h, near, seeds, seedRiver);

                var heights = new float[Res, Res];
                float range = Range * HeightScale, floor = Floor * HeightScale;
                for (int j = 0; j < Res; j++) for (int i = 0; i < Res; i++) heights[j, i] = Mathf.Clamp01((h[j * Res + i] + floor) / range);
                data.heightmapResolution = Res; // resets size, so set it afterwards
                data.size = new Vector3(2 * Half, range, 2 * Half);
                data.SetHeights(0, 0, heights);
                data.alphamapResolution = WorldSplatRes; data.baseMapResolution = 1024;
                var splat = PaintWorld(h, riverEdge, lakes);
                data.SetAlphamaps(0, 0, splat);
                EditorUtility.SetDirty(data);

                var terrain = terrainGo.GetComponent<Terrain>();
                terrainGo.transform.position = new Vector3(-Half, SeaY - floor, -Half);
                terrain.heightmapPixelError = 2; terrain.basemapDistance = 20000;
                terrain.Flush();
                terrain.materialTemplate = TerrainMaterial(data);
                BuildWorldWater(rivers);
                var camp = Object.FindObjectOfType<CampsiteEnvironment>();
                if (camp) camp.Rebuild();
                AssetDatabase.SaveAssets();
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);

                int land = 0, steep = 0, gentle = 0; float top = 0;
                for (int j = 1; j < Res - 1; j++)
                for (int i = 1; i < Res - 1; i++)
                {
                    int k = j * Res + i; if (h[k] <= 0) continue; land++; top = Mathf.Max(top, h[k]);
                    float gx = (h[k + 1] - h[k - 1]) / (2 * Cell), gz = (h[k + Res] - h[k - Res]) / (2 * Cell), slope = Mathf.Atan(Mathf.Sqrt(gx * gx + gz * gz)) * Mathf.Rad2Deg;
                    if (slope > 48) steep++; else if (slope < 8) gentle++;
                }
                return string.Format("[Primal] World expanded to {0:0} m in {1:0.0}s. Land {2:0}%, highest point {3:0} m above sea, {4:0.0}% under 8 deg, {5:0.0}% steeper than 48 deg, camp at y {6:0.00}.",
                    2 * Half, clock.Elapsed.TotalSeconds, 100f * land / h.Length, top, 100f * gentle / land, 100f * steep / land, terrain.SampleHeight(Vector3.zero) + terrain.transform.position.y);
            }
            finally { Half = BaseHalf; SeaY = BaseSeaY; Res = BaseRes; }
        }

        /// <summary>Catmull-Rom sample of the base heightmap at base world position (x, z).</summary>
        static float Bicubic(float[] a, float x, float z)
        {
            float fx = Mathf.Clamp((x + BaseHalf) / (2 * BaseHalf) * (BaseRes - 1), 0, BaseRes - 1.001f), fz = Mathf.Clamp((z + BaseHalf) / (2 * BaseHalf) * (BaseRes - 1), 0, BaseRes - 1.001f);
            int i = (int)fx, j = (int)fz; float u = fx - i, v = fz - j;
            float Row(int row)
            {
                int k = Mathf.Clamp(row, 0, BaseRes - 1) * BaseRes;
                return Cubic(a[k + Mathf.Max(i - 1, 0)], a[k + i], a[k + i + 1], a[k + Mathf.Min(i + 2, BaseRes - 1)], u);
            }
            return Cubic(Row(j - 1), Row(j), Row(j + 1), Row(j + 2), v);
        }

        static float Cubic(float a, float b, float c, float d, float t) => b + .5f * t * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a)));

        /// <summary>Coasts that stand high (rocky in the base) get a cliff face again: the middle of a varying elevation band is
        /// remapped steeper, with ledges and gullies. Low beach coasts are untouched.</summary>
        static void SteepenCoasts(float[] h, float[] wide, float[] free)
        {
            var land = new byte[h.Length]; for (int k = 0; k < h.Length; k++) land[k] = (byte)(h[k] > 0 ? 1 : 0);
            var toSea = Distance(land, false);
            Parallel.For(0, Res, j =>
            {
                for (int i = 0; i < Res; i++)
                {
                    int k = j * Res + i; float v = h[k], d = toSea[k]; if (v <= .5f || d > 170) continue;
                    float x = X(i), z = X(j), band = 16 + 40 * Fbm(x, z, 1 / 260f, 3, 111); if (v >= band) continue;
                    float rocky = S(7, 17, wide[k] + (Noise(x / 120 + 3, z / 120) - .5f) * 8) * (1 - S(90, 170, d)) * free[k];
                    if (rocky <= 0) continue;
                    float t = v / band, face = S(.28f, .72f, t + (Ridged(x, z, 1 / 38f, 3, 112) - .5f) * .22f);
                    h[k] = Mathf.Max(.5f, Mathf.Lerp(v, face * band, rocky * .85f * S(0, .12f, t)));
                }
            });
        }

        /// <summary>The camp keeps its level pad at y = 0; only the immediate ground is flat, the rest eases into the land.</summary>
        static void SettleWorldCamp(float[] h)
        {
            ForCells(0, 0, 130, (k, d) => h[k] = Mathf.Lerp(h[k], -SeaY, 1 - S(34, 125, d)));
        }

        // ================================================================ rivers
        struct RiverPoint { public Vector2 at; public float level, half, depth, oldHalf; }

        /// <summary>Centre lines, levels and widths from the base river ribbons (left/right vertex pairs every 4 m), carried
        /// to the new scale and given the small bends a 3x stretch lacks.</summary>
        static List<List<RiverPoint>> ReadRivers(Mesh mesh)
        {
            var v = mesh.vertices; var strips = new List<List<Vector3>>(); var widths = new List<List<float>>();
            Vector2 last = P(1e9f, 1e9f);
            for (int n = 0; n + 1 < v.Length; n += 2)
            {
                var mid = (v[n] + v[n + 1]) / 2;
                if ((P(mid.x, mid.z) - last).magnitude > 12 || mesh.uv[n].y < mesh.uv[Mathf.Max(n - 2, 0)].y) { strips.Add(new List<Vector3>()); widths.Add(new List<float>()); }
                last = P(mid.x, mid.z);
                strips[strips.Count - 1].Add(mid); widths[widths.Count - 1].Add(Vector2.Distance(P(v[n].x, v[n].z), P(v[n + 1].x, v[n + 1].z)) / 2.24f);
            }
            var rivers = new List<List<RiverPoint>>();
            for (int s = 0; s < strips.Count; s++)
            {
                var line = strips[s]; if (line.Count < 2) continue;
                var pts = new List<RiverPoint>(); float along = 0, total = 0;
                for (int n = 1; n < line.Count; n++) total += WorldScale * Vector2.Distance(P(line[n].x, line[n].z), P(line[n - 1].x, line[n - 1].z));
                for (int n = 0; n < line.Count - 1; n++)
                {
                    Vector2 Flat(int m) { var q = line[Mathf.Clamp(m, 0, line.Count - 1)]; return P(q.x, q.z) * WorldScale; }
                    Vector2 a = Flat(n), b = Flat(n + 1);
                    int steps = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude / 2));
                    for (int t = 0; t < steps; t++)
                    {
                        float u = t / (float)steps; var p = CatmullRom(Flat(n - 1), a, b, Flat(n + 2), u);
                        var side = new Vector2(-(b - a).y, (b - a).x).normalized;
                        float fade = S(0, 70, along) * S(0, 70, total - along);
                        p += side * fade * ((Noise(along / 110 + s * 9.1f, 2.7f) - .5f) * 26 + (Noise(along / 42 + s * 3.3f, 8.1f) - .5f) * 8);
                        float oldW = Mathf.Lerp(widths[s][n], widths[s][n + 1], u);
                        pts.Add(new RiverPoint { at = p, level = (Mathf.Lerp(line[n].y, line[n + 1].y, u) - BaseSeaY + .18f) * HeightScale,
                            half = oldW * 1.7f, depth = Mathf.Lerp(1.1f, 1.7f, Mathf.InverseLerp(3, 7, oldW)), oldHalf = oldW * WorldScale });
                        along += (b - a).magnitude / steps;
                    }
                }
                rivers.Add(pts);
            }
            return rivers;
        }

        /// <summary>Keeps every river down in the land: where the base's water stands above the stretched ground beside it, the
        /// level drops (never rising downstream, never below the lake, river or sea it runs into). Lakes keep their level.</summary>
        static void SettleRiverLevels(float[] h, List<List<RiverPoint>> rivers, Lake[] lakes)
        {
            Lake Near(Vector2 p, float q) { foreach (var lake in lakes) if (Q(lake, p / WorldScale) < q) return lake; return null; }
            for (int s = 0; s < rivers.Count; s++)
            {
                var r = rivers[s]; var mouth = r[r.Count - 1].at;
                float floor = .68f, run = float.MaxValue, closest = 40 * 40; // sea level, unless it ends in a lake or an earlier river
                var into = Near(mouth, 1.6f); if (into != null) floor = into.level;
                else for (int o = 0; o < s; o++) foreach (var p in rivers[o]) { float d = (p.at - mouth).sqrMagnitude; if (d < closest) { closest = d; floor = p.level; } }
                var level = new float[r.Count];
                for (int n = 0; n < r.Count; n++)
                {
                    var p = r[n]; var along = r[Mathf.Min(n + 4, r.Count - 1)].at - r[Mathf.Max(n - 4, 0)].at;
                    var side = new Vector2(-along.y, along.x).normalized * (p.oldHalf + 8);
                    float bank = Mathf.Min(Sample(h, p.at.x + side.x, p.at.y + side.y), Sample(h, p.at.x - side.x, p.at.y - side.y));
                    var lake = Near(p.at, 1.35f);
                    run = Mathf.Min(run, lake != null ? lake.level : Mathf.Min(p.level, bank + .3f));
                    level[n] = Mathf.Max(floor, run);
                }
                for (int n = 0; n < r.Count; n++)
                {
                    float sum = 0; for (int m = -12; m <= 12; m++) sum += level[Mathf.Clamp(n + m, 0, r.Count - 1)];
                    var p = r[n]; p.level = sum / 25; r[n] = p;
                }
            }
        }

        /// <summary>The stretched channel becomes a floodplain at the river's level, with a narrower bed cut into it.
        /// Returns each cell's distance past the new bank.</summary>
        static float[] CutRivers(float[] h, int[] near, List<Vector2> seeds, List<RiverPoint> points)
        {
            var edge = Fill(999);
            Parallel.For(0, Res, j =>
            {
                for (int i = 0; i < Res; i++)
                {
                    int k = j * Res + i, s = near[k]; if (s < 0) continue;
                    var r = points[s]; var cell = P(X(i), X(j));
                    float d = Vector2.Distance(cell, seeds[s]), bank = d - r.half; edge[k] = bank; if (bank > 110) continue;
                    float ragged = (Noise(cell.x / 23, cell.y / 23) - .5f) * 3;
                    if (bank < 0) { h[k] = r.level - r.depth * (1 - d * d / (r.half * r.half)); continue; }
                    float plain = r.level + .3f + Mathf.Min(bank, 3) * .2f + bank * .045f + Sq(Mathf.Max(0, bank - 22 + ragged * 4)) * .0045f;
                    if (h[k] > plain) h[k] = Mathf.Lerp(plain, h[k], S(14, 110, bank));
                    else if (h[k] > -1.5f || r.level > 2.5f) h[k] = Mathf.Lerp(plain, h[k], S(r.oldHalf - r.half, r.oldHalf - r.half + 22, bank)); // raise the old wide bed, not the sea floor
                }
            });
            return edge;
        }

        // ================================================================ paint
        static float[,,] PaintWorld(float[] h, float[] riverEdge, Lake[] lakes)
        {
            var land = new byte[h.Length]; for (int k = 0; k < h.Length; k++) land[k] = (byte)(h[k] > 0 ? 1 : 0);
            var toSea = Distance(land, false);
            var alpha = new float[WorldSplatRes, WorldSplatRes, Layers.Length];
            Parallel.For(0, WorldSplatRes, j =>
            {
                var w = new float[Layers.Length];
                for (int i = 0; i < WorldSplatRes; i++)
                {
                    float x = -Half + (i + .5f) / WorldSplatRes * 2 * Half, z = -Half + (j + .5f) / WorldSplatRes * 2 * Half;
                    float height = Sample(h, x, z);
                    float gx = (Sample(h, x + 2 * Cell, z) - Sample(h, x - 2 * Cell, z)) / (4 * Cell), gz = (Sample(h, x, z + 2 * Cell) - Sample(h, x, z - 2 * Cell)) / (4 * Cell);
                    float slope = Mathf.Atan(Mathf.Sqrt(gx * gx + gz * gz)) * Mathf.Rad2Deg;
                    int k = Index(x, z); float n = Noise(x / 55 + 900, z / 55 + 900) - .5f, fine = Noise(x / 17 + 40, z / 17 + 70) - .5f;
                    float old = height / HeightScale; // biome thresholds are written in base metres

                    // biome regions where they were, with edges broken up at the new scale
                    float wx = x / WorldScale + (Noise(x / 420 + 50, z / 420) - .5f) * 120 + (Fbm(x, z, 1 / 110f, 3, 121) - .5f) * 55;
                    float wz = z / WorldScale + (Noise(x / 420, z / 420 + 50) - .5f) * 120 + (Fbm(x, z, 1 / 110f, 3, 122) - .5f) * 55;
                    System.Array.Clear(w, 0, w.Length);
                    foreach (var (layer, at) in BaseBiomes)
                        foreach (var c in at) { float d = Vector2.Distance(P(wx, wz), P(c.x, c.y)) / c.z; w[layer] = Mathf.Max(w[layer], Mathf.Exp(-d * d)); }
                    float sum = .0001f;
                    for (int l = 0; l < w.Length; l++) { w[l] = w[l] * w[l] * w[l]; sum += w[l]; }
                    w[Grass] += .002f; sum += .002f;
                    for (int l = 0; l < w.Length; l++) w[l] /= sum;

                    float volcanic = w[Volcanic];
                    Blend(w, Highland, .8f * S(80, 125, old + n * 40) * (1 - volcanic));
                    Blend(w, Mountain, S(135, 185, old + n * 45 + fine * 18) * (1 - volcanic));
                    Blend(w, Cliff, S(31, 41, slope + n * 8 + fine * 6)); // the stretched land is gentler, so rock shows a little earlier
                    Blend(w, Snow, S(180, 225, old + n * 40 + fine * 16) * (1 - S(40, 52, slope)));
                    float beach = (1 - S(11, 34, toSea[k] + n * 18)) * (1 - S(3, 6.5f, height)) * (1 - S(24, 34, slope));
                    Blend(w, Sand, height < 0 ? 1 : beach);
                    float lake = 99; foreach (var l in lakes) lake = Mathf.Min(lake, Q(l, P(x, z) / WorldScale));
                    Blend(w, Riverbed, Mathf.Max(1 - S(-.5f, 2.5f, riverEdge[k]), 1 - S(1, 1.05f, lake)));
                    for (int l = 0; l < w.Length; l++) alpha[j, i, l] = w[l];
                }
            });
            return alpha;
        }

        // ================================================================ water
        static void BuildWorldWater(List<List<RiverPoint>> rivers)
        {
            var water = GameObject.Find("Primal World/Water").transform;
            for (int n = water.childCount - 1; n >= 0; n--) Object.DestroyImmediate(water.GetChild(n).gameObject);
            var sea = WaterMaterial("Ocean", new Color(.16f, .33f, .43f));
            var fresh = WaterMaterial("Freshwater", new Color(.22f, .42f, .47f));

            var ocean = new MeshBuilder();
            const int cells = 164; const float extent = 6600; // past the far plane from any shore; ~80 m cells keep vertex fog smooth
            for (int j = 0; j <= cells; j++) for (int i = 0; i <= cells; i++)
                ocean.Vert(new Vector3(-extent + i * 2 * extent / cells, SeaY, -extent + j * 2 * extent / cells), Vector3.up, new Vector2(i, j), Color.white);
            for (int j = 0; j < cells; j++) for (int i = 0; i < cells; i++) { int a = j * (cells + 1) + i; ocean.Index(a, a + cells + 1, a + 1); ocean.Index(a + 1, a + cells + 1, a + cells + 2); }
            WaterObject(water, "Ocean", ocean, sea);

            var baseLakes = AssetDatabase.LoadAssetAtPath<Mesh>(BaseFolder + "/Lakes.asset");
            var lv = baseLakes.vertices; var lakeMesh = new MeshBuilder();
            foreach (var q in lv) lakeMesh.Vert(new Vector3(q.x * WorldScale, SeaY + (q.y - BaseSeaY) * HeightScale, q.z * WorldScale), Vector3.up, P(q.x, q.z) * WorldScale * .1f, Color.white);
            var lt = baseLakes.triangles; for (int n = 0; n < lt.Length; n += 3) lakeMesh.Index(lt[n], lt[n + 1], lt[n + 2]);
            WaterObject(water, "Lakes", lakeMesh, fresh);

            var riverMesh = new MeshBuilder();
            foreach (var r in rivers)
            {
                int prevL = -1, prevR = -1;
                for (int n = 0; n < r.Count; n += 2)
                {
                    var a = r[Mathf.Max(n - 1, 0)].at; var b = r[Mathf.Min(n + 1, r.Count - 1)].at; var p = r[n].at;
                    var side = new Vector2(-(b - a).y, (b - a).x).normalized * r[n].half * 1.15f;
                    float y = SeaY + r[n].level - .2f;
                    int left = riverMesh.Vert(new Vector3(p.x + side.x, y, p.y + side.y), Vector3.up, new Vector2(0, n * .2f), Color.white);
                    int right = riverMesh.Vert(new Vector3(p.x - side.x, y, p.y - side.y), Vector3.up, new Vector2(1, n * .2f), Color.white);
                    if (prevL >= 0) { riverMesh.Index(prevL, left, right); riverMesh.Index(prevL, right, prevR); }
                    prevL = left; prevR = right;
                }
            }
            WaterObject(water, "Rivers", riverMesh, fresh);
        }
    }
}

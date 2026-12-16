using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// The biome overhaul of the 6 km world (2026-12-03). The coastline, volcanic island and archipelago come from the approved
    /// 6 km terrain (saved once to Base/Coast6km.bytes, so re-runs are repeatable); the interior is rebuilt from the regions and
    /// landforms below: a northern alpine plateau with passes, tundra, taiga, badlands, desert with a salt flat, grassland,
    /// woodland with karst, rainforest, savanna and a wetland delta. Each region has its own elevation profile, so it reads even
    /// without vegetation. Then a new river network (sources on the plateau, lakes and springs, tributaries, waterfalls where it
    /// leaves the plateau, a delta into the south-east bay), erosion masked by biome, and a 20-layer paint (Primal.Biomes).
    /// Re-running discards hand edits to the 6 km terrain.
    /// </summary>
    public static partial class PrimalWorldGenerator
    {
        const string CoastPath = BaseFolder + "/Coast6km.bytes";

        // ================================================================ blueprint, world metres (x east, z north; land spans about -2750..1750 by -2750..2800)
        /// <summary>Biome regions: anchors (x, z, radius x, radius z). Edges are domain-warped at two scales, so regions meet in ragged, uneven borders.</summary>
        static readonly (int biome, Vector4[] at)[] Regions =
        {
            (Biomes.Tundra,     new[] { new Vector4(-500, 2650, 1500, 330), new Vector4(700, 2450, 520, 330), new Vector4(-1550, 2500, 450, 300) }),
            (Biomes.Taiga,      new[] { new Vector4(-2100, 1750, 700, 750), new Vector4(-1550, 1250, 420, 380), new Vector4(-2350, 2350, 420, 380) }),
            (Biomes.Badlands,   new[] { new Vector4(-2350, 50, 500, 800), new Vector4(-2050, -750, 420, 380) }),
            (Biomes.Desert,     new[] { new Vector4(-1900, -1850, 720, 620), new Vector4(-1250, -2400, 480, 320) }),
            (Biomes.Grassland,  new[] { new Vector4(-150, 0, 820, 700), new Vector4(250, 650, 420, 380) }),
            (Biomes.Woodland,   new[] { new Vector4(-1150, 750, 520, 520), new Vector4(-1300, -450, 380, 420), new Vector4(650, 250, 300, 420), new Vector4(-600, 1250, 380, 260) }),
            (Biomes.Rainforest, new[] { new Vector4(1150, 1650, 620, 720), new Vector4(1350, 850, 420, 420) }),
            (Biomes.Savanna,    new[] { new Vector4(100, -1850, 850, 650), new Vector4(-550, -1300, 420, 320) }),
            (Biomes.Swamp,      new[] { new Vector4(1250, -450, 470, 720), new Vector4(1050, 200, 300, 300) }),
        };

        // the alpine plateau: a broad snowy highland ringed by peaks, broken by three passes
        /// <summary>Plateau lobes (x, z, radius x, radius z), merged smoothly into one highland with an irregular rim.</summary>
        static readonly Vector4[] PlateauLobes = { new Vector4(-1000, 1960, 580, 360), new Vector4(-300, 2000, 680, 420), new Vector4(420, 1880, 500, 350), new Vector4(-500, 1640, 470, 290), new Vector4(-1300, 2220, 320, 220), new Vector4(100, 2230, 380, 200) };
        const float PlateauTop = 235;
        static readonly Vector3[] Basins = { V(-800, 2000, 260), V(-150, 2060, 280), V(350, 1900, 220) };     // glacial basins (x, z, radius)
        static readonly Vector2[] PassGaps = { P(-300, 1430), P(-1460, 1900), P(800, 1790) };                   // where the peak ring opens
        /// <summary>Pass and ravine routes: x, z, floor height above sea. Terrain above the floor is cut down along the route.</summary>
        static readonly Vector3[][] Routes =
        {
            new[] { V(-300, 2050, 236), V(-270, 1720, 196), V(-240, 1380, 118), V(-200, 1180, 62) },   // South Pass: plateau to Highland Lake
            new[] { V(-900, 1950, 236), V(-1300, 1860, 168), V(-1680, 1750, 104) },                     // West Pass: into the taiga
            new[] { V(300, 1900, 236), V(650, 1720, 170), V(920, 1460, 104) },                          // East Pass: into the rainforest
        };
        /// <summary>Ravines: x, z, depth below the land, half-width.</summary>
        static readonly Vector4[][] Ravines =
        {
            new[] { new Vector4(-2350, 1550, 4, 16), new Vector4(-2050, 1350, 30, 20), new Vector4(-1800, 1450, 34, 22), new Vector4(-1650, 1650, 6, 16) }, // taiga gorge
            new[] { new Vector4(1140, 1880, 4, 14), new Vector4(1220, 1660, 30, 18), new Vector4(1190, 1420, 4, 14) },                                           // rainforest gorge
        };
        static readonly Vector4 Karst = new Vector4(-1450, -350, 420, 380), SaltFlat = new Vector4(-1500, -1750, 330, 220);

        static Lake[] WorldLakes() => new[]
        {
            new Lake { name = "Highland Lake", c = P(-217, 1095), rx = 165, rz = 120, depth = 9 },
            new Lake { name = "Rainforest Lake", c = P(973, 1008), rx = 170, rz = 115, depth = 8 },
            new Lake { name = "West Lake", c = P(-2092, 363), rx = 185, rz = 125, depth = 9 },
            new Lake { name = "Oasis", c = P(-1682, -1266), rx = 95, rz = 70, depth = 4 },
            new Lake { name = "West Tarn", c = P(-800, 2000), rx = 120, rz = 80, depth = 6, ice = true },
            new Lake { name = "Glacier Tarn", c = P(-150, 2060), rx = 140, rz = 90, depth = 7 },
            new Lake { name = "East Tarn", c = P(350, 1900), rx = 100, rz = 70, depth = 6, ice = true },
            new Lake { name = "Frozen Pond", c = P(-700, 2560), rx = 70, rz = 45, depth = 2, ice = true },
            new Lake { name = "Frost Pond", c = P(300, 2500), rx = 60, rz = 42, depth = 2, ice = true },
            new Lake { name = "Rime Pond", c = P(-1500, 2440), rx = 62, rz = 40, depth = 2, ice = true },
            new Lake { name = "Hot Spring", c = P(2050, 1350), rx = 34, rz = 26, depth = 2 },
            new Lake { name = "Steam Pool", c = P(2560, 620), rx = 30, rz = 24, depth = 2 },
        };

        static River[] WorldRivers() => new[]
        {
            // 0: the trunk river, from the glacier tarn over the south escarpment (falls), through Highland Lake and the grassland to the south coast
            new River { name = "Glacier River", w0 = 2.5f, w1 = 11, sea = true, path = new[] { P(-150, 2060), P(-420, 1760), P(-470, 1450), P(-330, 1250), P(-217, 1095), P(-330, 820), P(-160, 470), P(-420, 120), P(-300, -330), P(-640, -800), P(-480, -1300), P(-850, -1750), P(-1000, -2150), P(-1070, -2450) } },
            // 1: taiga river through West Lake and out through a badlands canyon to the west coast
            new River { name = "Taiga River", w0 = 2.5f, w1 = 8, sea = true, path = new[] { P(-1600, 1950), P(-1900, 1500), P(-1760, 1050), P(-2000, 660), P(-2092, 363), P(-2360, 240), P(-2620, 170), P(-2800, 140) } },
            // 2: woodland brook, joins the trunk river
            new River { name = "Woodland Brook", w0 = 2, w1 = 4.5f, joins = 0, path = new[] { P(-1250, 900), P(-1060, 560), P(-800, 300), P(-600, 60), P(-430, -60) } },
            // 3: rainforest creek through the gorge into Rainforest Lake (before the East River, so the lake takes the lower inflow's level)
            new River { name = "Rainforest Creek", w0 = 2, w1 = 5, path = new[] { P(1050, 2000), P(1170, 1780), P(1230, 1580), P(1170, 1380), P(1040, 1080) } },
            // 4: east river, from the east tarn over the north-east escarpment, through Rainforest Lake and the wetlands into the bay
            new River { name = "East River", w0 = 2.5f, w1 = 10, sea = true, path = new[] { P(350, 1900), P(620, 2060), P(820, 1930), P(950, 1650), P(900, 1300), P(973, 1008), P(880, 700), P(1060, 350), P(940, 0), P(1100, -330), P(1180, -620), P(1290, -820) } },
            // 5: savanna river, from springs in the central downs to the south coast
            new River { name = "Savanna River", w0 = 2, w1 = 7, sea = true, path = new[] { P(300, -420), P(460, -900), P(300, -1400), P(560, -1900), P(690, -2250) } },
            // 6-7: delta distributaries leaving the East River
            new River { name = "Delta North Arm", w0 = 4, w1 = 5, sea = true, from = 4, path = new[] { P(1110, -380), P(1300, -480), P(1480, -470), P(1650, -500) } },
            new River { name = "Delta South Arm", w0 = 4, w1 = 5, sea = true, from = 4, path = new[] { P(1140, -560), P(1060, -760), P(1080, -960), P(1150, -1120) } },
            // 8: tundra stream, over the north escarpment to the north coast
            new River { name = "Rime Stream", w0 = 2, w1 = 4, sea = true, path = new[] { P(-800, 2000), P(-620, 2330), P(-560, 2560), P(-520, 2780) } },
            // 9-10: dry washes (beds without water)
            new River { name = "Old Wash", w0 = 3, w1 = 7, sea = true, dry = true, path = new[] { P(-1682, -1266), P(-1820, -1700), P(-2050, -2150), P(-2250, -2450) } },
            new River { name = "Red Canyon", w0 = 3, w1 = 6, sea = true, dry = true, path = new[] { P(-2050, -150), P(-2300, -380), P(-2550, -420), P(-2800, -480) } },
        };

        /// <summary>Archipelago and islet characters, cycled over the small islands by size.</summary>
        enum Isle { Jungle, Karst, DuneCay, PineRock, SaltMarsh, Meadow, Basalt }

        // per-build fields
        static float[][] biomeGrid; const int BiomeRes = 1025; // region weights on a 6 m grid, bilinear between
        static int[] isle; static Isle[] isleKind; static int mainland, volcano;

        // ================================================================ entry
        [MenuItem("PRIMAL/World/Biome Overhaul (rebuilds the 6 km interior)")]
        static void OverhaulMenu()
        {
            if (EditorUtility.DisplayDialog("Biome overhaul", "Rebuild the 6 km interior, rivers and paint from the biome blueprint? Hand edits to the 6 km terrain are lost.", "Rebuild", "Cancel")) Debug.Log(Overhaul());
        }

        public static string Overhaul()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Exit Play Mode first.";
            var clock = System.Diagnostics.Stopwatch.StartNew(); var times = new System.Text.StringBuilder();
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath);
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(DataPath);
            var terrainGo = GameObject.Find("Primal World/World Terrain");
            if (!data || !terrainGo || data.heightmapResolution != WorldRes) return "Needs the expanded 6 km terrain.";
            float range = Range * HeightScale, floor = Floor * HeightScale;
            if (!File.Exists(CoastPath)) SaveCoast(data, range, floor);
            Half = WorldHalf; SeaY = WorldSeaY; Res = WorldRes;
            try
            {
                var old = LoadCoast(range, floor);
                var land = new byte[old.Length]; for (int k = 0; k < old.Length; k++) land[k] = (byte)(old[k] > 0 ? 1 : 0);
                FindIslands(land);
                var toSea = Distance(land, false); BoxBlur(toSea, 2);
                BuildBiomeGrid();
                times.AppendFormat(" setup {0:0}s", clock.Elapsed.TotalSeconds);

                var h = new float[old.Length]; var erodable = new float[old.Length];
                var wide = (float[])old.Clone(); BoxBlur(wide, 20); BoxBlur(wide, 20);
                Parallel.For(0, Res, j =>
                {
                    var w = new float[Biomes.Count];
                    for (int i = 0; i < Res; i++)
                    {
                        int k = j * Res + i; float x = X(i), z = X(j);
                        if (land[k] == 0) { h[k] = old[k]; continue; }
                        if (isle[k] != mainland) { h[k] = isle[k] == volcano ? old[k] : IsleHeight(old[k], wide[k], toSea[k], x, z, isleKind[isle[k]]); erodable[k] = .3f; continue; }
                        BiomeWeights(x, z, w);
                        h[k] = MainlandHeight(x, z, w, old[k], toSea[k], out erodable[k]);
                    }
                });
                times.AppendFormat(" relief {0:0}s", clock.Elapsed.TotalSeconds);

                foreach (var route in Routes) CarveRoute(h, route);
                foreach (var ravine in Ravines) CarveRavine(h, ravine);
                var lakes = WorldLakes(); var rivers = WorldRivers();
                for (int n = 0; n < rivers.Length; n++) rivers[n].pts = Meander(rivers[n], n * 17 + 5, h, old);
                March(rivers, lakes, h);
                Valleys(h, rivers);
                times.AppendFormat(" valleys {0:0}s", clock.Elapsed.TotalSeconds);

                var before = (float[])h.Clone();
                Erode(h, 2049, 1200000, 3, 31u);
                Erode(h, 4097, 600000, 3, 37u);
                Thermal(h, 18, 50);
                for (int k = 0; k < h.Length; k++) h[k] = Mathf.Lerp(before[k], h[k], erodable[k]);
                SettleWorldCamp(h);
                times.AppendFormat(" erosion {0:0}s", clock.Elapsed.TotalSeconds);

                foreach (var lake in lakes) { lake.level = float.NaN; }
                March(rivers, lakes, h);
                var lakeQ = Fill(99); var riverEdge = Fill(999);
                foreach (var lake in lakes) CarveLake(h, lakeQ, lake);
                CarveChannels(h, riverEdge, rivers);
                for (int k = 0; k < h.Length; k++) if (land[k] == 1 && h[k] <= 0 && riverEdge[k] > 0 && lakeQ[k] > 1 && !WetlandPool(k)) h[k] = .3f; // the coastline stays where it was
                times.AppendFormat(" water {0:0}s", clock.Elapsed.TotalSeconds);

                var heights = new float[Res, Res];
                for (int j = 0; j < Res; j++) for (int i = 0; i < Res; i++) heights[j, i] = Mathf.Clamp01((h[j * Res + i] + floor) / range);
                data.SetHeights(0, 0, heights); heights = null;
                var layers = new TerrainLayer[Layers.Length]; for (int l = 0; l < layers.Length; l++) layers[l] = Layer(l);
                data.terrainLayers = layers; data.alphamapResolution = WorldSplatRes;
                var share = PaintBiomes(data, h, toSea, riverEdge, lakeQ, land);
                EditorUtility.SetDirty(data);
                times.AppendFormat(" paint {0:0}s", clock.Elapsed.TotalSeconds);

                var terrain = terrainGo.GetComponent<Terrain>(); terrain.Flush();
                terrain.materialTemplate = TerrainMaterial(data);
                BuildBiomeWater(rivers, lakes, h, land);
                var camp = Object.FindObjectOfType<CampsiteEnvironment>(); if (camp) camp.Rebuild();
                AssetDatabase.SaveAssets();
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
                return Report(h, land, rivers, lakes, share, clock, times, terrain);
            }
            finally { Half = BaseHalf; SeaY = BaseSeaY; Res = BaseRes; biomeGrid = null; isle = null; }
        }

        // ================================================================ coast source
        static void SaveCoast(TerrainData data, float range, float floor)
        {
            var raw = data.GetHeights(0, 0, WorldRes, WorldRes); var bytes = new byte[WorldRes * WorldRes * 2];
            for (int j = 0; j < WorldRes; j++) for (int i = 0; i < WorldRes; i++)
            {
                ushort v = (ushort)Mathf.RoundToInt(raw[j, i] * 65535); int k = (j * WorldRes + i) * 2; bytes[k] = (byte)v; bytes[k + 1] = (byte)(v >> 8);
            }
            Directory.CreateDirectory(BaseFolder); File.WriteAllBytes(CoastPath, bytes);
        }

        static float[] LoadCoast(float range, float floor)
        {
            var bytes = File.ReadAllBytes(CoastPath); var h = new float[WorldRes * WorldRes];
            for (int k = 0; k < h.Length; k++) h[k] = (bytes[2 * k] | bytes[2 * k + 1] << 8) / 65535f * range - floor;
            return h;
        }

        /// <summary>Connected land masses: the largest is the mainland, the one under the volcano the volcanic island, the rest islands with a character each.</summary>
        static void FindIslands(byte[] land)
        {
            isle = new int[land.Length]; for (int k = 0; k < isle.Length; k++) isle[k] = -1;
            var sizes = new List<int>(); var centres = new List<Vector2>(); var stack = new Stack<int>();
            for (int s = 0; s < land.Length; s++)
            {
                if (land[s] == 0 || isle[s] >= 0) continue;
                int id = sizes.Count, count = 0; double sx = 0, sz = 0; isle[s] = id; stack.Push(s);
                while (stack.Count > 0)
                {
                    int k = stack.Pop(); count++; sx += X(k % Res); sz += X(k / Res);
                    int i = k % Res;
                    if (i > 0 && land[k - 1] == 1 && isle[k - 1] < 0) { isle[k - 1] = id; stack.Push(k - 1); }
                    if (i < Res - 1 && land[k + 1] == 1 && isle[k + 1] < 0) { isle[k + 1] = id; stack.Push(k + 1); }
                    if (k >= Res && land[k - Res] == 1 && isle[k - Res] < 0) { isle[k - Res] = id; stack.Push(k - Res); }
                    if (k < land.Length - Res && land[k + Res] == 1 && isle[k + Res] < 0) { isle[k + Res] = id; stack.Push(k + Res); }
                }
                sizes.Add(count); centres.Add(P((float)(sx / count), (float)(sz / count)));
            }
            mainland = 0; for (int n = 1; n < sizes.Count; n++) if (sizes[n] > sizes[mainland]) mainland = n;
            volcano = isle[Index(2295, 990)];
            isleKind = new Isle[sizes.Count];
            var order = new List<int>(); for (int n = 0; n < sizes.Count; n++) if (n != mainland && n != volcano) order.Add(n);
            order.Sort((a, b) => sizes[b].CompareTo(sizes[a]));
            Isle[] cycle = { Isle.Jungle, Isle.Karst, Isle.PineRock, Isle.DuneCay, Isle.Meadow, Isle.Basalt, Isle.SaltMarsh };
            for (int n = 0; n < order.Count; n++) isleKind[order[n]] = cycle[n % cycle.Length];
        }

        // ================================================================ regions
        static void BuildBiomeGrid()
        {
            biomeGrid = new float[Biomes.Count][]; for (int b = 0; b < Biomes.Count; b++) biomeGrid[b] = new float[BiomeRes * BiomeRes];
            float step = 2 * Half / (BiomeRes - 1);
            Parallel.For(0, BiomeRes, j =>
            {
                var w = new float[Biomes.Count];
                for (int i = 0; i < BiomeRes; i++)
                {
                    float x = -Half + i * step, z = -Half + j * step;
                    float wx = x + (Fbm(x, z, 1 / 1150f, 3, 201) - .5f) * 980 + (Fbm(x, z, 1 / 320f, 3, 203) - .5f) * 330 + (Noise(x / 90 + 7, z / 90) - .5f) * 50;
                    float wz = z + (Fbm(x, z, 1 / 1150f, 3, 202) - .5f) * 980 + (Fbm(x, z, 1 / 320f, 3, 204) - .5f) * 330 + (Noise(x / 90, z / 90 + 7) - .5f) * 50;
                    System.Array.Clear(w, 0, w.Length); float sum = .0001f;
                    foreach (var (biome, at) in Regions)
                        foreach (var a in at) { float dx = (wx - a.x) / a.z, dz = (wz - a.y) / a.w; w[biome] = Mathf.Max(w[biome], Mathf.Exp(-(dx * dx + dz * dz))); }
                    for (int b = 0; b < w.Length; b++) { w[b] = w[b] * w[b] * w[b] * w[b]; sum += w[b]; } // sharpened: broad cores, transitions ~150-300 m wide
                    w[Biomes.Grassland] += .0005f; sum += .0005f;
                    for (int b = 0; b < w.Length; b++) biomeGrid[b][j * BiomeRes + i] = w[b] / sum;
                }
            });
        }

        static void BiomeWeights(float x, float z, float[] w)
        {
            float fx = Mathf.Clamp((x + Half) / (2 * Half) * (BiomeRes - 1), 0, BiomeRes - 1.001f), fz = Mathf.Clamp((z + Half) / (2 * Half) * (BiomeRes - 1), 0, BiomeRes - 1.001f);
            int i = (int)fx, j = (int)fz, k = j * BiomeRes + i; float u = fx - i, v = fz - j;
            for (int b = 0; b < w.Length; b++) { var g = biomeGrid[b]; w[b] = Mathf.Lerp(Mathf.Lerp(g[k], g[k + 1], u), Mathf.Lerp(g[k + BiomeRes], g[k + BiomeRes + 1], u), v); }
        }

        // ================================================================ elevation profiles (metres above sea)
        static float BiomeHeight(int b, float x, float z)
        {
            switch (b)
            {
                case Biomes.Grassland: return 30 + 16 * Fbm(x, z, 1 / 700f, 3, 301) + 9 * (Fbm(x, z, 1 / 230f, 3, 302) - .5f) + 14 * (Fbm(x, z, 1 / 420f, 3, 303) - .5f); // rolling hills
                case Biomes.Woodland: return 44 + 36 * (Fbm(x, z, 1 / 380f, 4, 311) - .3f) + 5 * (Fbm(x, z, 1 / 80f, 2, 312) - .5f);
                case Biomes.Taiga: return 78 + 52 * (Fbm(x, z, 1 / 450f, 4, 321) - .3f) + 24 * Ridged(x, z, 1 / 170f, 3, 322) + 3 * (Noise(x / 18, z / 18) - .5f); // knobbly, uneven floor
                case Biomes.Rainforest: return 66 + 100 * Mathf.Pow(Ridged(x, z, 1 / 480f, 4, 331), 1.3f) + 18 * (Fbm(x, z, 1 / 150f, 3, 332) - .5f); // steep ridges, deep humid valleys
                case Biomes.Tundra: return 58 + 18 * Fbm(x, z, 1 / 550f, 3, 341) + 7 * Mathf.Pow(Ridged(x, z, 1 / 70f, 2, 342), 3) - 5 * S(.62f, .74f, Noise(x / 95 + 40, z / 95));
                case Biomes.Badlands:
                {
                    float b0 = 40 + 140 * Fbm(x, z, 1 / 520f, 3, 351), t = b0 / 20, mesa = (Mathf.Floor(t) + S(.76f, 1, t - Mathf.Floor(t))) * 20; // layered mesas
                    float canyon = S(.83f, .965f, 1 - Mathf.Abs(2 * Noise(x / 460 + 3, z / 460 + 9) - 1)) + .6f * S(.88f, .975f, 1 - Mathf.Abs(2 * Noise(x / 210 + 51, z / 210) - 1));
                    return Mathf.Lerp(mesa, 22 + 4 * Noise(x / 40, z / 40), Mathf.Clamp01(canyon) * .92f) + 1.5f * (Noise(x / 25, z / 25) - .5f);
                }
                case Biomes.Desert:
                {
                    float u = x * .88f + z * .47f, crest = .5f + .5f * Mathf.Sin(u / 38 + 7 * Fbm(x, z, 1 / 380f, 2, 362));
                    float dunes = 14 * crest * crest * crest * S(.32f, .62f, Fbm(x, z, 1 / 520f, 2, 363));
                    float butte = 30 * S(.75f, .86f, Noise(x / 240 + 70, z / 240 + 10)) * (.65f + .35f * Ridged(x, z, 1 / 45f, 2, 364));
                    return 15 + 12 * Fbm(x, z, 1 / 800f, 2, 361) + dunes + butte;
                }
                case Biomes.Savanna:
                    return 22 + 9 * Fbm(x, z, 1 / 900f, 2, 371) + 3 * (Fbm(x, z, 1 / 140f, 2, 372) - .5f)
                         + 26 * Mathf.Pow(S(.8f, .93f, Noise(x / 280 + 5, z / 280 + 90)), 1.5f) * (.7f + .3f * Ridged(x, z, 1 / 30f, 2, 373)); // granite kopjes
                case Biomes.Swamp: return 1.7f + 1.4f * Fbm(x, z, 1 / 170f, 3, 381) - 2.4f * S(.52f, .66f, Noise(x / 80 + 300, z / 80 + 300)) - 1.4f * S(.6f, .8f, Fbm(x, z, 1 / 600f, 2, 382))
                                       - 2.2f * S(.9f, .975f, 1 - Mathf.Abs(2 * Noise(x / 260 + 41, z / 260 + 17) - 1)) - 1.6f * S(.92f, .98f, 1 - Mathf.Abs(2 * Noise(x / 110 + 5, z / 110 + 61) - 1)); // pools and a web of channels
                default: return 30;
            }
        }

        /// <summary>Plateau shape: 0 at its heart, 1 at the rim, warped.</summary>
        static float PlateauE(float x, float z)
        {
            float wx = x + (Fbm(x, z, 1 / 520f, 3, 401) - .5f) * 380 + (Fbm(x, z, 1 / 190f, 2, 409) - .5f) * 130;
            float wz = z + (Fbm(x, z, 1 / 520f, 3, 402) - .5f) * 260 + (Fbm(x, z, 1 / 190f, 2, 410) - .5f) * 110;
            const float k = .12f; double sum = 0;
            foreach (var l in PlateauLobes) { float dx = (wx - l.x) / l.z, dz = (wz - l.y) / l.w; sum += System.Math.Exp(-Mathf.Sqrt(dx * dx + dz * dz) / k); }
            if (sum <= 0) return 9;
            // smooth union of the lobes, then spurs and embayments along the rim
            return (float)(-k * System.Math.Log(sum)) + (Fbm(x, z, 1 / 300f, 3, 411) - .5f) * .38f + (Ridged(x, z, 1 / 140f, 2, 412) - .45f) * .14f;
        }

        static float SaltMask(float x, float z)
        {
            float dx = (x - SaltFlat.x) / SaltFlat.z, dz = (z - SaltFlat.y) / SaltFlat.w;
            float q = Mathf.Sqrt(dx * dx + dz * dz) + (Fbm(x, z, 1 / 170f, 3, 420) - .5f) * .9f + (Noise(x / 45, z / 45 + 9) - .5f) * .2f;
            return 1 - S(.55f, .75f, q);
        }

        /// <summary>The alpine plateau: a rolling snowy top with glacial basins, a broken ring of peaks near the rim, an escarpment
        /// whose steepness varies (cliffs in places, steep slopes elsewhere) and a broad foothill apron.</summary>
        static float Plateau(float x, float z, out float top)
        {
            float e = PlateauE(x, z); top = S(1.28f, 1.02f, e);
            if (e > 1.9f) return 0;
            float roll = PlateauTop + 18 * (Fbm(x, z, 1 / 650f, 3, 403) - .5f) + 7 * (Fbm(x, z, 1 / 180f, 2, 404) - .5f);
            foreach (var b in Basins) roll -= 24 * Bell(Vector2.Distance(P(x, z), P(b.x, b.y)) / b.z);
            float gap = 1; foreach (var g in PassGaps) gap *= 1 - Bell(Vector2.Distance(P(x, z), g) / 340);
            float ring = Mathf.Exp(-Sq((e - .88f) / .14f)) * Mathf.Pow(Ridged(x, z, 1 / 280f, 4, 405), 1.5f) * 230 * gap; // the peaks around the snowfield
            float width = .14f + .26f * Fbm(x, z, 1 / 420f, 2, 406); // escarpment: sheer in places, a steep slope elsewhere
            float edge = S(1 + width, 1, e) * (.9f + .1f * Ridged(x, z, 1 / 90f, 2, 407)); // gullies cut into the rim
            float apron = 120 * S(1.85f, 1.05f, e) * (.75f + .5f * Fbm(x, z, 1 / 260f, 2, 408));
            return Mathf.Max((roll + ring) * edge, apron);
        }

        static float MainlandHeight(float x, float z, float[] w, float old, float d, out float erodable)
        {
            float inland = 0, er = 0;
            for (int b = 0; b < w.Length; b++)
            {
                if (w[b] < .004f) continue;
                inland += w[b] * BiomeHeight(b, x, z);
                er += w[b] * (b == Biomes.Badlands ? .25f : b == Biomes.Desert ? .1f : b == Biomes.Swamp ? 0 : b == Biomes.Savanna ? .4f : 1);
            }
            float sum = 0; for (int b = 0; b < w.Length; b++) if (w[b] >= .004f) sum += w[b];
            inland /= Mathf.Max(sum, 1e-4f); er /= Mathf.Max(sum, 1e-4f);
            float karst = Region(x, z, Karst.x, Karst.y, Karst.z, Karst.w);
            if (karst > 0) inland += karst * 48 * S(.42f, .62f, Fbm(x, z, 1 / 240f, 2, 421)) * Mathf.Pow(S(.62f, .78f, Noise(x / 60 + 11, z / 60 + 19)), 1.2f); // limestone towers
            float salt = SaltMask(x, z);
            inland = Mathf.Lerp(inland, 7, salt);
            float plateau = Plateau(x, z, out float top);
            inland = SoftMax(inland, plateau, 25);
            er = Mathf.Lerp(er, .55f, top);
            // the coast keeps its approved profile (cliffs and beaches) and hands over to the new interior; flat biomes pull theirs low
            float low = Mathf.Clamp01(w[Biomes.Swamp] + .5f * w[Biomes.Savanna]);
            float coast = Mathf.Lerp(old, Mathf.Min(old, 1.2f + d * .04f), low);
            float t = S(30, 420, d + (Noise(x / 160 + 9, z / 160) - .5f) * 140);
            erodable = er * S(10, 60, d);
            float hh = Mathf.Lerp(coast, inland, t);
            bool pools = w[Biomes.Swamp] > .5f && d > 120;
            return pools ? Mathf.Max(hh, -1.2f) : Mathf.Max(hh, .35f);
        }

        static bool WetlandPool(int k)
        {
            float x = X(k % Res), z = X(k / Res); var w = new float[Biomes.Count]; BiomeWeights(x, z, w);
            return w[Biomes.Swamp] > .5f;
        }

        static float IsleHeight(float old, float wide, float d, float x, float z, Isle kind)
        {
            float shore = S(8, 60, d);
            switch (kind)
            {
                case Isle.Karst: return Mathf.Lerp(old, old * .45f + 4 + 55 * Mathf.Pow(S(.6f, .78f, Noise(x / 45 + 61, z / 45 + 3)), 1.1f), shore); // sheer limestone stacks over a low island
                case Isle.DuneCay: return Mathf.Min(old, 1 + d * .05f + 5 * Mathf.Pow(.5f + .5f * Mathf.Sin((x * .8f + z * .6f) / 30 + 4 * Noise(x / 200, z / 200)), 2));
                case Isle.SaltMarsh: return Mathf.Min(old, .9f + d * .02f + 1.2f * Noise(x / 40, z / 40));
                case Isle.PineRock: return old * 1.25f;
                case Isle.Meadow: return Mathf.Lerp(old, wide * .8f + 3, shore);
                case Isle.Basalt: { float t = old * 1.15f / 9; return Mathf.Lerp(old, (Mathf.Floor(t) + S(.8f, 1, t - Mathf.Floor(t))) * 9, shore); } // columnar steps
                default: return old;
            }
        }

        // ================================================================ passes and ravines
        static void CarveRoute(float[] h, Vector3[] route)
        {
            Parallel.For(0, Res, j =>
            {
                float z = X(j);
                for (int i = 0; i < Res; i++)
                {
                    float x = X(i), best = float.MaxValue, fl = 0;
                    for (int s = 0; s < route.Length - 1; s++)
                    {
                        float dd = SegmentDistance(P(x, z), P(route[s].x, route[s].y), P(route[s + 1].x, route[s + 1].y), out float t);
                        if (dd < best) { best = dd; fl = Mathf.Lerp(route[s].z, route[s + 1].z, t); }
                    }
                    best += (Noise(x / 90 + 13, z / 90 + 7) - .5f) * 50; // the pass winds instead of running ruler-straight
                    if (best > 600) continue;
                    float e = Mathf.Max(0, best - 45), target = fl + e * .32f + e * e * .0009f; // a broad floor, then walls easing back
                    int k = j * Res + i; if (target < h[k]) h[k] -= (h[k] - target) * (1 - S(80, 520, e));
                }
            });
        }

        static void CarveRavine(float[] h, Vector4[] line)
        {
            Parallel.For(0, Res, j =>
            {
                float z = X(j);
                for (int i = 0; i < Res; i++)
                {
                    float x = X(i), best = float.MaxValue, depth = 0, width = 0;
                    for (int s = 0; s < line.Length - 1; s++)
                    {
                        float dd = SegmentDistance(P(x, z), P(line[s].x, line[s].y), P(line[s + 1].x, line[s + 1].y), out float t);
                        if (dd < best) { best = dd; depth = Mathf.Lerp(line[s].z, line[s + 1].z, t); width = Mathf.Lerp(line[s].w, line[s + 1].w, t); }
                    }
                    if (best > width * 3) continue;
                    float wob = 1 + .3f * (Noise(x / 40, z / 40) - .5f);
                    h[j * Res + i] -= depth * Bell(best / (width * 3 * wob)) * (best < width ? 1 : .6f + .4f * Bell((best - width) / (width * 2)));
                }
            });
        }

        // ================================================================ rivers
        /// <summary>Control path to evenly spaced points, with meanders that grow where the land is low and flat; sea rivers run on until they reach it.</summary>
        static List<Vector2> Meander(River r, int seed, float[] h, float[] old)
        {
            var dense = new List<Vector2>(); var path = r.path;
            for (int s = 0; s < path.Length - 1; s++)
            {
                Vector2 p0 = path[Mathf.Max(s - 1, 0)], p1 = path[s], p2 = path[s + 1], p3 = path[Mathf.Min(s + 2, path.Length - 1)];
                for (int t = 0; t < 40; t++) dense.Add(CatmullRom(p0, p1, p2, p3, t / 40f));
            }
            dense.Add(path[path.Length - 1]);
            var even = Uniform(dense); float total = (even.Count - 1) * Step;
            var bent = new List<Vector2>();
            for (int n = 0; n < even.Count; n++)
            {
                var a = even[Mathf.Max(n - 3, 0)]; var b = even[Mathf.Min(n + 3, even.Count - 1)]; var side = new Vector2(-(b - a).y, (b - a).x).normalized;
                float dist = n * Step, flat = 1 - S(35, 150, Sample(h, even[n].x, even[n].y));
                float amp = (8 + 58 * flat) * S(0, 220, dist) * S(0, 220, total - dist) * (r.from >= 0 ? .5f : 1);
                float m = (Noise(dist / 700 + seed * .7f, 1.3f) - .5f) * 3 * amp + (Noise(dist / 260 + seed, 7.5f) - .5f) * 2 * amp + (Noise(dist / 100 + seed * 2.3f, 3.1f) - .5f) * .6f * amp;
                bent.Add(even[n] + side * m);
            }
            var pts = Uniform(bent);
            if (r.sea)
            {
                var dir = (pts[pts.Count - 1] - pts[Mathf.Max(pts.Count - 20, 0)]).normalized;
                for (int n = 0; n < 500 && Sample(old, pts[pts.Count - 1].x, pts[pts.Count - 1].y) > -1.5f; n++) pts.Add(pts[pts.Count - 1] + dir * Step);
            }
            return pts;
        }

        /// <summary>Water levels: never rising downstream, held by lakes, at least the level of what a river ends in or leaves from.</summary>
        static void March(River[] rivers, Lake[] lakes, float[] h)
        {
            for (int ri = 0; ri < rivers.Length; ri++)
            {
                var r = rivers[ri]; r.levels = new List<float>(); r.wet = new List<bool>();
                float join = .45f, level = float.MaxValue;
                if (r.joins >= 0) join = Mathf.Max(join, LevelNear(rivers[r.joins], r.pts[r.pts.Count - 1]));
                if (r.from >= 0) level = LevelNear(rivers[r.from], r.pts[0]);
                for (int n = 0; n < r.pts.Count; n++)
                {
                    var p = r.pts[n]; float ground = Sample(h, p.x, p.y); var lake = LakeAt(lakes, p);
                    if (lake != null)
                    {
                        if (float.IsNaN(lake.level)) lake.level = Mathf.Max(.6f, Mathf.Min(level == float.MaxValue ? ground - 1 : level, RimLevel(h, lake)));
                        level = Mathf.Min(level, lake.level);
                    }
                    else level = Mathf.Min(level == float.MaxValue ? ground - 1 : level - .0015f * Step, ground - (r.dry ? .6f : 1));
                    level = Mathf.Max(level, join);
                    r.levels.Add(level);
                    r.wet.Add(ground > (r.dry ? 3 : -.8f) && (lake == null || Q(lake, p) > .97f)); // dry beds stop short of the sea, so no channel opens to it
                }
            }
            foreach (var lake in lakes) if (float.IsNaN(lake.level)) lake.level = Mathf.Max(.6f, RimLevel(h, lake));
        }

        static float LevelNear(River r, Vector2 p)
        {
            float best = float.MaxValue, level = .45f;
            if (r.levels == null || r.levels.Count == 0) return level;
            for (int n = 0; n < r.pts.Count; n++) { float d = (r.pts[n] - p).sqrMagnitude; if (d < best) { best = d; level = r.levels[n]; } }
            return level;
        }

        /// <summary>Valleys before erosion: narrow ravines near the sources, broad floodplains low down.</summary>
        static void Valleys(float[] h, River[] rivers)
        {
            RiverSeeds(rivers, out var pos, out var level, out var width, out var depth);
            var near = NearestSeed(pos);
            // where the water drops fast (falls, rapids) the valley stays a narrow cleft: a wide cut there fans out in straight streaks
            var calm = new float[pos.Count];
            for (int s = 0; s < calm.Length; s++) calm[s] = 1 - .9f * S(.012f, .05f, Mathf.Abs(level[Mathf.Max(s - 6, 0)] - level[Mathf.Min(s + 6, calm.Length - 1)]) / (12 * Step));
            Parallel.For(0, Res, j =>
            {
                for (int i = 0; i < Res; i++)
                {
                    int k = j * Res + i, s = near[k]; if (s < 0) continue;
                    float d = Vector2.Distance(P(X(i), X(j)), pos[s]), e = Mathf.Max(0, d - (width[s] * 1.6f + 14));
                    float reach = Mathf.Lerp(140, 520, S(0, .5f, (depth[s] - 1.1f) / .7f)) * calm[s];
                    float target = level[s] + .6f + e * .07f + e * e * .0006f;
                    if (target < h[k]) h[k] -= (h[k] - target) * (1 - S(reach * .2f, reach, e));
                }
            });
        }

        // ================================================================ paint
        static float[] PaintBiomes(TerrainData data, float[] h, float[] toSea, float[] riverEdge, float[] lakeQ, byte[] land)
        {
            const int Strip = 256; int n = WorldSplatRes; var share = new float[Biomes.Count];
            var lakes = WorldLakes(); object gate = new object();
            for (int j0 = 0; j0 < n; j0 += Strip)
            {
                var alpha = new float[Strip, n, Biomes.Count];
                Parallel.For(0, Strip, jj =>
                {
                    var w = new float[Biomes.Count]; var mine = new float[Biomes.Count];
                    for (int i = 0; i < n; i++)
                    {
                        float x = -Half + (i + .5f) / n * 2 * Half, z = -Half + (j0 + jj + .5f) / n * 2 * Half;
                        PaintPoint(w, x, z, h, toSea, riverEdge, lakeQ, land);
                        for (int l = 0; l < w.Length; l++) { alpha[jj, i, l] = w[l]; if (land[Index(x, z)] == 1) mine[l] += w[l]; }
                    }
                    lock (gate) for (int l = 0; l < share.Length; l++) share[l] += mine[l];
                });
                data.SetAlphamaps(0, j0, alpha);
            }
            return share;
        }

        static void PaintPoint(float[] w, float x, float z, float[] h, float[] toSea, float[] riverEdge, float[] lakeQ, byte[] land)
        {
            float height = Sample(h, x, z);
            float gx = (Sample(h, x + 2 * Cell, z) - Sample(h, x - 2 * Cell, z)) / (4 * Cell), gz = (Sample(h, x, z + 2 * Cell) - Sample(h, x, z - 2 * Cell)) / (4 * Cell);
            float slope = Mathf.Atan(Mathf.Sqrt(gx * gx + gz * gz)) * Mathf.Rad2Deg;
            int k = Index(x, z); float n = Noise(x / 55 + 900, z / 55 + 900) - .5f, fine = Noise(x / 17 + 40, z / 17 + 70) - .5f;
            System.Array.Clear(w, 0, w.Length);
            int id = isle[k]; float red = 0, dry = 0;
            if (land[k] == 0 || id == mainland || id < 0)
            {
                BiomeWeights(x, z, w);
                dry = Mathf.Clamp01(w[Biomes.Desert] + w[Biomes.Badlands] + .5f * w[Biomes.Savanna]); red = Mathf.Clamp01(w[Biomes.Badlands] + .6f * w[Biomes.Desert]);
                // character within each biome
                Blend(w, Biomes.DrySoil, w[Biomes.Savanna] * .65f * S(.56f, .68f, Fbm(x, z, 1 / 140f, 4, 422) + fine * .08f));            // exposed soil
                Blend(w, Biomes.MountainRock, w[Biomes.Tundra] * .75f * S(.6f, .72f, Noise(x / 38 + 5, z / 38 + 6) + fine * .2f));       // exposed stone
                Blend(w, Biomes.AlpineMeadow, w[Biomes.Tundra] * .55f * S(.5f, .66f, Noise(x / 70 + 50, z / 70 + 8)));                   // moss
                Blend(w, Biomes.Snow, w[Biomes.Tundra] * .6f * S(.7f, .8f, Noise(x / 48 + 3, z / 48 + 9)) * (1 - S(20, 30, slope)));       // lying snow
                Blend(w, Biomes.AlpineMeadow, w[Biomes.Taiga] * .35f * S(.62f, .76f, Noise(x / 32 + 13, z / 32 + 4)));                   // moss-covered rock
                Blend(w, Biomes.Riverbed, w[Biomes.Swamp] * .8f * (1 - S(.2f, 1.6f, height)));                                          // mud at the water
                Blend(w, Biomes.Grassland, w[Biomes.Swamp] * .45f * S(2.6f, 4, height));                                               // dry hummocks
                Blend(w, Biomes.DrySoil, w[Biomes.Badlands] * .7f * (1 - S(10, 24, slope)));                                           // mesa tops and canyon floors
                Blend(w, Biomes.Cliff, w[Biomes.Badlands] * .45f * S(.45f, .55f, Mathf.Repeat(height / 7, 1)) * S(28, 42, slope));      // banded strata on the walls
                Blend(w, Biomes.Badlands, w[Biomes.Desert] * S(16, 28, slope));                                                       // rocky outcrops
                Blend(w, Biomes.Limestone, Region(x, z, Karst.x, Karst.y, Karst.z, Karst.w) * Mathf.Max(S(20, 34, slope), .6f * S(.6f, .7f, Noise(x / 30 + 8, z / 30 + 1))));
                Blend(w, Biomes.SaltFlat, SaltMask(x, z) * S(9, 7.4f, height));
                // the alpine plateau, by height and exposure
                float e = PlateauE(x, z);
                Blend(w, Biomes.AlpineMeadow, S(1.7f, 1.2f, e) * S(90, 150, height + n * 30) * (1 - S(200, 230, height)) * .9f);
                Blend(w, Biomes.MountainRock, S(140, 220, height + n * 45 + fine * 18) * S(16, 28, slope));
                Blend(w, Biomes.Snow, S(185, 220, height + n * 40 + fine * 16) * (1 - S(36, 48, slope)));
            }
            else if (id == volcano)
            {
                w[Biomes.Volcanic] = 1;
                Blend(w, Biomes.Ash, (1 - S(14, 24, slope)) * S(8, 30, height) * (.6f + .4f * S(.4f, .6f, Noise(x / 90, z / 90))));      // ash plains
                Blend(w, Biomes.Badlands, .85f * S(.86f, .95f, Ridged(x, z, 1 / 260f, 2, 501)) * S(30, 60, height));                   // cooled lava channels
                Blend(w, Biomes.Grassland, .7f * (1 - S(6, 22, height)) * S(.45f, .6f, Noise(x / 120 + 4, z / 120)));                  // first green on the shore
                foreach (var spring in new[] { P(2050, 1350), P(2560, 620) }) Blend(w, Biomes.SaltFlat, Bell(Vector2.Distance(P(x, z), spring) / 110) * .9f); // geothermal sinter
            }
            else
            {
                switch (isleKind[id])
                {
                    case Isle.Jungle: w[Biomes.Rainforest] = 1; break;
                    case Isle.Karst: w[Biomes.Woodland] = 1; Blend(w, Biomes.Limestone, Mathf.Max(S(22, 35, slope), S(14, 24, height))); break;
                    case Isle.DuneCay: w[Biomes.Sand] = 1; Blend(w, Biomes.Savanna, S(3, 5, height) * .7f); break;
                    case Isle.PineRock: w[Biomes.Taiga] = 1; break;
                    case Isle.SaltMarsh: w[Biomes.Swamp] = 1; Blend(w, Biomes.SaltFlat, .5f * S(.55f, .7f, Noise(x / 25, z / 25))); break;
                    case Isle.Meadow: w[Biomes.Grassland] = 1; break;
                    case Isle.Basalt: w[Biomes.Ash] = 1; Blend(w, Biomes.Volcanic, S(20, 32, slope)); break;
                }
            }
            if (red < .5f) Blend(w, Biomes.Cliff, S(34, 46, slope + n * 8 + fine * 6) * (id == volcano ? 0 : 1));
            else Blend(w, Biomes.Badlands, S(30, 42, slope + n * 8));
            float dunes = 1 + 2.5f * dry; // wide coastal dunes on the dry south-west, narrow beaches elsewhere
            float beach = (1 - S(12 * dunes, 34 * dunes, toSea[k] + n * 18)) * (1 - S(3, 6.5f + 4 * dry, height)) * (1 - S(24, 34, slope));
            Blend(w, Biomes.Sand, height < 0 && land[k] == 0 ? 1 : beach * (id == volcano ? .4f : 1));
            Blend(w, dry > .5f ? Biomes.DrySoil : Biomes.Riverbed, Mathf.Max(1 - S(-.5f, 2.5f, riverEdge[k]), 1 - S(1, 1.05f, lakeQ[k])));
        }

        // ================================================================ water
        static void BuildBiomeWater(River[] rivers, Lake[] lakes, float[] h, byte[] land)
        {
            var water = GameObject.Find("Primal World/Water").transform;
            for (int n = water.childCount - 1; n >= 0; n--) Object.DestroyImmediate(water.GetChild(n).gameObject);
            var sea = WaterMaterial("Ocean", new Color(.16f, .33f, .43f));
            var fresh = WaterMaterial("Freshwater", new Color(.22f, .42f, .47f));
            var bog = WaterMaterial("Swamp Water", new Color(.24f, .30f, .22f));
            var ice = WaterMaterial("Ice", new Color(.78f, .86f, .9f));

            var ocean = new MeshBuilder();
            const int cells = 164; const float extent = 6600;
            for (int j = 0; j <= cells; j++) for (int i = 0; i <= cells; i++)
                ocean.Vert(new Vector3(-extent + i * 2 * extent / cells, SeaY, -extent + j * 2 * extent / cells), Vector3.up, new Vector2(i, j), Color.white);
            for (int j = 0; j < cells; j++) for (int i = 0; i < cells; i++) { int a = j * (cells + 1) + i; ocean.Index(a, a + cells + 1, a + 1); ocean.Index(a + 1, a + cells + 1, a + cells + 2); }
            WaterObject(water, "Ocean", ocean, sea);

            var lakeMesh = new MeshBuilder(); var iceMesh = new MeshBuilder();
            foreach (var lake in lakes)
            {
                var b = lake.ice ? iceMesh : lakeMesh;
                const float s = 6; int nx = Mathf.CeilToInt(lake.rx * 2.6f / s), nz = Mathf.CeilToInt(lake.rz * 2.6f / s);
                float y = SeaY + lake.level - .15f, x0 = lake.c.x - nx * s / 2, z0 = lake.c.y - nz * s / 2;
                for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++) Square(b, x0 + i * s, z0 + j * s, s, y, (a, c) => Mathf.Min(Q(lake, a), Q(lake, c)) <= 1.2f && Sample(h, (a.x + c.x) / 2, (a.y + c.y) / 2) < lake.level + .3f);
            }
            WaterObject(water, "Lakes", lakeMesh, fresh);
            WaterObject(water, "Ice", iceMesh, ice);

            var pools = new MeshBuilder(); var w = new float[Biomes.Count]; const float level = .35f, cellSize = 8;
            for (float z = -1400; z < 900; z += cellSize)
            for (float x = 600; x < 1900; x += cellSize)
            {
                BiomeWeights(x + 4, z + 4, w); if (w[Biomes.Swamp] < .3f) continue;
                Square(pools, x, z, cellSize, SeaY + level, (a, c) => land[Index(x + 4, z + 4)] == 1 && Mathf.Min(Mathf.Min(Sample(h, a.x, a.y), Sample(h, c.x, c.y)), Mathf.Min(Sample(h, a.x, c.y), Sample(h, c.x, a.y))) < level);
            }
            WaterObject(water, "Wetland Pools", pools, bog);

            var riverMesh = new MeshBuilder();
            foreach (var r in rivers)
            {
                if (r.dry) continue;
                int prevL = -1, prevR = -1;
                for (int n = 0; n < r.pts.Count; n += 2)
                {
                    if (!r.wet[n]) { prevL = -1; continue; }
                    var a = r.pts[Mathf.Max(n - 1, 0)]; var b = r.pts[Mathf.Min(n + 1, r.pts.Count - 1)];
                    var side = new Vector2(-(b - a).y, (b - a).x).normalized * Mathf.Lerp(r.w0, r.w1, n / (float)(r.pts.Count - 1)) * 1.12f;
                    float y = SeaY + r.levels[n] - .18f; var p = r.pts[n];
                    int l = riverMesh.Vert(new Vector3(p.x + side.x, y, p.y + side.y), Vector3.up, new Vector2(0, n * .2f), Color.white);
                    int rr = riverMesh.Vert(new Vector3(p.x - side.x, y, p.y - side.y), Vector3.up, new Vector2(1, n * .2f), Color.white);
                    if (prevL >= 0) { riverMesh.Index(prevL, l, rr); riverMesh.Index(prevL, rr, prevR); }
                    prevL = l; prevR = rr;
                }
            }
            WaterObject(water, "Rivers", riverMesh, fresh);
        }

        static void Square(MeshBuilder b, float x, float z, float s, float y, System.Func<Vector2, Vector2, bool> keep)
        {
            if (!keep(P(x, z), P(x + s, z + s))) return;
            int v0 = b.Vert(new Vector3(x, y, z), Vector3.up, P(x, z) * .1f, Color.white), v1 = b.Vert(new Vector3(x, y, z + s), Vector3.up, P(x, z + s) * .1f, Color.white);
            int v2 = b.Vert(new Vector3(x + s, y, z + s), Vector3.up, P(x + s, z + s) * .1f, Color.white), v3 = b.Vert(new Vector3(x + s, y, z), Vector3.up, P(x + s, z) * .1f, Color.white);
            b.Index(v0, v1, v2); b.Index(v0, v2, v3);
        }

        // ================================================================ report
        static string Report(float[] h, byte[] land, River[] rivers, Lake[] lakes, float[] share, System.Diagnostics.Stopwatch clock, System.Text.StringBuilder times, Terrain terrain)
        {
            int cells = 0, steep = 0, gentle = 0, top = 0, topWalk = 0, topFlat = 0; float peak = 0;
            for (int j = 1; j < Res - 1; j++)
            for (int i = 1; i < Res - 1; i++)
            {
                int k = j * Res + i; if (land[k] == 0 || h[k] <= 0) continue; cells++; peak = Mathf.Max(peak, h[k]);
                float gx = (h[k + 1] - h[k - 1]) / (2 * Cell), gz = (h[k + Res] - h[k - Res]) / (2 * Cell), s = Mathf.Atan(Mathf.Sqrt(gx * gx + gz * gz)) * Mathf.Rad2Deg;
                if (s > 46) steep++; else if (s < 8) gentle++;
                if (h[k] > 190) { top++; if (s <= 30) topWalk++; if (s < 12) topFlat++; }
            }
            var r = new System.Text.StringBuilder();
            r.AppendFormat("[Primal] Biome overhaul in {0:0}s ({1}). Highest {2:0} m above sea, camp at y {3:0.00}.\n", clock.Elapsed.TotalSeconds, times, peak, terrain.SampleHeight(Vector3.zero) + terrain.transform.position.y);
            r.AppendFormat("  Land: {0:0.0}% under 8 deg, {1:0.0}% steeper than 46 deg. Alpine (>190 m): {2:0.0} km2, {3:0}% walkable (<=30 deg), {4:0}% buildable (<12 deg).\n",
                100f * gentle / cells, 100f * steep / cells, top * Cell * Cell / 1e6f, 100f * topWalk / Mathf.Max(top, 1), 100f * topFlat / Mathf.Max(top, 1));
            float total = 0; foreach (var s in share) total += s;
            r.Append("  Paint share:"); for (int l = 0; l < share.Length; l++) if (share[l] / total > .002f) r.AppendFormat(" {0} {1:0.0}%,", Biomes.All[l].name, 100 * share[l] / total);
            r.Append('\n');
            foreach (var lake in lakes) r.AppendFormat("  {0}: {1:0.0} m{2}\n", lake.name, lake.level, lake.ice ? " (ice)" : "");
            foreach (var river in rivers) r.AppendFormat("  {0}: {1:0} m, {2:0.0} -> {3:0.0} m{4}\n", river.name, river.pts.Count * Step, river.levels[0], river.levels[river.levels.Count - 1], river.dry ? " (dry)" : "");
            return r.ToString();
        }
    }
}

using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Builds the Primal open world: a 2000 x 2000 m Unity Terrain (x and z from -1000 to +1000) with paintable biome colour
    /// layers and a terrain collider, plus ocean, lake and river water. The blueprint below is the geography; the same
    /// blueprint always yields the same world (own seeded noise and RNG). Pipeline: land mask, coast profile (rocky headlands,
    /// sandy bays), ridge-network mountains with spurs, carved river valleys, hydraulic and thermal erosion, then settlement
    /// flats, lakes and river channels. Output: Assets/Primal/World and the "Primal World" object in the Game scene.
    /// After the build the terrain asset is the source of truth: refine it with the Terrain tools; Generate(true) discards those edits.
    /// </summary>
    public static partial class PrimalWorldGenerator
    {
        public const string Folder = "Assets/Primal/World", DataPath = Folder + "/PrimalWorld.asset", ScenePath = "Assets/Scenes/Game.unity";
        /// <summary>Sea level is world y = -24, so the gameplay camp (y ~ 0) sits ~24 m above the sea.</summary>
        // The blueprint builds a 2 km base; Expand() then turns it into the 6 km world. The grid fields below follow whichever is being worked on.
        public const float BaseHalf = 1000, BaseSeaY = -24, Floor = 60, Range = 640;
        static float Half = BaseHalf, SeaY = BaseSeaY;
        static int Res = 2049;
        const int SplatRes = 1024;
        static float Cell => 2 * Half / (Res - 1);

        // ================================================================ blueprint (x = east, z = north, metres)
        static Vector2 P(float x, float z) => new Vector2(x, z);
        static Vector3 V(float x, float z, float w) => new Vector3(x, z, w);
        static Vector4 C(float x, float z, float h, float w) => new Vector4(x, z, h, w);

        /// <summary>Main continent coastline, clockwise from the north-west. Peninsulas and bays are drawn; noise roughens it.</summary>
        static readonly Vector2[] Continent =
        {
            P(-770, 890), P(-700, 905), P(-640, 860), P(-560, 890), P(-490, 872), P(-420, 895), P(-330, 890), P(-230, 850),
            P(-120, 880), P(0, 852), P(80, 875), P(160, 850), P(250, 800), P(330, 765), P(400, 690), P(460, 600), P(535, 510),
            P(525, 420), P(540, 330), P(515, 240), P(555, 150), P(545, 60), P(590, -20), P(540, -90), P(555, -160), P(575, -210),
            P(560, -260), P(510, -290), P(470, -340), P(495, -400), P(470, -480), P(410, -540), P(355, -580), P(300, -630),
            P(250, -700), P(185, -735), P(170, -795), P(110, -745), P(55, -800), P(-40, -830), P(-100, -800), P(-170, -850),
            P(-250, -800), P(-320, -850), P(-390, -820), P(-420, -860), P(-455, -905), P(-520, -900), P(-535, -790), P(-590, -730),
            P(-640, -815), P(-700, -800), P(-730, -760), P(-710, -690), P(-760, -630), P(-840, -590), P(-900, -510), P(-880, -420),
            P(-905, -310), P(-870, -215), P(-910, -130), P(-875, -40), P(-905, 55), P(-870, 190), P(-770, 265), P(-860, 300),
            P(-900, 380), P(-895, 550), P(-830, 625), P(-890, 720), P(-850, 830),
        };

        /// <summary>Second main island: the volcano, east across a ~90 m strait, with lobes, ridges and a harbour.</summary>
        static readonly Vector2[] VolcanicIsland =
        {
            P(625, 320), P(615, 390), P(645, 450), P(635, 505), P(690, 555), P(760, 540), P(800, 570), P(865, 535), P(898, 485),
            P(905, 430), P(900, 370), P(885, 320), P(905, 260), P(895, 200), P(860, 150), P(845, 100), P(790, 85), P(755, 120),
            P(715, 100), P(670, 140), P(670, 205), P(630, 250),
        };
        static readonly Vector2 VolcanoPeak = P(765, 330);
        /// <summary>Volcanic cones: x, z, height, radius, crater radius. The first is the main volcano; the others are flank cones.</summary>
        static readonly float[][] Cones = { new float[] { 765, 330, 180, 235, 38 }, new float[] { 680, 458, 70, 72, 12 }, new float[] { 858, 205, 48, 58, 10 } };

        /// <summary>Small islands: a.x, a.z, b.x, b.z, radius, height, kind (0 rocky ridge, 1 table rock, 2 low dunes, 3 twin hills, 4 crescent round a lagoon).</summary>
        static readonly float[][] Islands =
        {
            // south-east archipelago
            new float[] { 630, -160, 715, -205, 42, 38, 0 }, new float[] { 780, -250, 800, -345, 52, 32, 1 }, new float[] { 890, -130, 900, -235, 30, 7, 2 },
            new float[] { 600, -370, 615, -450, 36, 30, 3 }, new float[] { 690, -480, 815, -560, 58, 72, 0 }, new float[] { 885, -420, 895, -525, 38, 24, 4 },
            new float[] { 515, -600, 600, -625, 40, 9, 2 }, new float[] { 690, -640, 730, -735, 48, 44, 1 }, new float[] { 820, -700, 905, -640, 42, 46, 3 },
            new float[] { 480, -770, 520, -850, 32, 28, 0 }, new float[] { 600, -835, 705, -870, 46, 26, 4 }, new float[] { 770, -830, 880, -880, 48, 34, 3 },
            new float[] { 345, -835, 395, -865, 28, 32, 0 }, new float[] { 900, -850, 905, -870, 18, 26, 1 },
            // scattered islets
            new float[] { 590, 700, 660, 745, 30, 30, 0 }, new float[] { 700, 640, 715, 630, 22, 6, 2 }, new float[] { -880, 870, -850, 845, 22, 20, 0 },
            new float[] { -720, -925, -680, -940, 24, 12, 1 }, new float[] { -265, -905, -235, -915, 22, 16, 0 }, new float[] { 860, 600, 880, 615, 20, 10, 2 },
            // sea stacks off rocky headlands
            new float[] { -932, -140, -932, -140, 9, 15, 1 }, new float[] { -470, -950, -470, -950, 8, 13, 1 }, new float[] { 200, -840, 200, -840, 8, 12, 1 },
            new float[] { 600, -300, 600, -300, 9, 13, 1 },
        };
        static readonly float[] IslandCliffs = { .65f, .95f, 0, .45f, .35f };

        /// <summary>Sheltered bays cut into the coast (x, z, radius x, radius z). Their shores are beaches.</summary>
        static readonly Vector4[] Harbours =
        {
            new Vector4(-455, 905, 45, 35),   // north cove at the end of the Western Pass
            new Vector4(-800, 270, 45, 38),   // west inlet below the north-west hills
            new Vector4(-610, -775, 55, 45),  // south-west bay, coastal plains
            new Vector4(-350, -862, 55, 48),  // south harbour, mouth of the main river
            new Vector4(445, -335, 45, 38),   // south-east bay
            new Vector4(730, 108, 48, 38),    // volcanic island harbour
        };

        /// <summary>Mountain ranges: crest vertices (x, z, crest height above sea, half-width). Ranges with spurs grow side ridges every ~100 m, leaving valleys between them.</summary>
        static readonly (bool spurs, Vector4[] crest)[] Ranges =
        {
            (true, new[] { C(-400, 600, 215, 230), C(-320, 640, 265, 250), C(-230, 612, 300, 260), C(-140, 662, 335, 275), C(-50, 638, 318, 280), C(40, 678, 345, 280),
                           C(130, 640, 312, 270), C(210, 652, 285, 255), C(290, 580, 235, 220) }),                                                     // Frozen Peaks: a chain of summits and saddles
            (true, new[] { C(-300, 748, 190, 150), C(-160, 772, 235, 160), C(-20, 788, 245, 160), C(120, 762, 220, 150), C(230, 708, 180, 140) }), // Frozen Peaks, northern crest (glacial valleys between the two crests)
            (true, new[] { C(290, 575, 230, 155), C(370, 500, 185, 140), C(430, 410, 140, 120), C(462, 320, 95, 100) }),    // north-east ridge
            (true, new[] { C(-800, 760, 185, 150), C(-720, 740, 235, 165), C(-640, 710, 240, 170), C(-560, 660, 190, 155) }), // north-west mountains
            (true, new[] { C(-790, 680, 180, 145), C(-830, 560, 160, 135), C(-825, 440, 120, 120), C(-810, 330, 80, 105) }),  // west spine
            (true, new[] { C(-820, 150, 70, 115), C(-805, -40, 115, 135), C(-795, -210, 125, 135), C(-805, -380, 95, 125), C(-790, -520, 60, 100) }), // rocky west coast hills
            (true, new[] { C(-760, -650, 75, 80), C(-725, -740, 100, 85), C(-690, -790, 75, 65) }),                           // south-west headland
            (true, new[] { C(-545, -780, 65, 65), C(-505, -865, 85, 60) }),                                                    // southern rock peninsula
            (true, new[] { C(-200, -785, 60, 80), C(-60, -785, 80, 90), C(90, -760, 75, 85), C(170, -765, 55, 65) }),           // south coast ridges
            (true, new[] { C(420, -440, 70, 95), C(480, -360, 95, 100), C(545, -250, 75, 80) }),                              // south-east headland
            // interior hill ranges: rolling relief between the rivers that still leaves broad lowland
            (true, new[] { C(440, 260, 75, 125), C(460, 100, 90, 135), C(420, -40, 55, 115) }),                                // deep forest hills
            (true, new[] { C(-560, 190, 70, 130), C(-470, 40, 85, 140), C(-500, -110, 60, 120) }),                             // western forest ridge
            (true, new[] { C(90, 330, 55, 125), C(40, 200, 62, 130), C(90, 120, 35, 105) }),                                  // central downs
            (true, new[] { C(-130, -420, 42, 115), C(-10, -490, 55, 125), C(90, -430, 36, 105) }),                             // southern downs
            // volcanic island: lava ridges radiating from the crater rim
            (false, new[] { C(800, 360, 150, 50), C(845, 410, 75, 55), C(880, 445, 12, 40) }),
            (false, new[] { C(795, 295, 150, 50), C(835, 230, 70, 55), C(860, 175, 12, 40) }),
            (false, new[] { C(735, 295, 150, 50), C(695, 220, 65, 55), C(680, 160, 10, 40) }),
            (false, new[] { C(720, 335, 150, 50), C(670, 345, 65, 50), C(635, 350, 8, 35) }),
            (false, new[] { C(740, 370, 150, 50), C(700, 450, 75, 55), C(680, 525, 12, 40) }),
            (false, new[] { C(770, 375, 150, 50), C(795, 460, 75, 50), C(780, 545, 10, 40) }),
        };

        /// <summary>Raised rolling uplands: x, z, radius x, radius z, height.</summary>
        static readonly float[][] Plateaus =
        {
            new float[] { -60, 440, 430, 190, 42 },  // Highlands below the Frozen Peaks
            new float[] { 320, 480, 160, 130, 38 },  // north-east highlands
            new float[] { 862, 330, 55, 95, 30 },    // lava field east of the volcano
        };

        /// <summary>Mountain passes: x, z, floor height (m above sea). Terrain along the route is cut down to a V-shaped saddle.</summary>
        static readonly Vector3[][] Passes =
        {
            new[] { V(-420, 480, 60), V(-440, 580, 76), V(-455, 680, 72), V(-460, 780, 40), V(-458, 865, 6), V(-456, 905, 0) }, // Western Pass: highlands to the north cove
            new[] { V(90, 470, 92), V(200, 530, 112), V(300, 500, 98), V(345, 440, 72) },                    // Eastern Pass: highlands into the deep forest
        };
        const float PassWidth = 22;

        /// <summary>Level ground kept for settlements and farming: x, z, radius.</summary>
        static readonly Vector3[] Settlements =
        {
            V(-290, 330, 60), V(-420, -180, 70), V(-440, -500, 75), V(60, -300, 70), V(330, -130, 75),
            V(160, 330, 55), V(-650, -640, 50), V(700, 175, 38), V(-620, 40, 55),
        };

        sealed class Lake { public string name; public Vector2 c; public float rx, rz, depth, level = float.NaN; public bool ice; }
        static Lake[] NewLakes() => new[]
        {
            new Lake { name = "Highland Lake", c = P(-70, 360), rx = 55, rz = 40, depth = 6 },
            new Lake { name = "West Lake", c = P(-700, 120), rx = 60, rz = 42, depth = 7 },
            new Lake { name = "Deep Forest Lake", c = P(320, 330), rx = 55, rz = 38, depth = 6 },
            new Lake { name = "Coastal Lake", c = P(-560, -420), rx = 45, rz = 32, depth = 4 },
        };

        /// <summary>Rivers run source to mouth through these control points; meanders are added where the land is low and flat.
        /// Half-width w0 at the source to w1 at the mouth. A river with joins >= 0 ends in that river.</summary>
        sealed class River { public string name; public Vector2[] path; public float w0, w1; public int joins = -1, from = -1; public bool dry, sea; public List<Vector2> pts; public List<float> levels; public List<bool> wet; }
        static River[] NewRivers() => new[]
        {
            new River { name = "Main River", w0 = 3.5f, w1 = 7, path = new[] { P(-70, 360), P(-120, 300), P(-200, 230), P(-235, 120), P(-180, 30), P(-185, -80), P(-260, -190), P(-280, -320), P(-350, -430), P(-320, -560), P(-370, -690), P(-345, -800), P(-352, -910) } },
            new River { name = "West River", w0 = 3, w1 = 4.5f, path = new[] { P(-420, 420), P(-500, 380), P(-540, 300), P(-630, 250), P(-650, 170), P(-700, 120), P(-760, 70), P(-850, 80), P(-990, 50) } },
            new River { name = "East River", w0 = 3, w1 = 6, path = new[] { P(110, 480), P(170, 400), P(250, 370), P(320, 330), P(360, 250), P(300, 160), P(320, 60), P(260, -40), P(270, -160), P(200, -260), P(215, -390), P(170, -470), P(235, -560), P(220, -660), P(262, -800) } },
            new River { name = "Coastal River", w0 = 2.5f, w1 = 4, path = new[] { P(-470, -260), P(-500, -350), P(-560, -420), P(-570, -510), P(-640, -580), P(-600, -680), P(-612, -820) } },
            new River { name = "Forest Brook", w0 = 2.5f, w1 = 3.5f, joins = 0, path = new[] { P(-390, 170), P(-330, 110), P(-310, 30), P(-240, -20), P(-195, -75) } },
            new River { name = "Strait Brook", w0 = 2.5f, w1 = 3.5f, path = new[] { P(430, 420), P(470, 360), P(500, 300), P(600, 295) } },
        };

        // biome colour layers: Primal.Biomes is the one palette (also the shader's _Color0.._Color19). The legacy 2 km blueprint below
        // still paints with its old names, mapped onto the nearest new layer.
        const int Sand = Biomes.Sand, Grass = Biomes.Grassland, Coastal = Biomes.Grassland, Temperate = Biomes.Woodland, Deep = Biomes.Rainforest, Marsh = Biomes.Swamp,
            Highland = Biomes.AlpineMeadow, Mountain = Biomes.MountainRock, Snow = Biomes.Snow, Volcanic = Biomes.Volcanic, Riverbed = Biomes.Riverbed, Cliff = Biomes.Cliff;
        static readonly (string name, Color color)[] Layers = System.Array.ConvertAll(Biomes.All, b => (b.name, b.color));
        /// <summary>Biome regions: layer, then soft centres (x, z, radius).</summary>
        static readonly (int layer, Vector3[] at)[] BaseBiomes =
        {
            (Grass, new[] { V(230, -150, 270), V(20, -250, 170), V(90, 140, 150), V(-110, -60, 150) }),
            (Coastal, new[] { V(-560, -620, 240), V(-300, -700, 160), V(-720, -470, 140) }),
            (Temperate, new[] { V(-380, 260, 240), V(-580, 380, 160), V(-300, -20, 120), V(0, 0, 150), V(740, -520, 330), V(650, 700, 120), V(-720, -935, 70), V(-250, -910, 60) }),
            (Deep, new[] { V(370, 300, 210), V(470, 80, 150), V(200, 420, 120) }),
            (Marsh, new[] { V(220, -500, 190) }),
            (Highland, new[] { V(-60, 450, 230), V(330, 500, 150), V(-790, 0, 170), V(-660, 620, 140) }),
            (Volcanic, new[] { V(765, 330, 250) }),
        };

        // ================================================================ entry points
        [MenuItem("PRIMAL/World/Build World Terrain (first time only)")]
        static void BuildOnce()
        {
            if (File.Exists(DataPath)) { Debug.LogWarning("[Primal] The world is already built (" + DataPath + "). Refine it with the Terrain tools; PrimalWorldGenerator.Generate(true) rebuilds it from the blueprint and discards those edits."); return; }
            Generate(false);
        }

        // per-build working fields (single-threaded setup, read-only while the parallel passes run)
        static byte[] kind;      // 0 sea, 1 mainland or volcanic island, 2 small island
        static float[] landFrac; // share of land within ~60 m: low on headlands, high in bays
        static List<Seg> ridges;

        public static string Generate(bool overwrite)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Exit Play Mode first.";
            if (!overwrite && File.Exists(DataPath)) return "World already exists.";
            Half = BaseHalf; SeaY = BaseSeaY; Res = 2049;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath);
            var camp = Object.FindObjectOfType<CampsiteEnvironment>();
            var times = new System.Text.StringBuilder();

            var lakes = NewLakes(); var rivers = NewRivers();
            BuildRidges();
            kind = LandMask();
            var landF = new float[kind.Length]; for (int k = 0; k < kind.Length; k++) landF[k] = kind[k] > 0 ? 1 : 0;
            landFrac = (float[])landF.Clone(); BoxBlur(landFrac, 40); BoxBlur(landFrac, 40);
            var toSea = Distance(kind, false); BoxBlur(toSea, 3); BoxBlur(toSea, 3); // soften chamfer rays
            var toLand = Distance(kind, true);
            var h = new float[Res * Res];
            Parallel.For(0, Res, j =>
            {
                for (int i = 0; i < Res; i++)
                {
                    int k = j * Res + i; float x = X(i), z = X(j);
                    h[k] = kind[k] == 0 ? -SeaDepth(toLand[k], Cliffiness(x, z, k, rivers), x, z) : LandHeight(x, z, k, toSea[k], rivers);
                }
            });
            times.AppendFormat(" relief {0:0.0}s max {1:0}", clock.Elapsed.TotalSeconds, Max(h));
            CarvePasses(h);
            foreach (var r in rivers) r.pts = Resample(r.path, r.name.Length * 31 + r.path.Length, h);
            MarchRivers(rivers, lakes, h);
            CarveValleys(h, rivers);
            times.AppendFormat(" valleys {0:0.0}s max {1:0}", clock.Elapsed.TotalSeconds, Max(h));

            Erode(h, 513, 650000, 3, 7u);
            Erode(h, 1025, 450000, 3, 11u);
            times.AppendFormat(" erosion {0:0.0}s max {1:0}", clock.Elapsed.TotalSeconds, Max(h));
            Thermal(h, 28, 50);
            times.AppendFormat(" thermal {0:0.0}s max {1:0}", clock.Elapsed.TotalSeconds, Max(h));

            var blur = (float[])h.Clone(); BoxBlur(blur, 20); BoxBlur(blur, 20); BoxBlur(blur, 20);
            FlattenSettlements(h, blur);
            if (camp) SettleCamp(h, blur, camp.transform.position);
            foreach (var lake in lakes) lake.level = float.NaN;
            var riverEdge = Fill(999); var lakeQ = Fill(99);
            MarchRivers(rivers, lakes, h);
            foreach (var lake in lakes) CarveLake(h, lakeQ, lake);
            CarveChannels(h, riverEdge, rivers);
            times.AppendFormat(" water {0:0.0}s", clock.Elapsed.TotalSeconds);

            Directory.CreateDirectory(Folder + "/Layers"); Directory.CreateDirectory(Folder + "/Water");
            var data = BuildTerrainData(h, toSea, riverEdge, lakeQ, rivers, overwrite, out var splat);
            var world = GameObject.Find("Primal World");
            if (!world) world = new GameObject("Primal World");
            else
            {
                var previousTerrain = world.transform.Find("World Terrain");
                var previousWater = world.transform.Find("Water");
                if (previousTerrain) Object.DestroyImmediate(previousTerrain.gameObject);
                if (previousWater) Object.DestroyImmediate(previousWater.gameObject);
            }
            var terrainGo = Terrain.CreateTerrainGameObject(data); terrainGo.name = "World Terrain";
            terrainGo.transform.SetParent(world.transform, false);
            terrainGo.transform.position = new Vector3(-Half, SeaY - Floor, -Half);
            GameObjectUtility.SetStaticEditorFlags(terrainGo, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            var terrain = terrainGo.GetComponent<Terrain>();
            data.SetAlphamaps(0, 0, splat); AssetDatabase.SaveAssets(); // a new Terrain object resets the splat maps of fresh TerrainData, so paint again
            terrain.materialTemplate = TerrainMaterial(data);
            terrain.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // self-shadowing speckles hillsides with flickering shards; it still receives shadows
            terrain.drawInstanced = false; terrain.heightmapPixelError = 1; // error is measured in the PS1 low-res target's pixels; higher values swallow lakes and channels
            terrain.basemapDistance = 5000; terrain.drawTreesAndFoliage = false; terrain.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            BuildWater(world.transform, rivers, lakes);

            if (camp) { camp.distantRidges = false; camp.worldTerrain = terrain; camp.Rebuild(); EditorUtility.SetDirty(camp); }
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);

            int landCells = 0, steep = 0, walkable = 0, gentle = 0; float top = float.MinValue;
            for (int j = 1; j < Res - 1; j++)
            for (int i = 1; i < Res - 1; i++)
            {
                int k = j * Res + i; if (h[k] <= 0) continue; landCells++; top = Mathf.Max(top, h[k]);
                float gx = (h[k + 1] - h[k - 1]) / (2 * Cell), gz = (h[k + Res] - h[k - Res]) / (2 * Cell), s = Mathf.Atan(Mathf.Sqrt(gx * gx + gz * gz)) * Mathf.Rad2Deg;
                if (s > 48) steep++; else walkable++; if (s < 8) gentle++;
            }
            var report = new System.Text.StringBuilder();
            report.AppendFormat("[Primal] World built in {0:0.0}s ({1}). Land {2:0}% of 2000x2000 m, highest point {3:0} m above sea.\n", clock.Elapsed.TotalSeconds, times, 100f * landCells / h.Length, top);
            report.AppendFormat("  Land slope: {0:0.0}% under 8 deg (settlement/farming), {1:0.0}% walkable (<= 48 deg), {2:0.0}% too steep.\n", 100f * gentle / landCells, 100f * walkable / landCells, 100f * steep / landCells);
            foreach (var lake in lakes) report.AppendFormat("  {0}: surface {1:0.0} m\n", lake.name, lake.level);
            foreach (var r in rivers) report.AppendFormat("  {0}: {1:0} m long, {2:0.0} m -> {3:0.0} m\n", r.name, r.pts.Count * Step, r.levels[0], r.levels[r.levels.Count - 1]);
            Debug.Log(report.ToString());
            kind = null; landFrac = null;
            SaveBase(); // a fresh blueprint build replaces the 2 km base, then grows into the shipped world
            return report + Expand();
        }

        // ================================================================ review captures
        /// <summary>Orthographic top-down render of the whole world (no fog or shadows) for reviewing geography.</summary>
        [MenuItem("PRIMAL/World/Capture Survey Map")]
        public static void CaptureSurvey() => CaptureSurvey("Assets/Screenshots/World/world_topdown.png", 2048, Vector2.zero, WorldHalf);
        /// <summary>Top-down capture of a square region: centre (x, z) and half-extent in metres.</summary>
        public static void CaptureSurvey(string path, int size, Vector2 centre, float extent) =>
            Capture(path, size, size, new Vector3(centre.x, 2000, centre.y), new Vector3(centre.x, 0, centre.y + .001f), 0, extent, true, 0);

        /// <summary>Aerial views like the reference sheet: 45 degrees from the south, 45 degrees from the north-east (opposite side) and a low oblique from the south.</summary>
        [MenuItem("PRIMAL/World/Capture Aerial Views")]
        public static void CaptureAerials()
        {
            Capture("Assets/Screenshots/World/aerial_45_south.png", 2048, 1536, new Vector3(0, 4500, -4800), new Vector3(0, 0, -180), 52, 0, true, 0);
            Capture("Assets/Screenshots/World/aerial_45_northeast.png", 2048, 1536, new Vector3(3450, 4500, 3450), new Vector3(-120, 0, -120), 52, 0, true, 0);
            Capture("Assets/Screenshots/World/aerial_oblique_south.png", 2048, 1152, new Vector3(-450, 1440, -5550), new Vector3(0, 60, 750), 55, 0, true, 0);
        }

        /// <summary>Renders one review image. ortho > 0 = orthographic half-size; replica = full-detail mesh copy of the terrain
        /// (terrain LOD drops lakes and channels from far away); fog = PS1 fog density.</summary>
        public static void Capture(string path, int width, int height, Vector3 eye, Vector3 target, float fov, float ortho, bool replica, float fog)
        {
            Shader.SetGlobalFloat("_PS1_Brightness", 1); Shader.SetGlobalFloat("_PS1_ColorDepth", 64); Shader.SetGlobalFloat("_PS1_FogDensity", fog);
            Shader.SetGlobalFloat("_PS1_Dither", 0); Shader.SetGlobalVector("_PS1_SnapRes", Vector4.zero);
            var go = new GameObject("Survey Camera") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.aspect = width / (float)height;
            if (ortho > 0) { cam.orthographic = true; cam.orthographicSize = ortho; } else cam.fieldOfView = fov;
            cam.nearClipPlane = replica ? 1 : .2f; cam.farClipPlane = 20000; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.05f, .1f, .15f);
            go.transform.SetPositionAndRotation(eye, ortho > 0 ? Quaternion.Euler(90, 0, 0) : Quaternion.LookRotation(target - eye, Vector3.up)); // top-down: north up
            Light sun = null; foreach (var l in Object.FindObjectsOfType<Light>()) if (l.type == LightType.Directional) sun = l;
            var sunRotation = sun ? sun.transform.rotation : Quaternion.identity; if (sun) sun.transform.rotation = Quaternion.Euler(50, 135, 0); // map lighting from the north-west
            var shadows = QualitySettings.shadows; QualitySettings.shadows = ShadowQuality.Disable;
            var ambient = RenderSettings.ambientLight; var ambientMode = RenderSettings.ambientMode;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(.55f, .55f, .58f); // readable north faces
            var terrain = Terrain.activeTerrain; var parts = new List<GameObject>();
            var sky = replica ? GameObject.Find("Sky") : null; if (sky) sky.SetActive(false); // the camp sky dome follows the game camera; keep it out of map views
            if (terrain && replica)
            {
                var data = terrain.terrainData; var origin = terrain.transform.position; int step = (data.heightmapResolution - 1) / 1024; const int chunk = 128;
                int samples = (data.heightmapResolution - 1) / step;
                for (int cz = 0; cz < samples; cz += chunk)
                for (int cx = 0; cx < samples; cx += chunk)
                {
                    var verts = new List<Vector3>(); var normals = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
                    for (int j = 0; j <= chunk; j++)
                    for (int i = 0; i <= chunk; i++)
                    {
                        int hx = (cx + i) * step, hz = (cz + j) * step; float u = hx / (float)(data.heightmapResolution - 1), v = hz / (float)(data.heightmapResolution - 1);
                        verts.Add(origin + new Vector3(u * data.size.x, data.GetHeight(hx, hz), v * data.size.z));
                        normals.Add(data.GetInterpolatedNormal(u, v)); uvs.Add(new Vector2(u, v));
                        if (i < chunk && j < chunk) { int a = j * (chunk + 1) + i; tris.Add(a); tris.Add(a + chunk + 1); tris.Add(a + 1); tris.Add(a + 1); tris.Add(a + chunk + 1); tris.Add(a + chunk + 2); }
                    }
                    var mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave }; mesh.SetVertices(verts); mesh.SetNormals(normals); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
                    var part = new GameObject("Survey terrain", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.HideAndDontSave };
                    part.GetComponent<MeshFilter>().sharedMesh = mesh; part.GetComponent<MeshRenderer>().sharedMaterial = terrain.materialTemplate; parts.Add(part);
                }
                terrain.enabled = false;
            }
            var rt = new RenderTexture(width, height, 24) { antiAliasing = 4 }; cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(width, height, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, width, height), 0, 0); tex.Apply(); RenderTexture.active = null;
            Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllBytes(path, tex.EncodeToPNG());
            cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(go);
            QualitySettings.shadows = shadows; RenderSettings.ambientMode = ambientMode; RenderSettings.ambientLight = ambient; if (sun) sun.transform.rotation = sunRotation; if (terrain) terrain.enabled = true; if (sky) sky.SetActive(true);
            foreach (var part in parts) { Object.DestroyImmediate(part.GetComponent<MeshFilter>().sharedMesh); Object.DestroyImmediate(part); }
        }

        // ================================================================ land and coast
        static float X(int i) => -Half + i * Cell;
        static float Max(float[] a) { float m = float.MinValue; foreach (var v in a) m = Mathf.Max(m, v); return m; }
        static float[] Fill(float v) { var a = new float[Res * Res]; for (int k = 0; k < a.Length; k++) a[k] = v; return a; }

        /// <summary>Box blur of radius r cells (running sums, cost independent of r).</summary>
        static void BoxBlur(float[] a, int r)
        {
            var tmp = new float[a.Length];
            Parallel.For(0, Res, j =>
            {
                double s = 0; int row = j * Res;
                for (int i = -r; i <= r; i++) s += a[row + Mathf.Clamp(i, 0, Res - 1)];
                for (int i = 0; i < Res; i++) { tmp[row + i] = (float)(s / (2 * r + 1)); s += a[row + Mathf.Min(i + r + 1, Res - 1)] - a[row + Mathf.Max(i - r, 0)]; }
            });
            Parallel.For(0, Res, i =>
            {
                double s = 0;
                for (int j = -r; j <= r; j++) s += tmp[Mathf.Clamp(j, 0, Res - 1) * Res + i];
                for (int j = 0; j < Res; j++) { a[j * Res + i] = (float)(s / (2 * r + 1)); s += tmp[Mathf.Min(j + r + 1, Res - 1) * Res + i] - tmp[Mathf.Max(j - r, 0) * Res + i]; }
            });
        }

        static byte[] LandMask()
        {
            var land = new byte[Res * Res];
            Parallel.For(0, Res, j => { for (int i = 0; i < Res; i++) land[j * Res + i] = LandKind(X(i), X(j)); });
            return land;
        }

        static byte LandKind(float x, float z)
        {
            if (Mathf.Abs(x) > 985 || Mathf.Abs(z) > 985) return 0;
            float wx = (Fbm(x, z, 1 / 260f, 3, 1) - .5f) * 120 + (Fbm(x, z, 1 / 90f, 3, 2) - .5f) * 85 + (Noise(x / 40 + 40, z / 40) - .5f) * 30;
            float wz = (Fbm(x, z, 1 / 260f, 3, 3) - .5f) * 120 + (Fbm(x, z, 1 / 90f, 3, 4) - .5f) * 85 + (Noise(x / 40, z / 40 + 40) - .5f) * 30;
            float px = x + wx, pz = z + wz;
            byte l = (byte)(Inside(Continent, px, pz) || Inside(VolcanicIsland, px, pz) ? 1 : 0);
            if (l == 1)
                foreach (var b in Harbours)
                {
                    float qx = (px - b.x) / b.z, qz = (pz - b.y) / b.w;
                    if (Mathf.Sqrt(qx * qx + qz * qz) < 1 + .4f * (Noise(px / 28 + b.x * .01f, pz / 28) - .5f)) return 0;
                }
            if (l == 0) for (int n = 0; n < Islands.Length; n++) if (IsleQ(n, x, z, out _) < 1) return 2;
            return l;
        }

        static bool Inside(Vector2[] poly, float x, float z)
        {
            bool inside = false;
            for (int a = 0, b = poly.Length - 1; a < poly.Length; b = a++)
                if ((poly[a].y > z) != (poly[b].y > z) && x < (poly[b].x - poly[a].x) * (z - poly[a].y) / (poly[b].y - poly[a].y) + poly[a].x) inside = !inside;
            return inside;
        }

        /// <summary>Normalised distance into island n: 0 on its spine, 1 on its (ragged) shore, more than 1 at sea.</summary>
        static float IsleQ(int n, float x, float z, out float t)
        {
            var s = Islands[n]; float r = s[4]; t = 0;
            if (x < Mathf.Min(s[0], s[2]) - 2 * r || x > Mathf.Max(s[0], s[2]) + 2 * r || z < Mathf.Min(s[1], s[3]) - 2 * r || z > Mathf.Max(s[1], s[3]) + 2 * r) return 9;
            float f = 1 / (r * 1.1f);
            float wx = x + (Noise(x * f + n * 3.7f, z * f + n * 1.3f) - .5f) * r * .9f, wz = z + (Noise(x * f + n * 5.1f + 40, z * f + n * 2.9f) - .5f) * r * .9f;
            float q = SegmentDistance(P(wx, wz), P(s[0], s[1]), P(s[2], s[3]), out t) / r;
            q /= 1 + .3f * (Noise(wx / (r * .5f) + n * 7.3f, wz / (r * .5f)) - .5f); // ragged shore
            if (s[6] == 4) // crescent: a lagoon bitten out of one side
            {
                Vector2 a = P(s[0], s[1]), b = P(s[2], s[3]), dir = (b - a).sqrMagnitude > 1 ? (b - a).normalized : Vector2.right;
                var bite = (a + b) / 2 + new Vector2(-dir.y, dir.x) * r * .6f;
                q = Mathf.Max(q, 1.6f - .6f * Vector2.Distance(P(wx, wz), bite) / (r * .72f));
            }
            return q;
        }

        static float IslandRelief(float x, float z, out float cliff)
        {
            float best = 0; cliff = 0;
            for (int n = 0; n < Islands.Length; n++)
            {
                float q = IsleQ(n, x, z, out float t); if (q >= 1) continue;
                var s = Islands[n]; float hh = s[5], r = s[4], v;
                switch ((int)s[6])
                {
                    case 0: v = hh * Mathf.Pow(1 - q, 1.2f) * (.7f + .6f * Ridged(x, z, 1 / (r * .9f), 3, 50 + n)) * (.75f + .5f * Noise(t * 2.5f + n, .5f)); break;
                    case 1: v = hh * S(1, .62f, q) * (.92f + .16f * Fbm(x, z, 1 / 40f, 2, 50 + n)); break;
                    case 2: v = hh * (1 - q * q) * (.6f + .8f * Fbm(x, z, 1 / 50f, 2, 50 + n)); break;
                    case 3:
                        float ha = Mathf.Exp(-Sq(Vector2.Distance(P(x, z), P(s[0], s[1])) / (.75f * r))), hb = .8f * Mathf.Exp(-Sq(Vector2.Distance(P(x, z), P(s[2], s[3])) / (.65f * r)));
                        v = hh * Mathf.Max(ha, hb) * (1 - q * q * q) + 3 * (1 - q); break;
                    default: v = hh * Mathf.Pow(1 - q, .9f) * (.8f + .4f * Ridged(x, z, 1 / (r * .9f), 3, 50 + n)); break;
                }
                if (v > best) { best = v; cliff = IslandCliffs[(int)s[6]]; }
            }
            return best;
        }

        /// <summary>Chamfer distance (metres) from every cell to the nearest land (target true) or sea (target false) cell.</summary>
        static float[] Distance(byte[] kinds, bool target)
        {
            float D1 = Cell, D2 = Cell * 1.41421356f;
            var d = new float[Res * Res];
            for (int k = 0; k < d.Length; k++) d[k] = (kinds[k] > 0) == target ? 0 : 1e9f;
            for (int j = 0; j < Res; j++)
            for (int i = 0; i < Res; i++)
            {
                int k = j * Res + i; float v = d[k]; if (v == 0) continue;
                if (i > 0) v = Mathf.Min(v, d[k - 1] + D1);
                if (j > 0) { v = Mathf.Min(v, d[k - Res] + D1); if (i > 0) v = Mathf.Min(v, d[k - Res - 1] + D2); if (i < Res - 1) v = Mathf.Min(v, d[k - Res + 1] + D2); }
                d[k] = v;
            }
            for (int j = Res - 1; j >= 0; j--)
            for (int i = Res - 1; i >= 0; i--)
            {
                int k = j * Res + i; float v = d[k]; if (v == 0) continue;
                if (i < Res - 1) v = Mathf.Min(v, d[k + 1] + D1);
                if (j < Res - 1) { v = Mathf.Min(v, d[k + Res] + D1); if (i < Res - 1) v = Mathf.Min(v, d[k + Res + 1] + D2); if (i > 0) v = Mathf.Min(v, d[k + Res - 1] + D2); }
                d[k] = v;
            }
            return d;
        }

        /// <summary>0 = beach coast, 1 = cliff coast. Headlands and peninsulas turn rocky, bays sandy; cliff height varies along the shore.</summary>
        static float Cliffiness(float x, float z, int k, River[] rivers)
        {
            float c = .12f + .4f * Fbm(x, z, 1 / 220f, 2, 71) + (.5f - landFrac[k]) * 2.4f;
            c = Mathf.Max(c, .85f * S(-760, -840, x) * S(-560, -460, z) * S(560, 460, z) * S(.35f, .55f, Noise(z / 150 + 17, 3.3f))); // rocky west coastline, broken by coves
            c = Mathf.Max(c, .75f * S(760, 830, z) * S(-620, -540, x) * S(380, 300, x));    // Frozen Peaks meet the sea
            c = Mathf.Max(c, .8f * S(-640, -740, x) * S(560, 660, z));                      // north-west mountains
            c = Mathf.Max(c, .7f * S(260, 200, Vector2.Distance(P(x, z), VolcanoPeak)));   // volcanic island
            if (kind != null && kind[k] == 2) { IslandRelief(x, z, out float ic); c = Mathf.Max(c * .6f, ic); }
            // beaches: harbours, river mouths, coastal plains and the grassland shore
            foreach (var b in Harbours) { float r = Mathf.Max(b.z, b.w) * 1.4f; c *= S(r, r * 1.9f, Vector2.Distance(P(x, z), P(b.x, b.y))); }
            foreach (var river in rivers) if (river.joins < 0) c *= S(60, 120, Vector2.Distance(P(x, z), river.path[river.path.Length - 1]));
            c *= 1 - .75f * Region(x, z, -560, -610, 260, 200) - .5f * Region(x, z, 230, -560, 220, 140);
            return Mathf.Clamp01(c);
        }

        static float LandHeight(float x, float z, int k, float d, River[] rivers)
        {
            float c = Cliffiness(x, z, k, rivers), cs = S(.3f, .75f, c);
            float cliffH = (7 + 34 * Fbm(x, z, 1 / 140f, 3, 77)) * cs;
            float shore = .25f + Mathf.Min(d, 45) * .045f;
            if (kind[k] == 2) return shore + .5f * cliffH * S(0, 3 + cliffH * .3f, d) + IslandRelief(x, z, out _);
            // Inland relief is only trimmed where it would rise faster than the coast allows: a varying cliff, then a slope that
            // steepens inland (gentle behind beaches, steep behind rocky coasts). Relief that already fits is left untouched.
            float ks = Mathf.Lerp(.2f, .85f, cs) * (.7f + .6f * Fbm(x, z, 1 / 170f, 2, 83));
            float limit = shore + cliffH * S(0, 3 + cliffH * .6f, d) + Mathf.Max(0, d - 18 * (1 - cs)) * ks + Sq(Mathf.Max(0, d - 40)) * .006f; // beaches keep a flat strip
            return SmoothMin(shore + Inland(x, z, d), limit, Mathf.Lerp(1.5f, 18, S(0, 90, d)));
        }

        static float SeaDepth(float d, float c, float x, float z) =>
            Mathf.Min(.5f + d * Mathf.Lerp(.035f, .22f, S(.3f, .75f, c)), 38 + 14 * Fbm(x, z, 1 / 300f, 2, 79));

        // ================================================================ inland relief
        static float Inland(float x, float z, float d)
        {
            float L = 2 + .032f * Mathf.Min(d, 700) + 22 * (Fbm(x, z, 1 / 520f, 3, 5) - .5f); // land rises gently away from the sea, in broad swells
            float amp = 16;
            amp = Mathf.Lerp(amp, 32, Region(x, z, -380, 250, 300, 260));  // temperate forest hills
            amp = Mathf.Lerp(amp, 30, Region(x, z, 330, 250, 220, 230));   // deep forest hills
            amp = Mathf.Lerp(amp, 9, Region(x, z, 200, -150, 320, 220));   // open grassland: low rolling swells
            amp = Mathf.Lerp(amp, 7, Region(x, z, -160, -80, 170, 170));   // main river valley
            amp = Mathf.Lerp(amp, 5, Region(x, z, -560, -610, 260, 200));  // coastal plains
            amp = Mathf.Lerp(amp, 8, Region(x, z, 0, 0, 180, 180));        // camp surroundings
            float hills = amp * (Fbm(x, z, 1 / 210f, 4, 7) - .35f);

            float plateau = 0;
            foreach (var q in Plateaus)
            {
                float dx = (x - q[0]) / q[2], dz = (z - q[1]) / q[3], e = Mathf.Sqrt(dx * dx + dz * dz) + (Noise(x / 120 + q[0] * .01f, z / 120) - .5f) * .35f;
                plateau = Mathf.Max(plateau, q[4] * S(1.15f, .25f, e) * (.8f + .4f * Fbm(x, z, 1 / 150f, 3, 21)));
            }
            float m = Mountains(x, z);
            foreach (var cone in Cones)
            {
                float dv = Vector2.Distance(P(x, z), P(cone[0], cone[1])); if (dv >= cone[3]) continue;
                float v = cone[2] * Mathf.Pow(1 - Mathf.Max(dv, cone[4] * .7f) / cone[3], 1.4f) * (.92f + .16f * Ridged(x, z, 1 / 70f, 3, 31));
                float rim = cone[2] * Mathf.Pow(1 - cone[4] / cone[3], 1.4f);
                m = SoftMax(m, v, 12);
                if (dv < cone[4]) m = Mathf.Min(m, rim - cone[2] * .18f * (1 - dv * dv / (cone[4] * cone[4]))); // crater
            }
            float R = Mathf.Max(L + hills * (1 - S(20, 120, m)), 1.5f) + SoftMax(plateau, m, 20);
            float marsh = .9f + 1.4f * Fbm(x, z, 1 / 120f, 3, 47) - 2.1f * S(.58f, .7f, Noise(x / 45 + 300, z / 45 + 300)); // pools dip below sea level and fill
            return Mathf.Lerp(R, marsh, Region(x, z, 220, -500, 210, 150));
        }

        static float Region(float x, float z, float cx, float cz, float rx, float rz)
        {
            float dx = (x - cx) / rx, dz = (z - cz) / rz;
            float q = Mathf.Sqrt(dx * dx + dz * dz) + (Noise(x / 90 + 500, z / 90 + 500) - .5f) * .3f;
            return 1 - S(.6f, 1, q);
        }

        struct Seg { public Vector2 a, b; public float ha, hb, wa, wb, x0, x1, z0, z1; public bool crest; }
        static Seg MakeSeg(Vector4 a, Vector4 b, bool crest)
        {
            float reach = Mathf.Max(a.w, b.w) * (crest ? 2.2f : 1);
            return new Seg { a = P(a.x, a.y), b = P(b.x, b.y), ha = a.z, hb = b.z, wa = a.w, wb = b.w, crest = crest,
                x0 = Mathf.Min(a.x, b.x) - reach, x1 = Mathf.Max(a.x, b.x) + reach, z0 = Mathf.Min(a.y, b.y) - reach, z1 = Mathf.Max(a.y, b.y) + reach };
        }

        /// <summary>Crest segments plus side spurs grown off ranges every ~100 m (alternating sides, bent halfway) so ranges read as
        /// interconnected ridges with valleys between, not as single walls.</summary>
        static void BuildRidges()
        {
            ridges = new List<Seg>(); uint rng = 2024;
            foreach (var (spurs, crest) in Ranges)
            {
                float total = 0;
                for (int s = 0; s < crest.Length - 1; s++) { ridges.Add(MakeSeg(crest[s], crest[s + 1], true)); total += Vector2.Distance(crest[s], crest[s + 1]); }
                if (!spurs) continue;
                for (float at = 35 + Rand(ref rng) * 30; at < total - 25; at += 85 + Rand(ref rng) * 40)
                {
                    var c = CrestAt(crest, at, out var tangent); var normal = new Vector2(-tangent.y, tangent.x);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        if (Rand(ref rng) < .18f) continue;
                        float ang = (Rand(ref rng) - .5f) * 100 * Mathf.Deg2Rad, len = c.w * (1.3f + Rand(ref rng) * .9f), h0 = c.z * (.36f + Rand(ref rng) * .16f); // stands on the crest's broad base
                        var dir = Turn(normal * side, ang);
                        var a = P(c.x, c.y); var b = a + dir * len;
                        var mid = a + dir * len * .5f + new Vector2(-dir.y, dir.x) * (Rand(ref rng) - .5f) * len * .4f;
                        ridges.Add(MakeSeg(C(a.x, a.y, h0, c.w * .56f), C(mid.x, mid.y, h0 * .6f, c.w * .46f), false));
                        ridges.Add(MakeSeg(C(mid.x, mid.y, h0 * .6f, c.w * .46f), C(b.x, b.y, 0, c.w * .34f), false));
                        if (Rand(ref rng) < .6f) // a side branch off the spur
                        {
                            var twig = mid + Turn(dir, (Rand(ref rng) < .5f ? -1 : 1) * (35 + Rand(ref rng) * 25) * Mathf.Deg2Rad) * len * (.35f + Rand(ref rng) * .25f);
                            ridges.Add(MakeSeg(C(mid.x, mid.y, h0 * .55f, c.w * .38f), C(twig.x, twig.y, 0, c.w * .28f), false));
                        }
                    }
                }
            }
        }

        static Vector2 Turn(Vector2 v, float a) => new Vector2(v.x * Mathf.Cos(a) - v.y * Mathf.Sin(a), v.x * Mathf.Sin(a) + v.y * Mathf.Cos(a));

        static Vector4 CrestAt(Vector4[] crest, float at, out Vector2 tangent)
        {
            for (int s = 0; s < crest.Length - 1; s++)
            {
                float len = Vector2.Distance(crest[s], crest[s + 1]);
                if (at <= len || s == crest.Length - 2) { tangent = ((Vector2)crest[s + 1] - (Vector2)crest[s]).normalized; return Vector4.Lerp(crest[s], crest[s + 1], Mathf.Clamp01(at / len)); }
                at -= len;
            }
            tangent = Vector2.right; return crest[0];
        }

        static float Mountains(float x, float z)
        {
            float px = x + (Fbm(x, z, 1 / 180f, 2, 61) - .5f) * 70, pz = z + (Fbm(x, z, 1 / 180f, 2, 62) - .5f) * 70; // irregular crest lines
            var p = P(px, pz); float crest = 0, skirt = 0;
            foreach (var s in ridges)
            {
                if (px < s.x0 || px > s.x1 || pz < s.z0 || pz > s.z1) continue;
                float d = SegmentDistance(p, s.a, s.b, out float t), w = Mathf.Lerp(s.wa, s.wb, t);
                if (d >= w * (s.crest ? 2.2f : 1)) continue;
                var c = Vector2.Lerp(s.a, s.b, t);
                float hh = Mathf.Lerp(s.ha, s.hb, t) * (.7f + .55f * Noise(c.x / 75 + 11, c.y / 75 + 3)); // individual peaks and saddles along the crest
                if (d < w) crest = SoftMax(crest, hh * (s.crest ? .58f : 1) * Bell(d / w), 10);
                if (s.crest) skirt = SoftMax(skirt, .42f * hh * Bell(d / (2.2f * w)), 10); // broad base under the crest: concave flanks and foothills
            }
            float m = crest + skirt;
            return m * (.66f + .72f * Ridged(px, pz, 1 / 150f, 4, 9)); // sub-ridges, gullies and secondary summits
        }

        static void CarvePasses(float[] h)
        {
            foreach (var route in Passes)
                Parallel.For(0, Res, j =>
                {
                    float z = X(j);
                    for (int i = 0; i < Res; i++)
                    {
                        float x = X(i), best = float.MaxValue, floor = 0;
                        for (int s = 0; s < route.Length - 1; s++)
                        {
                            float d = SegmentDistance(P(x, z), P(route[s].x, route[s].y), P(route[s + 1].x, route[s + 1].y), out float t);
                            if (d < best) { best = d; floor = Mathf.Lerp(route[s].z, route[s + 1].z, t); }
                        }
                        float e = Mathf.Max(0, best - PassWidth), target = floor + e * .35f + e * e * .0015f; // V-shaped saddle
                        int k = j * Res + i; if (target < h[k]) h[k] -= (h[k] - target) * (1 - S(30, 190, e)); // fades out: no crease where it meets the slopes
                    }
                });
        }

        static void FlattenSettlements(float[] h, float[] blur)
        {
            foreach (var s in Settlements)
            {
                float centre = blur[Index(s.x, s.y)];
                ForCells(s.x, s.y, s.z, (k, d) => { if (h[k] > .5f) h[k] = Mathf.Lerp(h[k], Mathf.Max(.8f, Mathf.Lerp(blur[k], centre, .6f)), S(s.z, s.z * .5f, d)); });
            }
        }

        /// <summary>The gameplay camp stands on the world terrain: level at the camp's own height (spawns, props and the
        /// player arrive at y ~ 0), easing into the natural lie of the land over ~190 m with no edge.</summary>
        static void SettleCamp(float[] h, float[] blur, Vector3 o)
        {
            float target = o.y - SeaY;
            ForCells(o.x, o.z, 200, (k, d) =>
            {
                float soft = 1 - S(55, 190, d), hard = 1 - S(22, 60, d);
                float v = Mathf.Lerp(h[k], target + (blur[k] - target) * .3f, soft);
                h[k] = Mathf.Lerp(v, target, hard);
            });
        }

        // ================================================================ erosion
        /// <summary>Droplet hydraulic erosion on an n x n copy of the heightmap; the height change is upsampled back.
        /// Deterministic: one thread, own RNG. Heights are normalised by 400 m so the classic droplet constants apply.</summary>
        static void Erode(float[] h, int n, int droplets, int radius, uint seed)
        {
            const float Scale = 400, Inertia = .05f, Capacity = 4, MinCapacity = .01f, ErodeSpeed = .3f, DepositSpeed = .3f, Evaporate = .015f, Gravity = 4;
            const int Life = 70;
            int step = (Res - 1) / (n - 1);
            var g = new float[n * n];
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) g[j * n + i] = h[j * step * Res + i * step] / Scale;
            var before = (float[])g.Clone();
            var bx = new List<int>(); var bw = new List<float>(); float wsum = 0;
            for (int dy = -radius; dy <= radius; dy++) for (int dx = -radius; dx <= radius; dx++)
            {
                float dist = Mathf.Sqrt(dx * dx + dy * dy); if (dist > radius) continue;
                bx.Add(dy * n + dx); bw.Add(1 - dist / (radius + 1)); wsum += 1 - dist / (radius + 1);
            }
            for (int b = 0; b < bw.Count; b++) bw[b] /= wsum;
            var offs = bx.ToArray(); var wts = bw.ToArray();
            uint s = seed;
            for (int it = 0; it < droplets; it++)
            {
                float px = radius + 1 + Rand(ref s) * (n - 2 * radius - 3), py = radius + 1 + Rand(ref s) * (n - 2 * radius - 3);
                if (g[(int)py * n + (int)px] * Scale < 1.5f) continue; // land only
                float dx = 0, dy = 0, speed = 1, water = 1, sediment = 0;
                for (int life = 0; life < Life; life++)
                {
                    int nx = (int)px, ny = (int)py, k = ny * n + nx; float ox = px - nx, oy = py - ny;
                    float h00 = g[k], h10 = g[k + 1], h01 = g[k + n], h11 = g[k + n + 1];
                    float gx = (h10 - h00) * (1 - oy) + (h11 - h01) * oy, gy = (h01 - h00) * (1 - ox) + (h11 - h10) * ox;
                    float hOld = h00 * (1 - ox) * (1 - oy) + h10 * ox * (1 - oy) + h01 * (1 - ox) * oy + h11 * ox * oy;
                    dx = dx * Inertia - gx * (1 - Inertia); dy = dy * Inertia - gy * (1 - Inertia);
                    float len = Mathf.Sqrt(dx * dx + dy * dy); if (len < 1e-7f) break;
                    dx /= len; dy /= len; px += dx; py += dy;
                    if (px < radius + 1 || py < radius + 1 || px >= n - radius - 2 || py >= n - radius - 2) break;
                    int mx = (int)px, my = (int)py, m = my * n + mx; float ux = px - mx, uy = py - my;
                    float hNew = g[m] * (1 - ux) * (1 - uy) + g[m + 1] * ux * (1 - uy) + g[m + n] * (1 - ux) * uy + g[m + n + 1] * ux * uy;
                    if (hNew * Scale < 0) break; // reached the sea: the load is lost offshore
                    float dh = hNew - hOld, cap = Mathf.Max(-dh * speed * water * Capacity, MinCapacity);
                    if (sediment > cap || dh > 0)
                    {
                        float dep = dh > 0 ? Mathf.Min(dh, sediment) : (sediment - cap) * DepositSpeed;
                        sediment -= dep;
                        g[k] += dep * (1 - ox) * (1 - oy); g[k + 1] += dep * ox * (1 - oy); g[k + n] += dep * (1 - ox) * oy; g[k + n + 1] += dep * ox * oy;
                    }
                    else
                    {
                        float er = Mathf.Min((cap - sediment) * ErodeSpeed, -dh);
                        for (int b = 0; b < offs.Length; b++) g[k + offs[b]] -= er * wts[b];
                        sediment += er;
                    }
                    speed = Mathf.Sqrt(Mathf.Max(0, speed * speed - dh * Gravity));
                    water *= 1 - Evaporate;
                }
            }
            Parallel.For(0, Res, j =>
            {
                float fy = j / (float)step; int gy = Mathf.Min((int)fy, n - 2); float v = fy - gy;
                for (int i = 0; i < Res; i++)
                {
                    float fx = i / (float)step; int gx = Mathf.Min((int)fx, n - 2); float u = fx - gx; int a = gy * n + gx;
                    float delta = Mathf.Lerp(Mathf.Lerp(g[a] - before[a], g[a + 1] - before[a + 1], u), Mathf.Lerp(g[a + n] - before[a + n], g[a + n + 1] - before[a + n + 1], u), v) * Scale;
                    int k = j * Res + i; float was = h[k]; h[k] += delta;
                    if (was > .3f && h[k] < .3f) h[k] = Mathf.Min(was, .3f); // erosion never opens inland seas
                }
            });
        }

        /// <summary>Thermal relaxation: slopes steeper than talusDeg shed material downhill, so no face stays a vertical wall.</summary>
        static void Thermal(float[] h, int iterations, float talusDeg)
        {
            float t1 = Mathf.Tan(talusDeg * Mathf.Deg2Rad) * Cell, t2 = t1 * 1.41421356f;
            int[] off = { -1, 1, -Res, Res, -Res - 1, -Res + 1, Res - 1, Res + 1 };
            float[] tal = { t1, t1, t1, t1, t2, t2, t2, t2 };
            var a = h; var b = (float[])h.Clone();
            for (int it = 0; it < iterations; it++)
            {
                var src = a; var dst = b;
                Parallel.For(1, Res - 1, j =>
                {
                    for (int i = 1; i < Res - 1; i++)
                    {
                        int k = j * Res + i; float v = src[k], flow = 0;
                        for (int o = 0; o < 8; o++)
                        {
                            float diff = src[k + off[o]] - v;
                            if (diff > tal[o]) flow += diff - tal[o]; else if (-diff > tal[o]) flow -= -diff - tal[o];
                        }
                        dst[k] = v + flow * .1f;
                    }
                });
                a = dst; b = src;
            }
            if (a != h) System.Array.Copy(a, h, h.Length);
        }

        // ================================================================ rivers and lakes
        const float Step = 2;

        static void MarchRivers(River[] rivers, Lake[] lakes, float[] pre)
        {
            foreach (var r in rivers)
            {
                r.levels = new List<float>(); r.wet = new List<bool>();
                float join = float.MinValue;
                if (r.joins >= 0)
                {
                    var main = rivers[r.joins]; var end = r.pts[r.pts.Count - 1]; float best = float.MaxValue;
                    for (int n = 0; n < main.pts.Count; n++) { float d = (main.pts[n] - end).sqrMagnitude; if (d < best) { best = d; join = main.levels[n]; } }
                }
                float level = float.MaxValue;
                for (int n = 0; n < r.pts.Count; n++)
                {
                    var p = r.pts[n]; float ground = Sample(pre, p.x, p.y);
                    var lake = LakeAt(lakes, p);
                    if (lake != null)
                    {
                        if (float.IsNaN(lake.level)) lake.level = Mathf.Max(.6f, Mathf.Min(level == float.MaxValue ? ground - 1 : level, RimLevel(pre, lake)));
                        level = Mathf.Min(level, lake.level);
                    }
                    else level = Mathf.Min(level == float.MaxValue ? ground - 1 : level - .002f * Step, ground - 1); // never flows uphill
                    level = Mathf.Max(level, Mathf.Max(join, .45f));
                    r.levels.Add(level);
                    r.wet.Add(ground > -.8f && (lake == null || Q(lake, p) > .97f));
                }
            }
            foreach (var lake in lakes) if (float.IsNaN(lake.level)) lake.level = RimLevel(pre, lake);
        }

        /// <summary>Evenly spaced points along the control path, with meanders that grow where the land is low and flat and fade at source and mouth.</summary>
        static List<Vector2> Resample(Vector2[] path, int seed, float[] h)
        {
            var dense = new List<Vector2>();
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
                float dist = n * Step, flat = 1 - S(30, 130, Sample(h, even[n].x, even[n].y));
                float amp = (5 + 26 * flat) * S(0, 90, dist) * S(0, 90, total - dist);
                float m = (Noise(dist / 240 + seed * .7f, 1.3f) - .5f) * 3 * amp // broad sweeping bends
                        + (Noise(dist / 95 + seed, 7.5f) - .5f) * 2 * amp + (Noise(dist / 38 + seed * 2.3f, 3.1f) - .5f) * .6f * amp;
                bent.Add(even[n] + side * m);
            }
            return Uniform(bent);
        }

        static List<Vector2> Uniform(List<Vector2> line)
        {
            var pts = new List<Vector2> { line[0] }; float carry = 0;
            for (int n = 1; n < line.Count; n++)
            {
                var a = line[n - 1]; var b = line[n]; float len = (b - a).magnitude, at = Step - carry;
                while (at <= len) { pts.Add(Vector2.Lerp(a, b, at / len)); at += Step; }
                carry = len - (at - Step);
            }
            return pts;
        }

        /// <summary>For each cell, the nearest seed point (vector chamfer propagation; exact distance to the propagated seed).</summary>
        static int[] NearestSeed(List<Vector2> seeds)
        {
            var near = new int[Res * Res]; var dist = new float[Res * Res];
            for (int k = 0; k < near.Length; k++) { near[k] = -1; dist[k] = float.MaxValue; }
            for (int s = 0; s < seeds.Count; s++)
            {
                int k = Index(seeds[s].x, seeds[s].y); float d = (P(X(k % Res), X(k / Res)) - seeds[s]).sqrMagnitude;
                if (d < dist[k]) { dist[k] = d; near[k] = s; }
            }
            int[] fwd = { -1, -Res - 1, -Res, -Res + 1 }, bwd = { 1, Res + 1, Res, Res - 1 };
            for (int pass = 0; pass < 2; pass++)
            {
                var off = pass == 0 ? fwd : bwd;
                for (int jj = 0; jj < Res; jj++)
                {
                    int j = pass == 0 ? jj : Res - 1 - jj;
                    for (int ii = 0; ii < Res; ii++)
                    {
                        int i = pass == 0 ? ii : Res - 1 - ii, k = j * Res + i; var cell = P(X(i), X(j));
                        foreach (var o in off)
                        {
                            int m = k + o; if (m < 0 || m >= near.Length || near[m] < 0) continue;
                            int mi = m % Res; if (Mathf.Abs(mi - i) > 1) continue;
                            float d = (cell - seeds[near[m]]).sqrMagnitude;
                            if (d < dist[k]) { dist[k] = d; near[k] = near[m]; }
                        }
                    }
                }
            }
            return near;
        }

        static void RiverSeeds(River[] rivers, out List<Vector2> pos, out List<float> level, out List<float> width, out List<float> depth)
        {
            pos = new List<Vector2>(); level = new List<float>(); width = new List<float>(); depth = new List<float>();
            foreach (var r in rivers)
                for (int n = 0; n < r.pts.Count; n++)
                {
                    if (!r.wet[n]) continue; // points out at sea or inside a lake shape nothing (else a mouth would carve the far shore)
                    float t = n / (float)(r.pts.Count - 1);
                    pos.Add(r.pts[n]); level.Add(r.levels[n]); width.Add(Mathf.Lerp(r.w0, r.w1, t)); depth.Add(Mathf.Lerp(1.1f, 1.8f, t));
                }
        }

        /// <summary>Broad valleys along every river before erosion: a floor at the river's level widening into V-shaped sides, so rivers sit in real valleys.</summary>
        static void CarveValleys(float[] h, River[] rivers)
        {
            RiverSeeds(rivers, out var pos, out var level, out var width, out var depth);
            var near = NearestSeed(pos);
            Parallel.For(0, Res, j =>
            {
                for (int i = 0; i < Res; i++)
                {
                    int k = j * Res + i, s = near[k]; if (s < 0) continue;
                    float d = Vector2.Distance(P(X(i), X(j)), pos[s]), e = Mathf.Max(0, d - (width[s] + 12));
                    float reach = Mathf.Lerp(60, 210, S(0, .4f, (depth[s] - 1.1f) / .7f)); // headwaters cut narrow ravines, lower reaches broad valleys
                    float target = level[s] + .5f + e * .1f + e * e * .0018f; // floor, then sides up to ~30 degrees
                    if (target < h[k]) h[k] -= (h[k] - target) * (1 - S(reach * .2f, reach, e)); // the cut fades out, so slopes beyond the reach keep their height
                }
            });
        }

        /// <summary>The river channel itself, after erosion, at the final monotonic water levels; also records each cell's distance past the bank.</summary>
        static void CarveChannels(float[] h, float[] edge, River[] rivers)
        {
            RiverSeeds(rivers, out var pos, out var level, out var width, out var depth);
            var near = NearestSeed(pos);
            Parallel.For(0, Res, j =>
            {
                for (int i = 0; i < Res; i++)
                {
                    int k = j * Res + i, s = near[k]; if (s < 0) continue;
                    float d = Vector2.Distance(P(X(i), X(j)), pos[s]), w = width[s], bank = d - w;
                    edge[k] = bank; if (bank > 45) continue;
                    float v = bank < 0 ? level[s] - depth[s] * (1 - d * d / (w * w)) : level[s] + .2f + bank * .16f + Sq(Mathf.Max(0, bank - 5)) * .03f + Sq(Mathf.Max(0, bank - 15)) * .25f;
                    h[k] = SmoothMin(h[k], v, 1);
                }
            });
        }

        /// <summary>Basin below the water line; on the downhill side a low natural dam (sloping away) holds the lake, so it sits in
        /// the land instead of in a pit cut into the slope. The outflow channel is carved through the dam afterwards.</summary>
        static void CarveLake(float[] h, float[] lakeQ, Lake lake)
        {
            float rr = Mathf.Min(lake.rx, lake.rz);
            ForCells(lake.c.x, lake.c.y, Mathf.Max(lake.rx, lake.rz) + 170, (k, d) =>
            {
                float q = Q(lake, P(X(k % Res), X(k / Res))), e = Mathf.Max(0, (q - 1) * rr);
                float v = q < 1 ? lake.level - .4f - lake.depth * (1 - q * q) : lake.level - .4f + e * .2f + Sq(Mathf.Max(0, e - 8)) * .004f;
                if (q < 1) h[k] = SmoothMin(h[k], v, 1.5f);
                else if (v < h[k]) h[k] -= (h[k] - v) * (1 - S(15, 130, e)); // shore slopes fade into the surrounding land
                float dam = lake.level + .35f - e * .04f - Sq(Mathf.Max(0, e - 10)) * .004f;
                if (q >= 1 && dam > h[k]) h[k] = -SmoothMin(-h[k], -dam, 1.5f);
                if (q < lakeQ[k]) lakeQ[k] = q;
            });
        }

        static Lake LakeAt(Lake[] lakes, Vector2 p) { foreach (var l in lakes) if (Q(l, p) < 1) return l; return null; }
        static float Q(Lake l, Vector2 p)
        {
            float dx = (p.x - l.c.x) / l.rx, dz = (p.y - l.c.y) / l.rz;
            return Mathf.Sqrt(dx * dx + dz * dz) + (Noise(p.x / 30 + l.c.x * .01f, p.y / 30 + l.c.y * .01f) - .5f) * .4f; // irregular shoreline
        }
        /// <summary>Water level from the surrounding ground: just under the lowest point of the shore, where the lake spills out.</summary>
        static float RimLevel(float[] pre, Lake l)
        {
            var rim = new float[64];
            for (int a = 0; a < 64; a++) { float t = a / 64f * Mathf.PI * 2; rim[a] = Sample(pre, l.c.x + Mathf.Cos(t) * l.rx * 1.15f, l.c.y + Mathf.Sin(t) * l.rz * 1.15f); }
            System.Array.Sort(rim);
            return rim[0] - .3f;
        }

        // ================================================================ terrain asset
        static TerrainData BuildTerrainData(float[] h, float[] toSea, float[] riverEdge, float[] lakeQ, River[] rivers, bool overwrite, out float[,,] splat)
        {
            if (overwrite && File.Exists(DataPath)) AssetDatabase.DeleteAsset(DataPath);
            var layers = new TerrainLayer[Layers.Length];
            for (int l = 0; l < Layers.Length; l++) layers[l] = Layer(l);
            var data = new TerrainData { heightmapResolution = Res };
            data.size = new Vector3(2 * Half, Range, 2 * Half);
            data.alphamapResolution = SplatRes; data.baseMapResolution = 1024;
            data.terrainLayers = layers;
            AssetDatabase.CreateAsset(data, DataPath);

            var heights = new float[Res, Res];
            for (int j = 0; j < Res; j++) for (int i = 0; i < Res; i++) heights[j, i] = Mathf.Clamp01((h[j * Res + i] + Floor) / Range);
            data.SetHeights(0, 0, heights);

            var alpha = new float[SplatRes, SplatRes, Layers.Length];
            Parallel.For(0, SplatRes, j =>
            {
                var w = new float[Layers.Length];
                for (int i = 0; i < SplatRes; i++)
                {
                    float x = -Half + (i + .5f) / SplatRes * 2 * Half, z = -Half + (j + .5f) / SplatRes * 2 * Half;
                    Paint(w, x, z, h, toSea, riverEdge, lakeQ, rivers);
                    for (int l = 0; l < w.Length; l++) alpha[j, i, l] = w[l];
                }
            });
            splat = alpha;
            data.SetAlphamaps(0, 0, alpha);
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets(); // persist the splat sub-assets before the material references them
            return data;
        }

        static void Paint(float[] w, float x, float z, float[] h, float[] toSea, float[] riverEdge, float[] lakeQ, River[] rivers)
        {
            float height = Sample(h, x, z);
            float gx = (Sample(h, x + 2 * Cell, z) - Sample(h, x - 2 * Cell, z)) / (4 * Cell), gz = (Sample(h, x, z + 2 * Cell) - Sample(h, x, z - 2 * Cell)) / (4 * Cell);
            float slope = Mathf.Atan(Mathf.Sqrt(gx * gx + gz * gz)) * Mathf.Rad2Deg;
            int k = Index(x, z); float n = Noise(x / 40 + 900, z / 40 + 900) - .5f;

            float wx = x + (Noise(x / 140 + 50, z / 140) - .5f) * 120, wz = z + (Noise(x / 140, z / 140 + 50) - .5f) * 120;
            for (int l = 0; l < w.Length; l++) w[l] = 0;
            foreach (var (layer, at) in BaseBiomes)
                foreach (var c in at) { float d = Vector2.Distance(P(wx, wz), P(c.x, c.y)) / c.z; w[layer] = Mathf.Max(w[layer], Mathf.Exp(-d * d)); }
            float sum = .0001f;
            for (int l = 0; l < w.Length; l++) { w[l] = w[l] * w[l] * w[l]; sum += w[l]; }
            w[Grass] += .002f; sum += .002f;
            for (int l = 0; l < w.Length; l++) w[l] /= sum;

            float volcanic = w[Volcanic]; // the volcano stays scorched rock up to the rim
            Blend(w, Highland, .8f * S(80, 125, height + n * 40) * (1 - volcanic));
            Blend(w, Mountain, S(135, 185, height + n * 45) * (1 - volcanic));
            Blend(w, Cliff, S(33, 45, slope + n * 8));
            Blend(w, Snow, S(180, 225, height + n * 40) * (1 - S(40, 52, slope)));
            float beach = (1 - S(5, 18, toSea[k] + n * 8)) * (1 - S(2.5f, 5.5f, height)) * (1 - S(.3f, .75f, kind != null && kind[k] > 0 ? Cliffiness(x, z, k, rivers) : 0));
            Blend(w, Sand, height < 0 ? 1 : beach);
            Blend(w, Riverbed, Mathf.Max(1 - S(-.5f, 2, riverEdge[k]), 1 - S(1, 1.08f, lakeQ[k])));
        }

        static void Blend(float[] w, int layer, float f)
        {
            if (f <= 0) return;
            for (int l = 0; l < w.Length; l++) w[l] *= 1 - f;
            w[layer] += f;
        }

        static TerrainLayer Layer(int l)
        {
            string file = Layers[l].name.Replace(" ", "");
            string texPath = Folder + "/Layers/" + file + ".png", layerPath = Folder + "/Layers/" + file + ".terrainlayer";
            var tex = new Texture2D(8, 8, TextureFormat.RGB24, false);
            var px = new Color[64]; for (int p = 0; p < px.Length; p++) px[p] = Layers[l].color;
            tex.SetPixels(px); tex.Apply();
            File.WriteAllBytes(texPath, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath);
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
            if (!layer) { layer = new TerrainLayer(); AssetDatabase.CreateAsset(layer, layerPath); }
            layer.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            layer.tileSize = new Vector2(4, 4);
            EditorUtility.SetDirty(layer);
            return layer;
        }

        static Material TerrainMaterial(TerrainData data)
        {
            string path = Folder + "/PrimalWorldTerrain.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat) { mat = new Material(Shader.Find("Primal/PS1 Terrain")); AssetDatabase.CreateAsset(mat, path); }
            for (int l = 0; l < Layers.Length; l++) mat.SetColor("_Color" + l, Layers[l].color);
            mat.SetTexture("_Control", data.GetAlphamapTexture(0)); // built-in terrain does not bind it for custom single-pass shaders
            for (int c = 1; c < Biomes.ControlMaps; c++) mat.SetTexture("_Control" + c, c < data.alphamapTextureCount ? data.GetAlphamapTexture(c) : Texture2D.blackTexture);
            Biomes.BindGrassCover(mat);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ================================================================ water
        static void BuildWater(Transform world, River[] rivers, Lake[] lakes)
        {
            var water = new GameObject("Water").transform; water.SetParent(world, false);
            var sea = WaterMaterial("Ocean", new Color(.16f, .33f, .43f));
            var fresh = WaterMaterial("Freshwater", new Color(.22f, .42f, .47f));

            var ocean = new MeshBuilder(); // tessellated so per-vertex fog stays smooth
            const int cells = 120; const float extent = 4800; // edge lies beyond the fog floor
            for (int j = 0; j <= cells; j++) for (int i = 0; i <= cells; i++)
                ocean.Vert(new Vector3(-extent + i * 2 * extent / cells, SeaY, -extent + j * 2 * extent / cells), Vector3.up, new Vector2(i, j), Color.white);
            for (int j = 0; j < cells; j++) for (int i = 0; i < cells; i++) { int a = j * (cells + 1) + i; ocean.Index(a, a + cells + 1, a + 1); ocean.Index(a + 1, a + cells + 1, a + cells + 2); }
            WaterObject(water, "Ocean", ocean, sea);

            var lakeMesh = new MeshBuilder();
            foreach (var lake in lakes)
            {
                const float s = 5; int nx = Mathf.CeilToInt(lake.rx * 2.5f / s), nz = Mathf.CeilToInt(lake.rz * 2.5f / s);
                float y = SeaY + lake.level - .15f, x0 = lake.c.x - nx * s / 2, z0 = lake.c.y - nz * s / 2;
                for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++)
                {
                    Vector3 a = new Vector3(x0 + i * s, y, z0 + j * s), b = a + Vector3.forward * s, c = a + new Vector3(s, 0, s), d = a + Vector3.right * s;
                    if (Mathf.Min(Mathf.Min(Q(lake, P(a.x, a.z)), Q(lake, P(c.x, c.z))), Mathf.Min(Q(lake, P(b.x, b.z)), Q(lake, P(d.x, d.z)))) > 1.15f) continue;
                    int v0 = lakeMesh.Vert(a, Vector3.up, P(a.x, a.z) * .1f, Color.white), v1 = lakeMesh.Vert(b, Vector3.up, P(b.x, b.z) * .1f, Color.white);
                    int v2 = lakeMesh.Vert(c, Vector3.up, P(c.x, c.z) * .1f, Color.white), v3 = lakeMesh.Vert(d, Vector3.up, P(d.x, d.z) * .1f, Color.white);
                    lakeMesh.Index(v0, v1, v2); lakeMesh.Index(v0, v2, v3);
                }
            }
            WaterObject(water, "Lakes", lakeMesh, fresh);

            var riverMesh = new MeshBuilder();
            foreach (var r in rivers)
            {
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

        static Material WaterMaterial(string name, Color color)
        {
            string path = Folder + "/Water/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat) { mat = new Material(Shader.Find("Primal/PS1 Lit")); AssetDatabase.CreateAsset(mat, path); }
            mat.color = color; EditorUtility.SetDirty(mat);
            return mat;
        }

        static void WaterObject(Transform parent, string name, MeshBuilder b, Material mat)
        {
            string path = Folder + "/Water/" + name + ".asset";
            var mesh = b.ToMesh(name);
            if (File.Exists(path)) AssetDatabase.DeleteAsset(path); // replace outright: copying into the old asset leaves stale GPU buffers
            AssetDatabase.CreateAsset(mesh, path);
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)); go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            // not batching-static: three meshes gain nothing from it, and the map lifts the rivers while it takes its picture
        }

        // ================================================================ grid and maths helpers
        static int Index1(float w) => Mathf.Clamp(Mathf.RoundToInt((w + Half) / Cell), 0, Res - 1);
        static int Index(float x, float z) => Index1(z) * Res + Index1(x);

        static void ForCells(float cx, float cz, float radius, System.Action<int, float> visit)
        {
            for (int j = Index1(cz - radius); j <= Index1(cz + radius); j++)
            for (int i = Index1(cx - radius); i <= Index1(cx + radius); i++)
            {
                float dx = X(i) - cx, dz = X(j) - cz, d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d <= radius) visit(j * Res + i, d);
            }
        }

        static float Sample(float[] h, float x, float z)
        {
            float fx = Mathf.Clamp((x + Half) / Cell, 0, Res - 1.001f), fz = Mathf.Clamp((z + Half) / Cell, 0, Res - 1.001f);
            int i = (int)fx, j = (int)fz; float u = fx - i, v = fz - j; int k = j * Res + i;
            return Mathf.Lerp(Mathf.Lerp(h[k], h[k + 1], u), Mathf.Lerp(h[k + Res], h[k + Res + 1], u), v);
        }

        static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b, out float t)
        {
            var ab = b - a; t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
            return Vector2.Distance(p, a + ab * t);
        }

        static Vector2 CatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t) =>
            .5f * (2 * p1 + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (3 * p1 - p0 - 3 * p2 + p3) * t * t * t);

        static float S(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
        static float Sq(float v) => v * v;
        static float Bell(float u) => 1 - S(0, 1, u);
        static float SmoothMin(float a, float b, float k) { float m = Mathf.Clamp01(.5f + .5f * (b - a) / k); return Mathf.Lerp(b, a, m) - k * m * (1 - m); }
        /// <summary>Smooth maximum whose blend never exceeds the smaller value, so a zero contribution adds nothing.</summary>
        static float SoftMax(float a, float b, float k) { k = Mathf.Min(k, Mathf.Min(a, b)); return k <= 0 ? Mathf.Max(a, b) : -SmoothMin(-a, -b, k); }
        static float Rand(ref uint s) { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return (s & 0xFFFFFF) / 16777216f; }

        // Seeded Perlin noise (thread-safe and independent of Unity's implementation, so the world never drifts between versions).
        static readonly int[] Perm = BuildPerm();
        static int[] BuildPerm()
        {
            var rng = new System.Random(1997); var a = new int[256];
            for (int i = 0; i < 256; i++) a[i] = i;
            for (int i = 255; i > 0; i--) { int j = rng.Next(i + 1); (a[i], a[j]) = (a[j], a[i]); }
            var p = new int[512]; for (int i = 0; i < 512; i++) p[i] = a[i & 255];
            return p;
        }
        static float Grad(int hash, float x, float y)
        {
            switch (hash & 7) { case 0: return x + y; case 1: return -x + y; case 2: return x - y; case 3: return -x - y; case 4: return x; case 5: return -x; case 6: return y; default: return -y; }
        }
        /// <summary>Perlin noise, roughly 0..1.</summary>
        static float Noise(float x, float y)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y); float xf = x - xi, yf = y - yi; xi &= 255; yi &= 255;
            float u = xf * xf * xf * (xf * (xf * 6 - 15) + 10), v = yf * yf * yf * (yf * (yf * 6 - 15) + 10);
            int aa = Perm[Perm[xi] + yi], ab = Perm[Perm[xi] + yi + 1], ba = Perm[Perm[xi + 1] + yi], bb = Perm[Perm[xi + 1] + yi + 1];
            float n = Mathf.Lerp(Mathf.Lerp(Grad(aa, xf, yf), Grad(ba, xf - 1, yf), u), Mathf.Lerp(Grad(ab, xf, yf - 1), Grad(bb, xf - 1, yf - 1), u), v);
            return Mathf.Clamp01(n * .5f + .5f);
        }
        static float Fbm(float x, float z, float freq, int octaves, float seed)
        {
            float sum = 0, amp = 1, norm = 0;
            for (int o = 0; o < octaves; o++) { sum += amp * Noise(x * freq + seed * 13.7f + o * 17.1f, z * freq + seed * 7.3f + o * 31.7f); norm += amp; amp *= .5f; freq *= 2.03f; }
            return sum / norm;
        }
        static float Ridged(float x, float z, float freq, int octaves, float seed)
        {
            float sum = 0, amp = 1, norm = 0;
            for (int o = 0; o < octaves; o++) { float r = 1 - Mathf.Abs(2 * Noise(x * freq + seed * 13.7f + o * 17.1f, z * freq + seed * 7.3f + o * 31.7f) - 1); sum += amp * r * r; norm += amp; amp *= .5f; freq *= 2.03f; }
            return sum / norm;
        }
    }
}

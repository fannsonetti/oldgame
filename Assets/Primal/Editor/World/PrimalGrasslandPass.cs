using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// The central grassland's environment pass (2026-12-03), on top of the approved terrain and only inside the grassland region:
    /// rolling hills and named rises, the Red Ridge and the Falls bench, three streams with a waterfall, fords, stepping stones and
    /// log bridges, four ponds, woodland copses, animal trails and the landmark/zone plan (Resources/World/GrasslandFeatures.json)
    /// that GrasslandFeatures builds and WorldScatter and AnimalField read. Repeatable: the untouched grassland rectangle is kept
    /// in Backups/pre_grassland_pass_2026-12-03/grassland_rect.bin and every run starts from it. Other biomes are never touched.
    /// </summary>
    public static partial class PrimalWorldGenerator
    {
        const string GrassPlanPath = "Assets/Resources/World/GrasslandFeatures.json", GrassKeepPath = "Backups/pre_grassland_pass_2026-12-03/grassland_rect.bin";
        const float GX0 = -800, GX1 = 1000, GZ0 = -1150, GZ1 = 1600;

        // ================================================================ the authored layout (metres; world x, z)
        struct Rise { public float x, z, r, h; public Rise(float x, float z, float r, float h) { this.x = x; this.z = z; this.r = r; this.h = h; } }
        static readonly Rise[] GrassHills =
        {
            new Rise(380, 750, 150, 16),   // Lookout Hill, the tor on its crown
            new Rise(260, 1000, 110, 8),   // Windy Rise
            new Rise(705, -320, 75, 9),    // East Hollow's hill
            new Rise(689, -321, 20, 4.4f), // exposed crown over East Hollow
            new Rise(640, -560, 70, 6),    // Arch Hill
            new Rise(-60, 190, 60, 3.5f),  // the Old Oak's knoll
            new Rise(-160, -60, 70, 4),    // the Giant's Marbles
        };
        /// <summary>A long rise with one steep face toward <c>face</c>: a = start, b = end, rise above the ground, face and back widths.</summary>
        struct Bank { public Vector2 a, b, face; public float rise, faceWidth, backWidth; }
        static readonly Bank[] GrassBanks =
        {
            new Bank { a = P(110, 1349), b = P(250, 1358), face = P(180, 1300), rise = 9, faceWidth = 7, backWidth = 45 },     // the Falls bench
            new Bank { a = P(-50, -640), b = P(290, -745), face = P(120, -780), rise = 10, faceWidth = 9, backWidth = 75 },   // Red Ridge
        };
        /// <summary>width: full water width once grown (metres); lip: where a falls drops over the Falls bench (zero = none);
        /// calmPoints: authored points from the source that keep their line exactly (the spring and the falls).</summary>
        struct Brook { public string name; public Vector2[] path; public float width, endLevel; public int calmPoints; public float meander; public Vector2 lip; }
        static readonly Brook[] GrassStreams =
        {
            new Brook { name = "Northbrook", width = 4.2f, endLevel = 35.0f, calmPoints = 7, meander = 5, lip = P(173, 1350), path = new[] {
                P(168, 1428), P(170, 1398), P(172, 1372), P(173, 1352), P(173, 1344), P(173, 1334), P(170, 1312), P(168, 1300), P(160, 1250), P(150, 1190), P(132, 1120),
                P(110, 1060), P(80, 990), P(55, 925), P(40, 870), P(10, 815), P(-40, 762), P(-100, 722), P(-165, 682), P(-234, 640) } },
            new Brook { name = "Willow Brook", width = 3.0f, endLevel = 34.7f, calmPoints = 1, meander = 4, path = new[] {
                P(300, 450), P(262, 446), P(220, 432), P(180, 425), P(130, 412), P(90, 404), P(40, 398), P(0, 400), P(-40, 405), P(-80, 412), P(-120, 422), P(-152, 431) } },
            new Brook { name = "Spring Run", width = 3.2f, endLevel = 33.8f, calmPoints = 1, meander = 4, path = new[] {
                P(520, -120), P(495, -170), P(455, -228), P(410, -282), P(368, -334), P(343, -400), P(334, -468) } },
        };
        struct Pool { public string name; public Vector2 c; public float r, depth; public bool onStream; public Pool(string n, float x, float z, float r, float d, bool on = false) { name = n; c = P(x, z); this.r = r; depth = d; onStream = on; } }
        static readonly Pool[] GrassPonds =
        {
            new Pool("Spring Pool", 168, 1430, 3.5f, .6f), new Pool("Plunge Pool", 173, 1340, 7, 1.8f, true),
            new Pool("Hollow Pond", 300, 450, 20, 1.4f), new Pool("Reed Pond", 520, -120, 24, 1.5f), new Pool("Mire Pond", -250, -650, 13, 1),
        };
        /// <summary>Crossings: stream index, near point, kind (stones, bridge, ford).</summary>
        static readonly (int stream, float x, float z, string kind)[] GrassCrossings =
        {
            (0, 10, 815, "bridge"), (0, 150, 1190, "stones"), (0, 80, 990, "ford"),
            (1, 40, 398, "stones"), (1, 180, 425, "bridge"), (2, 410, -282, "ford"), (2, 455, -228, "stones"),
        };
        static GrasslandPlan.Landmark L(string kind, string name, float x, float z, float yaw, float size, float x2 = 0, float z2 = 0) =>
            new GrasslandPlan.Landmark { kind = kind, name = name, x = x, z = z, yaw = yaw, size = size, x2 = x2, z2 = z2 };
        static readonly GrasslandPlan.Landmark[] GrassLandmarks =
        {
            L("tor", "Lookout Tor", 380, 750, 0, 1.4f), L("tor", "Hare Stones", 430, 280, 0, .8f),
            L("shelter", "Tor Shelter", 352, 722, 225, 1),
            L("cliff", "Falls Cliff", 92, 1344.5f, 0, 1, 268, 1356) /* covers the whole terrain scarp, 12-04 */, L("shelter", "Falls Overhang", 220.1f, 1351.1f, 176, 1) /* mouth 1.8 m proud of the escarpment's face line, 12-04 */,
            L("cliff", "Red Ridge", -51, -644, 0, 1.1f, 289, -749), L("cave", "Wolf Den", 109.3f, -693.4f, 197, 1) /* mouth flush with the ridge foot, 12-04 */, L("shelter", "Ridge Overhang", 228, -732, 197, 1.1f),
            L("cave", "East Hollow", 672, -320, 270, .9f),
            L("arch", "Sky Arch", -110, 385, 20, 1), L("arch", "Little Arch", 640, -560, 110, .65f),
            L("split", "Split Rock", 250, 150, 35, 1.1f), L("erratics", "Giant's Marbles", -160, -60, 0, 1),
            L("oak", "Old Oak", -60, 190, 0, 1.15f), L("oak", "Twin Oaks", 160, -860, 0, .85f), L("oak", "Twin Oaks", 176, -846, 0, .8f),
            L("oak", "Moot Oak", 610, -380, 0, .95f), L("oak", "Brook Oak", 95, 900, 0, .85f),
            L("snag", "Lightning Tree", 470, 1010, 0, 1), L("snag", "Grey Snag", -150, -330, 0, .8f),
            L("boulder", "Waystone", 0, 330, 20, 1.3f), L("boulder", "Boulder", 300, -160, 70, 1.1f), L("boulder", "Boulder", -100, 1000, 140, 1.2f),
            L("fallen", "Fallen Tree", 200, 820, 0, 1, 212, 812), L("fallen", "Fallen Tree", -60, -820, 0, .9f, -48, -811),
            L("fallen", "Fallen Tree", 560, -200, 0, 1, 569, -213), L("fallen", "Fallen Tree", 290, 1110, 0, .9f, 300, 1101),
        };
        static GrasslandPlan.Zone Z(string kind, float x, float z, float r) => new GrasslandPlan.Zone { kind = kind, x = x, z = z, r = r };
        static readonly GrasslandPlan.Zone[] GrassZones =
        {
            // land kept open for settlements and fields
            Z("open", 0, 0, 150), Z("open", 120, 580, 120), Z("open", 480, 110, 110), Z("open", -60, -480, 95), Z("open", 440, -760, 95), Z("open", -120, 900, 85),
            Z("clearing", -150, -230, 32), Z("clearing", 130, -240, 28), Z("clearing", -60, 190, 22),
            // woodland copses (painted as woodland; trees, litter and mushrooms follow)
            Z("copse", 130, 300, 32), Z("copse", 340, 410, 38), Z("copse", -120, 545, 30), Z("copse", 60, 1060, 40), Z("copse", 340, 1090, 38),
            Z("copse", 400, 920, 32), Z("copse", 420, -40, 30), Z("copse", 690, -200, 40), Z("copse", 0, -760, 38), Z("copse", 300, -570, 34),
            Z("copse", 560, -820, 36), Z("copse", -80, 660, 28), Z("copse", 240, 870, 26), Z("copse", -260, -560, 30), Z("copse", 450, 560, 30),
            // berry thickets
            Z("thicket", 165, 330, 11), Z("thicket", 310, 385, 10), Z("thicket", -95, 520, 9), Z("thicket", 90, 1040, 12), Z("thicket", 365, 1060, 10),
            Z("thicket", 440, -60, 10), Z("thicket", 700, -170, 12), Z("thicket", 30, -740, 11), Z("thicket", 330, -560, 9), Z("thicket", -60, 640, 9),
            Z("thicket", 530, -800, 10), Z("thicket", -20, 430, 9), Z("thicket", 470, -260, 10), Z("thicket", 150, 860, 10),
            // wildflower meadows, mushrooms, tall grass
            Z("flowers", 190, 700, 60), Z("flowers", -40, 300, 55), Z("flowers", 330, -60, 50), Z("flowers", 560, -480, 60), Z("flowers", 100, -560, 45),
            Z("flowers", 300, 1220, 50), Z("flowers", -200, 820, 45), Z("flowers", 500, 20, 40), Z("flowers", 100, -800, 40), Z("flowers", -160, 140, 40),
            Z("mushrooms", -60, 190, 11),
            Z("tallgrass", 250, 520, 40), Z("tallgrass", -150, 700, 35), Z("tallgrass", 420, 1000, 40), Z("tallgrass", 600, -300, 40), Z("tallgrass", 200, -430, 35),
            Z("tallgrass", -200, -700, 35), Z("tallgrass", 50, 1150, 35), Z("tallgrass", 360, 200, 35), Z("tallgrass", -120, 300, 25),
            // concentrated deposits
            Z("flint", 400, 725, 22), Z("flint", 175, -720, 26), Z("flint", 35, 880, 16), Z("flint", 268, 168, 14), Z("flint", 630, -540, 18), Z("flint", 190, 1320, 14),
            Z("stone", -130, -95, 28), Z("stone", 450, 1080, 32), Z("stone", -10, -690, 32), Z("stone", 330, 700, 26),
            // wildlife: bones, warrens, dens
            Z("bones", 482, 1022, 12), Z("bones", 108, -712, 14), Z("bones", -220, 760, 12), Z("bones", 430, 310, 12), Z("bones", 60, -830, 12), Z("bones", 300, 620, 12),
            Z("warren", 260, 640, 16), Z("warren", 330, 250, 15), Z("warren", -140, 230, 14), Z("warren", 60, -520, 15), Z("warren", 520, -640, 15), Z("warren", 300, 1180, 14), Z("warren", -40, 1000, 12),
            Z("den", 110, -691, 6), Z("den", 672, -320, 6),
        };
        static readonly Vector2[][] GrassTrails =
        {
            new[] { P(260, 640), P(285, 560), P(298, 478) }, new[] { P(330, 250), P(320, 350), P(305, 430) },
            new[] { P(108, -706), P(190, -640), P(280, -560), P(330, -480) }, new[] { P(60, -520), P(200, -480), P(300, -440) },
            new[] { P(672, -320), P(600, -250), P(540, -160) }, new[] { P(300, 1180), P(240, 1230), P(185, 1300) },
            new[] { P(-140, 230), P(-120, 330), P(-130, 410) }, new[] { P(470, 1010), P(380, 940), P(250, 880), P(60, 890) },
            new[] { P(520, -640), P(450, -560), P(380, -470) },
        };

        // ================================================================ the pass
        [MenuItem("PRIMAL/World/Grassland Environment Pass")]
        static void GrasslandPassMenu()
        {
            if (EditorUtility.DisplayDialog("Grassland pass", "Sculpt, paint and populate the central grassland? Each run starts again from the untouched grassland kept in " + GrassKeepPath + ".", "Run", "Cancel")) Debug.Log(GrasslandPass());
        }

        public static string GrasslandPass()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Exit Play Mode first.";
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath);
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(DataPath);
            var terrainGo = GameObject.Find("Primal World/World Terrain");
            if (!data || !terrainGo || data.heightmapResolution != WorldRes || data.alphamapLayers != Biomes.Count) return "Needs the 6 km, 20-layer terrain.";
            var regions = WorldRegions.Map; if (regions == null) return "Needs Resources/World/Regions.bytes.";
            CheckLandmarkModels();
            return OnWorldGrid(() => Run(data, terrainGo.GetComponent<Terrain>(), regions, scene, clock));
        }

        sealed class Rect2 { public int i0, j0, w, h; public float x0, z0, cell; }

        static string Run(TerrainData data, Terrain terrain, byte[] regions, UnityEngine.SceneManagement.Scene scene, System.Diagnostics.Stopwatch clock)
        {
            var log = new System.Text.StringBuilder();
            float range = Range * HeightScale, floor = Floor * HeightScale;
            var hr = new Rect2 { i0 = Index1(GX0), j0 = Index1(GZ0) }; hr.w = Index1(GX1) - hr.i0 + 1; hr.h = Index1(GZ1) - hr.j0 + 1; hr.x0 = X(hr.i0); hr.z0 = X(hr.j0); hr.cell = Cell;
            int n = data.alphamapResolution; float acell = 2 * Half / n;
            var ar = new Rect2 { i0 = (int)((GX0 + Half) / acell), j0 = (int)((GZ0 + Half) / acell), cell = acell };
            ar.w = (int)((GX1 + Half) / acell) - ar.i0 + 1; ar.h = (int)((GZ1 + Half) / acell) - ar.j0 + 1; ar.x0 = -Half + (ar.i0 + .5f) * acell; ar.z0 = -Half + (ar.j0 + .5f) * acell;
            int layers = data.alphamapLayers;

            // ---- start from the untouched grassland
            float[,] raw; float[,,] alpha;
            if (File.Exists(GrassKeepPath))
            {
                using (var r = new BinaryReader(File.OpenRead(GrassKeepPath)))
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
                Directory.CreateDirectory(Path.GetDirectoryName(GrassKeepPath));
                using (var w = new BinaryWriter(File.Create(GrassKeepPath)))
                {
                    w.Write(hr.w); w.Write(hr.h); w.Write(ar.w); w.Write(ar.h); w.Write(layers);
                    for (int j = 0; j < hr.h; j++) for (int i = 0; i < hr.w; i++) w.Write(raw[j, i]);
                    for (int j = 0; j < ar.h; j++) for (int i = 0; i < ar.w; i++) for (int l = 0; l < layers; l++) w.Write(alpha[j, i, l]);
                }
                log.Append("Kept the untouched grassland in " + GrassKeepPath + ". ");
            }
            var h = new float[hr.w * hr.h]; for (int j = 0; j < hr.h; j++) for (int i = 0; i < hr.w; i++) h[j * hr.w + i] = raw[j, i] * range - floor;
            var before = (float[])h.Clone();

            // ---- where the grassland is: metres to its edge, from the baked region grid
            const int N = WorldRegions.Res; float rc = 2 * Half / N; var edge = new float[N * N];
            for (int k = 0; k < edge.Length; k++) edge[k] = regions[k] == Biomes.Grassland ? 1e6f : 0;
            Chamfer(edge, N);
            float ToEdge(float x, float z)
            {
                float gx = Mathf.Clamp((x + Half) / rc - .5f, 0, N - 1.001f), gz = Mathf.Clamp((z + Half) / rc - .5f, 0, N - 1.001f);
                int i = (int)gx, j = (int)gz; float u = gx - i, v = gz - j; int k = j * N + i;
                return rc * Mathf.Lerp(Mathf.Lerp(edge[k], edge[k + 1], u), Mathf.Lerp(edge[k + N], edge[k + N + 1], u), v);
            }
            // the painted riverbeds, blurred: the boundary river and the coast's streams keep their banks
            var bed0 = new float[ar.w * ar.h]; for (int j = 0; j < ar.h; j++) for (int i = 0; i < ar.w; i++) bed0[j * ar.w + i] = alpha[j, i, Biomes.Riverbed];
            var wet = (float[])bed0.Clone(); Blur(wet, ar.w, ar.h, 6); Blur(wet, ar.w, ar.h, 6);

            foreach (var l in GrassLandmarks) if (WorldRegions.At(terrain, new Vector3(l.x, 0, l.z)) != Biomes.Grassland) log.Append("[outside: " + l.name + "] ");
            foreach (var z in GrassZones) if (WorldRegions.At(terrain, new Vector3(z.x, 0, z.z)) != Biomes.Grassland) log.Append("[outside: " + z.kind + " " + z.x + "," + z.z + "] ");

            // ---- relief: rolling hills (gentler in the open land, none at the camp), named rises, the two banks
            var openZones = System.Array.FindAll(GrassZones, z => z.kind == "open");
            System.Threading.Tasks.Parallel.For(0, hr.h, j =>
            {
                for (int i = 0; i < hr.w; i++)
                {
                    float x = hr.x0 + i * hr.cell, z = hr.z0 + j * hr.cell, toEdge = ToEdge(x, z), inside = S(20, 90, toEdge); if (toEdge < 5) continue;
                    float guard = 1 - S(.03f, .3f, Grid(wet, ar, x, z)); if (guard <= 0) continue;
                    float flat = 1; foreach (var o in openZones) flat = Mathf.Min(flat, Mathf.Lerp(.25f, 1, S(o.r - 10, o.r + 60, Mathf.Sqrt(Sq(x - o.x) + Sq(z - o.z)))));
                    float roll = 2 * (Fbm(x, z, 1 / 420f, 3, 801) - .5f), small = 2 * (Fbm(x, z, 1 / 150f, 2, 802) - .5f);
                    float rolling = 7 * roll * (roll < 0 ? .45f : 1) + 2.2f * small;
                    float add = rolling * flat * S(150, 240, Mathf.Sqrt(x * x + z * z)) * inside, named = 0;
                    foreach (var hill in GrassHills) named += hill.h * Bell(Mathf.Sqrt(Sq(x - hill.x) + Sq(z - hill.z)) / hill.r);
                    foreach (var b in GrassBanks) named += BankRise(b, x, z);
                    add += named * S(5, 30, toEdge); inside = 1; // the named rises are placed by hand: only the edge's last metres soften them
                    // hollows never sink below the boundary river beside them: every stream must still reach it downhill
                    float river = z > -340 ? Mathf.Lerp(33.3f, 35.8f, Mathf.InverseLerp(-340, 976, z)) : Mathf.Lerp(29.6f, 33.3f, Mathf.InverseLerp(-778, -340, z));
                    int k = j * hr.w + i; float old = h[k];
                    h[k] = Mathf.Max(old + add * inside * guard, Mathf.Min(old, river + .9f));
                }
            });

            // ---- grade the approaches into the rock mouths, retaining the hillside above each chamber
            foreach (var l in GrassLandmarks)
            {
                if (l.kind != "cave" && l.kind != "shelter") continue;
                var forward = P(Mathf.Sin(l.yaw * Mathf.Deg2Rad), Mathf.Cos(l.yaw * Mathf.Deg2Rad));
                var right = P(forward.y, -forward.x);
                var mouth = P(l.x, l.z);
                var approach = mouth + forward * (6 * l.size);
                float level = Grid(h, hr, approach.x, approach.y);
                ForGrid(hr, l.x, l.z, 10 * l.size, (k, _) =>
                {
                    var delta = P(hr.x0 + k % hr.w * hr.cell, hr.z0 + k / hr.w * hr.cell) - mouth;
                    float ahead = Vector2.Dot(delta, forward) / l.size;
                    float across = Mathf.Abs(Vector2.Dot(delta, right)) / l.size;
                    float blend = S(-2.8f, -.65f, ahead) * S(8, 3, ahead) * S(5.7f, 2.7f, across);
                    h[k] = Mathf.Lerp(h[k], level, blend);
                });
            }

            float deepest = 0;
            // ---- ponds that feed streams or stand alone: irregular outlines, their level from the lowest point of their rim
            var outlines = new float[GrassPonds.Length][]; var pondLevel = new float[GrassPonds.Length];
            for (int p = 0; p < GrassPonds.Length; p++)
            {
                outlines[p] = PondOutline(GrassPonds[p], p);
                if (GrassPonds[p].onStream) continue; var c = GrassPonds[p].c; float rim = float.MaxValue;
                for (int k = 0; k < 36; k++)
                {
                    var dir = P(Mathf.Cos(k * Mathf.PI / 18), Mathf.Sin(k * Mathf.PI / 18)); float rad = OutlineAt(outlines[p], c, c + dir) + 6;
                    rim = Mathf.Min(rim, Grid(h, hr, c.x + dir.x * rad, c.y + dir.y * rad));
                }
                pondLevel[p] = rim - .6f;
            }

            // ---- streams: each settles into the low ground of its valley and meanders; a surface that only ever falls; pools on the
            // bends, riffles on the steeps, fords wide and shallow; one falls where a brook has a lip
            // where the rivers the streams join have their own water (their mesh, not their paint, which reaches well beyond it)
            var riverCells = CoveredCells(GameObject.Find("Primal World/Water/Rivers")?.GetComponent<MeshFilter>(), GX0, GZ0, GX1, GZ1);
            bool InRiver(float x, float z) => riverCells.TryGetValue(((long)Mathf.RoundToInt(z) << 32) ^ (uint)Mathf.RoundToInt(x), out float y) && y > SeaY + Grid(before, hr, x, z); // open water, not ribbon under its bank
            var ways = new Waterway[GrassStreams.Length];
            for (int s = 0; s < GrassStreams.Length; s++)
            {
                var brook = GrassStreams[s]; var line = Spline(brook.path, 2);
                // run on until the stream is inside the river it joins: no stub of dry ground at the mouth
                { var dir = (line[line.Count - 1] - line[line.Count - 3]).normalized; for (int k = 0; k < 20 && !InRiver(line[line.Count - 1].x, line[line.Count - 1].y); k++) line.Add(line[line.Count - 1] + dir * 2); }
                float calm = 0; for (int k = 1; k < Mathf.Min(brook.calmPoints, brook.path.Length); k++) calm += Vector2.Distance(brook.path[k - 1], brook.path[k]);
                var arc = Arc(line); float total = arc[line.Count - 1];
                var shift = new float[line.Count];
                for (int k = 1; k < line.Count - 1; k++)
                {
                    var t = (line[k + 1] - line[k - 1]).normalized; var side = new Vector2(-t.y, t.x); float best = float.MaxValue;
                    for (int o = -12; o <= 12; o++)
                    {
                        float cost = Grid(h, hr, line[k].x + side.x * o, line[k].y + side.y * o) + .015f * o * o;
                        if (cost < best) { best = cost; shift[k] = o; }
                    }
                }
                Smooth(shift, 12); Smooth(shift, 12);
                var laid = new List<Vector2>(line);
                for (int k = 1; k < line.Count - 1; k++)
                {
                    float free = S(calm, calm + 40, arc[k]) * S(total, total - 40, arc[k]);
                    var t = (laid[k + 1] - laid[k - 1]).normalized; var side = new Vector2(-t.y, t.x);
                    float wander = brook.meander * ((Noise(arc[k] / 45 + s * 31, 7.5f) - .5f) * 4 + (Noise(arc[k] / 17 + s * 13, 2.5f) - .5f) * 1.6f);
                    line[k] = laid[k] + side * free * (Mathf.Clamp(shift[k], -10, 10) + wander);
                }
                arc = Arc(line); total = arc[line.Count - 1]; int count = line.Count;
                var w = new Waterway { name = brook.name, line = line, arc = arc, surf = new float[count], half = new float[count], depth = new float[count], bend = new float[count], ford = new float[count], speed = new float[count], rough = new float[count] };
                for (int k = 1; k < count - 1; k++)
                {
                    var t0 = (line[k] - line[k - 1]).normalized; var t1 = (line[k + 1] - line[k]).normalized;
                    w.bend[k] = Mathf.Asin(Mathf.Clamp(t0.x * t1.y - t0.y * t1.x, -1, 1)) / Mathf.Max(.5f * (arc[k + 1] - arc[k - 1]), .1f);
                }
                Smooth(w.bend, 4);
                if (brook.lip != Vector2.zero) w.lip = NearestOn(line, brook.lip);
                var bed = w.surf; // the bed line first; the surface is .45 above it
                int source = System.Array.FindIndex(GrassPonds, pd => !pd.onStream && Vector2.Distance(pd.c, line[0]) < pd.r);
                for (int k = 0; k < count; k++)
                {
                    float ground = Grid(h, hr, line[k].x, line[k].y) - .8f;
                    bed[k] = k == 0 ? (source >= 0 ? pondLevel[source] - .45f : ground) : Mathf.Min(bed[k - 1] - .0012f * (arc[k] - arc[k - 1]), ground);
                }
                for (int k = 0; k < count; k++) bed[k] = Mathf.Max(bed[k], brook.endLevel - .45f + (total - arc[k]) * .0006f); // never below the river it joins
                ways[s] = w;
            }
            // a plunge pool sits low under its falls: everything from the lip to the pool lies at its level, everything downstream runs from it
            for (int p = 0; p < GrassPonds.Length; p++)
            {
                if (!GrassPonds[p].onStream) continue; var w = ways[NearestWay(ways, GrassPonds[p].c, out int k)]; var bed = w.surf;
                pondLevel[p] = bed[k] + .45f - 2;
                for (int q = k; q < w.line.Count; q++) bed[q] = Mathf.Min(bed[q], q == k ? pondLevel[p] - .45f : bed[q - 1] - .0012f * (w.arc[q] - w.arc[q - 1]));
                if (w.lip >= 0 && w.lip < k) for (int q = w.lip + 1; q < k; q++) bed[q] = pondLevel[p] - .45f;
            }
            foreach (var x in GrassCrossings)
            {
                if (x.kind != "ford") continue; var w = ways[x.stream]; float at = w.arc[NearestOn(w.line, P(x.x, x.z))];
                for (int q = 0; q < w.line.Count; q++) w.ford[q] = Mathf.Max(w.ford[q], Bell(Mathf.Abs(w.arc[q] - at) / 9));
            }
            for (int s = 0; s < ways.Length; s++)
            {
                var w = ways[s]; var bed = w.surf; int count = w.line.Count; float total = w.Length;
                for (int k = 0; k < count; k++) bed[k] = Mathf.Max(bed[k], GrassStreams[s].endLevel - .45f + (total - w.arc[k]) * .0006f);
                // no step steeper than a 15% run of rapids, cut back upstream, except over the falls
                for (int k = count - 2; k >= 0; k--) if (k != w.lip) bed[k] = Mathf.Min(bed[k], bed[k + 1] + .15f * (w.arc[k + 1] - w.arc[k]));
                float Dip(int k) => .25f * S(total - 14, total, w.arc[k]);
                for (int k = 0; k < count; k++) bed[k] += .45f - Dip(k); // the mouth dips under the river's surface
                for (int k = 0; k < count; k++)
                {
                    int a = Mathf.Max(k - 1, 0), b = Mathf.Min(k + 1, count - 1); if (a == w.lip) a = k; if (k == w.lip) b = k;
                    float grade = b > a ? (w.surf[a] + Dip(a) - w.surf[b] - Dip(b)) / Mathf.Max(w.arc[b] - w.arc[a], .1f) : .01f; // the dip is not a rapid
                    float pool = Mathf.Max(S(.4f, .9f, Mathf.Abs(Turn(w.bend[k]))), S(.64f, .8f, Noise(w.arc[k] / 70 + s * 7, 4.1f))), riffle = S(.004f, .025f, grade) * (1 - pool);
                    w.depth[k] = Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(.5f, .95f, pool), .28f, riffle), .2f, w.ford[k]);
                    w.half[k] = GrassStreams[s].width * .5f * (.55f + .45f * S(0, 150, w.arc[k])) * Mathf.Lerp(.82f, 1.2f, Noise(w.arc[k] / 37 + s * 5, 6.3f)) * (1 + .2f * pool + .15f * riffle) * (1 + 1.3f * w.ford[k]);
                    w.speed[k] = Mathf.Clamp01(.32f + grade * 60 + .35f * riffle - .2f * pool);
                    w.rough[k] = Mathf.Lerp(.75f, 1.3f, Noise(w.arc[k] / 23 + s * 3, 8.9f));
                }
                Smooth(w.depth, 3); Smooth(w.half, 3);
                if (w.lip >= 0) { w.depth[w.lip] = .3f; w.speed[w.lip] = 1; } // a shallow, quick sheet over the rock lip
                // a pond that feeds the stream stands at the stream's head: its outflow channel and valley would otherwise leave it perched
                int fed = System.Array.FindIndex(GrassPonds, pd => !pd.onStream && Vector2.Distance(pd.c, w.line[0]) < pd.r);
                if (fed >= 0) pondLevel[fed] = Mathf.Min(pondLevel[fed], w.surf[0]);
            }

            // ---- carve: each cell takes its channel from the nearest stream, its basin from any pond, whichever is lower
            var target = new float[h.Length]; for (int k = 0; k < target.Length; k++) target[k] = float.MaxValue;
            var nearest = new float[h.Length]; var nearWay = new int[h.Length]; var nearPoint = new int[h.Length]; var cutThrough = new bool[h.Length];
            var bankTop = new float[h.Length]; var bankShare = new float[h.Length]; // the least ground beside a channel, so no stream spills into a hollow
            for (int k = 0; k < nearest.Length; k++) nearest[k] = float.MaxValue;
            const float valleyReach = 32;
            for (int s = 0; s < ways.Length; s++)
                for (int k = 0; k < ways[s].line.Count; k++)
                {
                    int ws = s, wk = k; var c = ways[s].line[k];
                    ForGrid(hr, c.x, c.y, ways[s].half[k] + valleyReach, (cell, d) => { if (d < nearest[cell]) { nearest[cell] = d; nearWay[cell] = ws; nearPoint[cell] = wk; } });
                }
            System.Threading.Tasks.Parallel.For(0, hr.h, j =>
            {
                for (int i = 0; i < hr.w; i++)
                {
                    int k = j * hr.w + i; if (nearest[k] == float.MaxValue) continue;
                    var way = ways[nearWay[k]]; var r = Locate(way, nearPoint[k], P(hr.x0 + i * hr.cell, hr.z0 + j * hr.cell));
                    // through the falls' escarpment the stream runs in a slot of its own, not a valley: the cliff stands either side
                    float gorge = way.lip >= 0 ? Mathf.Lerp(.1f, 1, S(8, 30, Mathf.Abs(r.s - way.arc[way.lip]))) : 1;
                    float valley = 24 * r.rough * gorge; if (Mathf.Abs(r.across) > r.half + valley) continue;
                    // the valley's outer third eases back into the land, so a steep hillside (the stream's head above all) meets it
                    // in a slope rather than a sheer step where the carve stops
                    float ease = 1 - S(.7f, 1, (Mathf.Abs(r.across) - r.half) / valley);
                    target[k] = Mathf.Lerp(h[k], ChannelGround(r, valley), ease);
                    if (Mathf.Abs(r.across) < r.half + 2.5f) cutThrough[k] = true; // the channel itself is cut right through to the river beyond the edge
                    // beside the water the ground stands at least a little above it, falling back to the land within a few metres:
                    // a hollow next to the channel gets a bank instead of a side pool (not at the mouth, where the river takes over)
                    float e = Mathf.Abs(r.across) - r.half;
                    if (e > 0 && r.s < way.Length - 20 && !InRiver(hr.x0 + i * hr.cell, hr.z0 + j * hr.cell))
                    { bankTop[k] = r.level + .18f + e * .1f; bankShare[k] = 1 - S(2.5f, 6, e); }
                }
            });
            for (int p = 0; p < GrassPonds.Length; p++)
            {
                var pd = GrassPonds[p]; float level = pondLevel[p], far = 0; foreach (float rad in outlines[p]) far = Mathf.Max(far, rad);
                // a plunge pool is a steep-sided basin at the cliff foot: its bank must not bite into the escarpment behind it
                var deep = PondDeep(pd, p); float bank = pd.onStream ? 1.2f : pd.name == "Reed Pond" || pd.name == "Mire Pond" ? .2f : .45f; var outline = outlines[p];
                // ...nor under its falls' brink: upstream of the brink the stream's own sill stands
                var brink = new Vector2(float.NaN, 0); var down = Vector2.zero;
                if (pd.onStream)
                {
                    var w = ways[NearestWay(ways, pd.c, out _)];
                    if (w.lip >= 0) { brink = (w.line[w.lip] + w.line[w.lip + 1]) / 2; down = (w.line[w.lip + 1] - w.line[w.lip]).normalized; }
                }
                ForGrid(hr, pd.c.x, pd.c.y, far + (pd.onStream ? 4 : 12), (cell, d) =>
                {
                    var at = P(hr.x0 + cell % hr.w * hr.cell, hr.z0 + cell / hr.w * hr.cell);
                    if (!float.IsNaN(brink.x) && Vector2.Dot(at - brink, down) < .3f) return;
                    float t = PondGround(pd, outline, deep, level, at, bank);
                    if (t < target[cell]) target[cell] = t;
                });
            }
            System.Threading.Tasks.Parallel.For(0, hr.h, j =>
            {
                for (int i = 0; i < hr.w; i++)
                {
                    int k = j * hr.w + i;
                    float x = hr.x0 + i * hr.cell, z = hr.z0 + j * hr.cell, m = cutThrough[k] ? 1 : S(0, 4, ToEdge(x, z));
                    if (target[k] < h[k]) h[k] = Mathf.Lerp(h[k], target[k], m);
                    else if (bankShare[k] > 0 && h[k] < bankTop[k]) h[k] = Mathf.Lerp(h[k], Mathf.Min(bankTop[k], target[k]), bankShare[k] * S(0, 4, ToEdge(x, z)));
                }
            });
            for (int k = 0; k < h.Length; k++) deepest = Mathf.Max(deepest, before[k] - h[k]);

            // ---- the river environment: every waterway split into reaches of their own character, banks shaped to suit (PrimalRiverEnvironment)
            var runs = RiverRuns(ways, terrain); var islands = new List<Island>(); var keep = new List<Vector2>();
            foreach (var x in GrassCrossings) { var w = ways[x.stream]; keep.Add(w.line[NearestOn(w.line, P(x.x, x.z))]); }
            foreach (var w in ways) if (w.lip >= 0) { keep.Add(w.line[w.lip]); keep.Add(w.line[Mathf.Min(w.lip + 6, w.line.Count - 1)]); }
            var preRiver = (float[])h.Clone();
            if (SculptRiverBanks) SculptRivers(runs, h, hr, keep, GrassPonds, outlines, islands, log);
            var settle = SettleAuthoredScatter(terrain, h, preRiver, hr);

            // ---- write the heights
            float most = 0; int changed = 0;
            var heights = new float[hr.h, hr.w];
            for (int j = 0; j < hr.h; j++) for (int i = 0; i < hr.w; i++)
            {
                int k = j * hr.w + i; float dv = Mathf.Abs(h[k] - before[k]); if (dv > .02f) { changed++; most = Mathf.Max(most, dv); }
                heights[j, i] = dv > .001f ? Mathf.Clamp01((h[k] + floor) / range) : raw[j, i];
            }
            data.SetHeights(hr.i0, hr.j0, heights);
            log.AppendFormat("\n  authored scatter settled on the new banks: {0}", settle());

            // ---- the plan: authored landmarks, generated burrows, carcasses, fallen trees and crossings, and every footprint
            var marks = new List<GrasslandPlan.Landmark>(GrassLandmarks); var zones = new List<GrasslandPlan.Zone>(GrassZones);
            var rng = new System.Random(20261203);
            float Rnd(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            foreach (var z in GrassZones)
            {
                if (z.kind == "warren") for (int k = 0, count = 4 + rng.Next(4); k < count; k++) { float a = Rnd(0, Mathf.PI * 2), d = Rnd(0, z.r); marks.Add(L("burrow", "Burrow", z.x + Mathf.Cos(a) * d, z.z + Mathf.Sin(a) * d, Rnd(0, 360), Rnd(.8f, 1.1f))); }
                if (z.kind == "bones") marks.Add(L("carcass", "Carcass", z.x + Rnd(-3, 3), z.z + Rnd(-3, 3), Rnd(0, 360), Rnd(.8f, 1.15f)));
                if (z.kind == "copse")
                {
                    for (int k = 0, count = 1 + rng.Next(2); k < count; k++)
                    {
                        float a = Rnd(0, Mathf.PI * 2), d = Rnd(.25f, .8f) * z.r, yaw = Rnd(0, 360), length = Rnd(9, 14);
                        var at = P(z.x + Mathf.Cos(a) * d, z.z + Mathf.Sin(a) * d); var dir = P(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad));
                        marks.Add(L("fallen", "Fallen Tree", at.x, at.y, 0, length / 12, at.x + dir.x * length, at.y + dir.y * length));
                    }
                    zones.Add(Z("sticks", z.x, z.z, z.r * .9f)); zones.Add(Z("mushrooms", z.x + Rnd(-.3f, .3f) * z.r, z.z + Rnd(-.3f, .3f) * z.r, z.r * .45f));
                }
            }
            var crossings = new List<string>(); var stoneLines = new List<(Vector2 a, Vector2 b)>();
            foreach (var x in GrassCrossings)
            {
                if (x.kind == "ford") { crossings.Add("ford"); continue; }
                var way = ways[x.stream]; int k = NearestOn(way.line, P(x.x, x.z)); var t = way.Tangent(k); var side = new Vector2(-t.y, t.x);
                float hw = way.half[k], surface = SeaY + way.surf[k]; var c = way.line[k];
                if (x.kind == "stones")
                {
                    var a = c - side * (hw + 1.2f); var b = c + side * (hw + 1.2f); var m = L("stones", "Stepping Stones", a.x, a.y, 0, 1, b.x, b.y); m.y = surface; marks.Add(m);
                    stoneLines.Add((a, b));
                }
                else
                {
                    var a = c - side * (hw + 4); var b = c + side * (hw + 3.5f);
                    var m = L("fallen", "Log Bridge", a.x, a.y, 0, .9f, b.x, b.y); m.y = SeaY + Mathf.Max(Grid(h, hr, a.x, a.y), Grid(h, hr, b.x, b.y)) + .45f; marks.Add(m);
                }
                crossings.Add(x.kind);
            }
            // each falls: its brink (where the water leaves the rock), its foot in the pool; the cliff is notched to the lip from this
            // (the falling water itself is built by the landmark bake, over the rock it pours down: BakeFalls)
            var impacts = new List<Vector2>();
            foreach (var way in ways)
            {
                if (way.lip < 0) continue; int k = way.lip; var dir = (way.line[k + 1] - way.line[k]).normalized; var edge2 = (way.line[k] + way.line[k + 1]) / 2;
                var brink = new Vector3(edge2.x, SeaY + way.surf[k], edge2.y); var foot = edge2 + dir * 1.6f;
                var m = L("falls", way.name + " Falls", brink.x, brink.z, Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg, way.half[k], foot.x, foot.y); m.y = brink.y; marks.Add(m);
                impacts.Add(foot);
            }
            for (int k = 0; k < marks.Count; k++) { var m = marks[k]; m.seed = 7001 + k * 131; marks[k] = m; }
            foreach (var m in marks)
            {
                float r = m.kind == "tor" ? 15 * m.size : m.kind == "arch" ? 10 * m.size : m.kind == "cave" ? 9 * m.size : m.kind == "shelter" ? 5.5f * m.size : m.kind == "split" ? 6 * m.size
                    : m.kind == "erratics" ? 14 * m.size : m.kind == "oak" ? 12 * m.size : m.kind == "snag" ? 4 * m.size : m.kind == "boulder" ? 3 * m.size : m.kind == "burrow" ? 2 : m.kind == "carcass" ? 2.5f : 0;
                if (r > 0) zones.Add(Z("clear", m.x, m.z, r));
                if (m.kind == "fallen" || m.kind == "cliff" || m.kind == "stones")
                {
                    var a = P(m.x, m.z); var b = P(m.x2, m.z2); float length = Vector2.Distance(a, b), w = m.kind == "cliff" ? 5 : m.kind == "stones" ? 1.5f : 1.8f;
                    for (float t = 0; t <= length; t += w * 1.5f) { var p = Vector2.Lerp(a, b, t / Mathf.Max(length, .01f)); zones.Add(Z("clear", p.x, p.y, w)); }
                }
            }
            // waterside growth, appended last so every earlier zone keeps its index (and its items their ids): reeds in the slack
            // water of inner bends and pond margins, ferns and rank grass on damp banks, stones on cut banks and round the falls
            var shore = new System.Random(20261204);
            float WetRnd(float a, float b) => a + (float)shore.NextDouble() * (b - a);
            bool NearCrossing(Vector2 p) { foreach (var x in GrassCrossings) if (Vector2.Distance(p, P(x.x, x.z)) < 9) return true; return false; }
            int reedZones = 0, bankZones = 0;
            foreach (var way in ways)
            {
                for (float at = WetRnd(4, 14); at < way.Length - 8; at += WetRnd(9, 20))
                {
                    int k = System.Array.BinarySearch(way.arc, at); if (k < 0) k = Mathf.Min(~k, way.line.Count - 1);
                    var t = way.Tangent(k); var left = new Vector2(-t.y, t.x); float turn = Turn(way.bend[k]), hw = way.half[k];
                    if (NearCrossing(way.line[k]) || way.lip >= 0 && Mathf.Abs(at - way.arc[way.lip]) < 10) continue;
                    float inner = turn >= 0 ? 1 : -1; if (Mathf.Abs(turn) < .2f && shore.NextDouble() < .5) inner = -inner;
                    if (way.speed[k] < .7f) { var c = way.line[k] + left * inner * (hw + 1.1f); zones.Add(Z("reeds", c.x, c.y, WetRnd(1.5f, 2.6f))); reedZones++; }
                    if (shore.NextDouble() < .35) { var c = way.line[k] + left * (shore.NextDouble() < .5 ? 1 : -1) * (hw + WetRnd(3, 4.5f)); zones.Add(Z("damp", c.x, c.y, WetRnd(2.5f, 4))); }
                    if (Mathf.Abs(turn) > .45f && shore.NextDouble() < .6) { var c = way.line[k] - left * inner * (hw + .5f); zones.Add(Z("bankstones", c.x, c.y, WetRnd(1.4f, 2.2f))); bankZones++; }
                }
            }
            for (int p = 0; p < GrassPonds.Length; p++)
            {
                var pd = GrassPonds[p]; bool marshy = pd.name == "Reed Pond" || pd.name == "Mire Pond", plunge = pd.onStream;
                int around = Mathf.Max(5, Mathf.RoundToInt(pd.r * 1.1f));
                for (int k = 0; k < around; k++)
                {
                    float a = (k + WetRnd(-.3f, .3f)) / around * Mathf.PI * 2; var dir = P(Mathf.Cos(a), Mathf.Sin(a));
                    var brink = pd.c + dir * OutlineAt(outlines[p], pd.c, pd.c + dir);
                    if (NearCrossing(brink)) continue;
                    if (plunge) { var c = brink + dir * .4f; zones.Add(Z("bankstones", c.x, c.y, WetRnd(1.5f, 2.4f))); bankZones++; continue; }
                    if (shore.NextDouble() < (marshy ? .9f : .55f)) { var c = brink + dir * .5f; zones.Add(Z("reeds", c.x, c.y, WetRnd(1.8f, marshy ? 3.6f : 2.8f))); reedZones++; }
                    if (shore.NextDouble() < .3) { var c = brink + dir * WetRnd(3.5f, 5); zones.Add(Z("damp", c.x, c.y, WetRnd(2.5f, 4))); }
                    else if (!marshy && shore.NextDouble() < .2) { var c = brink + dir * .3f; zones.Add(Z("bankstones", c.x, c.y, WetRnd(1.2f, 1.8f))); bankZones++; }
                }
            }
            RiverFeatures(runs, islands, h, hr, keep, GrassPonds, outlines, pondLevel, marks, zones, stoneLines, log);
            var plan = new GrasslandPlan { landmarks = marks.ToArray(), zones = zones.ToArray() };
            Directory.CreateDirectory(Path.GetDirectoryName(GrassPlanPath)); File.WriteAllText(GrassPlanPath, JsonUtility.ToJson(plan, true)); AssetDatabase.ImportAsset(GrassPlanPath);
            GrasslandPlan.Reload();

            // ---- paint, on the rectangle's own copy
            var stamps = new float[ar.w * ar.h, 4]; // bed, damp margin, worn soil, leaf litter
            void Put(float x, float z, float r, int ch, System.Func<float, float> f) => ForGrid(ar, x, z, r, (k, d) => stamps[k, ch] = Mathf.Max(stamps[k, ch], f(d)));
            // banks: the bed under the water, gravel bars on inner bends and at fords, raw soil on cut banks, the odd damp patch;
            // grass runs down to the water everywhere else (no even margin round every stream)
            foreach (var way in ways)
                for (int k = 0; k < way.line.Count; k++)
                {
                    float hw = way.half[k], turn = Turn(way.bend[k]), ford = way.ford[k]; var p = way.line[k]; var t = way.Tangent(k); var left = new Vector2(-t.y, t.x);
                    ForGrid(ar, p.x, p.y, hw + 4, (cell, d) =>
                    {
                        float x = ar.x0 + cell % ar.w * ar.cell, z = ar.z0 + cell / ar.w * ar.cell, side = Mathf.Sign(Vector2.Dot(P(x, z) - p, left));
                        float inner = Mathf.Max(0, side * turn), outer = Mathf.Max(0, -side * turn);
                        float bed = .8f * S(hw + .6f, hw - .6f, d);
                        float bar = Mathf.Max(inner * .75f, ford * .7f) * S(hw + 3.2f, hw + .8f, d) + .3f * S(.45f, .72f, Fbm(x, z, 1 / 9f, 2, 811)) * S(hw + 1.8f, hw + .2f, d);
                        float cut = outer * .6f * S(hw + 2.4f, hw + .3f, d) * S(.3f, .6f, Fbm(x, z, 1 / 7f, 2, 812));
                        stamps[cell, 0] = Mathf.Max(stamps[cell, 0], bed); stamps[cell, 1] = Mathf.Max(stamps[cell, 1], bar); stamps[cell, 2] = Mathf.Max(stamps[cell, 2], cut);
                    });
                }
            for (int p = 0; p < GrassPonds.Length; p++)
            {
                var pd = GrassPonds[p]; var outline = outlines[p]; float far = 0; foreach (float rad in outline) far = Mathf.Max(far, rad);
                ForGrid(ar, pd.c.x, pd.c.y, far + 5, (cell, d) =>
                {
                    float x = ar.x0 + cell % ar.w * ar.cell, z = ar.z0 + cell / ar.w * ar.cell, rad = OutlineAt(outline, pd.c, P(x, z));
                    float beach = .6f * S(.55f, .7f, Fbm(pd.c.x + (x - pd.c.x) / Mathf.Max(d, .1f) * 20, pd.c.y + (z - pd.c.y) / Mathf.Max(d, .1f) * 20, 1 / 14f, 1, 813 + p));
                    stamps[cell, 0] = Mathf.Max(stamps[cell, 0], .85f * S(rad + .8f, rad - 1, d));
                    stamps[cell, 1] = Mathf.Max(stamps[cell, 1], Mathf.Max(beach * S(rad + 3, rad + .5f, d), .35f * S(.45f, .72f, Fbm(x, z, 1 / 9f, 2, 811)) * S(rad + 2.5f, rad, d)));
                });
            }
            foreach (var z in GrassZones)
            {
                if (z.kind != "copse") continue;
                ForGrid(ar, z.x, z.z, z.r + 6, (k, d) =>
                {
                    float x = ar.x0 + k % ar.w * ar.cell, y = ar.z0 + k / ar.w * ar.cell;
                    float pockets = S(.36f, .73f, Fbm(x, y, 1 / 12f, 3, 803));
                    float raggedEdge = d + (Fbm(x, y, 1 / 27f, 2, 804) - .5f) * 22;
                    stamps[k, 3] = Mathf.Max(stamps[k, 3], .48f * pockets * S(z.r + 4, z.r * .42f, raggedEdge));
                });
            }
            foreach (var trail in GrassTrails)
            {
                var line = Spline(trail, 1.5f);
                for (int k = 0; k < line.Count; k++)
                {
                    var t = (line[Mathf.Min(k + 1, line.Count - 1)] - line[Mathf.Max(k - 1, 0)]).normalized; var p = line[k] + new Vector2(-t.y, t.x) * (Noise(k * .03f, trail.Length) - .5f) * 10;
                    float wear = .26f * S(.27f, .72f, Fbm(p.x, p.y, 1 / 11f, 2, 805));
                    Put(p.x, p.y, 1.8f, 2, d => wear * S(1.8f, .35f, d));
                }
            }
            int painted = 0;
            System.Threading.Tasks.Parallel.For(0, ar.h, j =>
            {
                var cur = new float[layers]; int mine = 0;
                for (int i = 0; i < ar.w; i++)
                {
                    int k = j * ar.w + i; float x = ar.x0 + i * ar.cell, z = ar.z0 + j * ar.cell;
                    float dist = ToEdge(x, z), land = S(5, 30, dist), water = S(0, 3, dist); if (water <= 0) continue;
                    float sum = 0; for (int c = 0; c < 4; c++) sum += stamps[k, c];
                    float bareRock = alpha[j, i, Biomes.MountainRock];
                    float limestone = alpha[j, i, Biomes.Limestone];
                    float soil = alpha[j, i, Biomes.DrySoil];
                    float restore = land * (1 - S(.035f, .3f, alpha[j, i, Biomes.Riverbed]))
                        * (1 - S(.12f, .38f, alpha[j, i, Biomes.Savanna] + alpha[j, i, Biomes.Sand] + alpha[j, i, Biomes.Swamp]));
                    if (sum <= 0 && (bareRock + limestone + soil) * restore < .002f) continue;
                    for (int l = 0; l < layers; l++) cur[l] = alpha[j, i, l];
                    if (restore > 0 && bareRock + limestone + soil > .002f)
                    {
                        // The earlier relief pass painted even shallow bumps as exposed rock. Keep it on steep faces.
                        float dx = (Grid(h, hr, x + 2, z) - Grid(h, hr, x - 2, z)) * .25f;
                        float dz = (Grid(h, hr, x, z + 2) - Grid(h, hr, x, z - 2)) * .25f;
                        float slope = Mathf.Sqrt(dx * dx + dz * dz);
                        float turf = restore * (1 - S(.32f, .70f, slope));
                        float removeRock = bareRock * turf, removeLimestone = limestone * turf, removeSoil = soil * restore;
                        cur[Biomes.MountainRock] -= removeRock;
                        cur[Biomes.Limestone] -= removeLimestone;
                        cur[Biomes.DrySoil] -= removeSoil;
                        cur[Biomes.Grassland] += removeRock + removeLimestone + removeSoil;
                    }
                    if (cur[Biomes.Swamp] > .05f || cur[Biomes.Sand] > .5f) water = 0; // other biomes' paint stays theirs
                    Blend(cur, Biomes.Woodland, stamps[k, 3] * land * (1 - cur[Biomes.Riverbed]));
                    Blend(cur, Biomes.DrySoil, stamps[k, 2] * land);
                    Blend(cur, Biomes.Riverbed, stamps[k, 1] * water);
                    Blend(cur, Biomes.Riverbed, stamps[k, 0] * water);
                    float total = 0; for (int l = 0; l < layers; l++) total += cur[l];
                    for (int l = 0; l < layers; l++) alpha[j, i, l] = cur[l] / Mathf.Max(total, 1e-4f);
                    mine++;
                }
                System.Threading.Interlocked.Add(ref painted, mine);
            });
            PaintRivers(runs, alpha, ar, h, hr, islands, GrassPonds, outlines, keep);
            data.SetAlphamaps(ar.i0, ar.j0, alpha);
            terrain.Flush();

            // ---- water: one terrain-clipped surface for the streams, one for the ponds, a falling sheet and its spray for each falls
            var waterRoot = GameObject.Find("Primal World/Water").transform;
            foreach (Transform old in waterRoot.Cast<Transform>().ToArray())
                if (old.name == "Grassland Streams" || old.name == "Grassland Ponds" || old.name.StartsWith("Grassland Falls")) Object.DestroyImmediate(old.gameObject);
            var surfaceMat = WaterSurfaceMaterial("Freshwater", false); // shared with the rivers and lakes, which read as deep, calm water
            EncodeWorldWater(waterRoot.Find("Rivers"), true); EncodeWorldWater(waterRoot.Find("Lakes"), false); RiverWaterCharacter(runs, waterRoot.Find("Rivers"));
            WaterSurfaces(ways, GrassPonds, outlines, pondLevel, h, hr, stoneLines, impacts.ToArray(), InRiver, out var streamSurface, out var pondSurface);
            WaterMeshObject(waterRoot, "Grassland Streams", streamSurface, surfaceMat);
            WaterMeshObject(waterRoot, "Grassland Ponds", pondSurface, surfaceMat);

            FitWaterToBanks(); // rivers and lakes onto the banks just made; bakes the water map
            landmarkGroundFresh = true; // the ground under the landmarks was just made: the bake keeps it as its new base
            BakeGrasslandLandmarks(terrain, marks);
            EditorUtility.SetDirty(data); AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            CaptureSurvey("Captures/grass_after.png", 1024, P(100, 240), 1300);
            log.AppendFormat("\n[Primal] Grassland pass in {0:0}s: {1:0.00} km2 reshaped (most {2:0.0} m, deepest cut {3:0.0} m); {4} texels painted; {5} landmarks, {6} zones; crossings: {7}.",
                clock.Elapsed.TotalSeconds, changed * Cell * Cell / 1e6f, most, deepest, painted, marks.Count, zones.Count, string.Join(", ", crossings));
            foreach (var way in ways)
                log.AppendFormat("\n  {0}: {1:0} m, surface {2:0.0} -> {3:0.0} m, {4:0.0}-{5:0.0} m wide, {6:0.00}-{7:0.00} m deep{8}", way.name, way.Length, way.surf[0], way.surf[way.surf.Length - 1],
                    way.half.Min() * 2, way.half.Max() * 2, way.depth.Min(), way.depth.Max(), way.lip >= 0 ? string.Format(", falls {0:0.0} m", way.surf[way.lip] - way.surf[way.lip + 1]) : "");
            for (int p = 0; p < GrassPonds.Length; p++) log.AppendFormat("\n  {0}: level {1:0.0} m", GrassPonds[p].name, pondLevel[p]);
            log.AppendFormat("\n  water: {0} + {1} surface vertices; {2} reed, {3} bank-stone zones", streamSurface.vertexCount, pondSurface.vertexCount, reedZones, bankZones);
            return log.ToString();
        }

        static float[] Arc(List<Vector2> line) { var arc = new float[line.Count]; for (int k = 1; k < line.Count; k++) arc[k] = arc[k - 1] + Vector2.Distance(line[k - 1], line[k]); return arc; }

        /// <summary>Box-filters an array in place over +-r entries (ends clamped).</summary>
        static void Smooth(float[] a, int r)
        {
            var src = (float[])a.Clone();
            for (int k = 0; k < a.Length; k++) { float sum = 0; for (int q = -r; q <= r; q++) sum += src[Mathf.Clamp(k + q, 0, a.Length - 1)]; a[k] = sum / (2 * r + 1); }
        }

        static int NearestWay(Waterway[] ways, Vector2 to, out int index)
        {
            int stream = 0; index = 0; float best = float.MaxValue;
            for (int s = 0; s < ways.Length; s++) for (int k = 0; k < ways[s].line.Count; k++) { float d = (ways[s].line[k] - to).sqrMagnitude; if (d < best) { best = d; stream = s; index = k; } }
            return stream;
        }

        /// <summary>A bank's added height: full along its crest, falling steeply on the face side and gently behind, rounded at the ends.</summary>
        static float BankRise(Bank b, float x, float z)
        {
            var ab = b.b - b.a; float length = ab.magnitude; var dir = ab / length; var nrm = new Vector2(-dir.y, dir.x);
            var p = P(x, z) - b.a; float t = Vector2.Dot(p, dir), across = Vector2.Dot(p, nrm), beyond = Mathf.Max(0, Mathf.Max(-t, t - length));
            bool face = Mathf.Sign(across) == Mathf.Sign(Vector2.Dot(b.face - b.a, nrm));
            float shape = face ? 1 - S(0, b.faceWidth, Mathf.Abs(across)) : 1 - S(0, b.backWidth, Mathf.Abs(across));
            return b.rise * shape * (1 - S(0, 30, beyond));
        }

        static List<Vector2> Spline(Vector2[] pts, float step)
        {
            var line = new List<Vector2>();
            for (int k = 0; k < pts.Length - 1; k++)
            {
                Vector2 p0 = pts[Mathf.Max(k - 1, 0)], p1 = pts[k], p2 = pts[k + 1], p3 = pts[Mathf.Min(k + 2, pts.Length - 1)];
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(p1, p2) / step));
                for (int q = 0; q < steps; q++) line.Add(CatmullRom(p0, p1, p2, p3, q / (float)steps));
            }
            line.Add(pts[pts.Length - 1]);
            return line;
        }

        static Vector2 Nearest(List<Vector2>[] lines, Vector2 to, out int stream, out int index)
        {
            stream = 0; index = 0; float best = float.MaxValue;
            for (int s = 0; s < lines.Length; s++) for (int k = 0; k < lines[s].Count; k++) { float d = (lines[s][k] - to).sqrMagnitude; if (d < best) { best = d; stream = s; index = k; } }
            return lines[stream][index];
        }

        static int NearestOn(List<Vector2> line, Vector2 to) { int best = 0; for (int k = 1; k < line.Count; k++) if ((line[k] - to).sqrMagnitude < (line[best] - to).sqrMagnitude) best = k; return best; }

        static float Grid(float[] a, Rect2 r, float x, float z)
        {
            float gx = Mathf.Clamp((x - r.x0) / r.cell, 0, r.w - 1.001f), gz = Mathf.Clamp((z - r.z0) / r.cell, 0, r.h - 1.001f);
            int i = (int)gx, j = (int)gz; float u = gx - i, v = gz - j; int k = j * r.w + i;
            return Mathf.Lerp(Mathf.Lerp(a[k], a[k + 1], u), Mathf.Lerp(a[k + r.w], a[k + r.w + 1], u), v);
        }

        static void ForGrid(Rect2 r, float cx, float cz, float radius, System.Action<int, float> visit)
        {
            int a0 = Mathf.Max(0, Mathf.FloorToInt((cx - radius - r.x0) / r.cell)), a1 = Mathf.Min(r.w - 1, Mathf.CeilToInt((cx + radius - r.x0) / r.cell));
            int b0 = Mathf.Max(0, Mathf.FloorToInt((cz - radius - r.z0) / r.cell)), b1 = Mathf.Min(r.h - 1, Mathf.CeilToInt((cz + radius - r.z0) / r.cell));
            for (int j = b0; j <= b1; j++) for (int i = a0; i <= a1; i++)
            {
                float dx = r.x0 + i * r.cell - cx, dz = r.z0 + j * r.cell - cz, d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d <= radius) visit(j * r.w + i, d);
            }
        }

        static void Blur(float[] a, int w, int h, int r)
        {
            var tmp = new float[a.Length];
            for (int j = 0; j < h; j++) { float sum = 0; int cnt = 0; for (int i = -r; i < w + r; i++) { if (i + r < w) { sum += a[j * w + i + r]; cnt++; } if (i - r - 1 >= 0) { sum -= a[j * w + i - r - 1]; cnt--; } if (i >= 0 && i < w) tmp[j * w + i] = sum / Mathf.Max(cnt, 1); } }
            for (int i = 0; i < w; i++) { float sum = 0; int cnt = 0; for (int j = -r; j < h + r; j++) { if (j + r < h) { sum += tmp[(j + r) * w + i]; cnt++; } if (j - r - 1 >= 0) { sum -= tmp[(j - r - 1) * w + i]; cnt--; } if (j >= 0 && j < h) a[j * w + i] = sum / Mathf.Max(cnt, 1); } }
        }

        /// <summary>Two-pass chamfer distance (in cells) to the nearest zero cell.</summary>
        static void Chamfer(float[] d, int n)
        {
            const float D = 1.41421f;
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++)
            {
                int k = j * n + i; float v = d[k];
                if (i > 0) v = Mathf.Min(v, d[k - 1] + 1);
                if (j > 0) { v = Mathf.Min(v, d[k - n] + 1); if (i > 0) v = Mathf.Min(v, d[k - n - 1] + D); if (i < n - 1) v = Mathf.Min(v, d[k - n + 1] + D); }
                d[k] = v;
            }
            for (int j = n - 1; j >= 0; j--) for (int i = n - 1; i >= 0; i--)
            {
                int k = j * n + i; float v = d[k];
                if (i < n - 1) v = Mathf.Min(v, d[k + 1] + 1);
                if (j < n - 1) { v = Mathf.Min(v, d[k + n] + 1); if (i < n - 1) v = Mathf.Min(v, d[k + n + 1] + D); if (i > 0) v = Mathf.Min(v, d[k + n - 1] + D); }
                d[k] = v;
            }
        }
    }
}

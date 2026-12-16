using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Edits on top of the biome overhaul (2026-12-03), applied to the live 6 km terrain without rebuilding it:
    /// - small-scale relief (uneven ground, low knolls, rock outcrops) where the overhaul left the land too smooth, with broad
    ///   level patches kept for building and the water, coast and camp left alone;
    /// - the swamp rebuilt as one wetland: a warped web of shallow channels, flooded woodland basins, hummocks and mud banks;
    /// - the starting grassland given back its pre-overhaul temperate-forest patches (from the backup terrain).
    /// BakeRegions writes the biome region grid the map's fog of war and the Early Access frontier read.
    /// </summary>
    public static partial class PrimalWorldGenerator
    {
        const string RegionsPath = "Assets/Resources/World/Regions.bytes";
        /// <summary>The pre-overhaul terrain: copy Backups/pre_biome_overhaul_2026-12-03/World/PrimalWorld.asset here (without its .meta) to restore the meadow; without it that step is skipped.</summary>
        const string OldWorldPath = "Assets/_Compare/OldWorld.asset";
        /// <summary>Surface of the wetland pools, metres above the sea.</summary>
        const float WetLevel = .35f;

        static T OnWorldGrid<T>(System.Func<T> body)
        {
            Half = WorldHalf; SeaY = WorldSeaY; Res = WorldRes;
            try { return body(); }
            finally { Half = BaseHalf; SeaY = BaseSeaY; Res = BaseRes; biomeGrid = null; isle = null; }
        }

        static byte[] CoastLand()
        {
            var old = LoadCoast(Range * HeightScale, Floor * HeightScale);
            var land = new byte[old.Length]; for (int k = 0; k < old.Length; k++) land[k] = (byte)(old[k] > 0 ? 1 : 0);
            return land;
        }

        // ================================================================ regions
        [MenuItem("PRIMAL/World/Bake Regions (map fog and frontier)")]
        static void BakeRegionsMenu() => Debug.Log(BakeRegions());

        /// <summary>The geographic biome of every cell of a WorldRegions.Res grid: sea, mainland biome by the blueprint's region
        /// weights, the alpine plateau, the volcanic island or the archipelago.</summary>
        public static string BakeRegions() => OnWorldGrid(() =>
        {
            if (!File.Exists(CoastPath)) return "Needs " + CoastPath + " (run the biome overhaul once).";
            var land = CoastLand(); FindIslands(land); BuildBiomeGrid();
            const int N = WorldRegions.Res; var map = new byte[N * N]; var count = new int[256];
            Parallel.For(0, N, j =>
            {
                var w = new float[Biomes.Count];
                for (int i = 0; i < N; i++)
                {
                    float x = -Half + (i + .5f) / N * 2 * Half, z = -Half + (j + .5f) / N * 2 * Half; int k = Index(x, z);
                    byte r;
                    if (land[k] == 0) r = WorldRegions.Sea;
                    else if (isle[k] == volcano) r = Biomes.Volcanic;
                    else if (isle[k] != mainland) r = WorldRegions.Archipelago;
                    else if (PlateauE(x, z) < 1.2f) r = Biomes.Snow;
                    else { BiomeWeights(x, z, w); int best = 0; for (int b = 1; b < w.Length; b++) if (w[b] > w[best]) best = b; r = (byte)best; }
                    map[j * N + i] = r;
                }
            });
            int folded = FoldPockets(map, N, 6000);
            if (!Terrain.activeTerrain) return "Open the world scene first: the grassland is outlined from its paint.";
            OutlineMeadow(map, N, Terrain.activeTerrain.terrainData);
            folded += FoldPockets(map, N, 6000);
            foreach (var r in map) count[r]++;
            Directory.CreateDirectory(Path.GetDirectoryName(RegionsPath)); File.WriteAllBytes(RegionsPath, map); AssetDatabase.ImportAsset(RegionsPath);
            var report = new System.Text.StringBuilder("[Primal] Regions baked (" + RegionsPath + ", " + folded + " stray pocket cells folded in):");
            float km2 = Sq(2 * Half / N) / 1e6f;
            for (int r = 0; r < 256; r++) if (count[r] > 0 && r != WorldRegions.Sea) report.AppendFormat(" {0} {1:0.0} km2,", WorldRegions.Name(r), count[r] * km2);
            return report.ToString();
        });

        /// <summary>The Early Access frontier stands on this outline, so the grassland is the central meadow as painted rather than the
        /// blueprint's wider weights: the largest body of grass paint, with the groves it encloses. Ground it loses joins its neighbours.</summary>
        static void OutlineMeadow(byte[] map, int n, TerrainData data)
        {
            var control = System.Array.ConvertAll(data.alphamapTextures, t => t.GetPixels32()); int a = data.alphamapWidth;
            bool Open(int k) => map[k] != WorldRegions.Sea && map[k] != WorldRegions.Archipelago && map[k] != Biomes.Snow && map[k] != Biomes.Volcanic;
            var grass = new bool[n * n];
            for (int k = 0; k < grass.Length; k++)
            {
                int p = (k / n) * a / n * a + (k % n) * a / n, best = 0, most = -1;
                for (int l = 0; l < data.alphamapLayers; l++) { var c = control[l / 4][p]; int v = l % 4 == 0 ? c.r : l % 4 == 1 ? c.g : l % 4 == 2 ? c.b : c.a; if (v > most) { most = v; best = l; } }
                grass[k] = Open(k) && best == Biomes.Grassland;
            }
            var meadow = Share(grass, n, 8, .5f);                          // mostly grass within ~50 m: drops slivers and specks
            meadow = Share(Share(meadow, n, 20, 0), n, 20, .999f);         // closes necks under ~230 m, so groves in the meadow count as inside
            for (int k = 0; k < meadow.Length; k++) meadow[k] &= Open(k);

            var seen = new bool[n * n]; var largest = new System.Collections.Generic.List<int>();
            for (int s = 0; s < meadow.Length; s++)
                if (meadow[s] && !seen[s]) { var body = Flood(n, s, seen, k => meadow[k]); if (body.Count > largest.Count) largest = body; }
            var inside = new bool[n * n]; foreach (int k in largest) inside[k] = true;
            var outside = new bool[n * n]; Flood(n, 0, outside, k => !inside[k]); // the grid's corner is sea
            for (int k = 0; k < inside.Length; k++) inside[k] |= !outside[k] && Open(k);
            EndAtGlacierRiver(inside, n);

            var orphan = new bool[n * n]; var front = new System.Collections.Generic.Queue<int>();
            for (int k = 0; k < map.Length; k++)
            {
                orphan[k] = !inside[k] && map[k] == Biomes.Grassland;
                if (inside[k]) map[k] = Biomes.Grassland;
            }
            for (int k = 0; k < map.Length; k++) if (!orphan[k] && !inside[k] && map[k] != WorldRegions.Sea) front.Enqueue(k);
            while (front.Count > 0)
            {
                int k = front.Dequeue();
                foreach (int q in new[] { k - 1, k + 1, k - n, k + n }) if (q >= 0 && q < map.Length && orphan[q]) { orphan[q] = false; map[q] = map[k]; front.Enqueue(q); }
            }
            for (int k = 0; k < map.Length; k++) if (orphan[k]) map[k] = Biomes.Woodland; // cut off from every neighbour
        }

        /// <summary>The developed meadow stops at the Glacier River: the river is cut out of the mask and only the bank the world's
        /// centre lies on is kept. It is the first strip of the river mesh (vertex pairs, bridged across lakes).</summary>
        static void EndAtGlacierRiver(bool[] inside, int n)
        {
            var v = GameObject.Find("Primal World/Water/Rivers").GetComponent<MeshFilter>().sharedMesh.vertices;
            Vector2 Mid(int i) => (new Vector2(v[i].x + v[i + 1].x, v[i].z + v[i + 1].z) / 2 + Vector2.one * Half) * (n / (2 * Half));
            for (int i = 2; i + 1 < v.Length; i += 2)
            {
                Vector2 a = Mid(i - 2), b = Mid(i); float length = Vector2.Distance(a, b);
                if (length * 2 * Half / n > 500) break; // the next river starts far away
                for (float s = 0; s <= length; s += .5f)
                {
                    var p = Vector2.Lerp(a, b, s / Mathf.Max(length, .001f));
                    for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) inside[Mathf.Clamp((int)p.y + y, 0, n - 1) * n + Mathf.Clamp((int)p.x + x, 0, n - 1)] = false;
                }
            }
            var near = new bool[n * n]; foreach (int k in Flood(n, n / 2 * n + n / 2, new bool[n * n], k => inside[k])) near[k] = true;
            System.Array.Copy(near, inside, near.Length);
        }

        /// <summary>Cells where more than <paramref name="over"/> of the square of radius <paramref name="r"/> around them is set:
        /// 0 grows a mask, .999 shrinks it, .5 smooths it.</summary>
        static bool[] Share(bool[] mask, int n, int r, float over)
        {
            var sum = new int[(n + 1) * (n + 1)]; int w = n + 1;
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) sum[(y + 1) * w + x + 1] = (mask[y * n + x] ? 1 : 0) + sum[y * w + x + 1] + sum[(y + 1) * w + x] - sum[y * w + x];
            var result = new bool[n * n];
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                int x0 = Mathf.Max(0, x - r), x1 = Mathf.Min(n, x + r + 1), y0 = Mathf.Max(0, y - r), y1 = Mathf.Min(n, y + r + 1);
                result[y * n + x] = sum[y1 * w + x1] - sum[y0 * w + x1] - sum[y1 * w + x0] + sum[y0 * w + x0] > over * (x1 - x0) * (y1 - y0);
            }
            return result;
        }

        static System.Collections.Generic.List<int> Flood(int n, int start, bool[] seen, System.Func<int, bool> into)
        {
            var cells = new System.Collections.Generic.List<int>(); var stack = new System.Collections.Generic.Stack<int>();
            seen[start] = true; stack.Push(start);
            while (stack.Count > 0)
            {
                int k = stack.Pop(); cells.Add(k); int i = k % n;
                foreach (int q in new[] { i > 0 ? k - 1 : -1, i < n - 1 ? k + 1 : -1, k - n, k + n })
                    if (q >= 0 && q < seen.Length && !seen[q] && into(q)) { seen[q] = true; stack.Push(q); }
            }
            return cells;
        }

        /// <summary>Land pockets cut off from the main body of their region and smaller than <paramref name="smallest"/> cells (slivers
        /// where no blueprint region reaches) join the region that surrounds them most. The largest piece of every region stays.</summary>
        static int FoldPockets(byte[] map, int n, int smallest)
        {
            var label = new int[map.Length]; for (int k = 0; k < label.Length; k++) label[k] = -1;
            var pieces = new System.Collections.Generic.List<(byte region, System.Collections.Generic.List<int> cells)>();
            var stack = new System.Collections.Generic.Stack<int>();
            for (int s = 0; s < map.Length; s++)
            {
                if (label[s] >= 0 || map[s] == WorldRegions.Sea) continue;
                var cells = new System.Collections.Generic.List<int>(); byte r = map[s]; label[s] = pieces.Count; stack.Push(s);
                while (stack.Count > 0)
                {
                    int k = stack.Pop(); cells.Add(k); int i = k % n;
                    foreach (int q in new[] { i > 0 ? k - 1 : -1, i < n - 1 ? k + 1 : -1, k - n, k + n })
                        if (q >= 0 && q < map.Length && label[q] < 0 && map[q] == r) { label[q] = pieces.Count; stack.Push(q); }
                }
                pieces.Add((r, cells));
            }
            var biggest = new int[256];
            foreach (var p in pieces) biggest[p.region] = Mathf.Max(biggest[p.region], p.cells.Count);
            int folded = 0;
            foreach (var p in pieces)
            {
                if (p.cells.Count >= smallest || p.cells.Count == biggest[p.region]) continue;
                var around = new int[256];
                foreach (int k in p.cells) { int i = k % n; foreach (int q in new[] { i > 0 ? k - 1 : -1, i < n - 1 ? k + 1 : -1, k - n, k + n }) if (q >= 0 && q < map.Length && map[q] != p.region && map[q] != WorldRegions.Sea) around[map[q]]++; }
                int best = -1; for (int r = 0; r < 255; r++) if (around[r] > 0 && (best < 0 || around[r] > around[best])) best = r;
                if (best < 0) continue; // an islet of its own
                foreach (int k in p.cells) map[k] = (byte)best;
                folded += p.cells.Count;
            }
            return folded;
        }

        // ================================================================ polish
        [MenuItem("PRIMAL/World/Polish Terrain (detail, swamp, starting meadow)")]
        static void PolishMenu()
        {
            if (EditorUtility.DisplayDialog("Polish terrain", "Add small-scale relief, rebuild the swamp and restore the starting meadow's forest patches on the 6 km terrain? It applies on top of the current terrain (running it twice doubles the relief): back the terrain up first.", "Polish", "Cancel")) Debug.Log(Polish());
        }

        /// <summary>How much new relief each biome takes: the smooth, open ones the most; the swamp gets its own landform.</summary>
        static float Roughen(int b) => b == Biomes.Grassland || b == Biomes.Savanna ? 1 : b == Biomes.Woodland ? .8f : b == Biomes.Tundra ? .7f
            : b == Biomes.Desert ? .5f : b == Biomes.Taiga ? .4f : b == Biomes.Rainforest ? .3f : b == Biomes.Badlands ? .25f : 0;

        /// <summary>Uneven ground, low knolls and rock outcrops, in metres. Broad level patches stay nearly flat for building.</summary>
        static float Detail(float x, float z, out float rock)
        {
            float flats = Mathf.Lerp(.3f, 1, S(.38f, .62f, Noise(x / 280 + 90, z / 280 + 40)));
            float rough = .28f * (Fbm(x, z, 1 / 6f, 2, 601) - .5f) * 2;
            float undulate = 1.2f * (Fbm(x, z, 1 / 42f, 3, 602) - .5f) * 2;
            float knolls = 4.5f * Mathf.Pow(S(.64f, .9f, Fbm(x, z, 1 / 170f, 2, 603)), 1.6f);
            rock = S(.74f, .83f, Noise(x / 85 + 60, z / 85 + 20) + .08f * (Noise(x / 12, z / 12) - .5f));
            float outcrop = rock * (.8f + 2.4f * Ridged(x, z, 1 / 11f, 2, 604));
            return rough + flats * (undulate + knolls) + outcrop;
        }

        /// <summary>The wetland: low ground cut by a warped, three-scale web of shallow channels that all join up, sunk basins of
        /// flooded woodland and raised hummocks. Metres above the sea; the water stands at WetLevel.</summary>
        static float SwampHeight(float x, float z, out float channel, out float flood, out float hummock)
        {
            float wx = x + (Fbm(x, z, 1 / 260f, 3, 711) - .5f) * 160, wz = z + (Fbm(x, z, 1 / 260f, 3, 712) - .5f) * 160;
            // the 0.5 level lines of noise run on and on and cross each other: at three scales they make a connected network
            float c1 = Mathf.Abs(2 * Noise(wx / 190 + 11, wz / 190 + 3) - 1), c2 = Mathf.Abs(2 * Noise(wx / 75 + 5, wz / 75 + 29) - 1), c3 = Mathf.Abs(2 * Noise(wx / 32 + 41, wz / 32 + 7) - 1);
            channel = Mathf.Max(S(.05f, .02f, c1), Mathf.Max(.85f * S(.06f, .025f, c2), .55f * S(.08f, .035f, c3))); // about 6, 4 and 2 m across
            flood = S(.6f, .7f, Fbm(x, z, 1 / 240f, 3, 713)); // scattered stands of flooded woodland, not a lake
            hummock = S(.66f, .8f, Noise(x / 48 + 70, z / 48 + 15)) * (1 - flood * .5f);
            float ground = 1.2f + .8f * Fbm(x, z, 1 / 210f, 3, 714) + .18f * (Fbm(x, z, 1 / 9f, 2, 715) - .5f);
            float h = Mathf.Lerp(ground, WetLevel - .4f + .1f * (Fbm(x, z, 1 / 14f, 2, 716) - .5f), flood);
            h += hummock * 1.3f * (1 - channel);
            return Mathf.Lerp(h, WetLevel - .75f, channel * (1 - .7f * hummock));
        }

        public static string Polish()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Exit Play Mode first.";
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath);
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(DataPath);
            var terrainGo = GameObject.Find("Primal World/World Terrain");
            if (!data || !terrainGo || data.heightmapResolution != WorldRes || data.alphamapLayers != Biomes.Count) return "Needs the 6 km, 20-layer terrain.";
            if (!File.Exists(CoastPath)) return "Needs " + CoastPath + ".";
            var oldWorld = AssetDatabase.LoadAssetAtPath<TerrainData>(OldWorldPath);
            return OnWorldGrid(() =>
            {
                float range = Range * HeightScale, floor = Floor * HeightScale;
                var land = CoastLand(); FindIslands(land); BuildBiomeGrid();
                var toSea = Distance(land, false); BoxBlur(toSea, 2);
                var h = new float[Res * Res];
                {
                    var raw = data.GetHeights(0, 0, Res, Res);
                    for (int j = 0; j < Res; j++) for (int i = 0; i < Res; i++) h[j * Res + i] = raw[j, i] * range - floor;
                }
                // water guard: the painted riverbeds and lake beds, widened a little
                int n = data.alphamapResolution;
                var bedTex = data.GetAlphamapTexture(Biomes.Riverbed / 4).GetPixels32(); int ch = Biomes.Riverbed % 4;
                var wet = new float[Res * Res];
                Parallel.For(0, Res, j => { for (int i = 0; i < Res; i++) { var c = bedTex[Mathf.Min(j * n / Res, n - 1) * n + Mathf.Min(i * n / Res, n - 1)]; wet[j * Res + i] = (ch == 0 ? c.r : ch == 1 ? c.g : ch == 2 ? c.b : c.a) / 255f; } });
                var river = (float[])wet.Clone(); // the actual beds, for keeping channels through the swamp
                BoxBlur(wet, 6); BoxBlur(wet, 6);
                var rocky = new float[Res * Res]; var swampShare = new float[Res * Res];
                double added = 0; int touched = 0; float most = 0; object gate = new object();

                Parallel.For(0, Res, j =>
                {
                    var w = new float[Biomes.Count]; double sum = 0; int cells = 0; float top = 0;
                    for (int i = 0; i < Res; i++)
                    {
                        int k = j * Res + i; if (land[k] == 0 || isle[k] != mainland) continue;
                        float x = X(i), z = X(j);
                        BiomeWeights(x, z, w);
                        float amount = 0; for (int b = 0; b < w.Length; b++) amount += w[b] * Roughen(b);
                        amount *= 1 - .7f * S(1.6f, 1.15f, PlateauE(x, z));
                        float guard = (1 - S(.03f, .3f, wet[k])) * S(70, 150, Mathf.Sqrt(x * x + z * z)) * S(25, 90, toSea[k]) * S(1.5f, 6, h[k]);
                        float add = Detail(x, z, out float rock) * amount * guard;
                        rocky[k] = rock * amount * guard;
                        float sw = S(.12f, .55f, w[Biomes.Swamp]) * S(10, 80, toSea[k]) * S(9, 4, h[k]); // only the low wetland floor: its rising edges keep their slopes
                        swampShare[k] = sw;
                        float nh = h[k] + add;
                        if (sw > 0)
                        {
                            float hs = SwampHeight(x, z, out _, out _, out _);
                            hs = Mathf.Lerp(hs, Mathf.Min(h[k], hs), S(.05f, .4f, river[k])); // the East River and its delta arms keep their beds
                            nh = Mathf.Lerp(nh, hs, sw);
                        }
                        if (Mathf.Abs(nh - h[k]) > .01f) { sum += Mathf.Abs(nh - h[k]); cells++; top = Mathf.Max(top, Mathf.Abs(nh - h[k])); }
                        h[k] = nh;
                    }
                    lock (gate) { added += sum; touched += cells; most = Mathf.Max(most, top); }
                });
                var heights = new float[Res, Res];
                for (int j = 0; j < Res; j++) for (int i = 0; i < Res; i++) heights[j, i] = Mathf.Clamp01((h[j * Res + i] + floor) / range);
                data.SetHeights(0, 0, heights); heights = null;

                // paint, in strips
                bool meadow = oldWorld && oldWorld.alphamapResolution == n && oldWorld.alphamapLayers >= 5;
                const int Strip = 256; long movedToForest = 0, mud = 0;
                for (int j0 = 0; j0 < n; j0 += Strip)
                {
                    var alpha = data.GetAlphamaps(0, j0, n, Strip);
                    var old = meadow ? oldWorld.GetAlphamaps(0, j0, n, Strip) : null;
                    Parallel.For(0, Strip, jj =>
                    {
                        var w = new float[Biomes.Count]; var cur = new float[Biomes.Count]; long moved = 0, muddy = 0;
                        for (int i = 0; i < n; i++)
                        {
                            float x = -Half + (i + .5f) / n * 2 * Half, z = -Half + (j0 + jj + .5f) / n * 2 * Half; int k = Index(x, z);
                            if (land[k] == 0 || isle[k] != mainland) continue;
                            for (int l = 0; l < cur.Length; l++) cur[l] = alpha[jj, i, l];
                            BiomeWeights(x, z, w);
                            // the starting grassland's old forest patches (old layers 3 temperate and 4 deep forest) become woodland again
                            if (old != null)
                            {
                                float forest = old[jj, i, 3] + old[jj, i, 4], move = cur[Biomes.Grassland] * Mathf.Clamp01(forest) * S(.3f, .7f, w[Biomes.Grassland]);
                                if (move > .01f) { cur[Biomes.Grassland] -= move; cur[Biomes.Woodland] += move; moved++; }
                            }
                            float rock = Sample(rocky, x, z);
                            if (rock > .02f) Blend(cur, Biomes.MountainRock, .65f * S(.1f, .6f, rock));
                            float sw = Sample(swampShare, x, z);
                            if (sw > .01f)
                            {
                                // repaint the wetland from its new ground: mud along every waterline, silt in the channels, dry hummocks
                                float height = Sample(h, x, z), bed = Sample(river, x, z);
                                var s = new float[Biomes.Count]; s[Biomes.Swamp] = 1;
                                float bank = 1 - S(.12f, .3f, Mathf.Abs(height - WetLevel));
                                Blend(s, Biomes.Riverbed, Mathf.Max(.9f * bank, .7f * S(WetLevel - .55f, WetLevel - .7f, height)));
                                Blend(s, Biomes.Grassland, .5f * S(1.6f, 2.3f, height));
                                Blend(s, Biomes.Woodland, .4f * S(1.9f, 2.5f, height));
                                Blend(s, Biomes.Riverbed, S(.2f, .6f, bed)); // the rivers keep their own beds
                                for (int l = 0; l < cur.Length; l++) cur[l] = Mathf.Lerp(cur[l], s[l], sw);
                                if (bank > .5f) muddy++;
                            }
                            float total = 0; for (int l = 0; l < cur.Length; l++) total += cur[l];
                            for (int l = 0; l < cur.Length; l++) alpha[jj, i, l] = cur[l] / Mathf.Max(total, 1e-4f);
                        }
                        System.Threading.Interlocked.Add(ref movedToForest, moved); System.Threading.Interlocked.Add(ref mud, muddy);
                    });
                    data.SetAlphamaps(0, j0, alpha);
                }

                var terrain = terrainGo.GetComponent<Terrain>(); terrain.Flush();
                terrain.materialTemplate = TerrainMaterial(data); // the restored woodland colour and grass cover
                int pools = RebuildWetlandPools(h, land);
                EditorUtility.SetDirty(data); AssetDatabase.SaveAssets();
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
                string regions = BakeRegions();
                return string.Format("[Primal] Terrain polished in {0:0}s: {1:0.00} km2 reshaped (mean {2:0.00} m, most {3:0.0} m); meadow forest restored on {4} texels{5}; {6} mud-bank texels; {7} wetland pool cells.\n{8}",
                    clock.Elapsed.TotalSeconds, touched * Cell * Cell / 1e6f, added / Mathf.Max(touched, 1), most, movedToForest, meadow ? "" : " (old terrain missing: skipped)", mud, pools, regions);
            });
        }

        /// <summary>The swamp's standing water: one flat sheet at WetLevel over every low cell of the wetland. The terrain cuts its shoreline.</summary>
        static int RebuildWetlandPools(float[] h, byte[] land)
        {
            var water = GameObject.Find("Primal World/Water").transform;
            var old = water.Find("Wetland Pools"); if (old) Object.DestroyImmediate(old.gameObject);
            var bog = WaterMaterial("Swamp Water", new Color(.24f, .30f, .22f));
            var pools = new MeshBuilder(); var w = new float[Biomes.Count]; const float size = 4; int cells = 0;
            for (float z = -1600; z < 1000; z += size)
            for (float x = 400; x < 2100; x += size)
            {
                BiomeWeights(x + size / 2, z + size / 2, w); if (w[Biomes.Swamp] < .1f || land[Index(x + size / 2, z + size / 2)] == 0) continue;
                float low = Mathf.Min(Mathf.Min(Sample(h, x, z), Sample(h, x + size, z + size)), Mathf.Min(Mathf.Min(Sample(h, x, z + size), Sample(h, x + size, z)), Sample(h, x + size / 2, z + size / 2)));
                if (low >= WetLevel) continue;
                Square(pools, x, z, size, SeaY + WetLevel, (a, c) => true); cells++;
            }
            WaterObject(water, "Wetland Pools", pools, bog);
            return cells;
        }
    }
}

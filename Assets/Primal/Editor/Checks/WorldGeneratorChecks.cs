using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Primal.WorldGen;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>Checks of the procedural world generator that need no scene. Results: Temp/PrimalValidation/WorldGen/results.txt.</summary>
    public static class WorldGeneratorChecks
    {
        public const string Folder = "Temp/PrimalValidation/WorldGen";
        static readonly List<string> results = new List<string>();

        static void Check(bool ok, string label) => results.Add((ok ? "PASS " : "FAIL ") + label);

        [MenuItem("PRIMAL/World/Check World Generator")]
        public static void Run()
        {
            results.Clear(); plans.Clear();
            foreach (var group in new Action[] { Settings, Noise, Land, Water })
            {
                try { group(); }
                catch (Exception e) { Check(false, group.Method.Name + " threw " + e); }
            }
            Directory.CreateDirectory(Folder); File.WriteAllLines(Folder + "/results.txt", results);
            int failures = results.Count(r => r.StartsWith("FAIL"));
            string summary = $"[World generator checks] {results.Count} checks; failures: {failures}";
            if (failures == 0) Debug.Log(summary);
            else Debug.LogError(summary + "\n" + string.Join("\n", results.Where(r => r.StartsWith("FAIL"))));
        }

        static void Settings()
        {
            var old = JsonUtility.FromJson<SaveData>("{\"id\":\"x\",\"seed\":\"7\",\"version\":6}");
            Check(old.world != null && old.world.mode == WorldMode.Preset, "A save without settings is the preset map");
            var s = WorldSettings.Procedural(); s.sizeKm2 = 37; s.sea = 61;
            var back = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(new SaveData { world = s }));
            Check(back.world.Same(s), "Settings survive saving");
            Check(!WorldSettings.Procedural().Same(s), "Different settings are told apart");
            Check(WorldSettings.Procedural().Side == 4032, "16 km2 is 4032 m");
            var wild = new WorldSettings { mode = WorldMode.Procedural, sizeKm2 = 900, sea = -5, vegetation = 0 }.Clamped();
            Check(wild.sizeKm2 == 64 && wild.sea == 15 && wild.vegetation == 25 && wild.Side == 8000, "Out-of-range settings are clamped");
            Check(SaveSystem.SeedToInt("-12") == -12 && SaveSystem.SeedToInt("0") == 0, "Numeric seeds are used as they are");
            Check(SaveSystem.SeedToInt("ab") == (23 * 31 + 'a') * 31 + 'b', "Word seeds keep their formula");
            Check(SaveSystem.SeedToInt("99999999999") != SaveSystem.SeedToInt("99999999998"), "Seeds too long for a number still differ");
            var made = SaveSystem.Create("Seed check (temporary)", " 42 ", 1);
            try { Check(made.seed == "42" && made.world.mode == WorldMode.Preset, "Seeds are trimmed, and worlds are preset unless asked"); }
            finally { SaveSystem.Delete(made); }
        }

        static void Noise()
        {
            Check(GenNoise.Hash(1, 2, 3) == 41063746u, "The hash has not changed: " + GenNoise.Hash(1, 2, 3) + "u");
            Check(GenNoise.Stream(9, 1) != GenNoise.Stream(9, 2) && GenNoise.Stream(9, 1) != GenNoise.Stream(8, 1), "Streams are separate");
            double sum = 0, least = 9, most = -9, leastRidge = 9, mostRidge = -9; int count = 0;
            for (int x = 0; x < 400; x++)
                for (int z = 0; z < 250; z++)
                {
                    double v = GenNoise.Fbm(5, x * .37, z * .37, 5), r = GenNoise.Ridged(5, x * .37, z * .37, 4);
                    sum += v; count++; least = Math.Min(least, v); most = Math.Max(most, v);
                    leastRidge = Math.Min(leastRidge, r); mostRidge = Math.Max(mostRidge, r);
                }
            Check(least >= -1 && most <= 1 && most > .4 && least < -.4, $"Layered noise stays in -1..1 and uses it ({least:0.00}..{most:0.00})");
            Check(Math.Abs(sum / count) < .05, $"Layered noise is centred ({sum / count:0.000})");
            Check(leastRidge >= 0 && mostRidge <= 1 && mostRidge > .8, $"Ridged noise stays in 0..1 and has crests ({leastRidge:0.00}..{mostRidge:0.00})");
            double jump = 0;
            foreach (double x in new[] { -1, -.5, 0, .25, 1, 7 })
                for (int i = 0; i < 50; i++)
                    jump = Math.Max(jump, Math.Abs(GenNoise.Gradient(3, x + 5e-7, i * .23 - 4) - GenNoise.Gradient(3, x - 5e-7, i * .23 - 4)));
            Check(jump < 1e-4, $"Noise has no seams ({jump:e1})");
            bool unit = true; for (int i = -500; i < 500; i++) { double u = GenNoise.Unit(4, i, -i * 3); unit &= u >= 0 && u < 1; }
            Check(unit, "Unit values are 0..1");
        }

        const int Seeds = 20;
        static readonly Dictionary<string, WorldPlan> plans = new Dictionary<string, WorldPlan>();

        /// <summary>A plan at default settings with one change, built once per run.</summary>
        static WorldPlan Plan(int seed, string field = null, int value = 0)
        {
            string key = seed + field + value;
            if (plans.TryGetValue(key, out var plan)) return plan;
            return plans[key] = WorldGenerator.Build(seed, With(field, value));
        }

        static WorldSettings With(string field, int value)
        {
            var s = WorldSettings.Procedural();
            if (field != null) typeof(WorldSettings).GetField(field).SetValue(s, value);
            return s;
        }

        /// <summary>Sizes, in cells, of the connected groups of cells that pass.</summary>
        static List<int> Groups(WorldPlan p, Func<int, bool> passes)
        {
            var seen = new bool[p.N * p.N]; var sizes = new List<int>(); var open = new Stack<int>();
            for (int s = 0; s < seen.Length; s++)
            {
                if (seen[s] || !passes(s)) continue;
                int size = 0; open.Push(s); seen[s] = true;
                while (open.Count > 0)
                {
                    int i = open.Pop(), x = i % p.N, z = i / p.N; size++;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = x + dx, nz = z + dz; if (nx < 0 || nz < 0 || nx >= p.N || nz >= p.N) continue;
                            int j = nz * p.N + nx; if (seen[j] || !passes(j)) continue;
                            seen[j] = true; open.Push(j);
                        }
                }
                sizes.Add(size);
            }
            return sizes;
        }

        static int Count(WorldPlan p, Func<int, bool> passes) => Enumerable.Range(0, p.N * p.N).Count(passes);

        static void Land()
        {
            var first = Plan(1);
            Check(first.Checksum == WorldGenerator.Build(1, WorldSettings.Procedural()).Checksum, "The same seed and settings give the same world");
            Check(first.Checksum == Task.Run(() => WorldGenerator.Build(1, WorldSettings.Procedural())).Result.Checksum, "A background thread gives the same world");
            Check(first.Checksum != Plan(2).Checksum, "Different seeds give different worlds");
            Check(first.N == 252 && first.Side == 4032, "16 km2 is 252 cells a side");
            Check(first.Index(first.Centre(777).x, first.Centre(777).z) == 777 && first.Index(-1e6, 1e6) == (first.N - 1) * first.N, "Positions and cells convert both ways and clamp");

            foreach (int sea in new[] { 15, 45, 80 })
            {
                double worst = 0; bool edge = true;
                for (int seed = 1; seed <= Seeds; seed++)
                {
                    var p = Plan(seed, "sea", sea); worst = Math.Max(worst, Math.Abs(p.SeaShare - sea / 100.0));
                    for (int k = 0; k < p.N; k++)
                        edge &= p.height[k] < 0 && p.height[(p.N - 1) * p.N + k] < 0 && p.height[k * p.N] < 0 && p.height[k * p.N + p.N - 1] < 0;
                }
                Check(worst < .03, $"Sea {sea} % gives about that much sea (worst {worst:0.000} off)");
                Check(edge, $"Sea {sea} %: every edge of the world is sea");
            }

            int mountain = 0, scattered = 0, few = 0, many = 0; double gentlest = 1;
            for (int seed = 1; seed <= Seeds; seed++)
            {
                var p = Plan(seed); Func<int, bool> high = i => p.Metres(i) > 90;
                var groups = Groups(p, high); mountain += groups.Sum(); scattered += groups.Where(g => g * 256 < 50000).Sum();
                int land = Count(p, i => p.height[i] >= 0);
                gentlest = Math.Min(gentlest, Count(p, i => p.height[i] >= 0 && p.Slope(i) < 5) / (double)land);
                var none = Plan(seed, "mountains", 0); few += Count(none, i => none.Metres(i) > 90);
                var all = Plan(seed, "mountains", 100); many += Count(all, i => all.Metres(i) > 90);
            }
            Check(mountain > 0 && scattered < mountain * .1, $"Mountains form ranges ({scattered} of {mountain} cells are scattered)");
            Check(few < many * .25, $"Mountain Density changes the mountains ({few} against {many} cells)");
            Check(gentlest > .35, $"There is plenty of gentle land (least {gentlest:0.00})");

            // A square continent has most of its coast the same distance from the world's edge.
            double square = 0;
            for (int seed = 1; seed <= Seeds; seed++)
            {
                var p = Plan(seed); var rings = new int[26]; int coast = 0;
                for (int z = 1; z < p.N - 1; z++)
                    for (int x = 1; x < p.N - 1; x++)
                    {
                        int i = z * p.N + x; if (p.IsSea(i) || !(p.IsSea(i - 1) || p.IsSea(i + 1) || p.IsSea(i - p.N) || p.IsSea(i + p.N))) continue;
                        coast++; rings[Math.Min(Math.Min(x, p.N - 1 - x), Math.Min(z, p.N - 1 - z)) * 50 / p.N]++;
                    }
                square += rings.Zip(rings.Skip(1), (a, b) => a + b).Max() / (double)coast / Seeds;
            }
            Check(square < .35, $"Coasts do not follow the square edge of the world ({square:0.00} of the coast in one narrow ring)");

            int noIslands = 0, allIslands = 0, oneLand = 0, fiveLands = 0;
            for (int seed = 1; seed <= Seeds; seed++)
            {
                int Lands(WorldPlan p, int least) => Groups(p, i => !p.IsSea(i)).Count(g => g >= least);
                noIslands += Lands(Plan(seed, "islands", 0), 4); allIslands += Lands(Plan(seed, "islands", 100), 4);
                oneLand += Lands(Plan(seed, "continents", 100), 800); fiveLands += Lands(Plan(seed, "continents", 0), 800);
            }
            Check(allIslands > noIslands * 1.5, $"Island Frequency adds islands ({noIslands} to {allIslands} over {Seeds} worlds)");
            Check(fiveLands > oneLand * 1.5, $"Continent Scale changes how many large lands there are ({fiveLands} to {oneLand} over {Seeds} worlds)");

            var stop = new CancellationTokenSource(); stop.Cancel(); bool stopped = false;
            try { WorldGenerator.Build(1, WorldSettings.Procedural(), stop.Token); } catch (OperationCanceledException) { stopped = true; }
            Check(stopped, "Building can be cancelled");
        }

        static IEnumerable<int> Around(WorldPlan p, int i)
        {
            int x = i % p.N, z = i / p.N;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    if ((dx != 0 || dz != 0) && x + dx >= 0 && z + dz >= 0 && x + dx < p.N && z + dz < p.N) yield return i + dz * p.N + dx;
        }

        static void Water()
        {
            int endless = 0, uphill = 0, narrowing = 0, buried = 0, uneven = 0, floating = 0, below = 0, lakes = 0, longRivers = 0, some = 0, most = 0, none = 0;
            foreach (int rivers in new[] { 50, 100 })
                for (int seed = 1; seed <= Seeds; seed++)
                {
                    var p = Plan(seed, "rivers", rivers); var length = new int[p.N * p.N]; int longest = 0;
                    for (int i = 0; i < length.Length; i++)
                    {
                        if (p.IsSea(i)) { if (p.water[i] != short.MinValue || p.river[i] != 0 || p.down[i] != -1) below++; continue; }
                        if (p.water[i] == short.MinValue) { if (p.river[i] != 0) buried++; continue; }
                        if (p.water[i] <= p.height[i]) buried++;
                        foreach (int j in Around(p, i))
                        {
                            if (p.IsLake(i) && p.IsLake(j) && p.water[i] != p.water[j]) uneven++;
                            if (p.water[j] == short.MinValue && (p.IsSea(j) ? p.IsLake(i) : p.height[j] <= p.water[i])) floating++;
                        }
                        if (p.IsLake(i)) { lakes++; continue; }
                        if (rivers == 100) most++; else some++;
                        int d = p.down[i];
                        if (!p.IsSea(d)) { if (p.water[d] > p.water[i]) uphill++; if (p.river[d] != 0 && p.river[d] < p.river[i]) narrowing++; }
                        int steps = 0, at = i; while (at >= 0 && !p.IsSea(at) && steps <= length.Length) { at = p.down[at]; steps++; }
                        if (at < 0 || steps > length.Length) endless++; else longest = Math.Max(longest, steps);
                    }
                    if (rivers == 50 && longest * WorldPlan.Cell > 1000) longRivers++;
                }
            for (int seed = 1; seed <= Seeds; seed++) none += Plan(seed, "rivers", 0).river.Count(r => r != 0);
            Check(endless == 0, $"Every river reaches the sea ({endless} cells do not)");
            Check(uphill == 0, $"No river runs uphill ({uphill} cells do)");
            Check(narrowing == 0, $"Rivers never narrow downstream ({narrowing} cells do)");
            Check(buried == 0, $"Fresh water lies above its bed ({buried} cells do not)");
            Check(uneven == 0, $"Each lake is level ({uneven} steps found)");
            Check(floating == 0, $"Dry ground beside fresh water is higher than the water ({floating} places are not)");
            Check(below == 0, $"The sea holds no fresh water ({below} cells do)");
            Check(none == 0 && some > 0 && most > some, $"River Density changes the rivers ({none}, {some}, {most} cells)");
            Check(longRivers >= 18, $"Most worlds have a long river ({longRivers} of {Seeds})");
            Check(lakes > 0, $"There are lakes ({lakes} cells)");
            int wet = Plan(1).rain.Sum(r => r); Check(Plan(1, "humidity", 0).rain.Sum(r => r) < wet && Plan(1, "humidity", 100).rain.Sum(r => r) > wet, "Humidity changes the rain");
        }



    }
}

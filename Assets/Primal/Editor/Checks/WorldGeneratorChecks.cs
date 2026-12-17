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
            foreach (var group in new Action[] { Settings, Noise, Land, Folds, Water, Climate, Sizes })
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
            Check(new PlanetSurface(16).Period == 5632, "16 km2 repeats every 5632 m");
            var wild = new WorldSettings { mode = WorldMode.Procedural, sizeKm2 = 900, sea = -5, vegetation = 0 }.Clamped();
            Check(wild.sizeKm2 == 128 && wild.sea == 15 && wild.vegetation == 25, "Out-of-range settings are clamped");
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
            double s3 = 0, low3 = 9, high3 = -9, jump3 = 0;
            for (int i = 0; i < 60000; i++)
            {
                double x = i * .0371 - 900, y = i % 211 * .27, z = i % 97 * .31, v = GenNoise.Fbm(5, x, y, z, 4); s3 += v; low3 = Math.Min(low3, v); high3 = Math.Max(high3, v);
                double whole = i % 40 - 20; jump3 = Math.Max(jump3, Math.Abs(GenNoise.Gradient(3, whole + 5e-7, y, z) - GenNoise.Gradient(3, whole - 5e-7, y, z)));
            }
            Check(low3 >= -1 && high3 <= 1 && high3 > .4 && low3 < -.4 && Math.Abs(s3 / 60000) < .05, $"Solid noise stays in -1..1, uses it and is centred ({low3:0.00}..{high3:0.00}, {s3 / 60000:0.000})");
            Check(jump3 < 1e-4, $"Solid noise has no seams ({jump3:e1})");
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
            var seen = new bool[p.Cells]; var sizes = new List<int>(); var open = new Stack<int>();
            for (int s = 0; s < seen.Length; s++)
            {
                if (seen[s] || !passes(s)) continue;
                int size = 0; open.Push(s); seen[s] = true;
                while (open.Count > 0)
                {
                    int i = open.Pop(); size++;
                    foreach (int j in Around(p, i)) if (!seen[j] && passes(j)) { seen[j] = true; open.Push(j); }
                }
                sizes.Add(size);
            }
            return sizes;
        }

        static int Count(WorldPlan p, Func<int, bool> passes) => Enumerable.Range(0, p.Cells).Count(passes);

        static IEnumerable<int> Around(WorldPlan p, int i)
        {
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    if (dx != 0 || dz != 0) yield return p.Step(i, dx, dz);
        }

        static void Land()
        {
            var first = Plan(1);
            Check(first.Checksum == WorldGenerator.Build(1, WorldSettings.Procedural()).Checksum, "The same seed and settings give the same world");
            Check(first.Checksum == Task.Run(() => WorldGenerator.Build(1, WorldSettings.Procedural())).Result.Checksum, "A background thread gives the same world");
            Check(first.Checksum != Plan(2).Checksum, "Different seeds give different worlds");
            Check(first.N == 352 && first.Rows == 176, "16 km2 is 352 x 176 cells");
            bool both = true; for (int i = 0; i < first.Cells; i++) { var (x, z) = first.Centre(i); both &= first.Index(x, z) == i && first.Index(-x, -z) == i && first.Index(x + 3 * first.Surface.Period, z) == i; }
            Check(both, "Positions and cells convert both ways, also from other copies of the ground");

            foreach (int sea in new[] { 15, 50, 80 })
            {
                double worst = 0; for (int seed = 1; seed <= Seeds; seed++) worst = Math.Max(worst, Math.Abs(Plan(seed, "sea", sea).SeaShare - sea / 100.0));
                Check(worst < .03, $"Sea {sea} % gives about that much sea (worst {worst:0.000} off)");
            }

            int mountain = 0, scattered = 0, few = 0, many = 0; double gentlest = 1;
            for (int seed = 1; seed <= Seeds; seed++)
            {
                var p = Plan(seed); Func<int, bool> high = i => p.Metres(i) > 90;
                var groups = Groups(p, high); mountain += groups.Sum(); scattered += groups.Where(g => g * 256 < 20000).Sum();
                int land = Count(p, i => p.height[i] >= 0);
                gentlest = Math.Min(gentlest, Count(p, i => p.height[i] >= 0 && p.Slope(i) < 5) / (double)land);
                var none = Plan(seed, "mountains", 0); few += Count(none, i => none.Metres(i) > 90);
                var all = Plan(seed, "mountains", 100); many += Count(all, i => all.Metres(i) > 90);
            }
            Check(mountain > 0 && scattered < mountain * .1, $"Mountains form ranges ({scattered} of {mountain} cells are scattered)");
            Check(few == 0 && many > mountain, $"Mountain Intensity changes the mountains ({few}, {mountain}, {many} cells)");
            Check(gentlest > .3, $"There is plenty of gentle land (least {gentlest:0.00})");

            double large = 0, small = 0; int noIslands = 0, allIslands = 0, whole = 0, broken = 0;
            for (int seed = 1; seed <= Seeds; seed++)
            {
                int Lands(WorldPlan p, int least) => Groups(p, i => !p.IsSea(i)).Count(g => g >= least);
                double Inland(WorldPlan p) => Enumerable.Range(0, p.Cells).Where(i => !p.IsSea(i)).Average(i => p.ShoreMetres(i)) / Seeds;
                double Main(WorldPlan p) { var g = Groups(p, i => !p.IsSea(i)); return g.Max() / (double)g.Sum(); }
                noIslands += Lands(Plan(seed, "islands", 0), 4); allIslands += Lands(Plan(seed, "islands", 100), 4);
                large += Inland(Plan(seed, "continents", 100)); small += Inland(Plan(seed, "continents", 0));
                whole += (int)(100 * Main(Plan(seed, "fragmentation", 0))); broken += (int)(100 * Main(Plan(seed, "fragmentation", 100)));
            }
            Check(allIslands > noIslands * 1.5, $"Island Frequency adds islands ({noIslands} to {allIslands} over {Seeds} worlds)");
            Check(large > small * 1.5, $"Continent Scale makes land wider (on average {small:0} m to {large:0} m from a coast)");
            Check(broken < whole * .8, $"Fragmentation breaks land up (the largest holds {whole / Seeds} % to {broken / Seeds} %)");

            var stop = new CancellationTokenSource(); stop.Cancel(); bool stopped = false;
            try { WorldGenerator.Build(1, WorldSettings.Procedural(), stop.Token); } catch (OperationCanceledException) { stopped = true; }
            Check(stopped, "Building can be cancelled");
        }

        /// <summary>Nothing may show where the stored half of the plane meets itself.</summary>
        static void Folds()
        {
            double across = 0, inside = 0; int acrossCount = 0, insideCount = 0, dryFolds = 0, seaBorder = 0, border = 0; double least = 1e9;
            for (int seed = 1; seed <= Seeds; seed++)
            {
                var p = Plan(seed); double half = p.Surface.Half;
                for (int i = 0; i < p.Cells; i++)
                {
                    int x = i % p.N, z = i / p.N;
                    foreach (var (dx, dz) in new[] { (1, 0), (0, 1), (0, -1) })
                    {
                        bool folds = x + dx >= p.N || z + dz >= p.Rows || z + dz < 0; if (!folds && dz < 0) continue;
                        double step = Math.Abs(p.Metres(i) - p.Metres(p.Step(i, dx, dz)));
                        if (folds) { across += step; acrossCount++; } else { inside += step; insideCount++; }
                    }
                    if (x == 0 || z == 0 || z == p.Rows - 1) { border++; if (p.IsSea(i)) seaBorder++; }
                }
                foreach (var (fx, fz) in new[] { (0.0, 0.0), (half, 0.0), (0.0, half), (half, half) })
                {
                    double near = 1e9; for (int i = 0; i < p.Cells; i++) if (!p.IsSea(i)) { var (x, z) = p.Centre(i); near = Math.Min(near, p.Surface.Distance(fx, fz, x, z)); }
                    least = Math.Min(least, near); if (near < 150) dryFolds++;
                }
            }
            double ratio = across / acrossCount / (inside / insideCount);
            Check(ratio < 1.25, $"Ground is as smooth across a fold as anywhere else ({ratio:0.00}x the usual step)");
            Check(seaBorder < border * .8, $"Land crosses the edges of the stored half freely ({seaBorder * 100 / border} % of the edge is sea)");
            Check(dryFolds == 0, $"The fold points lie in open sea (land is never nearer than {least:0} m)");
        }

        static void Water()
        {
            int endless = 0, uphill = 0, narrowing = 0, buried = 0, uneven = 0, floating = 0, below = 0, lakes = 0, longRivers = 0; double reach = 0, some = 0, most = 0, none = 0;
            foreach (int rivers in new[] { 50, 100 })
                for (int seed = 1; seed <= Seeds; seed++)
                {
                    var p = Plan(seed, "rivers", rivers); var length = new int[p.Cells]; int longest = 0;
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
                    if (rivers == 50) { reach += longest * WorldPlan.Cell / (double)Seeds; if (longest * WorldPlan.Cell > 400) longRivers++; }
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
            Check(longRivers >= 18, $"Most worlds have a river longer than 400 m ({longRivers} of {Seeds}, {reach:0} m on average)");
            Check(lakes > 0, $"There are lakes ({lakes} cells)");
            int wet = Plan(1).rain.Sum(r => r); Check(Plan(1, "humidity", 0).rain.Sum(r => r) < wet && Plan(1, "humidity", 100).rain.Sum(r => r) > wet, "Humidity changes the rain");
        }

        static void Climate()
        {
            int unnamed = 0, wrongSea = 0, hotSnow = 0, coldDesert = 0; double kinds = 0, equator = 0, poles = 0; int eq = 0, po = 0, starts = 0, near = 0;
            for (int seed = 1; seed <= Seeds; seed++)
            {
                var p = Plan(seed); var count = new int[256]; int land = 0;
                for (int i = 0; i < p.Cells; i++)
                {
                    if (p.IsSea(i) != (p.region[i] == WorldPlan.SeaRegion)) wrongSea++;
                    if (!p.IsSea(i)) { land++; count[p.region[i]]++; if (p.region[i] >= Biomes.Count) unnamed++; }
                    double s = Math.Abs(p.Latitude(i)); if (p.IsSea(i)) { if (s < .2) { equator += p.temperature[i]; eq++; } else if (s > .85) { poles += p.temperature[i]; po++; } }
                }
                kinds += count.Count(c => c > land * .02);
                if (p.region[p.start] == Biomes.Grassland && p.Slope(p.start) < 8) starts++;
                bool fresh = false; var (sx, sz) = p.Centre(p.start);
                for (int i = 0; i < p.Cells && !fresh; i++) if (p.water[i] != short.MinValue) { var (x, z) = p.Centre(i); fresh = p.Surface.Distance(sx, sz, x, z) < 500; }
                if (fresh) near++;
                var hot = Plan(seed, "temperature", 100); for (int i = 0; i < hot.Cells; i++) if (hot.region[i] == Biomes.Snow && hot.Metres(i) < 60 && Math.Abs(hot.Latitude(i)) < .8) hotSnow++;
                var cold = Plan(seed, "temperature", 0); for (int i = 0; i < cold.Cells; i++) if (cold.region[i] == Biomes.Desert && Math.Abs(cold.Latitude(i)) > .5) coldDesert++;
            }
            Check(unnamed == 0 && wrongSea == 0, "Every land cell has a known biome and every sea cell none");
            Check(kinds / Seeds >= 4, $"Worlds hold several biomes ({kinds / Seeds:0.0} on average)");
            Check(equator / eq > poles / po + 100, $"It is hot at the equator and cold at the poles ({equator / eq:0} against {poles / po:0} of 255)");
            Check(hotSnow == 0 && coldDesert == 0, $"Temperature moves the biomes ({hotSnow} snowy lowlands in hot worlds, {coldDesert} far deserts in cold ones)");
            Check(starts == Seeds, $"Every world starts on gentle grassland ({starts} of {Seeds})");
            Check(near == Seeds, $"Fresh water lies within 500 m of every start ({near} of {Seeds})");
            var rules = BiomeRules.All.Concat(new[] { new BiomeRule { paint = Biomes.Volcanic, tempMax = 1, wetMax = 1, highest = 999, slopeMax = 90, weight = 9 } }).ToArray();
            var extra = WorldGenerator.Build(1, WorldSettings.Procedural(), default, rules); Check(extra.region.Any(r => r == Biomes.Volcanic), "A new biome needs one new rule and no other change");
        }

        static void Sizes()
        {
            foreach (int km2 in new[] { 4, 32, 64, 128 })
            {
                int bad = 0, river = 0; double ms = 0, worst = 0;
                for (int seed = 1; seed <= 5; seed++)
                {
                    var clock = System.Diagnostics.Stopwatch.StartNew(); var p = WorldGenerator.Build(seed, With("sizeKm2", km2)); ms += clock.Elapsed.TotalMilliseconds / 5; worst = Math.Max(worst, clock.Elapsed.TotalMilliseconds);
                    if (Math.Abs(p.SeaShare - .5) > .03 || p.region[p.start] != Biomes.Grassland) bad++;
                    river += p.river.Count(r => r != 0);
                }
                Check(bad == 0 && river > 0, $"{km2} km2 worlds are whole ({bad} bad, {river / 5} river cells, {ms:0} ms on average, {worst:0} ms at worst)");
            }
        }
    }
}

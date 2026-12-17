using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Primal.Procedural;
using Primal.WorldGen;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>The procedural worlds specification's validation: the same seed always gives the same land, and every slider at both ends
    /// gives a world one can arrive in. Takes some minutes in the background. Results: Temp/PrimalValidation/WorldGen/procedural.txt.</summary>
    public static class ProceduralWorldChecks
    {
        const string File = WorldGeneratorChecks.Folder + "/procedural.txt";
        static readonly string[] Sliders = { "sea", "continents", "roughness", "mountains", "temperature", "humidity", "vegetation", "rivers", "islands" };
        /// <summary>Checksums of seeds 1 to 3 at the default settings. They change only with <see cref="WorldGenerator.Version"/>.</summary>
        static readonly string[] Known = { "b945c80aa6356953", "4025d7228637d9ec", "80342dd9605f79ac" };

        [MenuItem("PRIMAL/World/Check Procedural Worlds")]
        public static void Run() => Task.Run(() =>
        {
            var results = new List<string>(); var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var group in new Action<List<string>>[] { Same, Sweep, Grounds })
                try { group(results); }
                catch (Exception e) { results.Add("FAIL " + group.Method.Name + " threw " + e); }
            int failures = results.Count(r => r.StartsWith("FAIL")); string summary = $"[Procedural world checks] {results.Count} checks; failures: {failures} ({clock.Elapsed.TotalSeconds:0} s)";
            Directory.CreateDirectory(WorldGeneratorChecks.Folder); System.IO.File.WriteAllLines(File, results.Concat(new[] { summary }));
            if (failures == 0) Debug.Log(summary); else Debug.LogError(summary + "\n" + string.Join("\n", results.Where(r => r.StartsWith("FAIL"))));
        });

        static void Check(List<string> results, bool ok, string label) => results.Add((ok ? "PASS " : "FAIL ") + label);

        static WorldSettings With(int km2, string field = null, int value = 0)
        {
            var s = WorldSettings.Procedural(); s.sizeKm2 = km2; if (field != null) typeof(WorldSettings).GetField(field).SetValue(s, value); return s;
        }

        static string Wrong(WorldPlan p)
        {
            var faults = StartStage.Faults(p); bool open = false;
            for (int k = 0; k < p.N; k++) open |= !p.IsSea(p.At(k, 0)) || !p.IsSea(p.At(k, p.Rows - 1)) || !p.IsSea(p.At(0, k)) || !p.IsSea(p.At(p.N - 1, k));
            if (open) faults.Add("land touches the edge"); return faults.Count == 0 ? null : string.Join(", ", faults);
        }

        static void Same(List<string> results)
        {
            const int seeds = 200; var sums = new ulong[seeds]; var bad = new ConcurrentBag<string>(); int changed = 0;
            for (int s = 0; s < seeds; s++)
            {
                var p = WorldGenerator.Build(s + 1, With(16)); sums[s] = p.Checksum; string wrong = Wrong(p); if (wrong != null) bad.Add($"seed {s + 1}: {wrong}");
            }
            Parallel.For(0, seeds, new ParallelOptions { MaxDegreeOfParallelism = 4 }, s => { if (WorldGenerator.Build(s + 1, With(16)).Checksum != sums[s]) System.Threading.Interlocked.Increment(ref changed); });
            Check(results, bad.IsEmpty, $"{seeds} default worlds have a good start and sea all round ({string.Join("; ", bad.Take(6))})");
            Check(results, changed == 0, $"{seeds} seeds give the same land twice ({changed} changed)");
            Check(results, sums.Distinct().Count() == seeds, "Every seed gives its own land");
            string first = string.Join(" ", sums.Take(3).Select(c => c.ToString("x16"))); Check(results, first == string.Join(" ", Known), "Seeds 1 to 3 give the land they always have: " + first);
            var deep = WorldGenerator.Build(5, With(4, "vegetation", 200)); Check(results, deep.height.SequenceEqual(WorldGenerator.Build(5, With(4, "vegetation", 25)).height), "Vegetation leaves the land alone");
        }

        static void Sweep(List<string> results)
        {
            foreach (int km2 in new[] { 4, 16, 64 })
            {
                double worst = 0, sum = 0; int count = 0; var bad = new List<string>(); var all = new Dictionary<string, double>();
                foreach (string slider in Sliders)
                    foreach (bool high in new[] { false, true })
                        for (int seed = 1; seed <= 5; seed++)
                        {
                            int value = high ? slider == "sea" ? WorldSettings.MaxSea : slider == "vegetation" ? WorldSettings.MaxVegetation : 100 : slider == "sea" ? WorldSettings.MinSea : slider == "vegetation" ? WorldSettings.MinVegetation : 0;
                            var clock = System.Diagnostics.Stopwatch.StartNew(); var p = WorldGenerator.Build(seed, With(km2, slider, value)); double ms = clock.Elapsed.TotalMilliseconds; worst = Math.Max(worst, ms); sum += ms; count++;
                            string wrong = Wrong(p); if (wrong != null) bad.Add($"{slider} {value} seed {seed}: {wrong}");
                            if (slider == "sea" && Math.Abs(p.SeaShare - value / 100.0) > .04) bad.Add($"sea {value} seed {seed} gives {p.SeaShare:0.00}");
                        }
                Check(results, bad.Count == 0, $"{km2} km2: every slider at both ends, seeds 1-5 ({count} worlds, {sum / count:0} ms on average, {worst:0} at worst; {string.Join("; ", bad.Take(8))})");
            }
            var odd = new List<string>(); foreach (int v in new[] { 0, 100 }) { var s = With(16, "temperature", v); s.humidity = v; string wrong = Wrong(WorldGenerator.Build(1, s)); if (wrong != null) odd.Add(v + ": " + wrong); }
            Check(results, odd.Count == 0, $"Cold and dry together, and hot and wet, still have a grassland start ({string.Join("; ", odd)})");
        }

        static void Grounds(List<string> results)
        {
            var cases = new List<(string name, int seed, WorldSettings settings)>();
            foreach (int km2 in new[] { 4, 16, 64 }) for (int seed = 1; seed <= 5; seed++) cases.Add(($"{km2} km2 seed {seed}", seed, With(km2)));
            foreach (string slider in Sliders) foreach (int v in new[] { slider == "sea" ? 15 : slider == "vegetation" ? 25 : 0, slider == "sea" ? 80 : slider == "vegetation" ? 200 : 100 }) cases.Add(($"4 km2 {slider} {v}", 2, With(4, slider, v)));
            var bad = new List<string>(); int shallow = 0, nodes = 0, most = 0;
            foreach (var (name, seed, settings) in cases)
            {
                var g = new GroundMaker(WorldGenerator.Build(seed, settings)); string wrong = Lacks(g); if (wrong != null) bad.Add(name + ": " + wrong); most = Math.Max(most, g.features.zones.Length);
                foreach (var n in g.nodes) { nodes++; if (g.Depth(n.x, n.z) < .1) shallow++; }
            }
            Check(results, bad.Count == 0, $"{cases.Count} worlds have what a first day needs close by ({string.Join("; ", bad.Take(8))})");
            Check(results, shallow * 200 < nodes, $"Rivers hold water ({shallow} of {nodes} places are dry)"); Check(results, most <= 20000, $"Zones fit their numbers (most {most})");
            var one = new GroundMaker(WorldGenerator.Build(7, With(16))); var two = new GroundMaker(WorldGenerator.Build(7, With(16)));
            Check(results, one.heights.SequenceEqual(two.heights) && one.regions.SequenceEqual(two.regions) && one.water.texels.SequenceEqual(two.water.texels) && JsonUtility.ToJson(one.features) == JsonUtility.ToJson(two.features), "The same seed gives the same ground, water, landmarks and zones");
        }

        /// <summary>What the ground around the arrival lacks, against the specification.</summary>
        static string Lacks(GroundMaker g)
        {
            var lacks = new List<string>(); double Nearest(params string[] kinds) => g.features.zones.Where(z => kinds.Contains(z.kind)).Select(z => Math.Sqrt(z.x * z.x + z.z * z.z) - z.r).DefaultIfEmpty(1e9).Min();
            if (Nearest("copse", "watertrees") > 200) lacks.Add("no wood within 200 m"); if (Nearest("sticks") > 200) lacks.Add("no sticks within 200 m"); if (Nearest("thicket") > 200) lacks.Add("no berries within 200 m");
            if (Nearest("flint") > 400) lacks.Add("no flint within 400 m"); if (Nearest("stone") > 400) lacks.Add("no stone within 400 m"); if (Nearest("den") < 350) lacks.Add("a den within 350 m");
            double high = g.Height(-g.X0, -g.Z0); if (high < 1 || g.Depth(-g.X0, -g.Z0) > 0) lacks.Add($"the arrival is wet ({high:0.0} m)");
            float sea = (float)((WorldPlan.SeaLevel - GroundMaker.Foot) / GroundMaker.Tall); bool rim = false;
            for (int k = 0; k < g.Res; k++) rim |= g.heights[k] >= sea || g.heights[(g.Res - 1) * g.Res + k] >= sea || g.heights[k * g.Res] >= sea || g.heights[k * g.Res + g.Res - 1] >= sea;
            if (rim) lacks.Add("the edge is dry"); if (g.heights.Max() >= 1 || g.heights.Min() <= 0) lacks.Add("the terrain is too low for its mountains"); return lacks.Count == 0 ? null : string.Join(", ", lacks);
        }
    }
}

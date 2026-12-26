using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Primal.Caves.EditorTools
{
    /// <summary>Generates many caves and sums up what came out. Uses no Unity types, so it also runs outside the editor.</summary>
    public static class CaveSweepReport
    {
        public static string Run(int firstSeed, int seeds, CaveSizeSettings size, out int failed)
        {
            var ok = new List<CaveGenerationResult>();
            var reasons = new Dictionary<string, int>();
            var used = new Dictionary<string, int>();
            var prints = new HashSet<ulong>();
            int changed = 0, overlapping = 0;
            double slowest = 0, total = 0;
            ulong combined = 0;

            for (int seed = firstSeed; seed < firstSeed + seeds; seed++)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var cave = CaveGenerator.Generate(seed, size);
                double ms = watch.Elapsed.TotalMilliseconds;
                total += ms;
                slowest = Math.Max(slowest, ms);
                foreach (var f in cave.Failures) Count(reasons, f);
                if (!cave.Ok) continue;

                ok.Add(cave);
                ulong print = CaveGenerator.Fingerprint(cave.Layout);
                prints.Add(print);
                combined = combined * 31 + print;
                if (CaveGenerator.Fingerprint(CaveGenerator.Generate(seed, size).Layout) != print) changed++;
                if (SharedGround(cave.Layout) > 0) overlapping++;
                foreach (var m in cave.Layout.Modules) Count(used, m.Def.Id);
            }

            failed = seeds - ok.Count + changed + overlapping;
            var sb = new StringBuilder();
            sb.AppendLine("== " + size.Name + ": " + size.Chambers + " chambers, " + size.Junctions + " junctions, " + size.Loops + " loops, " + size.DeadEnds + "+ dead ends");
            sb.AppendLine("valid caves: " + ok.Count + "/" + seeds + "   different: " + prints.Count + "   changed when repeated: " + changed + "   modules sharing ground: " + overlapping);
            if (ok.Count > 0)
            {
                sb.AppendLine("modules: " + Span(ok, c => c.Report.Modules) + "   dead ends: " + Span(ok, c => c.Report.DeadEnds) + "   pillars: " + Span(ok, c => c.Report.Pillars)
                    + "   loops: " + Span(ok, c => c.Report.Loops) + "   loop spans: " + Spans(ok));
                sb.AppendLine("longest passage run: " + ok.Max(c => c.Report.LongestPassageRun) + "   farthest from a chamber: " + ok.Max(c => c.Report.FarthestFromChamber)
                    + " modules   depth: " + Span(ok, c => c.Report.Depth));
                sb.AppendLine("largest socket gap: " + (ok.Max(c => c.Report.MaxPositionError) * 1000).ToString("0.000") + " mm, " + ok.Max(c => c.Report.MaxHeadingError).ToString("0.0000")
                    + " degrees, floor step " + (ok.Max(c => c.Report.MaxFloorError) * 1000).ToString("0.000") + " mm   thinnest rock: " + ok.Min(c => c.Report.MinClearance).ToString("0.00") + " m");
                sb.AppendLine("steepest floor: " + ok.Max(c => c.Report.SteepestSlope).ToString("0.0") + " degrees   lowest floor: " + ok.Min(c => c.Report.Lowest).ToString("0.0") + " m (" + ok.Average(c => c.Report.Lowest).ToString("0.0")
                    + " average)   highest: " + ok.Max(c => c.Report.Highest).ToString("0.0") + " m (" + ok.Average(c => c.Report.Highest).ToString("0.0") + " average)");
                sb.AppendLine("attempts: " + Span(ok, c => c.Attempts) + "   time: " + (total / seeds).ToString("0") + " ms average, " + slowest.ToString("0") + " ms slowest");
                sb.AppendLine("modules used: " + used.Count + " of " + CaveModuleLibrary.Default.All.Count
                    + "   never used: " + string.Join(", ", CaveModuleLibrary.Default.All.Select(d => d.Id).Where(id => !used.ContainsKey(id))));
                sb.AppendLine("fingerprint: " + combined.ToString("x16"));
            }
            sb.AppendLine("failed attempts: " + string.Join(", ", reasons.OrderByDescending(k => k.Value).Take(8).Select(k => k.Value + " " + k.Key)));
            return sb.ToString();
        }

        static void Count(Dictionary<string, int> counts, string key) => counts[key] = counts.TryGetValue(key, out int c) ? c + 1 : 1;

        static string Span(List<CaveGenerationResult> caves, Func<CaveGenerationResult, int> value) =>
            caves.Min(value) + "-" + caves.Max(value) + " (" + caves.Average(value).ToString("0.0") + ")";

        /// <summary>How far apart in the tree the rooms joined by loops are: "distance x count".</summary>
        static string Spans(List<CaveGenerationResult> caves) => string.Join(", ",
            caves.SelectMany(c => c.Plan.Loops.Select(l => c.Plan.TreeDistance(l.A, l.B))).GroupBy(d => d).OrderBy(g => g.Key).Select(g => g.Key + "x" + g.Count()));

        /// <summary>
        /// Points of a 0.3 m lattice that lie inside two modules. This does not use the edge tests that the generator and
        /// the validator share, so it would catch a mistake in them.
        /// </summary>
        public static int SharedGround(CaveLayout layout)
        {
            const double step = 0.3;
            var seen = new HashSet<long>();
            int shared = 0;
            foreach (var m in layout.Modules)
            {
                int x0 = (int)Math.Floor(m.Outline.Min(p => p.X) / step), x1 = (int)Math.Ceiling(m.Outline.Max(p => p.X) / step);
                int y0 = (int)Math.Floor(m.Outline.Min(p => p.Y) / step), y1 = (int)Math.Ceiling(m.Outline.Max(p => p.Y) / step);
                for (int x = x0; x <= x1; x++)
                    for (int y = y0; y <= y1; y++)
                    {
                        var p = new CaveVec2(x * step, y * step);
                        if (CaveGeometry.PointInPolygon(p, m.Outline) && CaveGeometry.BoundaryDistance(p, m.Outline) > 0.02 && !seen.Add(((long)x << 32) ^ (uint)y)) shared++;
                    }
            }
            return shared;
        }
    }
}

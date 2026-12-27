using System;
using System.Collections.Generic;

namespace Primal.Caves
{
    /// <summary>
    /// Gives a finished plan-view layout its heights. Every room gets one level floor, and the passages between two rooms
    /// share out the climb. Because heights belong to rooms, loops always meet. The entrance is at height 0 and the cave
    /// mostly goes down from there.
    /// </summary>
    public static class CaveHeights
    {
        /// <summary>How much of the steepest allowed climb a run of passages is aimed at: from this far down to this far up.</summary>
        const double DownShare = 0.85, UpShare = 0.35;
        /// <summary>How unevenly a run shares its climb, as a part of the steepest slope.</summary>
        const double Unevenness = 0.45;

        /// <summary>The passages between two rooms, in walking order.</summary>
        sealed class Run
        {
            public int From, To;
            public readonly List<(CavePlacedModule Module, int Entry)> Passages = new List<(CavePlacedModule, int)>();
            /// <summary>Metres that count towards the climb. See <see cref="StepLength"/>.</summary>
            public double Length;
        }

        public static void Apply(CaveLayout layout, CaveRandom rng, double maxSlope)
        {
            double steepest = Math.Tan(maxSlope * Math.PI / 180.0);
            var runs = FindRuns(layout);
            var heights = RoomHeights(layout, runs, rng, steepest);
            foreach (var m in layout.Modules)
            {
                if (m.PlanNode < 0) continue;
                for (int i = 0; i < m.Floor.Length; i++) m.Floor[i] = heights[m.Index];
                foreach (var s in m.Sockets) s.Floor = heights[m.Index];
            }
            foreach (var run in runs) Slope(run, heights[run.From], heights[run.To], rng, steepest);
        }

        static List<Run> FindRuns(CaveLayout layout)
        {
            var runs = new List<Run>();
            var walked = new HashSet<int>();
            foreach (var room in layout.Modules)
            {
                if (room.PlanNode < 0) continue;
                foreach (var s in room.Sockets)
                {
                    if (!s.Linked || walked.Contains(s.LinkModule)) continue;
                    var run = new Run { From = room.Index };
                    var at = layout.Modules[s.LinkModule];
                    int entry = s.LinkSocket;
                    while (at.PlanNode < 0)
                    {
                        walked.Add(at.Index);
                        run.Passages.Add((at, entry));
                        for (int i = 0; i < Steps(at); i++) run.Length += StepLength(at, i);
                        var far = at.Sockets[1 - entry];
                        entry = far.LinkSocket;
                        at = layout.Modules[far.LinkModule];
                    }
                    run.To = at.Index;
                    runs.Add(run);
                }
            }
            return runs;
        }

        static double[] RoomHeights(CaveLayout layout, List<Run> runs, CaveRandom rng, double steepest)
        {
            // A height to aim for in every room, outwards from the entrance.
            var heights = new double[layout.Modules.Count];
            var seen = new HashSet<int> { layout.EntranceModule };
            var queue = new Queue<int>();
            queue.Enqueue(layout.EntranceModule);
            while (queue.Count > 0)
            {
                int at = queue.Dequeue();
                foreach (var run in runs)
                {
                    if (run.From != at && run.To != at) continue;
                    int to = run.From == at ? run.To : run.From;
                    if (!seen.Add(to)) continue;
                    double share = -DownShare + rng.NextDouble() * (DownShare + UpShare);
                    heights[to] = heights[at] + share * steepest * run.Length;
                    queue.Enqueue(to);
                }
            }

            // A loop may ask for more than its passages can climb. Lower rooms until every run can be walked.
            for (bool changed = true; changed;)
            {
                changed = false;
                foreach (var run in runs)
                {
                    double climb = steepest * run.Length;
                    if (heights[run.From] > heights[run.To] + climb + 1e-9) { heights[run.From] = heights[run.To] + climb; changed = true; }
                    if (heights[run.To] > heights[run.From] + climb + 1e-9) { heights[run.To] = heights[run.From] + climb; changed = true; }
                }
            }

            double entrance = heights[layout.EntranceModule];
            for (int i = 0; i < heights.Length; i++) heights[i] -= entrance;
            return heights;
        }

        /// <summary>Shares a climb over the steps of a run: some steeper, some flatter, none over the limit.</summary>
        static void Slope(Run run, double from, double to, CaveRandom rng, double steepest)
        {
            if (run.Passages.Count == 0) return;
            double mean = (to - from) / run.Length, average = 0, largest = 0;
            var extra = new List<double>();
            foreach (var (m, _) in run.Passages) for (int i = 0; i < Steps(m); i++) extra.Add((rng.NextDouble() * 2.0 - 1.0) * Unevenness * steepest);

            int k = 0;
            foreach (var (m, entry) in run.Passages) for (int i = 0; i < Steps(m); i++) average += extra[k++] * StepLength(m, Ordered(m, entry, i)) / run.Length;
            for (k = 0; k < extra.Count; k++) { extra[k] -= average; largest = Math.Max(largest, Math.Abs(extra[k])); }
            double room = Math.Max(0, steepest - Math.Abs(mean)), scale = largest > room ? room / largest : 1.0;

            double at = from;
            k = 0;
            for (int p = 0; p < run.Passages.Count; p++)
            {
                var (m, entry) = run.Passages[p];
                int steps = Steps(m);
                SetSection(m, entry == 0 ? 0 : steps, at);
                for (int i = 0; i < steps; i++)
                {
                    int step = Ordered(m, entry, i);
                    at += (mean + extra[k++] * scale) * StepLength(m, step);
                    if (p == run.Passages.Count - 1 && i == steps - 1) at = to;
                    SetSection(m, entry == 0 ? step + 1 : step, at);
                }
                m.Sockets[0].Floor = m.Floor[0];
                m.Sockets[1].Floor = m.Floor[steps];
            }
        }

        static int Ordered(CavePlacedModule m, int entry, int i) => entry == 0 ? i : Steps(m) - 1 - i;

        /// <summary>Steps of a passage. Its outline runs up the right-hand wall and back down the left, with a pair of points at each corner.</summary>
        public static int Steps(CavePlacedModule passage) => passage.Outline.Length / 2 - 1;

        /// <summary>The outline point on the left-hand wall across from point <paramref name="section"/> on the right.</summary>
        public static int Across(CavePlacedModule passage, int section) => passage.Outline.Length - 1 - section;

        static void SetSection(CavePlacedModule m, int section, double height)
        {
            m.Floor[section] = height;
            m.Floor[Across(m, section)] = height;
        }

        /// <summary>
        /// The two floor triangles of a step share the diagonal from the near left corner to the far right one, and each has a
        /// level edge. This is the shorter of their depths, so climb divided by it is the slope of the steeper triangle.
        /// </summary>
        public static double StepLength(CavePlacedModule m, int step)
        {
            CaveVec2 right = m.Outline[step], nextRight = m.Outline[step + 1];
            CaveVec2 left = m.Outline[Across(m, step)], nextLeft = m.Outline[Across(m, step + 1)];
            return Math.Min(LineDistance(nextRight, right, left), LineDistance(left, nextRight, nextLeft));
        }

        static double LineDistance(CaveVec2 p, CaveVec2 a, CaveVec2 b)
        {
            var along = b - a;
            return Math.Abs(along.X * (p.Y - a.Y) - along.Y * (p.X - a.X)) / along.Length;
        }
    }
}

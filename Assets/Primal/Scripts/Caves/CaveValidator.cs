using System;
using System.Collections.Generic;

namespace Primal.Caves
{
    public sealed class CaveValidationReport
    {
        public readonly List<string> Errors = new List<string>();
        public bool Ok => Errors.Count == 0;

        public int Modules, Passages, Chambers, Junctions, DeadEnds, Pillars;
        /// <summary>Independent loops in the finished cave, counted from its links and not from the plan.</summary>
        public int Loops;
        public int LongestPassageRun;
        /// <summary>Most modules between any part of the cave and its nearest chamber.</summary>
        public int FarthestFromChamber;
        /// <summary>Most modules between the entrance and any part of the cave.</summary>
        public int Depth;
        public double MaxPositionError, MaxHeadingError, MaxFloorError;
        /// <summary>Steepest floor in degrees.</summary>
        public double SteepestSlope;
        /// <summary>Lowest and highest floor. The entrance is at 0.</summary>
        public double Lowest, Highest;
        /// <summary>Smallest gap between two modules that are not joined.</summary>
        public double MinClearance = double.MaxValue;
    }

    /// <summary>
    /// Checks a finished cave from its geometry and links alone: sockets line up, nothing overlaps, everything can be
    /// reached, and the rooms are joined exactly as planned.
    /// </summary>
    public static class CaveValidator
    {
        public static CaveValidationReport Validate(CaveLayout layout, CavePlan plan, CaveSizeSettings size)
        {
            var r = new CaveValidationReport();
            int n = r.Modules = layout.Modules.Count;
            if (n == 0) { r.Errors.Add("empty cave"); return r; }

            var next = new List<int>[n];
            for (int i = 0; i < n; i++) next[i] = new List<int>();
            CheckSockets(layout, r, next);
            CheckSpace(layout, r, next);
            CheckFloors(layout, size, r);

            var chambers = new List<int>();
            foreach (var m in layout.Modules)
            {
                r.Pillars += m.PillarCentres.Length;
                switch (m.Def.Kind)
                {
                    case CaveModuleKind.Passage: r.Passages++; break;
                    case CaveModuleKind.Chamber: r.Chambers++; chambers.Add(m.Index); break;
                    case CaveModuleKind.Junction: r.Junctions++; break;
                    default: r.DeadEnds++; break;
                }
            }

            foreach (int d in Hops(next, new List<int> { layout.EntranceModule }))
            {
                if (d < 0) { r.Errors.Add("part of the cave cannot be reached from the entrance"); break; }
                r.Depth = Math.Max(r.Depth, d);
            }
            foreach (int d in Hops(next, chambers)) r.FarthestFromChamber = Math.Max(r.FarthestFromChamber, d);

            r.Loops = layout.Links.Count - n + 1;
            if (r.Loops != size.Loops) r.Errors.Add("loops " + r.Loops + ", wanted " + size.Loops);
            if (r.Chambers != size.Chambers) r.Errors.Add("chambers " + r.Chambers + ", wanted " + size.Chambers);
            if (r.Junctions != size.Junctions) r.Errors.Add("junctions " + r.Junctions + ", wanted " + size.Junctions);
            if (r.DeadEnds < size.DeadEnds) r.Errors.Add("dead ends " + r.DeadEnds + ", wanted " + size.DeadEnds);

            CheckPlan(layout, plan, r);
            if (r.LongestPassageRun > size.MaxLinearRun) r.Errors.Add("passage run of " + r.LongestPassageRun + ", limit " + size.MaxLinearRun);
            return r;
        }

        static void CheckSockets(CaveLayout layout, CaveValidationReport r, List<int>[] next)
        {
            foreach (var m in layout.Modules)
                foreach (var s in m.Sockets)
                {
                    if (layout.IsEntrance(m.Index, s.Index)) { if (s.Linked) r.Errors.Add("the entrance is blocked"); continue; }
                    if (!s.Linked) { r.Errors.Add("open socket on " + m.Def.Id); continue; }
                    var back = layout.Modules[s.LinkModule].Sockets[s.LinkSocket];
                    if (back.LinkModule != m.Index || back.LinkSocket != s.Index) r.Errors.Add("one-sided link on " + m.Def.Id);
                    if (CaveOutline.MouthEdge(m.Outline, s.Position, s.Heading, s.Width) < 0) r.Errors.Add("socket without a mouth on " + m.Def.Id);
                }

            foreach (var link in layout.Links)
            {
                var a = layout.Modules[link.ModuleA].Sockets[link.SocketA];
                var b = layout.Modules[link.ModuleB].Sockets[link.SocketB];
                if (a.Width != b.Width) r.Errors.Add("socket widths differ");
                double gap = CaveVec2.Distance(a.Position, b.Position);
                double turn = CaveHeading.Error(a.Heading, b.Heading + 180.0);
                double step = Math.Abs(a.Floor - b.Floor);
                r.MaxFloorError = Math.Max(r.MaxFloorError, step);
                if (step > CaveSpec.FloorTolerance) r.Errors.Add("floor step of " + step.ToString("0.000") + " m at a socket");
                r.MaxPositionError = Math.Max(r.MaxPositionError, gap);
                r.MaxHeadingError = Math.Max(r.MaxHeadingError, turn);
                if (gap > CaveSpec.PositionTolerance) r.Errors.Add("socket gap of " + gap.ToString("0.000") + " m");
                if (turn > CaveSpec.HeadingTolerance) r.Errors.Add("socket turned by " + turn.ToString("0.0") + " degrees");
                next[link.ModuleA].Add(link.ModuleB);
                next[link.ModuleB].Add(link.ModuleA);
            }
        }

        /// <summary>Rooms are level, passage floors stay under the slope limit, and every opening is at the height of its floor.</summary>
        static void CheckFloors(CaveLayout layout, CaveSizeSettings size, CaveValidationReport r)
        {
            foreach (var m in layout.Modules)
            {
                foreach (double y in m.Floor) { r.Lowest = Math.Min(r.Lowest, y); r.Highest = Math.Max(r.Highest, y); }
                foreach (var s in m.Sockets)
                {
                    int edge = CaveOutline.MouthEdge(m.Outline, s.Position, s.Heading, s.Width);
                    if (edge < 0) continue; // reported with the sockets
                    double a = m.Floor[edge], b = m.Floor[(edge + 1) % m.Floor.Length];
                    if (Math.Abs(a - s.Floor) > 1e-6 || Math.Abs(b - s.Floor) > 1e-6) r.Errors.Add("an opening of " + m.Def.Id + " is not at floor height");
                }
                if (m.PlanNode >= 0)
                {
                    foreach (double y in m.Floor) if (Math.Abs(y - m.Floor[0]) > 1e-6) { r.Errors.Add(m.Def.Id + " is not level"); break; }
                    continue;
                }
                for (int i = 0; i < CaveHeights.Steps(m); i++)
                {
                    double slope = Math.Atan2(Math.Abs(m.Floor[i + 1] - m.Floor[i]), CaveHeights.StepLength(m, i)) * 180.0 / Math.PI;
                    r.SteepestSlope = Math.Max(r.SteepestSlope, slope);
                    if (slope > size.MaxSlope + 0.01) r.Errors.Add(m.Def.Id + " climbs at " + slope.ToString("0.0") + " degrees");
                }
            }
        }

        static void CheckSpace(CaveLayout layout, CaveValidationReport r, List<int>[] next)
        {
            for (int i = 0; i < layout.Modules.Count; i++)
                for (int j = i + 1; j < layout.Modules.Count; j++)
                {
                    CavePlacedModule a = layout.Modules[i], b = layout.Modules[j];
                    if (CaveVec2.Distance(a.Centre, b.Centre) > a.Radius + b.Radius + 2.0) continue;
                    if (CaveGeometry.Overlaps(a.Outline, b.Outline)) { r.Errors.Add(a.Def.Id + " overlaps " + b.Def.Id); continue; }
                    if (next[i].Contains(j)) continue;
                    double gap = CaveGeometry.MinDistance(a.Outline, b.Outline);
                    r.MinClearance = Math.Min(r.MinClearance, gap);
                    if (gap < CaveSpec.Clearance) r.Errors.Add("only " + gap.ToString("0.00") + " m of rock between " + a.Def.Id + " and " + b.Def.Id);
                }
        }

        /// <summary>Walks every passage run from room to room and compares what it finds with the plan.</summary>
        static void CheckPlan(CaveLayout layout, CavePlan plan, CaveValidationReport r)
        {
            var wanted = new List<string>();
            foreach (var node in plan.Nodes) if (node.Parent >= 0) wanted.Add(Key(node.Parent, node.Id));
            foreach (var loop in plan.Loops) wanted.Add(Key(loop.A, loop.B));

            var found = new List<string>();
            foreach (var room in layout.Modules)
            {
                if (room.PlanNode < 0) continue;
                if (room.Def.Kind != plan.Nodes[room.PlanNode].Role) r.Errors.Add("a room has the wrong kind");
                foreach (var s in room.Sockets)
                {
                    int run = 0, socket = s.LinkSocket;
                    if (!s.Linked) continue;
                    var at = layout.Modules[s.LinkModule];
                    while (at.PlanNode < 0 && run <= layout.Modules.Count)
                    {
                        run++;
                        var far = at.Sockets[1 - socket];
                        if (!far.Linked) break;
                        socket = far.LinkSocket;
                        at = layout.Modules[far.LinkModule];
                    }
                    r.LongestPassageRun = Math.Max(r.LongestPassageRun, run);
                    // Every run is walked from both ends, so keep one of the two.
                    if (at.PlanNode > room.PlanNode) found.Add(Key(room.PlanNode, at.PlanNode));
                    else if (at.PlanNode == room.PlanNode || at.PlanNode < 0) r.Errors.Add("a passage run leads nowhere new");
                }
            }
            wanted.Sort(string.CompareOrdinal);
            found.Sort(string.CompareOrdinal);
            if (string.Join(" ", wanted) != string.Join(" ", found)) r.Errors.Add("rooms are not joined as planned");
        }

        static string Key(int a, int b) => Math.Min(a, b) + "-" + Math.Max(a, b);

        /// <summary>Links between each module and the nearest of the given ones, or -1 when there is no way.</summary>
        static int[] Hops(List<int>[] next, List<int> from)
        {
            var hops = new int[next.Length];
            for (int i = 0; i < hops.Length; i++) hops[i] = -1;
            var queue = new Queue<int>();
            foreach (int i in from) { hops[i] = 0; queue.Enqueue(i); }
            while (queue.Count > 0)
            {
                int at = queue.Dequeue();
                foreach (int to in next[at])
                {
                    if (hops[to] >= 0) continue;
                    hops[to] = hops[at] + 1;
                    queue.Enqueue(to);
                }
            }
            return hops;
        }
    }
}

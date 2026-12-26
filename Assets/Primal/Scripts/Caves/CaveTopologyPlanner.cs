using System;
using System.Collections.Generic;

namespace Primal.Caves
{
    /// <summary>What one cave must contain. The presets are starting points.</summary>
    [Serializable]
    public sealed class CaveSizeSettings
    {
        public string Name = "Medium";
        /// <summary>Exact number of chambers, the entrance chamber included.</summary>
        public int Chambers = 6;
        /// <summary>Exact number of junctions.</summary>
        public int Junctions = 4;
        /// <summary>Fewest dead ends. Branches left over once the rooms run out become dead ends too.</summary>
        public int DeadEnds = 3;
        /// <summary>Exact number of loops. Each one reconnects two different branches.</summary>
        public int Loops = 3;
        /// <summary>Most passage modules in a row between two rooms.</summary>
        public int MaxLinearRun = 3;
        /// <summary>Steepest passage floor, in degrees. 0 makes a flat cave.</summary>
        public double MaxSlope = 24.0;

        public static CaveSizeSettings Small() => new CaveSizeSettings { Name = "Small", Chambers = 3, Junctions = 2, DeadEnds = 1, Loops = 1 };
        public static CaveSizeSettings Medium() => new CaveSizeSettings { Name = "Medium", Chambers = 6, Junctions = 4, DeadEnds = 3, Loops = 3 };
        public static CaveSizeSettings Large() => new CaveSizeSettings { Name = "Large", Chambers = 11, Junctions = 8, DeadEnds = 5, Loops = 5 };
    }

    public sealed class CavePlanNode
    {
        public int Id;
        public CaveModuleKind Role;
        public int Parent = -1;
        public int Depth;
        /// <summary>Passage modules wanted between the parent and this node. The build may use another number within the limit.</summary>
        public int ParentPassages;
        public readonly List<int> Children = new List<int>();
        /// <summary>Loops that end here.</summary>
        public int LoopEnds;

        /// <summary>Openings this node's module must have. The entrance also opens to the surface.</summary>
        public int Needed => 1 + Children.Count + LoopEnds;
    }

    /// <summary>The planned graph: a tree of rooms, plus the loops that join two of its branches. No geometry yet.</summary>
    public sealed class CavePlan
    {
        public readonly List<CavePlanNode> Nodes = new List<CavePlanNode>();
        /// <summary>Rooms to join with a loop, as (lower id, higher id). Neither is an ancestor of the other.</summary>
        public readonly List<(int A, int B)> Loops = new List<(int A, int B)>();

        public bool IsAncestor(int ancestor, int node)
        {
            for (int at = node; at >= 0; at = Nodes[at].Parent) if (at == ancestor) return true;
            return false;
        }

        /// <summary>Steps between two nodes along the tree.</summary>
        public int TreeDistance(int a, int b)
        {
            int steps = 0;
            for (; a != b; steps++)
            {
                if (Nodes[a].Depth >= Nodes[b].Depth) a = Nodes[a].Parent;
                else b = Nodes[b].Parent;
            }
            return steps;
        }
    }

    /// <summary>
    /// Plans the cave graph before any module is placed. Rooms are hung on open branches one by one, then pairs of rooms
    /// in different branches are chosen to be joined by loops. A draft that is too linear, or whose chambers bunch up,
    /// is thrown away.
    /// </summary>
    public static class CaveTopologyPlanner
    {
        /// <summary>Modules exist with up to four openings.</summary>
        const int MaxOpenings = 4;
        /// <summary>
        /// Most openings of a room on a loop, the loop's own included. With more, one of them nearly always ends up inside
        /// the ring with no ground to grow on.
        /// </summary>
        const int MaxLoopOpenings = 3;
        const int Drafts = 200;
        const int MaxLoopSpan = 5;

        public static CavePlan Plan(CaveRandom rng, CaveSizeSettings s)
        {
            for (int i = 0; i < Drafts; i++)
            {
                var plan = Draft(rng, s);
                if (plan != null && Problem(plan, s) == null) return plan;
            }
            return null;
        }

        static CavePlan Draft(CaveRandom rng, CaveSizeSettings s)
        {
            var plan = new CavePlan();
            int chambers = s.Chambers - 1, junctions = s.Junctions, deadEnds = 0;
            // One entry per branch still waiting for a room, holding the room it leaves from.
            var open = new List<int>();

            plan.Nodes.Add(new CavePlanNode { Role = CaveModuleKind.Chamber });
            for (int i = rng.Chance(0.6) ? 2 : 1; i > 0; i--) open.Add(0);

            while (chambers + junctions > 0)
            {
                // Shallow branches are filled first more often, which keeps the cave compact enough to reconnect.
                int slot = rng.WeightedPick(Indices(open.Count), i => 1.0 / (1.0 + plan.Nodes[open[i]].Depth * 0.4));
                int parent = open[slot];
                open.RemoveAt(slot);

                bool lastBranch = open.Count == 0, more = chambers + junctions > 1;
                var role = rng.Range(0, chambers + junctions) < junctions ? CaveModuleKind.Junction : CaveModuleKind.Chamber;
                if (lastBranch && more && junctions > 0) role = CaveModuleKind.Junction;
                else if (open.Count >= 2 && parent != 0 && deadEnds < s.DeadEnds && rng.Chance(0.15)) role = CaveModuleKind.DeadEnd;

                int branches = 0;
                if (role == CaveModuleKind.Junction) { junctions--; branches = rng.Chance(0.2) ? 3 : 2; }
                else if (role == CaveModuleKind.DeadEnd) deadEnds++;
                else
                {
                    chambers--;
                    double roll = rng.NextDouble();
                    branches = roll < 0.55 ? 0 : roll < 0.85 ? 1 : 2;
                    if (lastBranch && more) branches = Math.Max(branches, 1);
                }

                int id = AddNode(plan, rng, s, parent, role);
                for (int i = 0; i < branches; i++) open.Add(id);
            }

            if (!AddLoops(plan, rng, s.Loops, open)) return null;
            foreach (int parent in open) { AddNode(plan, rng, s, parent, CaveModuleKind.DeadEnd); deadEnds++; }
            while (deadEnds < s.DeadEnds)
            {
                var hosts = new List<int>();
                foreach (var n in plan.Nodes)
                    if (n.Id != 0 && n.Role != CaveModuleKind.DeadEnd && n.LoopEnds == 0 && n.Needed < MaxOpenings) hosts.Add(n.Id);
                if (hosts.Count == 0) return null;
                AddNode(plan, rng, s, hosts[rng.Range(0, hosts.Count)], CaveModuleKind.DeadEnd);
                deadEnds++;
            }
            return plan;
        }

        static int AddNode(CavePlan plan, CaveRandom rng, CaveSizeSettings s, int parent, CaveModuleKind role)
        {
            double roll = rng.NextDouble();
            int run = roll < 0.45 ? 1 : roll < 0.8 ? 2 : 3;
            var node = new CavePlanNode
            {
                Id = plan.Nodes.Count,
                Role = role,
                Parent = parent,
                Depth = plan.Nodes[parent].Depth + 1,
                ParentPassages = Math.Min(run, s.MaxLinearRun),
            };
            plan.Nodes.Add(node);
            plan.Nodes[parent].Children.Add(node.Id);
            return node.Id;
        }

        /// <summary>
        /// Joins rooms in different branches. A loop takes over a branch that was still open, or gives a chamber one more
        /// opening. A room takes part in one loop at most, so the loops spread out.
        /// </summary>
        static bool AddLoops(CavePlan plan, CaveRandom rng, int wanted, List<int> open)
        {
            bool Free(CavePlanNode n)
            {
                int waiting = 0;
                foreach (int id in open) if (id == n.Id) waiting++;
                return n.Id != 0 && n.Role != CaveModuleKind.DeadEnd && n.Needed + Math.Max(waiting, 1) <= MaxLoopOpenings;
            }

            var pairs = new List<(int A, int B)>();
            for (int a = 1; a < plan.Nodes.Count; a++)
                for (int b = a + 1; b < plan.Nodes.Count; b++)
                    if (Free(plan.Nodes[a]) && Free(plan.Nodes[b]) && CanJoin(plan, a, b)) pairs.Add((a, b));

            for (int made = 0; made < wanted; made++)
            {
                if (pairs.Count == 0) return false;
                var pick = rng.WeightedPick(pairs, p => 1.0 / (plan.TreeDistance(p.A, p.B) * plan.TreeDistance(p.A, p.B)));
                plan.Loops.Add(pick);
                plan.Nodes[pick.A].LoopEnds++;
                plan.Nodes[pick.B].LoopEnds++;
                open.Remove(pick.A);
                open.Remove(pick.B);
                pairs.RemoveAll(p => p.A == pick.A || p.B == pick.A || p.A == pick.B || p.B == pick.B);
            }
            return true;
        }

        static bool CanJoin(CavePlan plan, int a, int b) =>
            !plan.IsAncestor(a, b) && !plan.IsAncestor(b, a) && plan.TreeDistance(a, b) <= MaxLoopSpan;

        /// <summary>Why a plan makes a poor cave, or null when it is fine.</summary>
        public static string Problem(CavePlan plan, CaveSizeSettings s)
        {
            int n = plan.Nodes.Count;
            foreach (var node in plan.Nodes)
                if (node.Role == CaveModuleKind.Junction && node.Needed < 3) return "a junction with nothing to choose";

            // A branch counts when it leads to a chamber or joins a loop. A blind stub does not.
            var worthwhile = new bool[n];
            var chambers = new int[n];
            for (int i = n - 1; i >= 0; i--)
            {
                var node = plan.Nodes[i];
                if (node.Role == CaveModuleKind.Chamber) chambers[i]++;
                if (chambers[i] > 0 || node.LoopEnds > 0) worthwhile[i] = true;
                if (node.Parent < 0) continue;
                chambers[node.Parent] += chambers[i];
                worthwhile[node.Parent] |= worthwhile[i];
            }

            int real = 0, firstFork = -1;
            for (int i = 0; i < n; i++)
            {
                int ways = plan.Nodes[i].LoopEnds;
                foreach (int c in plan.Nodes[i].Children) if (worthwhile[c]) ways++;
                if (ways < 2) continue;
                if (firstFork < 0) firstFork = i;
                if (plan.Nodes[i].Role == CaveModuleKind.Junction) real++;
            }
            if (firstFork < 0 || plan.Nodes[firstFork].Depth > 1) return "first real choice comes too late";
            if (real * 2 < s.Junctions) return "too many junctions lead nowhere";

            // Rooms with one way in and one way out make a line however wide they are.
            for (int i = 1; i < n; i++)
            {
                int line = 0;
                for (int at = i; at > 0 && plan.Nodes[at].Needed == 2; at = plan.Nodes[at].Parent) line++;
                if (line > 2) return "too many rooms in a line";
            }

            if (s.Chambers >= 5)
            {
                foreach (int c in plan.Nodes[firstFork].Children)
                    if (chambers[c] > s.Chambers * 0.7) return "one branch holds most chambers";
                int deepest = 0;
                foreach (var node in plan.Nodes) deepest = Math.Max(deepest, node.Depth);
                var thirds = new int[3];
                foreach (var node in plan.Nodes)
                    if (node.Role == CaveModuleKind.Chamber) thirds[Math.Min(2, node.Depth * 3 / (deepest + 1))]++;
                if (thirds[0] == 0 || thirds[1] == 0 || thirds[2] == 0) return "chambers are missing from part of the cave";
            }

            for (int i = 0; i < n; i++)
            {
                int nearest = int.MaxValue;
                foreach (var node in plan.Nodes)
                    if (node.Role == CaveModuleKind.Chamber) nearest = Math.Min(nearest, plan.TreeDistance(i, node.Id));
                if (nearest > 2) return "part of the cave is far from any chamber";
            }
            return null;
        }

        static List<int> Indices(int count)
        {
            var list = new List<int>(count);
            for (int i = 0; i < count; i++) list.Add(i);
            return list;
        }
    }
}

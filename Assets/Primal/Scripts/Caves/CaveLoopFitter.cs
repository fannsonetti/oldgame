using System;
using System.Collections.Generic;

namespace Primal.Caves
{
    /// <summary>One module of a chain: a passage that may flex, or a rigid room crossed from one socket to another.</summary>
    public struct CaveChainStep
    {
        public CaveModuleDef Def;
        public int Entry;
        public int Exit;
        public double Stretch;
        public double Bend;
        /// <summary>From the entry to the exit, before any flex.</summary>
        public CavePose Rest;
        /// <summary>Points to test against taken ground: the middle line of a passage, or the walls of a room.</summary>
        public CaveVec2[] Track;

        public CaveChainStep(CaveModuleDef def, int entry, int exit)
        {
            Def = def;
            Entry = entry;
            Exit = exit;
            Stretch = 1.0;
            Bend = 0.0;
            CaveSocket a = def.Sockets[entry], b = def.Sockets[exit];
            double inward = a.Heading + 180.0;
            Rest = new CavePose(CaveVec2.Turn(b.Position - a.Position, -inward), CaveHeading.Normalise(b.Heading - inward));
            Track = def.Corridor != null ? def.Corridor.Track(entry == 1) : Array.ConvertAll(def.Outline, p => CaveVec2.Turn(p - a.Position, -inward));
        }

        public bool Flexible => Def.Corridor != null;
        public CaveWidth EntryWidth => Def.Sockets[Entry].Width;
        public CaveWidth ExitWidth => Def.Sockets[Exit].Width;

        public CavePose End(double stretch, double bend) => Flexible ? Def.Corridor.End(stretch, bend, Entry == 1) : Rest;

        /// <summary>The same module crossed the other way.</summary>
        public CaveChainStep Backwards() => new CaveChainStep(Def, Exit, Entry);

        /// <summary>The module to place, flexed where the fit asked for it.</summary>
        public CaveModuleDef Module() => Flexible ? Def.Corridor.Build(Stretch, Bend) : Def;
    }

    /// <summary>A planned room that must be part of a ring, and the ways to cross the modules that suit it.</summary>
    public sealed class CaveRingRoom
    {
        public int Node;
        /// <summary>Usual number of passages in front of this room.</summary>
        public int Run;
        /// <summary>By entry width.</summary>
        public readonly List<CaveChainStep>[] Ways = { new List<CaveChainStep>(), new List<CaveChainStep>(), new List<CaveChainStep>() };

        public CaveRingRoom(CavePlanNode node, List<CaveModuleDef> modules)
        {
            Node = node.Id;
            Run = node.ParentPassages;
            foreach (var def in modules)
            {
                if (def.Sockets.Length != node.Needed) continue;
                for (int entry = 0; entry < def.Sockets.Length; entry++)
                    for (int exit = 0; exit < def.Sockets.Length; exit++)
                        if (entry != exit) Ways[(int)def.Sockets[entry].Width].Add(new CaveChainStep(def, entry, exit));
            }
        }
    }

    /// <summary>
    /// Finds the ring of modules that closes a loop. The ring leaves one open socket, runs through every room that is still
    /// to be built on both branches, and comes back to another open socket. Many random first and second halves are laid
    /// out over free ground, halves whose ends nearly meet are joined, and their passages are then flexed a little until
    /// they meet exactly.
    /// </summary>
    public sealed class CaveLoopFitter
    {
        /// <summary>Halves laid out from each side.</summary>
        const int Samples = 500;
        /// <summary>Rough matches are plenty at this number.</summary>
        const int EnoughRough = 1500;
        /// <summary>Rings worked out exactly before giving up.</summary>
        const int MaxExact = 40;
        const int Iterations = 10;
        /// <summary>Metres that one degree of heading error counts as.</summary>
        const double DegreeWeight = 0.08;
        /// <summary>How far off a rough ring may be, for each passage in it that can take up the difference.</summary>
        const double MissPerPassage = 0.8, TurnPerPassage = 10.0;
        /// <summary>Halves are matched on a lattice this coarse, looking one cell to every side.</summary>
        const double Cell = 3.5;
        const int HeadingCells = 9;

        readonly List<CaveChainStep>[] passages = { new List<CaveChainStep>(), new List<CaveChainStep>(), new List<CaveChainStep>() };

        struct Half
        {
            public CaveChainStep[] Steps;
            public int Passages;
            public CavePose End;
            public CaveWidth Width;
        }

        public CaveLoopFitter(CaveModuleLibrary library)
        {
            foreach (var def in library.Passages)
                for (int entry = 0; entry < 2; entry++)
                    if (def.Corridor != null) passages[(int)def.Sockets[entry].Width].Add(new CaveChainStep(def, entry, 1 - entry));
        }

        /// <summary>
        /// Rings from one opening round to the other, best first, each one worked out only when asked for. Both poses point
        /// out of their openings. The ring crosses the <paramref name="down"/> rooms in order, then the
        /// <paramref name="up"/> rooms in reverse. <paramref name="longest"/> is the most passages in a row, and
        /// <paramref name="wants"/> may turn a ring down before it is worked out exactly.
        /// </summary>
        public IEnumerable<CaveChainStep[]> Fit(CavePose from, CaveWidth fromWidth, CavePose to, CaveWidth toWidth,
            List<CaveRingRoom> down, List<CaveRingRoom> up, int longest, CaveGround ground, CaveRandom rng, Func<CaveChainStep[], bool> wants)
        {
            // The second half carries the passages that join the two branches.
            var lattice = new Dictionary<long, List<Half>>();
            for (int i = 0; i < Samples; i++)
            {
                if (!Lay(to, toWidth, up, true, longest, ground, rng, out var half)) continue;
                long key = Key(half.End.Position, half.End.Heading, 0, 0, 0);
                if (!lattice.TryGetValue(key, out var bucket)) lattice[key] = bucket = new List<Half>();
                bucket.Add(half);
            }
            if (lattice.Count == 0) yield break;

            var rough = new List<(double Score, int Order, Half First, Half Second)>();
            for (int i = 0; i < Samples && rough.Count < EnoughRough; i++)
            {
                if (!Lay(from, fromWidth, down, false, longest, ground, rng, out var first)) continue;
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dh = -1; dh <= 1; dh++)
                        {
                            if (!lattice.TryGetValue(Key(first.End.Position, first.End.Heading + 180.0, dx, dy, dh), out var bucket)) continue;
                            foreach (var second in bucket)
                            {
                                if (second.Width != first.Width) continue;
                                int count = first.Passages + second.Passages;
                                double miss = CaveVec2.Distance(first.End.Position, second.End.Position);
                                double turn = CaveHeading.Error(first.End.Heading + 180.0, second.End.Heading);
                                if (miss > MissPerPassage * count || turn > TurnPerPassage * count) continue;
                                rough.Add(((miss + turn * DegreeWeight) / count + rng.NextDouble() * 0.6, rough.Count, first, second));
                            }
                        }
            }
            rough.Sort((x, y) => x.Score != y.Score ? x.Score.CompareTo(y.Score) : x.Order.CompareTo(y.Order));

            var goal = new CavePose(CaveVec2.Turn(to.Position - from.Position, -from.Heading), CaveHeading.Normalise(to.Heading + 180.0 - from.Heading));
            for (int i = 0, tried = 0; i < rough.Count && tried < MaxExact; i++)
            {
                CaveChainStep[] first = rough[i].First.Steps, second = rough[i].Second.Steps;
                var ring = new CaveChainStep[first.Length + second.Length];
                Array.Copy(first, ring, first.Length);
                for (int k = 0; k < second.Length; k++) ring[ring.Length - 1 - k] = second[k].Backwards();
                if (!wants(ring)) continue;
                tried++;
                if (Flex(ring, goal)) yield return ring;
            }
        }

        /// <summary>Lays random passages and rooms one after another. False when they run into taken ground.</summary>
        bool Lay(CavePose at, CaveWidth width, List<CaveRingRoom> rooms, bool joining, int longest, CaveGround ground, CaveRandom rng, out Half half)
        {
            half = default;
            var steps = new List<CaveChainStep>();
            var start = at.Position;
            for (int r = 0; r < rooms.Count + (joining ? 1 : 0); r++)
            {
                var room = r < rooms.Count ? rooms[r] : null;
                int run = room != null && rng.Chance(0.5) ? Math.Min(room.Run, longest) : rng.Range(1, longest + 1);
                for (int i = 0; i < run; i++)
                {
                    var options = passages[(int)width];
                    var step = options[rng.Range(0, options.Count)];
                    // One more draw when the pick is rare or a repeat, so common shapes stay common.
                    if (step.Def.Weight < 1.0 || i > 0 && step.Def == steps[steps.Count - 1].Def) step = options[rng.Range(0, options.Count)];
                    if (!Clear(at, step, ground, start)) return false;
                    steps.Add(step);
                    at = at.Then(step.Rest);
                    width = step.ExitWidth;
                    half.Passages++;
                }
                if (room == null) break;

                var ways = room.Ways[(int)width];
                if (ways.Count == 0) return false;
                var way = ways[rng.Range(0, ways.Count)];
                if (!Clear(at, way, ground, start)) return false;
                steps.Add(way);
                at = at.Then(way.Rest);
                width = way.ExitWidth;
            }
            half.Steps = steps.ToArray();
            half.End = at;
            half.Width = width;
            return true;
        }

        /// <summary>True when a module laid from this pose stays off taken ground. The first metres from the start are the opening itself.</summary>
        static bool Clear(CavePose at, CaveChainStep step, CaveGround ground, CaveVec2 start)
        {
            double r = -at.Heading * Math.PI / 180.0, c = Math.Cos(r), s = Math.Sin(r);
            foreach (var local in step.Track)
            {
                var p = new CaveVec2(at.Position.X + local.X * c - local.Y * s, at.Position.Y + local.X * s + local.Y * c);
                if (step.Flexible ? !ground.FreeForPassage(p) && CaveVec2.Distance(p, start) > 2.6 : !ground.FreeForWall(p)) return false;
            }
            return true;
        }

        static long Key(CaveVec2 p, double heading, int dx, int dy, int dh)
        {
            long x = (long)Math.Floor(p.X / Cell) + dx, y = (long)Math.Floor(p.Y / Cell) + dy;
            long h = ((long)Math.Floor((CaveHeading.Normalise(heading) + 180.0) * HeadingCells / 360.0) + dh + HeadingCells) % HeadingCells;
            return ((x + 100000) * 1000000 + y + 100000) * HeadingCells + h;
        }

        static CavePose EndOf(CaveChainStep[] chain, double[] flex)
        {
            var pose = new CavePose(new CaveVec2(0, 0), 0);
            for (int i = 0; i < chain.Length; i++)
                pose = pose.Then(chain[i].End(1.0 + flex[2 * i] * 0.2, flex[2 * i + 1] * CaveCorridor.MaxBend));
            return pose;
        }

        static void Miss(CavePose end, CavePose goal, double[] into)
        {
            into[0] = end.Position.X - goal.Position.X;
            into[1] = end.Position.Y - goal.Position.Y;
            into[2] = CaveHeading.Normalise(end.Heading - goal.Heading) * DegreeWeight;
        }

        /// <summary>
        /// Moves the stretch and bend of every passage by the smallest amounts that bring the end onto the goal
        /// (Gauss-Newton). False when that needs more flex than a passage allows.
        /// </summary>
        static bool Flex(CaveChainStep[] chain, CavePose goal)
        {
            int n = chain.Length * 2;
            var flex = new double[n];
            var miss = new double[3];
            var moved = new double[3];
            var j = new double[3, n];
            const double h = 1e-4;

            for (int round = 0; round < Iterations; round++)
            {
                Miss(EndOf(chain, flex), goal, miss);
                double left = Math.Abs(miss[0]) + Math.Abs(miss[1]) + Math.Abs(miss[2]);
                // A chain that can reach the goal is close after a few rounds. The rest are up against their limits.
                if (round == 3 && left > 0.2) return false;
                if (left < 1e-6)
                {
                    for (int i = 0; i < chain.Length; i++)
                    {
                        chain[i].Stretch = 1.0 + flex[2 * i] * 0.2;
                        chain[i].Bend = flex[2 * i + 1] * CaveCorridor.MaxBend;
                    }
                    return true;
                }

                for (int k = 0; k < n; k++)
                {
                    double keep = flex[k];
                    flex[k] = keep + h;
                    Miss(EndOf(chain, flex), goal, moved);
                    flex[k] = keep;
                    for (int r = 0; r < 3; r++) j[r, k] = (moved[r] - miss[r]) / h;
                }

                // Smallest step: solve (J Jt) y = -miss, then step = Jt y.
                var a = new double[3, 4];
                for (int r = 0; r < 3; r++)
                {
                    for (int c = 0; c < 3; c++)
                    {
                        double sum = r == c ? 1e-9 : 0;
                        for (int k = 0; k < n; k++) sum += j[r, k] * j[c, k];
                        a[r, c] = sum;
                    }
                    a[r, 3] = -miss[r];
                }
                if (!Solve3(a)) return false;
                for (int k = 0; k < n; k++)
                {
                    double v = flex[k] + j[0, k] * a[0, 3] + j[1, k] * a[1, 3] + j[2, k] * a[2, 3];
                    double low = -1.0, high = k % 2 == 0 ? (CaveCorridor.MaxStretch - 1.0) / 0.2 : 1.0;
                    flex[k] = v < low ? low : v > high ? high : v;
                }
            }
            return false;
        }

        /// <summary>Gauss-Jordan on a 3x4 system. The answer is left in the last column.</summary>
        static bool Solve3(double[,] a)
        {
            for (int c = 0; c < 3; c++)
            {
                int best = c;
                for (int r = c + 1; r < 3; r++) if (Math.Abs(a[r, c]) > Math.Abs(a[best, c])) best = r;
                if (Math.Abs(a[best, c]) < 1e-12) return false;
                for (int k = 0; k < 4; k++) { double t = a[c, k]; a[c, k] = a[best, k]; a[best, k] = t; }
                for (int r = 0; r < 3; r++)
                {
                    if (r == c) continue;
                    double f = a[r, c] / a[c, c];
                    for (int k = c; k < 4; k++) a[r, k] -= f * a[c, k];
                }
            }
            for (int r = 0; r < 3; r++) a[r, 3] /= a[r, r];
            return true;
        }
    }
}

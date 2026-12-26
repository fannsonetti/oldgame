using System;
using System.Collections.Generic;

namespace Primal.Caves
{
    /// <summary>
    /// Builds a <see cref="CavePlan"/> out of predefined modules. A module is turned so that one of its sockets faces the
    /// open socket it joins, at whatever angle that gives, and is kept only if it stays clear of everything else. Loops
    /// are built first, each as one whole ring; the other branches then grow off them one room at a time. When something
    /// cannot be placed, the last few parts are taken down and built differently.
    /// </summary>
    public sealed class CaveAssembler
    {
        /// <summary>Placements tried for one run of passages before trying another.</summary>
        const int RoomBudget = 80;
        /// <summary>Times the build may step back without getting any further before the attempt is given up.</summary>
        const int StepsBack = 5;
        /// <summary>Most parts taken down in one step back.</summary>
        const int MostPartsBack = 6;
        /// <summary>Length of ground kept free in front of the entrance.</summary>
        const double EntranceClear = 12.0;

        /// <summary>Length of ground kept free in front of every other opening that still waits for a module.</summary>
        const double ApronLength = 5.0;

        struct SocketRef
        {
            public int Module;
            public int Socket;
            public SocketRef(int module, int socket) { Module = module; Socket = socket; }
        }

        /// <summary>Set for a module that is placed as part of a loop: where the loop ends, and the socket it goes on through.</summary>
        struct LoopStep
        {
            public bool Closing;
            public bool Last;
            public SocketRef Target;
            public int Exit;
        }

        readonly CaveModuleLibrary library;
        readonly CaveLoopFitter fitter;
        readonly CaveRandom rng;
        readonly CavePlan plan;
        readonly CaveSizeSettings size;
        readonly CaveLayout layout = new CaveLayout();
        readonly CaveGround ground = new CaveGround();
        readonly int[] moduleOf;
        CavePlacedModule approach;
        int budget;

        /// <summary>Why the attempt failed. Empty on success.</summary>
        public string Failure = "";

        public CaveAssembler(CaveModuleLibrary library, CaveLoopFitter fitter, CaveRandom rng, CavePlan plan, CaveSizeSettings size)
        {
            this.library = library;
            this.fitter = fitter;
            this.rng = rng;
            this.plan = plan;
            this.size = size;
            moduleOf = new int[plan.Nodes.Count];
            for (int i = 0; i < moduleOf.Length; i++) moduleOf[i] = -1;
        }

        /// <summary>Places every room, passage and loop of the plan, or returns null and says why in <see cref="Failure"/>.</summary>
        public CaveLayout Run()
        {
            if (!PlaceEntrance()) return Fail("entrance");
            var parts = Parts();
            var marks = new (int Modules, int Links)[parts.Count];
            var failures = new int[parts.Count];
            int back = 0, furthest = -1;
            for (int i = 0; i < parts.Count; i++)
            {
                marks[i] = (layout.Modules.Count, layout.Links.Count);
                bool ring = parts[i].Loop >= 0;
                if (ring ? PlaceRing(plan.Loops[parts[i].Loop]) : PlaceBranch(plan.Nodes[parts[i].Node]))
                {
                    if (i > furthest) { furthest = i; back = 0; }
                    continue;
                }
                if (++back > StepsBack) return Fail(ring ? "loop" : "room (" + plan.Nodes[parts[i].Node].Role + ")");

                // The more often this part fails, the further back the build starts again.
                failures[i] = failures[i] % MostPartsBack + 1;
                int to = Math.Max(0, i - failures[i]);
                RollBack(marks[to].Modules, marks[to].Links);
                for (int id = 0; id < moduleOf.Length; id++) if (moduleOf[id] >= layout.Modules.Count) moduleOf[id] = -1;
                i = to - 1;
            }
            return layout;
        }

        /// <summary>What to build, in order: rings with the rooms that lead to them, then other rooms, dead ends last.</summary>
        List<(int Loop, int Node)> Parts()
        {
            var parts = new List<(int, int)>();
            var done = new bool[plan.Nodes.Count];
            done[0] = true;
            void Room(int id)
            {
                if (done[id]) return;
                Room(plan.Nodes[id].Parent);
                done[id] = true;
                parts.Add((-1, id));
            }

            var loops = new List<(int Depth, int Index)>();
            for (int i = 0; i < plan.Loops.Count; i++) loops.Add((plan.Nodes[Fork(plan.Loops[i])].Depth, i));
            loops.Sort((x, y) => x.Depth != y.Depth ? x.Depth.CompareTo(y.Depth) : x.Index.CompareTo(y.Index));
            foreach (var loop in loops)
            {
                var ends = plan.Loops[loop.Index];
                Room(Fork(ends));
                for (int at = ends.A; !done[at]; at = plan.Nodes[at].Parent) done[at] = true;
                for (int at = ends.B; !done[at]; at = plan.Nodes[at].Parent) done[at] = true;
                parts.Add((loop.Index, -1));
            }
            foreach (var node in plan.Nodes) if (node.Role != CaveModuleKind.DeadEnd) Room(node.Id);
            foreach (var node in plan.Nodes) Room(node.Id);
            return parts;
        }

        /// <summary>The room where the two branches of a loop part.</summary>
        int Fork((int A, int B) loop)
        {
            int at = loop.A;
            while (!plan.IsAncestor(at, loop.B)) at = plan.Nodes[at].Parent;
            return at;
        }

        CaveLayout Fail(string why) { Failure = why; return null; }

        bool PlaceEntrance()
        {
            var fits = new List<CaveModuleDef>();
            foreach (var def in library.Chambers) if (def.Sockets.Length == plan.Nodes[0].Needed) fits.Add(def);
            if (fits.Count == 0) return false;
            var room = Instantiate(rng.WeightedPick(fits, d => d.Weight), new CaveVec2(0, 0), rng.NextDouble() * 360.0, 0);
            Add(room);
            moduleOf[0] = room.Index;
            layout.EntranceModule = room.Index;
            layout.EntranceSocket = 0;

            // Nothing may be built across the way in.
            approach = Strip(room.Sockets[0], EntranceClear);
            return true;
        }

        static CavePlacedModule Strip(CaveSocketInstance mouth, double length)
        {
            double half = CaveSpec.WidthMetres(mouth.Width) * 0.5;
            var strip = new CaveModuleDef
            {
                Outline = new[] { new CaveVec2(half, 0.05), new CaveVec2(half, length), new CaveVec2(-half, length), new CaveVec2(-half, 0.05) },
            };
            return Instantiate(strip, mouth.Position, mouth.Heading, -1);
        }

        bool PlaceBranch(CavePlanNode node)
        {
            var starts = Free(moduleOf[node.Parent]);
            rng.Shuffle(starts);
            foreach (var start in starts)
                foreach (int run in Runs(node))
                {
                    budget = RoomBudget;
                    if (Passages(start, run, null, end => PlaceRoom(end, node))) return true;
                }
            return false;
        }

        /// <summary>The planned number of passages first, then the other lengths the limit allows.</summary>
        List<int> Runs(CavePlanNode node)
        {
            var runs = new List<int> { node.ParentPassages };
            for (int run = 1; run <= size.MaxLinearRun; run++) if (run != node.ParentPassages) runs.Add(run);
            return runs;
        }

        static CaveVec2 InFront(CaveVec2 position, double heading) => position + CaveVec2.FromHeading(heading) * ApronLength;

        /// <summary>Adds the planned number of passages from an opening, then calls <paramref name="finish"/> at the far end.</summary>
        bool Passages(SocketRef from, int left, string previous, Func<SocketRef, bool> finish)
        {
            if (left == 0) return finish(from);

            var width = Socket(from).Width;
            var options = new List<(double Key, CaveModuleDef Def, int Entry)>();
            foreach (var def in library.Passages)
                for (int entry = 0; entry < 2; entry++)
                {
                    if (def.Sockets[entry].Width != width) continue;
                    // Lower keys go first. Rare passages and repeats of the last one drift to the back.
                    double key = rng.NextDouble() / (def.Weight * (def.Id == previous ? 0.25 : 1.0));
                    options.Add((key, def, entry));
                }
            options.Sort((x, y) => x.Key.CompareTo(y.Key));

            foreach (var option in options)
            {
                if (budget <= 0) return false;
                int modules = layout.Modules.Count, links = layout.Links.Count;
                var placed = Attach(option.Def, option.Entry, from, -1);
                if (placed == null) continue;
                if (Passages(new SocketRef(placed.Index, 1 - option.Entry), left - 1, option.Def.Id, finish)) return true;
                RollBack(modules, links);
            }
            return false;
        }

        bool PlaceRoom(SocketRef from, CavePlanNode node)
        {
            var width = Socket(from).Width;
            var options = new List<(double Key, CaveModuleDef Def, int Entry)>();
            foreach (var def in library.Kind(node.Role))
            {
                if (def.Sockets.Length != node.Needed) continue;
                for (int entry = 0; entry < def.Sockets.Length; entry++)
                    if (def.Sockets[entry].Width == width) options.Add((rng.NextDouble() / def.Weight, def, entry));
            }
            options.Sort((x, y) => x.Key.CompareTo(y.Key));

            foreach (var option in options)
            {
                if (budget <= 0) return false;
                var placed = Attach(option.Def, option.Entry, from, node.Id);
                if (placed == null) continue;
                moduleOf[node.Id] = placed.Index;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Builds a loop in one go: everything on both of its branches that does not stand yet, and the passages that
        /// join them.
        /// </summary>
        bool PlaceRing((int A, int B) loop)
        {
            List<CaveRingRoom> down = Unbuilt(loop.A, out int start), up = Unbuilt(loop.B, out int end);
            var pairs = new List<(SocketRef From, SocketRef To)>();
            foreach (var from in Free(start))
                foreach (var to in Free(end))
                    if (from.Module != to.Module || from.Socket != to.Socket) pairs.Add((from, to));
            rng.Shuffle(pairs);

            ground.Clear();
            foreach (var m in layout.Modules) ground.Take(m);
            ground.Take(approach);

            foreach (var pair in pairs)
            {
                CaveSocketInstance from = Socket(pair.From), to = Socket(pair.To);
                var leaving = new CavePose(from.Position, from.Heading);
                var path = PathBetween(end, start);
                var waiting = Waiting(pair.From, pair.To);
                var rings = fitter.Fit(leaving, from.Width, new CavePose(to.Position, to.Heading), to.Width, down, up, size.MaxLinearRun, ground, rng,
                    ring => !Traps(to.Position, path, waiting, leaving, ring));
                foreach (var ring in rings) if (BuildRing(pair.From, pair.To, ring, down, up)) return true;
            }
            return false;
        }

        /// <summary>The rooms from the last standing one down to <paramref name="id"/>, in that order.</summary>
        List<CaveRingRoom> Unbuilt(int id, out int standing)
        {
            var rooms = new List<CaveRingRoom>();
            for (; moduleOf[id] < 0; id = plan.Nodes[id].Parent) rooms.Insert(0, new CaveRingRoom(plan.Nodes[id], library.Kind(plan.Nodes[id].Role)));
            standing = moduleOf[id];
            return rooms;
        }

        bool BuildRing(SocketRef from, SocketRef to, CaveChainStep[] ring, List<CaveRingRoom> down, List<CaveRingRoom> up)
        {
            int modules = layout.Modules.Count, links = layout.Links.Count, rooms = 0;
            var nodes = new List<int>();
            foreach (var r in down) nodes.Add(r.Node);
            for (int i = up.Count - 1; i >= 0; i--) nodes.Add(up[i].Node);

            for (int i = 0; i < ring.Length; i++)
            {
                var placed = Attach(ring[i].Module(), ring[i].Entry, from, ring[i].Flexible ? -1 : nodes[rooms],
                    new LoopStep { Closing = true, Last = i == ring.Length - 1, Target = to, Exit = ring[i].Exit });
                if (placed == null) { RollBack(modules, links); return false; }
                if (!ring[i].Flexible) rooms++;
                placed.InLoop = ring[i].Flexible && rooms == down.Count;
                from = new SocketRef(placed.Index, ring[i].Exit);
            }
            Join(from, to, true);
            for (int i = modules; i < layout.Modules.Count; i++)
                if (layout.Modules[i].PlanNode >= 0) moduleOf[layout.Modules[i].PlanNode] = i;
            return true;
        }

        /// <summary>Middles and openings along the shortest way between two standing modules.</summary>
        List<CaveVec2> PathBetween(int start, int end)
        {
            var cameFrom = new Dictionary<int, CaveSocketInstance> { [end] = null };
            var queue = new Queue<int>();
            queue.Enqueue(end);
            while (!cameFrom.ContainsKey(start))
            {
                int at = queue.Dequeue();
                foreach (var s in layout.Modules[at].Sockets)
                {
                    if (!s.Linked || cameFrom.ContainsKey(s.LinkModule)) continue;
                    cameFrom[s.LinkModule] = s;
                    queue.Enqueue(s.LinkModule);
                }
            }
            var path = new List<CaveVec2>();
            for (int at = start; ; at = cameFrom[at].Module)
            {
                path.Add(layout.Modules[at].Centre);
                if (at == end) return path;
                path.Add(cameFrom[at].Position);
            }
        }

        /// <summary>The space in front of the entrance and of every opening that still waits for a module, except these two.</summary>
        List<CaveVec2> Waiting(SocketRef a, SocketRef b)
        {
            var list = new List<CaveVec2>();
            foreach (var m in layout.Modules)
                foreach (var s in m.Sockets)
                    if (!s.Linked && (m.Index != a.Module || s.Index != a.Socket) && (m.Index != b.Module || s.Index != b.Socket)) list.Add(InFront(s.Position, s.Heading));
            return list;
        }

        /// <summary>
        /// True when a ring would close around an opening that still waits for a branch. The branch would have to grow
        /// inside the ring, where there is seldom enough ground for it.
        /// </summary>
        static bool Traps(CaveVec2 end, List<CaveVec2> path, List<CaveVec2> waiting, CavePose from, CaveChainStep[] chain)
        {
            var ring = new List<CaveVec2> { end };
            ring.AddRange(path);
            ring.Add(from.Position);
            var openings = new List<CaveVec2>(waiting);
            var at = from;
            foreach (var step in chain)
            {
                if (step.Flexible) ring.Add(at.Position + (at.Then(step.Rest).Position - at.Position) * 0.5);
                else
                {
                    ring.Add(at.Then(new CavePose(CaveGeometry.Centroid(step.Track), 0)).Position);
                    var entry = step.Def.Sockets[step.Entry];
                    double inward = entry.Heading + 180.0;
                    for (int s = 0; s < step.Def.Sockets.Length; s++)
                    {
                        if (s == step.Entry || s == step.Exit) continue;
                        var socket = step.Def.Sockets[s];
                        var side = at.Then(new CavePose(CaveVec2.Turn(socket.Position - entry.Position, -inward), socket.Heading - inward));
                        openings.Add(InFront(side.Position, side.Heading));
                    }
                }
                at = at.Then(step.Rest);
                ring.Add(at.Position);
            }
            var outline = ring.ToArray();
            foreach (var opening in openings) if (CaveGeometry.PointInPolygon(opening, outline)) return true;
            return false;
        }

        /// <summary>
        /// Joins a new module to an open socket through its socket <paramref name="entry"/>. Returns null when it does
        /// not fit.
        /// </summary>
        CavePlacedModule Attach(CaveModuleDef def, int entry, SocketRef to, int planNode, LoopStep loop = default)
        {
            budget--;
            var mine = def.Sockets[entry];
            var open = Socket(to);
            double rotation = CaveHeading.Normalise(open.Heading + 180.0 - mine.Heading);
            var module = Instantiate(def, open.Position - CaveVec2.Turn(mine.Position, rotation), rotation, planNode);
            if (!Fits(module, to, loop) || !KeepsOpen(module, entry, to, loop)) return null;
            Add(module);
            Join(to, new SocketRef(module.Index, entry), false);
            return module;
        }

        static CavePlacedModule Instantiate(CaveModuleDef def, CaveVec2 origin, double rotation, int planNode)
        {
            var m = new CavePlacedModule { Def = def, Origin = origin, Rotation = rotation, PlanNode = planNode };
            m.Outline = Array.ConvertAll(def.Outline, m.ToWorld);
            m.Floor = new double[m.Outline.Length];
            m.PillarCentres = Array.ConvertAll(def.PillarCentres, m.ToWorld);
            m.PillarRadii = def.PillarRadii;
            m.Sockets = new CaveSocketInstance[def.Sockets.Length];
            for (int i = 0; i < m.Sockets.Length; i++)
                m.Sockets[i] = new CaveSocketInstance
                {
                    Index = i,
                    Position = m.ToWorld(def.Sockets[i].Position),
                    Heading = CaveHeading.Normalise(def.Sockets[i].Heading + rotation),
                    Width = def.Sockets[i].Width,
                };
            m.Centre = CaveGeometry.Centroid(m.Outline);
            m.Radius = CaveGeometry.RadiusAbout(m.Centre, m.Outline);
            m.Min = m.Max = m.Outline[0];
            foreach (var p in m.Outline)
            {
                m.Min = new CaveVec2(Math.Min(m.Min.X, p.X), Math.Min(m.Min.Y, p.Y));
                m.Max = new CaveVec2(Math.Max(m.Max.X, p.X), Math.Max(m.Max.Y, p.Y));
            }
            return m;
        }

        bool Fits(CavePlacedModule module, SocketRef to, LoopStep loop)
        {
            int joined = to.Module;
            if (joined != layout.EntranceModule && Blocks(module, approach, false)) return false;
            if (joined == layout.EntranceModule && CaveGeometry.Overlaps(module.Outline, approach.Outline)) return false;
            foreach (var other in layout.Modules)
                if (Blocks(module, other, other.Index == joined || loop.Last && other.Index == loop.Target.Module)) return false;
            return true;
        }

        /// <summary>True when the module leaves every waiting opening usable, its own included.</summary>
        bool KeepsOpen(CavePlacedModule module, int entry, SocketRef to, LoopStep loop)
        {
            foreach (var other in layout.Modules)
                foreach (var s in other.Sockets)
                {
                    if (s.Linked || layout.IsEntrance(other.Index, s.Index)) continue;
                    if (other.Index == to.Module && s.Index == to.Socket) continue;
                    if (loop.Closing && other.Index == loop.Target.Module && s.Index == loop.Target.Socket) continue;
                    if (s.Apron == null) s.Apron = Strip(s, ApronLength);
                    if (Blocks(module, s.Apron, true)) return false;
                }
            foreach (var s in module.Sockets)
            {
                if (s.Index == entry || loop.Closing && s.Index == loop.Exit) continue;
                s.Apron = Strip(s, ApronLength);
                if (Blocks(s.Apron, approach, true)) return false;
                foreach (var other in layout.Modules) if (Blocks(s.Apron, other, true)) return false;
            }
            return true;
        }

        static bool Blocks(CavePlacedModule a, CavePlacedModule b, bool joined)
        {
            const double gap = CaveSpec.Clearance;
            if (a.Min.X > b.Max.X + gap || b.Min.X > a.Max.X + gap || a.Min.Y > b.Max.Y + gap || b.Min.Y > a.Max.Y + gap) return false;
            if (CaveGeometry.Overlaps(a.Outline, b.Outline)) return true;
            return !joined && CaveGeometry.CloserThan(a.Outline, b.Outline, gap);
        }

        void Add(CavePlacedModule module)
        {
            module.Index = layout.Modules.Count;
            foreach (var s in module.Sockets) s.Module = module.Index;
            layout.Modules.Add(module);
        }

        void Join(SocketRef a, SocketRef b, bool loop)
        {
            layout.Links.Add(new CaveLink { ModuleA = a.Module, SocketA = a.Socket, ModuleB = b.Module, SocketB = b.Socket, IsLoop = loop });
            SetLink(a, b.Module, b.Socket);
            SetLink(b, a.Module, a.Socket);
        }

        void SetLink(SocketRef s, int module, int socket)
        {
            var instance = Socket(s);
            instance.LinkModule = module;
            instance.LinkSocket = socket;
        }

        /// <summary>Undoes everything placed since the layout had this many modules and links.</summary>
        void RollBack(int modules, int links)
        {
            for (int i = layout.Links.Count - 1; i >= links; i--)
            {
                var link = layout.Links[i];
                SetLink(new SocketRef(link.ModuleA, link.SocketA), -1, -1);
                SetLink(new SocketRef(link.ModuleB, link.SocketB), -1, -1);
                layout.Links.RemoveAt(i);
            }
            layout.Modules.RemoveRange(modules, layout.Modules.Count - modules);
        }

        List<SocketRef> Free(int module)
        {
            var free = new List<SocketRef>();
            foreach (var s in layout.Modules[module].Sockets)
                if (!s.Linked && !layout.IsEntrance(module, s.Index)) free.Add(new SocketRef(module, s.Index));
            return free;
        }

        CaveSocketInstance Socket(SocketRef r) => layout.Modules[r.Module].Sockets[r.Socket];
    }
}

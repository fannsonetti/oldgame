using System.Collections.Generic;
using UnityEngine;

namespace Primal.Caves
{
    /// <summary>
    /// Flat coloured drawings of a cave's structure: module boundaries, sockets and connections. They are meshes and not
    /// gizmos, so they show in the Game view and in pictures too.
    /// </summary>
    public static class CaveDebugMesh
    {
        static readonly Color Boundary = new Color(0.2f, 0.85f, 1f);
        static readonly Color Pillar = new Color(1f, 0.85f, 0.2f);
        static readonly Color Branch = Color.white;
        static readonly Color Loop = new Color(1f, 0.25f, 0.95f);
        static readonly Color Entrance = new Color(0.3f, 1f, 0.3f);
        static readonly Color Unlinked = Color.red;
        static readonly Color DeadEnd = new Color(0.45f, 0.45f, 0.45f);
        static readonly Color[] Spots = { new Color(0.45f, 0.8f, 0.45f), new Color(0.35f, 0.6f, 1f), new Color(1f, 0.5f, 0.15f) };
        static readonly Color[] Widths = { new Color(1f, 0.6f, 0.1f), new Color(0.35f, 0.6f, 1f), new Color(0.65f, 1f, 0.8f) };

        /// <summary>Every module's outline and pillars.</summary>
        public static Mesh Boundaries(CaveLayout layout, float above)
        {
            var draw = new Drawing(above);
            foreach (var m in layout.Modules)
            {
                for (int i = 0; i < m.Outline.Length; i++)
                {
                    int next = (i + 1) % m.Outline.Length;
                    draw.Line(m.Outline[i], m.Floor[i], m.Outline[next], m.Floor[next], 0.12, Boundary);
                }
                for (int p = 0; p < m.PillarCentres.Length; p++) draw.Disc(m.PillarCentres[p], m.Floor[0], m.PillarRadii[p], Pillar);
            }
            return draw.ToMesh("Cave boundaries");
        }

        /// <summary>A disc on every socket and a line showing its way out. Colour is the width class; red is unlinked, green the entrance.</summary>
        public static Mesh Sockets(CaveLayout layout, float above)
        {
            var draw = new Drawing(above);
            foreach (var m in layout.Modules)
                foreach (var s in m.Sockets)
                {
                    bool entrance = layout.IsEntrance(m.Index, s.Index);
                    var colour = entrance ? Entrance : s.Linked ? Widths[(int)s.Width] : Unlinked;
                    draw.Disc(s.Position, s.Floor, entrance ? 0.8 : 0.35, colour);
                    draw.Line(s.Position, s.Floor, s.Position + CaveVec2.FromHeading(s.Heading) * (entrance ? 3.0 : 1.0), s.Floor, 0.16, colour);
                }
            return draw.ToMesh("Cave sockets");
        }

        /// <summary>Every place ore can be, as large as the largest deposit it has room for. Green is small, blue medium, orange large.</summary>
        public static Mesh OreSpots(CaveLayout layout, float above)
        {
            var draw = new Drawing(above);
            foreach (var m in layout.Modules)
                foreach (var s in m.Def.OreSpots)
                    draw.Disc(m.ToWorld(CaveOres.Middle(s, s.Largest)), m.Floor[0], CaveOres.ReachOf(s.Largest), Spots[(int)s.Largest]);
            return draw.ToMesh("Cave ore spots");
        }

        /// <summary>The cave as a graph: a line from the middle of each module through its sockets. The passage that closes each loop is magenta.</summary>
        public static Mesh Connections(CaveLayout layout, float above)
        {
            var draw = new Drawing(above);
            foreach (var link in layout.Links)
            {
                CavePlacedModule a = layout.Modules[link.ModuleA], b = layout.Modules[link.ModuleB];
                var colour = a.InLoop || b.InLoop ? Loop : Branch;
                var socket = a.Sockets[link.SocketA];
                draw.Line(a.Centre, Middle(a), socket.Position, socket.Floor, 0.22, colour);
                draw.Line(socket.Position, socket.Floor, b.Centre, Middle(b), 0.22, colour);
            }
            foreach (var m in layout.Modules)
                if (m.PlanNode >= 0) draw.Disc(m.Centre, m.Floor[0], m.Def.Kind == CaveModuleKind.Chamber ? 1.0 : 0.6, m.Def.Kind == CaveModuleKind.DeadEnd ? DeadEnd : Branch);
            return draw.ToMesh("Cave connections");
        }

        /// <summary>Floor height half way through a module.</summary>
        static double Middle(CavePlacedModule m)
        {
            int section = m.PlanNode < 0 ? CaveHeights.Steps(m) : 0;
            return (m.Floor[section / 2] + m.Floor[(section + 1) / 2]) * 0.5;
        }

        /// <summary>Every point is given in plan, with the height of the floor there.</summary>
        sealed class Drawing
        {
            readonly float above;
            readonly List<Vector3> points = new List<Vector3>();
            readonly List<Color> colours = new List<Color>();
            readonly List<int> triangles = new List<int>();

            public Drawing(float above) { this.above = above; }

            int Point(CaveVec2 p, double floor, Color c)
            {
                points.Add(new Vector3((float)p.X, (float)floor + above, (float)p.Y));
                colours.Add(c);
                return points.Count - 1;
            }

            public void Line(CaveVec2 a, double floorA, CaveVec2 b, double floorB, double width, Color c)
            {
                var along = b - a;
                if (along.Length < 1e-6) return;
                var side = new CaveVec2(-along.Y, along.X) * (width * 0.5 / along.Length);
                int i = Point(a + side, floorA, c); Point(b + side, floorB, c); Point(b - side, floorB, c); Point(a - side, floorA, c);
                triangles.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }

            public void Disc(CaveVec2 centre, double floor, double radius, Color c)
            {
                const int sides = 14;
                int middle = Point(centre, floor, c);
                for (int k = 0; k < sides; k++) Point(centre + CaveVec2.FromHeading(k * 360.0 / sides) * radius, floor, c);
                for (int k = 0; k < sides; k++) triangles.AddRange(new[] { middle, middle + 1 + k, middle + 1 + (k + 1) % sides });
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
                mesh.SetVertices(points);
                mesh.SetColors(colours);
                mesh.SetTriangles(triangles, 0);
                return mesh;
            }
        }
    }
}

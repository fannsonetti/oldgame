using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Primal.Caves
{
    /// <summary>Placeholder blockout meshes for cave layout tests. Floor, walls, optional ceiling and pillars.</summary>
    public static class CaveBlockoutMesh
    {
        const int PillarSidesMin = 8;
        const int MaxUInt16Vertices = 65000;
        const double AreaEps = 1e-6;
        const float EntranceLintelHeight = 2.6f;

        /// <summary>
        /// Floor, walls and optional ceiling of one placed module, in Unity world space. Walls are left open at linked
        /// sockets and at the entrance. Lintels close the gap above an opening when the neighbour is lower.
        /// </summary>
        public static Mesh Build(CaveLayout layout, int index, bool ceiling)
        {
            CavePlacedModule module = (layout != null && index >= 0 && index < layout.Modules.Count) ? layout.Modules[index] : null;
            if (module == null || module.Def == null) return new Mesh { name = "CaveBlockout_None" };
            string name = "CaveBlockout_" + module.Def.Id;
            CaveVec2[] outline = module.Outline;
            if (outline == null || outline.Length < 3) return new Mesh { name = name };

            float h = (float)module.Def.Height;
            double[] floor;
            CaveVec2[] poly = NormaliseWinding(outline, module.Floor, out floor);
            var buf = new BlockoutBuffer();
            // Rooms are level. Passages slope, and are floored step by step so that no triangle reaches across a step.
            if (module.Def.Kind == CaveModuleKind.Passage)
            {
                AddSlope(buf, module, 0f, Vector3.up);
                if (ceiling) AddSlope(buf, module, h, Vector3.down);
            }
            else
            {
                AddFloor(buf, poly, (float)floor[0], Vector3.up);
                if (ceiling) AddFloor(buf, poly, (float)floor[0] + h, Vector3.down);
            }

            bool[] open = new bool[poly.Length];
            AddOpenings(buf, layout, index, poly, h, open);
            AddWalls(buf, poly, floor, h, open);

            if (module.PillarCentres != null && module.PillarRadii != null)
            {
                int count = Math.Min(module.PillarCentres.Length, module.PillarRadii.Length);
                for (int i = 0; i < count; i++)
                    if (module.PillarRadii[i] > 0) AddPillar(buf, module.PillarCentres[i], module.PillarRadii[i], (float)floor[0], h, i, !ceiling);
            }
            return buf.ToMesh(name);
        }

        /// <summary>Marks the wall edges that are openings, and adds lintels above them where the opening is taller than its neighbour.</summary>
        static void AddOpenings(BlockoutBuffer buf, CaveLayout layout, int index, CaveVec2[] poly, float h, bool[] open)
        {
            CavePlacedModule module = layout.Modules[index];
            if (module.Sockets == null) return;
            for (int s = 0; s < module.Sockets.Length; s++)
            {
                CaveSocketInstance socket = module.Sockets[s];
                if (socket == null) continue;
                bool entrance = layout.IsEntrance(index, s);
                if (!socket.Linked && !entrance) continue;

                int edge = CaveOutline.MouthEdge(poly, socket.Position, socket.Heading, socket.Width);
                if (edge < 0) continue;
                open[edge] = true;

                // Lintel bottom: the neighbour's ceiling for a link, or the doorway height for the entrance.
                float lintelFrom = h;
                if (socket.Linked)
                {
                    CavePlacedModule other = socket.LinkModule < layout.Modules.Count ? layout.Modules[socket.LinkModule] : null;
                    if (other != null && other.Def != null) lintelFrom = (float)other.Def.Height;
                }
                else
                {
                    lintelFrom = EntranceLintelHeight;
                }
                float y = (float)socket.Floor;
                if (lintelFrom < h) AddLintel(buf, poly, edge, y + lintelFrom, y + h);
            }
        }

        static void AddLintel(BlockoutBuffer buf, CaveVec2[] poly, int edge, float low, float high)
        {
            CaveVec2 a = poly[edge], b = poly[(edge + 1) % poly.Length];
            Vector3 normal;
            if (!WallNormal(a, b, out normal)) return;
            AddQuad(buf, Plan(a, low), Plan(b, low), Plan(b, high), Plan(a, high), normal);
        }

        /// <summary>Returns the loop in counter-clockwise order (positive shoelace area), with the floor heights in the same order.</summary>
        static CaveVec2[] NormaliseWinding(CaveVec2[] pts, double[] heights, out double[] floor)
        {
            int n = pts.Length;
            double area2 = 0;
            for (int i = 0; i < n; i++)
            {
                CaveVec2 a = pts[i], b = pts[(i + 1) % n];
                area2 += a.X * b.Y - b.X * a.Y;
            }
            var result = new CaveVec2[n];
            floor = new double[n];
            for (int i = 0; i < n; i++)
            {
                int from = area2 >= 0 ? i : n - 1 - i;
                result[i] = pts[from];
                floor[i] = heights[from];
            }
            return result;
        }

        static double Cross2(CaveVec2 o, CaveVec2 a, CaveVec2 b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);

        /// <summary>Floor or ceiling of a passage. Uses the diagonals that <see cref="CaveHeights.StepLength"/> measures.</summary>
        static void AddSlope(BlockoutBuffer buf, CavePlacedModule m, float above, Vector3 facing)
        {
            for (int i = 0; i < CaveHeights.Steps(m); i++)
            {
                int leftNear = CaveHeights.Across(m, i), leftFar = CaveHeights.Across(m, i + 1);
                Vector3 a = Corner(m, i, above), b = Corner(m, i + 1, above), c = Corner(m, leftFar, above), d = Corner(m, leftNear, above);
                buf.AddTri(a, b, d, FaceNormal(a, b, d, facing));
                buf.AddTri(d, b, c, FaceNormal(d, b, c, facing));
            }
        }

        static Vector3 Corner(CavePlacedModule m, int i, float above) => Plan(m.Outline[i], (float)m.Floor[i] + above);

        static Vector3 FaceNormal(Vector3 a, Vector3 b, Vector3 c, Vector3 facing)
        {
            Vector3 n = Vector3.Cross(b - a, c - a).normalized;
            return Vector3.Dot(n, facing) < 0f ? -n : n;
        }

        static void AddFloor(BlockoutBuffer buf, CaveVec2[] poly, float y, Vector3 normal)
        {
            int first = buf.VertexCount;
            for (int i = 0; i < poly.Length; i++)
                buf.AddVertex(Plan(poly[i], y), normal);

            // Work on polygon indices. Collinear points add no area, so drop them first.
            var idx = new List<int>(poly.Length);
            for (int i = 0; i < poly.Length; i++) idx.Add(i);
            bool removed = true;
            while (removed && idx.Count > 3)
            {
                removed = false;
                for (int i = 0; i < idx.Count && idx.Count > 3; i++)
                {
                    int n = idx.Count;
                    if (Math.Abs(Cross2(poly[idx[(i + n - 1) % n]], poly[idx[i]], poly[idx[(i + 1) % n]])) <= AreaEps)
                    {
                        idx.RemoveAt(i);
                        removed = true;
                        i--;
                    }
                }
            }

            // Ear clipping.
            while (idx.Count > 3)
            {
                int ear = -1;
                for (int i = 0; i < idx.Count && ear < 0; i++)
                    if (IsEar(poly, idx, i)) ear = i;
                if (ear < 0) break; // degenerate outline: leave the remainder unfloored

                int n = idx.Count;
                buf.AddTriangle(first + idx[(ear + n - 1) % n], first + idx[ear], first + idx[(ear + 1) % n], normal);
                idx.RemoveAt(ear);
            }
            if (idx.Count == 3)
                buf.AddTriangle(first + idx[0], first + idx[1], first + idx[2], normal);
        }

        static bool IsEar(CaveVec2[] p, List<int> idx, int i)
        {
            int n = idx.Count;
            CaveVec2 a = p[idx[(i + n - 1) % n]], b = p[idx[i]], c = p[idx[(i + 1) % n]];
            if (Cross2(a, b, c) <= AreaEps) return false; // reflex or flat corner
            for (int k = 0; k < n; k++)
            {
                CaveVec2 q = p[idx[k]];
                if (CaveVec2.Distance(q, a) < 1e-9 || CaveVec2.Distance(q, b) < 1e-9 || CaveVec2.Distance(q, c) < 1e-9)
                    continue;
                // Points on the triangle edges also block the ear.
                if (Cross2(a, b, q) >= -AreaEps && Cross2(b, c, q) >= -AreaEps && Cross2(c, a, q) >= -AreaEps)
                    return false;
            }
            return true;
        }

        static void AddWalls(BlockoutBuffer buf, CaveVec2[] poly, double[] floor, float h, bool[] open)
        {
            int n = poly.Length;
            for (int i = 0; i < n; i++)
            {
                if (open[i]) continue;
                CaveVec2 a = poly[i], b = poly[(i + 1) % n];
                Vector3 normal;
                if (!WallNormal(a, b, out normal)) continue;
                float ya = (float)floor[i], yb = (float)floor[(i + 1) % n];
                AddQuad(buf, Plan(a, ya), Plan(b, yb), Plan(b, yb + h), Plan(a, ya + h), normal);
            }
        }

        /// <summary>Inward normal of a wall edge of a counter-clockwise loop. False for a zero-length edge.</summary>
        static bool WallNormal(CaveVec2 a, CaveVec2 b, out Vector3 normal)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            normal = Vector3.zero;
            if (len <= 1e-9) return false;
            // The loop is counter-clockwise, so the cave interior lies to the left of each edge.
            normal = new Vector3((float)(-dy / len), 0f, (float)(dx / len));
            return true;
        }

        static void AddPillar(BlockoutBuffer buf, CaveVec2 c, double r, float y, float h, int pillarIndex, bool topCap)
        {
            int sides = PillarSidesMin + pillarIndex % 3;
            var bottom = new Vector3[sides];
            var top = new Vector3[sides];
            for (int k = 0; k < sides; k++)
            {
                double a = 2.0 * Math.PI * k / sides;
                double rk = r * PillarRadiusFactor(pillarIndex, k);
                var rim = new CaveVec2(c.X + rk * Math.Cos(a), c.Y + rk * Math.Sin(a));
                bottom[k] = Plan(rim, y);
                top[k] = Plan(rim, y + h);
            }
            for (int k = 0; k < sides; k++)
            {
                int k2 = (k + 1) % sides;
                double mid = 2.0 * Math.PI * (k + 0.5) / sides;
                var outward = new Vector3((float)Math.Cos(mid), 0f, (float)Math.Sin(mid));
                AddQuad(buf, bottom[k], bottom[k2], top[k2], top[k], outward);
            }
            if (!topCap) return;
            Vector3 centreTop = Plan(c, y + h);
            for (int k = 0; k < sides; k++)
                buf.AddTri(centreTop, top[k], top[(k + 1) % sides], Vector3.up);
        }

        /// <summary>Deterministic 0.8 to 1.0 factor for one side of a pillar. No random calls.</summary>
        static double PillarRadiusFactor(int pillarIndex, int side)
        {
            int v = (side * 3 + pillarIndex * 7) % 5;
            return 0.8 + 0.2 * (v / 4.0);
        }

        static void AddQuad(BlockoutBuffer buf, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
        {
            buf.AddTri(a, b, c, n);
            buf.AddTri(a, c, d, n);
        }

        /// <summary>Cave-plane point to Unity world: (x, height, y).</summary>
        static Vector3 Plan(CaveVec2 p, float y) => new Vector3((float)p.X, y, (float)p.Y);

        private sealed class BlockoutBuffer
        {
            readonly List<Vector3> verts = new List<Vector3>();
            readonly List<Vector3> normals = new List<Vector3>();
            readonly List<int> tris = new List<int>();

            public int VertexCount => verts.Count;

            public int AddVertex(Vector3 p, Vector3 n)
            {
                verts.Add(p);
                normals.Add(n);
                return verts.Count - 1;
            }

            /// <summary>Adds a triangle with new vertices. Winding is chosen so the face points along n.</summary>
            public void AddTri(Vector3 a, Vector3 b, Vector3 c, Vector3 n)
            {
                int i0 = AddVertex(a, n), i1 = AddVertex(b, n), i2 = AddVertex(c, n);
                Orient(i0, i1, i2, n);
            }

            /// <summary>Adds a triangle from existing vertices (floor and ceiling).</summary>
            public void AddTriangle(int a, int b, int c, Vector3 n) => Orient(a, b, c, n);

            void Orient(int a, int b, int c, Vector3 n)
            {
                Vector3 cross = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
                if (Vector3.Dot(cross, n) < 0f)
                {
                    tris.Add(a); tris.Add(c); tris.Add(b);
                }
                else
                {
                    tris.Add(a); tris.Add(b); tris.Add(c);
                }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                if (verts.Count > MaxUInt16Vertices) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(verts);
                mesh.SetNormals(normals);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}

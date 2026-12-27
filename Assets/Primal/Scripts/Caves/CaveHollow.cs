using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Caves
{
    /// <summary>
    /// Tells how far a place lies outside a cave's hollow, from the cave's own rock surface. That surface is closed except
    /// at the mouth, and faces into the cave. Places are in the cave's plan. Safe on any thread once it is made.
    /// </summary>
    public sealed class CaveHollow
    {
        const float Cell = 1f;

        readonly List<Vector3> corners = new List<Vector3>();
        readonly List<float> rises = new List<float>(); // how far each triangle faces up
        readonly Dictionary<Vector3Int, List<int>> cells = new Dictionary<Vector3Int, List<int>>();
        readonly Dictionary<Vector2Int, List<int>> columns = new Dictionary<Vector2Int, List<int>>();

        public CaveHollow(IEnumerable<CaveRock> rocks, CaveMouth mouth)
        {
            foreach (var r in rocks)
                for (int i = 0; i < r.Points.Count; i += 3) Add(r.Points[i], r.Points[i + 1], r.Points[i + 2]);
            for (int i = 0; i < mouth.Triangles.Count; i += 3) Add(mouth.Points[mouth.Triangles[i]], mouth.Points[mouth.Triangles[i + 1]], mouth.Points[mouth.Triangles[i + 2]]);
        }

        void Add(Vector3 a, Vector3 b, Vector3 c)
        {
            int id = rises.Count;
            corners.Add(a); corners.Add(b); corners.Add(c);
            rises.Add(Vector3.Cross(b - a, c - a).y);
            Vector3Int low = CellOf(Vector3.Min(a, Vector3.Min(b, c))), high = CellOf(Vector3.Max(a, Vector3.Max(b, c)));
            for (int x = low.x; x <= high.x; x++)
                for (int z = low.z; z <= high.z; z++)
                {
                    List(columns, new Vector2Int(x, z)).Add(id);
                    for (int y = low.y; y <= high.y; y++) List(cells, new Vector3Int(x, y, z)).Add(id);
                }
        }

        static List<int> List<T>(Dictionary<T, List<int>> into, T key)
        {
            if (!into.TryGetValue(key, out var list)) into.Add(key, list = new List<int>());
            return list;
        }

        static Vector3Int CellOf(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell), Mathf.FloorToInt(p.z / Cell));

        /// <summary>Metres outside the hollow, negative inside. Never more than <paramref name="reach"/> either way.</summary>
        public float At(Vector3 p, float reach)
        {
            float best = reach * reach;
            var span = new Vector3(reach, reach, reach);
            Vector3Int low = CellOf(p - span), high = CellOf(p + span);
            for (int x = low.x; x <= high.x; x++)
                for (int y = low.y; y <= high.y; y++)
                    for (int z = low.z; z <= high.z; z++)
                        if (cells.TryGetValue(new Vector3Int(x, y, z), out var list))
                            foreach (int t in list) best = Math.Min(best, (Nearest(p, corners[3 * t], corners[3 * t + 1], corners[3 * t + 2]) - p).sqrMagnitude);
            return Inside(p) ? -Mathf.Sqrt(best) : Mathf.Sqrt(best);
        }

        /// <summary>
        /// Whether a place is in the hollow. The next surface straight above it is then a roof, or, where there is none, the
        /// next one below is a floor.
        /// </summary>
        public bool Inside(Vector3 p)
        {
            if (!columns.TryGetValue(new Vector2Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell)), out var list)) return false;
            float above = float.MaxValue, below = float.MinValue;
            bool roof = false, floor = false;
            foreach (int t in list)
            {
                if (rises[t] == 0f) continue;
                Vector3 a = corners[3 * t], b = corners[3 * t + 1], c = corners[3 * t + 2];
                // The sum of the parts keeps its sign over the whole triangle.
                double u = Side(b, c, p), v = Side(c, a, p), w = Side(a, b, p);
                if (!(u >= 0 && v >= 0 && w >= 0 || u <= 0 && v <= 0 && w <= 0)) continue;
                double all = u + v + w;
                if (all == 0) continue;
                float y = (float)((u * a.y + v * b.y + w * c.y) / all);
                if (y >= p.y) { if (y < above) { above = y; roof = rises[t] < 0f; } }
                else if (y > below) { below = y; floor = rises[t] > 0f; }
            }
            return above < float.MaxValue ? roof : floor;
        }

        static double Side(Vector3 a, Vector3 b, Vector3 p) => ((double)b.x - a.x) * ((double)p.z - a.z) - ((double)b.z - a.z) * ((double)p.x - a.x);

        /// <summary>The point of a triangle nearest to a place.</summary>
        static Vector3 Nearest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0) return a;
            Vector3 bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / (d1 - d3));
            Vector3 cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) return b + (c - b) * ((d4 - d3) / (d4 - d3 + d5 - d6));
            float sum = 1f / (va + vb + vc);
            return a + ab * (vb * sum) + ac * (vc * sum);
        }
    }
}

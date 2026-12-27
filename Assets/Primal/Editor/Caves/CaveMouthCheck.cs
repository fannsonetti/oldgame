using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Caves.EditorTools
{
    /// <summary>
    /// Checks the way into a site. The cave's rock, its tunnel, the crag and the land round it must join without a
    /// gap where their corners have exactly the same coordinates. The only edge left open is the one along the terrain.
    /// </summary>
    public static class CaveMouthCheck
    {
        public static List<string> Problems(CaveSite site, ICaveGround ground, out float leastCover)
        {
            var problems = new List<string>();
            var rock = CaveRock.Entrance(site, ground, out var mouth);
            var edges = new Dictionary<(Vector3, Vector3), int>();
            void Add(Vector3 a, Vector3 b, Vector3 c)
            {
                if (Vector3.Cross(b - a, c - a).magnitude < 1e-5f) problems.Add("sliver at " + a);
                foreach (var e in new[] { (a, b), (b, c), (c, a) }) { edges.TryGetValue(e, out int n); edges[e] = n + 1; }
            }
            void AddRock(CaveRock r) { for (int i = 0; i < r.Points.Count; i += 3) Add(r.Points[i], r.Points[i + 1], r.Points[i + 2]); }
            foreach (var m in site.Cave.Layout.Modules) AddRock(CaveRock.Build(site.Cave.Layout, m.Index));
            AddRock(rock);
            AddRock(mouth.Boulders);
            for (int i = 0; i < mouth.Triangles.Count; i += 3) Add(mouth.Points[mouth.Triangles[i]], mouth.Points[mouth.Triangles[i + 1]], mouth.Points[mouth.Triangles[i + 2]]);

            var along = new HashSet<Vector3>();
            for (int i = 0; i < mouth.EdgePoints; i++) along.Add(mouth.Points[i]);
            int rimOpen = 0;
            foreach (var e in edges)
            {
                if (e.Value > 1) problems.Add("edge used twice at " + e.Key.Item1);
                if (edges.ContainsKey((e.Key.Item2, e.Key.Item1))) continue;
                if (along.Contains(e.Key.Item1) && along.Contains(e.Key.Item2)) rimOpen++;
                else problems.Add("gap from " + e.Key.Item1 + " to " + e.Key.Item2);
            }
            if (rimOpen != mouth.EdgePoints) problems.Add("the land meets the terrain on " + rimOpen + " of " + mouth.EdgePoints + " sides");

            for (int i = 0; i < mouth.Triangles.Count; i += 3)
            {
                Vector3 a = mouth.Points[mouth.Triangles[i]], b = mouth.Points[mouth.Triangles[i + 1]], c = mouth.Points[mouth.Triangles[i + 2]];
                if (Vector3.Cross(b - a, c - a).y <= 0) problems.Add("the land is folded at " + a);
            }

            // Rock or land over every point of the tunnel's roof: the nearest surface above it that faces up.
            leastCover = float.MaxValue;
            var thin = new CaveVec2();
            for (int i = 0; i < rock.Points.Count; i += 3)
            {
                if (rock.Normals[i].y > -0.5f) continue;
                var p = (rock.Points[i] + rock.Points[i + 1] + rock.Points[i + 2]) / 3f;
                // Not the lip of the opening, where the face begins, nor ledges on the face beside it.
                var from = site.ToGround(new CaveVec2(p.x, p.z)) - site.Mouth;
                if (-CaveVec2.Dot(from, CaveVec2.FromHeading(site.Facing)) < 0.9 || Math.Abs(CaveVec2.Dot(from, CaveVec2.FromHeading(site.Facing + 90.0))) > CaveSpec.WidthMetres(site.Width) * 0.7) continue;
                float top = float.MaxValue;
                for (int k = 0; k < rock.Points.Count; k += 3) if (rock.Normals[k].y > 0 && Over(p, rock.Points[k], rock.Points[k + 1], rock.Points[k + 2], out float y) && y > p.y) top = Math.Min(top, y);
                for (int k = 0; k < mouth.Triangles.Count; k += 3) if (Over(p, mouth.Points[mouth.Triangles[k]], mouth.Points[mouth.Triangles[k + 1]], mouth.Points[mouth.Triangles[k + 2]], out float y) && y > p.y) top = Math.Min(top, y);
                if (top == float.MaxValue) top = (float)CaveMouth.Surface(site, ground, new CaveVec2(p.x, p.z));
                if (top - p.y >= leastCover) continue;
                leastCover = top - p.y;
                thin = from;
            }
            if (leastCover < 0.3f) problems.Add("only " + leastCover.ToString("0.00") + " m of rock over the tunnel, " + (-CaveVec2.Dot(thin, CaveVec2.FromHeading(site.Facing))).ToString("0.0") + " m in and " + CaveVec2.Dot(thin, CaveVec2.FromHeading(site.Facing + 90.0)).ToString("0.0") + " m aside");
            return problems;
        }

        /// <summary>Whether a triangle lies over or under a point, and at what height.</summary>
        static bool Over(Vector3 p, Vector3 a, Vector3 b, Vector3 c, out float y)
        {
            float d = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
            y = 0;
            if (Mathf.Abs(d) < 1e-7f) return false;
            float v = ((p.x - a.x) * (c.z - a.z) - (c.x - a.x) * (p.z - a.z)) / d, w = ((b.x - a.x) * (p.z - a.z) - (p.x - a.x) * (b.z - a.z)) / d;
            if (v < 0 || w < 0 || v + w > 1) return false;
            y = a.y + (b.y - a.y) * v + (c.y - a.y) * w;
            return true;
        }
    }
}

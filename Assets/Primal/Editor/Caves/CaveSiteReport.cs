using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Primal.Caves.EditorTools
{
    /// <summary>
    /// Finds every cave site of a land and checks them again from scratch, on a finer lattice than <see cref="CaveSites"/>
    /// uses. Uses no Unity types, so it also runs outside the editor.
    /// </summary>
    public static class CaveSiteReport
    {
        const double Step = 0.5;
        /// <summary>The finder checks points up to 1.5 m apart. The ground between them may dip this much.</summary>
        const double Dip = 0.5;

        public static List<CaveSite> Find(CaveSites sites)
        {
            var found = new List<CaveSite>();
            for (int cell = 0; cell < sites.Cells; cell++)
            {
                var site = sites.Find(cell);
                if (site != null) found.Add(site);
            }
            return found;
        }

        /// <summary>What is wrong with the sites of a land. Empty when all is well.</summary>
        public static List<string> Problems(ICaveGround ground, List<CaveSite> found, out double leastCover)
        {
            var problems = new List<string>();
            var taken = new Dictionary<long, int>();
            leastCover = double.MaxValue;
            foreach (var site in found)
            {
                string name = "cell " + site.Cell + ": ";
                var layout = site.Cave.Layout;

                // The tunnel must end at the cave's entrance, on its floor, and the mouth must be on the ground.
                var entrance = layout.Modules[layout.EntranceModule].Sockets[layout.EntranceSocket];
                var foot = site.ToGround(entrance.Position);
                var outward = CaveVec2.FromHeading(site.Facing);
                if (CaveVec2.Distance(foot + outward * CaveSites.TunnelLength, site.Mouth) > 1e-6) problems.Add(name + "the tunnel misses the cave");
                if (Math.Abs(site.Base + entrance.Floor - (site.MouthHeight - CaveSites.TunnelDrop)) > 1e-6) problems.Add(name + "the tunnel ends off the cave's floor");
                if (Math.Abs(ground.Height(site.Mouth, out _) - site.MouthHeight) > 1e-6) problems.Add(name + "the mouth is off the ground");

                var wetAt = new CaveVec2();
                int thin = 0, wet = 0, outside = 0, shared = 0;
                double least = double.MaxValue;
                foreach (var m in layout.Modules)
                {
                    var outline = Array.ConvertAll(m.Outline, site.ToGround);
                    // The highest roof of the module, over all of it, so a passage is checked more strictly than it needs.
                    double roof = m.Floor.Max() + m.Def.Height + site.Base;
                    double lowRoof = m.Floor.Min() + m.Def.Height + site.Base;
                    if (m.Floor.Min() + site.Base < CaveSites.AboveSea) wet++;
                    int x0 = (int)Math.Floor(outline.Min(p => p.X) / Step), x1 = (int)Math.Ceiling(outline.Max(p => p.X) / Step);
                    int y0 = (int)Math.Floor(outline.Min(p => p.Y) / Step), y1 = (int)Math.Ceiling(outline.Max(p => p.Y) / Step);
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            var at = new CaveVec2(x * Step, y * Step);
                            if (!CaveGeometry.PointInPolygon(at, outline)) continue;
                            if (at.X < 0 || at.Y < 0 || at.X > ground.Width || at.Y > ground.Depth) outside++;
                            double top = ground.Height(at, out double water);
                            if (!double.IsNaN(water) || top <= 0) { wet++; wetAt = at; }
                            double over = top - (m.PlanNode >= 0 ? roof : RoofOf(m, site, at, lowRoof));
                            least = Math.Min(least, over);
                            if (over < CaveSites.Cover - Dip) thin++;
                            long key = ((long)x << 32) ^ (uint)y;
                            if (taken.TryGetValue(key, out int other) && other != site.Cell) shared++;
                            taken[key] = site.Cell;
                        }
                }
                leastCover = Math.Min(leastCover, least);
                if (thin > 0) problems.Add(name + thin + " places with too little rock above, least " + least.ToString("0.00") + " m");
                if (wet > 0) problems.Add(name + wet + " places under or by water, such as " + wetAt.X.ToString("0.0") + ", " + wetAt.Y.ToString("0.0") + ", lowest floor " + site.LowestFloor.ToString("0.00"));
                if (outside > 0) problems.Add(name + "leaves the land");
                if (shared > 0) problems.Add(name + "meets another cave");

                // Along the tunnel, from where the hill alone should cover it.
                var hill = new CaveHill(site);
                double Top(CaveVec2 p) => ground.Height(p, out _) + hill.Rise(p);
                var side = CaveVec2.FromHeading(site.Facing + 90.0) * (CaveSpec.WidthMetres(site.Width) * 0.5);
                for (double t = CaveHill.RockDepth - 1.0; t <= CaveSites.TunnelLength; t += Step)
                {
                    double roof = site.MouthHeight - CaveSites.TunnelDrop * Math.Max(0.0, t - CaveSites.Porch) / (CaveSites.TunnelLength - CaveSites.Porch) + CaveSites.TunnelHeight;
                    var at = site.Mouth - outward * t;
                    if (Math.Min(Top(at), Math.Min(Top(at + side), Top(at - side))) >= roof + CaveSites.TunnelCover - Dip) continue;
                    problems.Add(name + "the tunnel breaks the surface " + t.ToString("0.0") + " m in");
                    break;
                }
            }
            return problems;
        }

        /// <summary>Roof height over a place in a sloping passage: that of the nearest point of its walls, taken from the higher side.</summary>
        static double RoofOf(CavePlacedModule m, CaveSite site, CaveVec2 at, double lowRoof)
        {
            double best = double.MaxValue, roof = lowRoof;
            for (int i = 0; i < CaveHeights.Steps(m); i++)
            {
                CaveVec2 a = site.ToGround((m.Outline[i] + m.Outline[CaveHeights.Across(m, i)]) * 0.5), b = site.ToGround((m.Outline[i + 1] + m.Outline[CaveHeights.Across(m, i + 1)]) * 0.5);
                double t = Math.Max(0, Math.Min(1, CaveVec2.Dot(at - a, b - a) / CaveVec2.Dot(b - a, b - a))), d = CaveVec2.Distance(at, a + (b - a) * t);
                if (d >= best) continue;
                best = d;
                roof = m.Floor[i] + (m.Floor[i + 1] - m.Floor[i]) * t + m.Def.Height + site.Base;
            }
            return roof;
        }

        /// <summary>A number that changes when any site moves or gets another cave.</summary>
        public static ulong Fingerprint(CaveSite site)
        {
            ulong hash = CaveGenerator.Fingerprint(site.Cave.Layout);
            foreach (double v in new[] { site.Cell, site.Mouth.X, site.Mouth.Y, site.MouthHeight, site.Facing })
                unchecked { hash = (hash ^ (ulong)(long)Math.Round(v * 1000.0)) * 1099511628211UL; }
            return hash;
        }

        public static string Summary(string name, CaveSites sites, List<CaveSite> found, List<string> problems, double leastCover, double seconds)
        {
            var sb = new StringBuilder();
            sb.Append(name + ": " + found.Count + " caves in " + sites.Cells + " cells (" + string.Join(", ", found.GroupBy(s => s.Cave.Size.Name).OrderBy(g => g.Key).Select(g => g.Count() + " " + g.Key)) + ")");
            if (found.Count > 0)
                sb.Append(", least rock above " + leastCover.ToString("0.00")
                    + " m, lowest floor " + found.Min(s => s.LowestFloor).ToString("0.0") + " m above the sea");
            sb.AppendLine(", " + seconds.ToString("0.0") + " s, " + problems.Count + " problems");
            foreach (var p in problems.Take(8)) sb.AppendLine("  " + p);
            return sb.ToString();
        }
    }
}

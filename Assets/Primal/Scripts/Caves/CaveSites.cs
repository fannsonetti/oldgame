using System;
using System.Collections.Generic;

namespace Primal.Caves
{
    /// <summary>The land caves are fitted under: a rectangle from (0, 0), in metres, x east and y north.</summary>
    public interface ICaveGround
    {
        double Width { get; }
        double Depth { get; }
        /// <summary>Metres above the sea. <paramref name="water"/> is the surface of fresh water at or close to the place, else NaN.</summary>
        double Height(CaveVec2 at, out double water);
    }

    /// <summary>
    /// A cave and where it lies in the land. The mouth is at ground level, in the front of a hill of its own (see
    /// <see cref="CaveHill"/>). A straight tunnel leads from it into the hill and down to the cave's entrance. The cave's plan is turned and moved as a whole.
    /// </summary>
    public sealed class CaveSite
    {
        public int Cell;
        public CaveGenerationResult Cave;
        /// <summary>The middle of the threshold, where the tunnel's floor meets the ground.</summary>
        public CaveVec2 Mouth;
        /// <summary>Height of the ground at the mouth, above the sea.</summary>
        public double MouthHeight;
        /// <summary>The direction one looks when leaving through the mouth.</summary>
        public double Facing;
        /// <summary>Least rock over the cave itself, and its lowest floor above the sea.</summary>
        public double LeastCover, LowestFloor;

        CaveSocketInstance Entrance => Cave.Layout.Modules[Cave.Layout.EntranceModule].Sockets[Cave.Layout.EntranceSocket];
        public CaveWidth Width => Entrance.Width;
        /// <summary>How far the cave's plan is turned.</summary>
        public double Turn => Facing - Entrance.Heading;
        /// <summary>Height of the cave's own zero above the sea.</summary>
        public double Base => MouthHeight - CaveSites.TunnelDrop;

        /// <summary>A point of the cave's plan, in the land.</summary>
        public CaveVec2 ToGround(CaveVec2 plan)
        {
            var e = Entrance;
            return Mouth + CaveVec2.Turn(plan - (e.Position + CaveVec2.FromHeading(e.Heading) * CaveSites.TunnelLength), Turn);
        }

        /// <summary>A place in the land, in the cave's plan. Undoes <see cref="ToGround"/>.</summary>
        public CaveVec2 ToPlan(CaveVec2 ground)
        {
            var e = Entrance;
            return e.Position + CaveVec2.FromHeading(e.Heading) * CaveSites.TunnelLength + CaveVec2.Turn(ground - Mouth, -Turn);
        }
    }

    /// <summary>
    /// Finds where a whole cave fits under the land. The land is divided into cells, and a cave never leaves its cell, so
    /// caves cannot meet, and any cell can be asked on its own, in any order and on any thread. Reads the land, changes
    /// nothing.
    /// </summary>
    public sealed class CaveSites
    {
        /// <summary>Metres behind the threshold where the tunnel stays level, above ground and inside the rocks.</summary>
        public const double Porch = 3.0;
        /// <summary>Length of the entrance tunnel. All but the porch lies on the ground the generator keeps free in front of every entrance.</summary>
        public const double TunnelLength = 12.0 + Porch;
        /// <summary>How far the tunnel goes down behind the porch: a slope of 22.6 degrees.</summary>
        public const double TunnelDrop = 5.0;
        public const double TunnelHeight = 3.0;
        /// <summary>Least rock over the tunnel, and over the cave. A rock roof may bulge a little above its module's height.</summary>
        public const double TunnelCover = 0.8, Cover = 1.5, RoofBulge = 0.3;
        /// <summary>Lowest floor of a cave above the sea, clear of tides and waves.</summary>
        public const double AboveSea = 3.0;

        const double CellSize = 512.0;
        /// <summary>Part of the cells that may have a cave. The rest stay empty even where one would fit.</summary>
        const double Share = 0.5;
        /// <summary>Spacing of the places tried for a mouth, and of the points of a room that are checked.</summary>
        const double MouthStep = 8.0, RoomStep = 1.0;
        /// <summary>Kept free along a cell's edge: half the rock wanted between two caves, and room for the walls.</summary>
        const double EdgeGap = 2.0;
        const int SiteSalt = 0x517E;
        static readonly double[] Turns = { 0, 25, -25 };

        struct Spot { public CaveVec2 At; public double Height, Facing, Order; }

        /// <summary>Somewhere the ground must be high enough: a place in the plan, and how high the roof is there.</summary>
        struct Need { public CaveVec2 At; public double Roof; }

        readonly ICaveGround ground;
        readonly int seed;
        public readonly int Columns, Rows;
        readonly double wide, deep;

        public CaveSites(ICaveGround ground, int worldSeed)
        {
            this.ground = ground;
            seed = worldSeed;
            Columns = Math.Max(1, (int)Math.Round(ground.Width / CellSize));
            Rows = Math.Max(1, (int)Math.Round(ground.Depth / CellSize));
            wide = ground.Width / Columns;
            deep = ground.Depth / Rows;
        }

        public int Cells => Columns * Rows;

        /// <summary>The cave of a cell, or null when none fits. Always the same for the same land and seed.</summary>
        public CaveSite Find(int cell)
        {
            var rng = new CaveRandom(CaveRandom.Derive(seed, cell, SiteSalt));
            // The wish comes first, so that it does not depend on the land.
            int wish = rng.Range(0, 3);
            if (!rng.Chance(Share)) return null;
            var low = new CaveVec2(cell % Columns * wide + EdgeGap, cell / Columns * deep + EdgeGap);
            var high = new CaveVec2(low.X + wide - 2 * EdgeGap, low.Y + deep - 2 * EdgeGap);
            var spots = Spots(low, high, rng);
            if (spots.Count == 0) return null;

            // The size it drew, or else the next smaller one that fits.
            for (int size = wish; size >= 0; size--)
            {
                var cave = CaveGenerator.Generate(seed, size == 2 ? CaveSizeSettings.Large() : size == 1 ? CaveSizeSettings.Medium() : CaveSizeSettings.Small(), cell);
                if (!cave.Ok) continue;
                var site = Fit(cave, spots, low, high);
                if (site == null) continue;
                site.Cell = cell;
                return site;
            }
            return null;
        }

        // ---- the mouth

        /// <summary>Places in a cell for a hill with a mouth in its front, the best ones first.</summary>
        List<Spot> Spots(CaveVec2 low, CaveVec2 high, CaveRandom rng)
        {
            var spots = new List<Spot>();
            for (double y = low.Y; y < high.Y; y += MouthStep)
                for (double x = low.X; x < high.X; x += MouthStep)
                {
                    var at = new CaveVec2(x + rng.NextDouble() * MouthStep, y + rng.NextDouble() * MouthStep);
                    double order = rng.NextDouble();
                    if (at.X > high.X || at.Y > high.Y) continue;
                    double here = Dry(at);
                    if (here < AboveSea + TunnelDrop) continue;

                    // Straight down the slope, and a little to either side of that.
                    const double reach = 4.0;
                    double east = Dry(at + new CaveVec2(reach, 0)) - Dry(at - new CaveVec2(reach, 0));
                    double north = Dry(at + new CaveVec2(0, reach)) - Dry(at - new CaveVec2(0, reach));
                    if (!(east * east + north * north > 1e-6)) continue; // level, or by water
                    double downhill = Heading(new CaveVec2(-east, -north));
                    foreach (double turn in Turns)
                    {
                        double facing = CaveHeading.Normalise(downhill + turn);
                        if (!Mouth(at, here, facing)) continue;
                        if (!Hill(at, here, facing, low, high, out double rise)) continue;
                        // Best on gentle land that rises a little behind the mouth, so that the hill grows out of it.
                        double fall = here - Dry(at + CaveVec2.FromHeading(facing) * 8.0);
                        spots.Add(new Spot { At = at, Height = here, Facing = facing, Order = Math.Floor((Math.Abs(rise - 1.5) + Math.Abs(fall)) / 1.5) + order });
                    }
                }
            // The order they were found in settles a tie, so the result does not depend on the sort.
            var sorted = new List<int>(spots.Count);
            for (int i = 0; i < spots.Count; i++) sorted.Add(i);
            sorted.Sort((a, b) => spots[a].Order != spots[b].Order ? spots[a].Order.CompareTo(spots[b].Order) : a.CompareTo(b));
            return sorted.ConvertAll(i => spots[i]);
        }

        /// <summary>Whether one can walk up to a mouth: dry, no step up, no drop, and not tilted much where the rocks stand.</summary>
        bool Mouth(CaveVec2 at, double here, double facing)
        {
            CaveVec2 outward = CaveVec2.FromHeading(facing), side = CaveVec2.FromHeading(facing + 90.0);
            for (double d = 0; d <= 8.0; d += 2.0)
            {
                double y = Dry(at + outward * d);
                if (!(y <= here + 0.1 * d && y >= here - 0.45 * d)) return false;
            }
            foreach (double u in new[] { -4.0, -1.8, 1.8, 4.0 })
                if (!(Math.Abs(Dry(at + side * u) - here) < 0.2 + 0.13 * Math.Abs(u))) return false;
            return true;
        }

        /// <summary>Whether a hill can stand behind a mouth: on dry land within the cell, and high enough over the tunnel.</summary>
        /// <param name="rise">How much higher the land itself is 10 m behind the mouth.</param>
        bool Hill(CaveVec2 mouth, double here, double facing, CaveVec2 low, CaveVec2 high, out double rise)
        {
            var hill = new CaveHill(mouth, facing);
            CaveVec2 inward = CaveVec2.FromHeading(facing + 180.0), side = CaveVec2.FromHeading(facing + 90.0) * 1.5;
            rise = Dry(mouth + inward * 10.0) - here;
            if (!(rise > -1.0 && rise < 8.0)) return false;
            for (double t = CaveHill.RockDepth - 1.0; t <= TunnelLength; t += 1.0)
            {
                double roof = here - TunnelDrop * Math.Max(0.0, t - Porch) / (TunnelLength - Porch) + TunnelHeight + TunnelCover;
                foreach (double u in new[] { -1.0, 0.0, 1.0 })
                {
                    var p = mouth + inward * t + side * u;
                    if (!(Dry(p) + hill.Rise(p) >= roof)) return false;
                }
            }
            foreach (var p in hill.Foot())
                if (p.X < low.X || p.Y < low.Y || p.X > high.X || p.Y > high.Y || double.IsNaN(Dry(p))) return false;
            return true;
        }

        // ---- the cave

        CaveSite Fit(CaveGenerationResult cave, List<Spot> spots, CaveVec2 low, CaveVec2 high)
        {
            var needs = Needs(cave.Layout);
            var hull = Hull(cave.Layout);
            double lowest = cave.Report.Lowest;
            foreach (var spot in spots)
            {
                var site = new CaveSite { Cave = cave, Mouth = spot.At, MouthHeight = spot.Height, Facing = spot.Facing };
                site.LowestFloor = site.Base + lowest;
                if (site.LowestFloor < AboveSea || !Inside(site, hull, low, high)) continue;
                site.LeastCover = LeastCover(site, needs, Cover);
                if (site.LeastCover >= Cover) return site;
            }
            return null;
        }

        /// <summary>Every place of a cave that needs ground over it, those with the highest roofs first, as they fail soonest.</summary>
        static List<Need> Needs(CaveLayout layout)
        {
            var needs = new List<Need>();
            foreach (var m in layout.Modules)
            {
                double up = m.Def.Height + RoofBulge;
                for (int i = 0; i < m.Outline.Length; i++)
                {
                    int next = (i + 1) % m.Outline.Length;
                    int parts = Math.Max(1, (int)Math.Ceiling(CaveVec2.Distance(m.Outline[i], m.Outline[next]) / RoomStep));
                    for (int k = 0; k < parts; k++)
                    {
                        double t = (double)k / parts;
                        needs.Add(new Need { At = m.Outline[i] + (m.Outline[next] - m.Outline[i]) * t, Roof = m.Floor[i] + (m.Floor[next] - m.Floor[i]) * t + up });
                    }
                }
                // A passage slopes, and its walls are close enough together for the height. In between only water matters.
                double inner = m.Floor[0];
                if (m.PlanNode < 0) foreach (double f in m.Floor) inner = Math.Min(inner, f);
                for (double y = m.Min.Y; y <= m.Max.Y; y += RoomStep)
                    for (double x = m.Min.X; x <= m.Max.X; x += RoomStep)
                        if (CaveGeometry.PointInPolygon(new CaveVec2(x, y), m.Outline)) needs.Add(new Need { At = new CaveVec2(x, y), Roof = inner + up });
            }
            var order = new List<int>(needs.Count);
            for (int i = 0; i < needs.Count; i++) order.Add(i);
            order.Sort((a, b) => needs[a].Roof != needs[b].Roof ? needs[b].Roof.CompareTo(needs[a].Roof) : a.CompareTo(b));
            return order.ConvertAll(i => needs[i]);
        }

        /// <summary>Least rock over the cave. Stops at the first place that has less than <paramref name="enough"/>, or that lies under water.</summary>
        double LeastCover(CaveSite site, List<Need> needs, double enough)
        {
            double least = double.MaxValue;
            foreach (var n in needs)
            {
                double over = Dry(site.ToGround(n.At)) - (site.Base + n.Roof);
                if (!(over >= enough)) return double.IsNaN(over) ? double.MinValue : over;
                least = Math.Min(least, over);
            }
            return least;
        }

        /// <summary>The corners of every module.</summary>
        static List<CaveVec2> Hull(CaveLayout layout)
        {
            var points = new List<CaveVec2>();
            foreach (var m in layout.Modules) points.AddRange(m.Outline);
            return points;
        }

        static bool Inside(CaveSite site, List<CaveVec2> points, CaveVec2 low, CaveVec2 high)
        {
            foreach (var p in points)
            {
                var at = site.ToGround(p);
                if (at.X < low.X || at.Y < low.Y || at.X > high.X || at.Y > high.Y) return false;
            }
            return true;
        }

        /// <summary>Height of dry land, or NaN at a river, a lake or the sea.</summary>
        double Dry(CaveVec2 at)
        {
            double y = ground.Height(at, out double water);
            return y > 0 && double.IsNaN(water) ? y : double.NaN;
        }

        static double Heading(CaveVec2 v) => Math.Atan2(v.X, v.Y) * 180.0 / Math.PI;
    }
}

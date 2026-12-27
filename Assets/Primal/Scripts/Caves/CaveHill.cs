using System;
using System.Collections.Generic;

namespace Primal.Caves
{
    /// <summary>
    /// The hill over a cave's mouth: how much it raises the land. The mouth lies in its front, and the tunnel goes down
    /// inside it. It depends only on where the mouth is and which way it faces.
    /// </summary>
    public sealed class CaveHill
    {
        public const double Height = 6.5;
        /// <summary>From the threshold back to the middle of the hill, and from there to its foot in front, behind and at the sides.</summary>
        const double Middle = 9.0, Front = 9.0, Back = 20.0, Sides = 19.0;
        /// <summary>How far behind the threshold the rocks of the mouth reach. From there on the hill alone covers the tunnel.</summary>
        public const double RockDepth = 7.0;

        readonly CaveVec2 mouth, inward, side;

        public CaveHill(CaveVec2 mouth, double facing)
        {
            this.mouth = mouth;
            inward = CaveVec2.FromHeading(facing + 180.0);
            side = CaveVec2.FromHeading(facing + 90.0);
        }

        public CaveHill(CaveSite site) : this(site.Mouth, site.Facing) { }

        /// <summary>Metres the hill adds to the land at a place.</summary>
        public double Rise(CaveVec2 land)
        {
            var d = land - mouth;
            double t = CaveVec2.Dot(d, inward) - Middle, u = CaveVec2.Dot(d, side);
            double a = t / (t < 0 ? Front : Back), b = u / Sides, r = Math.Sqrt(a * a + b * b);
            if (r >= 1.0) return 0.0;
            double down = Math.Max(0.0, (r - 0.2) / 0.8), round = 1.0 - down * down * (3.0 - 2.0 * down);
            // Uneven, but smooth enough to walk on, and level again at the foot.
            double lumps = 0.9 * Math.Sin(land.X * 0.43 + 1.3 * Math.Sin(land.Y * 0.31)) * Math.Sin(land.Y * 0.39 + 0.7);
            return round * (Height + lumps);
        }

        /// <summary>Places round the foot of the hill.</summary>
        public IEnumerable<CaveVec2> Foot()
        {
            for (int i = 0; i < 16; i++)
            {
                double a = i * Math.PI / 8.0, t = Math.Cos(a);
                yield return mouth + inward * (Middle + t * (t < 0 ? Front : Back)) + side * (Math.Sin(a) * Sides);
            }
        }
    }

    /// <summary>The land with the hill of a site on it.</summary>
    public sealed class CaveHillGround : ICaveGround
    {
        readonly ICaveGround land;
        readonly CaveHill hill;

        public CaveHillGround(ICaveGround land, CaveSite site) { this.land = land; hill = new CaveHill(site); }

        public double Width => land.Width;
        public double Depth => land.Depth;
        public double Height(CaveVec2 at, out double water) => land.Height(at, out water) + hill.Rise(at);
    }
}

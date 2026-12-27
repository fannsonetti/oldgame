using System;
using UnityEngine;

namespace Primal.Caves
{
    /// <summary>A point of the rock, and how much light reaches it: 1 in the open, less in corners.</summary>
    public struct CaveRockPoint
    {
        public Vector3 At;
        public float Shade;
        public CaveRockPoint(double x, double y, double z, double shade) { At = new Vector3((float)x, (float)y, (float)z); Shade = (float)shade; }
        public CaveVec2 Plan => new CaveVec2(At.x, At.z);
    }

    /// <summary>
    /// One slice across a passage: the floor from left to right, both walls from the floor up, and the roof from left to
    /// right. Every opening is such a slice. Its shape depends only on the width of the opening, so any two modules of the
    /// same width fit. The two modules at a joint do not even compute it separately: both ask for the arch of the same
    /// socket, so they get the very same points and no crack can open between them.
    /// </summary>
    public sealed class CaveArch
    {
        /// <summary>Quads up each wall, and across the floor and the roof.</summary>
        public const int Rows = 4, Across = 4;

        /// <summary>How far each row of a wall stands back from the wall line. The ledges of the rock.</summary>
        public static readonly double[] Ledge = { 0.0, 0.16, 0.06, 0.10, 0.0 };
        static readonly double[] WallShade = { 0.62, 0.92, 1.0, 0.95, 0.80 };

        public readonly CaveRockPoint[] Floor = new CaveRockPoint[Across + 1];
        public readonly CaveRockPoint[] Roof = new CaveRockPoint[Across + 1];
        public readonly CaveRockPoint[] Left = new CaveRockPoint[Rows + 1];
        public readonly CaveRockPoint[] Right = new CaveRockPoint[Rows + 1];

        /// <summary>Height at which an opening's walls turn into its roof.</summary>
        public static double Spring(CaveWidth w) => w == CaveWidth.Narrow ? 1.5 : w == CaveWidth.Medium ? 1.65 : 1.9;

        /// <summary>Height of an opening in the middle.</summary>
        public static double Crown(CaveWidth w) => w == CaveWidth.Narrow ? 2.3 : w == CaveWidth.Medium ? 2.5 : 3.0;

        /// <summary>Roof height over the floor at a place across a slice, -1 at the left wall to 1 at the right.</summary>
        public static double Rise(double across, double spring, double crown) => spring + (crown - spring) * Math.Sqrt(Math.Max(0.0, 1.0 - across * across));

        public static double ShadeAt(int row) => WallShade[row];

        /// <summary>The arch of a module's opening, as seen by someone walking out through it.</summary>
        public static CaveArch Of(CaveLayout layout, int module, int socket)
        {
            var s = layout.Modules[module].Sockets[socket];
            if (!s.Linked || module < s.LinkModule) return new CaveArch(s);
            return new CaveArch(layout.Modules[s.LinkModule].Sockets[s.LinkSocket]).Mirrored();
        }

        public CaveArch() { }

        CaveArch(CaveSocketInstance s)
        {
            double half = CaveSpec.WidthMetres(s.Width) * 0.5, spring = Spring(s.Width), crown = Crown(s.Width);
            var right = CaveVec2.FromHeading(s.Heading + 90.0);
            for (int k = 0; k <= Across; k++)
            {
                double u = 2.0 * k / Across - 1.0;
                var at = s.Position + right * (u * half);
                Floor[k] = new CaveRockPoint(at.X, s.Floor, at.Y, k == 0 || k == Across ? WallShade[0] : 1.0);
                Roof[k] = new CaveRockPoint(at.X, s.Floor + Rise(u, spring, crown), at.Y, k == 0 || k == Across ? WallShade[Rows] : 0.72);
            }
            for (int j = 0; j <= Rows; j++)
            {
                double y = s.Floor + spring * j / Rows;
                var l = s.Position - right * (half + Ledge[j]);
                var r = s.Position + right * (half + Ledge[j]);
                Left[j] = new CaveRockPoint(l.X, y, l.Y, WallShade[j]);
                Right[j] = new CaveRockPoint(r.X, y, r.Y, WallShade[j]);
            }
            Weld();
        }

        /// <summary>The corners belong to a wall and to the floor or roof. They must be the same point.</summary>
        public void Weld()
        {
            Floor[0] = Left[0];
            Floor[Across] = Right[0];
            Roof[0] = Left[Rows];
            Roof[Across] = Right[Rows];
        }

        /// <summary>The same slice seen from the other side.</summary>
        public CaveArch Mirrored()
        {
            var m = new CaveArch();
            for (int k = 0; k <= Across; k++) { m.Floor[k] = Floor[Across - k]; m.Roof[k] = Roof[Across - k]; }
            for (int j = 0; j <= Rows; j++) { m.Left[j] = Right[j]; m.Right[j] = Left[j]; }
            return m;
        }
    }
}

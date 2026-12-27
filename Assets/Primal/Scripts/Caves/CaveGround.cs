using System;
using System.Collections.Generic;

namespace Primal.Caves
{
    /// <summary>
    /// A coarse map of the ground that is already taken. It only spares the loop search from laying passages through
    /// standing modules. Whether a module really fits is always decided on its exact outline.
    /// </summary>
    public sealed class CaveGround
    {
        const double Cell = 0.5;
        /// <summary>Room walls must stay out of the inner band, and the middle line of a passage out of the outer one.</summary>
        const double Inner = 0.4, Outer = 1.35;

        /// <summary>Cells along each side of the map, with the entrance in the middle. Ground beyond it counts as free.</summary>
        const int Side = 1024;

        readonly byte[] taken = new byte[Side * Side];

        public void Clear() => Array.Clear(taken, 0, taken.Length);

        public void Take(CavePlacedModule module)
        {
            if (module.NearCells == null) Trace(module);
            foreach (int c in module.WideCells) taken[c] |= 1;
            foreach (int c in module.NearCells) taken[c] |= 2;
        }

        public bool FreeForPassage(CaveVec2 p) => (At(p) & 1) == 0;
        public bool FreeForWall(CaveVec2 p) => (At(p) & 2) == 0;

        int At(CaveVec2 p)
        {
            int c = Index(p.X, p.Y);
            return c < 0 ? 0 : taken[c];
        }

        static void Trace(CavePlacedModule m)
        {
            var inner = new List<int>();
            var outer = new List<int>();
            for (double x = Middle(m.Min.X - Outer); x <= m.Max.X + Outer; x += Cell)
                for (double y = Middle(m.Min.Y - Outer); y <= m.Max.Y + Outer; y += Cell)
                {
                    int cell = Index(x, y);
                    if (cell < 0) continue;
                    var p = new CaveVec2(x, y);
                    double d = CaveGeometry.PointInPolygon(p, m.Outline) ? 0 : CaveGeometry.BoundaryDistance(p, m.Outline);
                    if (d < Outer) outer.Add(cell);
                    if (d < Inner) inner.Add(cell);
                }
            m.NearCells = inner.ToArray();
            m.WideCells = outer.ToArray();
        }

        static double Middle(double v) => (Math.Floor(v / Cell) + 0.5) * Cell;

        static int Index(double x, double y)
        {
            int cx = (int)Math.Floor(x / Cell) + Side / 2, cy = (int)Math.Floor(y / Cell) + Side / 2;
            return cx < 0 || cy < 0 || cx >= Side || cy >= Side ? -1 : cy * Side + cx;
        }
    }
}

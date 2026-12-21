using System;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>Frozen water, and the frozen surfaces of overworld planets.</summary>
    public sealed partial class PlanetGround
    {
        /// <summary>How firmly the water at a place is frozen: ice lies wherever this is above 0. The sea follows the plan's sea ice, rivers and lakes its temperature.</summary>
        public float Frozen(double x, double z, double water)
        {
            if (Plan.ice == null) return -1;
            var f = surface.Fold(x, z); x = f.x; z = f.z; bool fresh = !double.IsNaN(water);
            double gx = x / WorldPlan.Cell - .5, gz = z / WorldPlan.Cell - .5, fx = Math.Floor(gx), fz = Math.Floor(gz), u = gx - fx, v = gz - fz, sum = 0, all = 0;
            for (int k = 0; k < 4; k++)
            {
                int c = Plan.At((int)fx + (k & 1), (int)fz + (k >> 1)); if (!fresh && !Plan.IsSea(c)) continue; // land has no sea ice: what lies beside it decides
                double w = ((k & 1) == 0 ? 1 - u : u) * ((k >> 1) == 0 ? 1 - v : v); all += w; sum += w * (fresh ? Plan.temperature[c] : Plan.ice[c]);
            }
            if (all < 1e-6) return -1; sum /= all;
            if (fresh ? sum > Freezing + 12 : sum <= 0) return -1;
            var d = surface.Direction(x, z); double s = globe / 14, ragged = GenNoise.Gradient(floes, d.x * s, d.y * s, d.z * s);
            return (float)(fresh ? (Freezing - sum) / 40 + .12 * ragged : Math.Min(sum / 255 - .3 + .25 * ragged, sum / 64 - .1));
        }
    }
}

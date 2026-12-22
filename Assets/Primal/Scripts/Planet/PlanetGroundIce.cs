using System;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>Frozen water, and the frozen surfaces of overworld planets.</summary>
    public sealed partial class PlanetGround
    {
        const int Leads = 1320, Patches = 1321, Drifts = 1322, Crevasses = 1324;

        /// <summary>How firmly the water at a place is frozen: ice lies wherever this is above 0. The sea follows the plan's sea ice, rivers and lakes its temperature.
        /// Over an overworld's ice shelves it passes 1 and grows to 2, which is how thick the shelf stands out of the sea.</summary>
        public float Frozen(double x, double z, double water)
        {
            if (Plan.ice == null) return -1;
            var f = surface.Fold(x, z); x = f.x; z = f.z; bool fresh = !double.IsNaN(water);
            double gx = x / WorldPlan.Cell - .5, gz = z / WorldPlan.Cell - .5, fx = Math.Floor(gx), fz = Math.Floor(gz), u = gx - fx, v = gz - fz, sum = 0, all = 0, shelf = 0;
            for (int k = 0; k < 4; k++)
            {
                int c = Plan.At((int)fx + (k & 1), (int)fz + (k >> 1)); if (!fresh && !Plan.IsSea(c)) continue; // land has no sea ice: what lies beside it decides
                double w = ((k & 1) == 0 ? 1 - u : u) * ((k >> 1) == 0 ? 1 - v : v); all += w; sum += w * (fresh ? Plan.temperature[c] : Plan.ice[c]);
                if (Plan.cover != null && Plan.cover[c] == (byte)Surface.IceShelf) shelf += w;
            }
            if (all < 1e-6) return -1; sum /= all; shelf /= all;
            if (fresh ? sum > Freezing + 12 : sum <= 0) return -1;
            var d = surface.Direction(x, z); double s = globe / 14, ragged = GenNoise.Gradient(floes, d.x * s, d.y * s, d.z * s);
            if (fresh) return (float)((Freezing - sum) / 40 + .12 * ragged);
            double firm = Math.Min(sum / 255 - .3 + .25 * ragged, sum / 64 - .1); if (Plan.cover == null) return (float)firm;
            double stand = shelf + .2 * ragged; if (stand > .5) return (float)(1 + Math.Min(1, (stand - .5) * 2.5));
            // Leads: cracks a few metres wide that part the pack into floes, and close towards the coast and in the firmest ice.
            s = globe / 95; double crack = Math.Abs(GenNoise.Gradient(GenNoise.Stream(Plan.Seed, Leads), d.x * s, d.y * s, d.z * s) + .12 * ragged);
            return (float)Math.Min(firm, (crack - .045 * (1.25 - sum / 255) - .01) * 9 + shelf);
        }

        /// <summary>Metres that wind and flow add to lasting snow: drifts some 26 m apart with a gentle and a steep side, which sink away in places, and on moving ice fields of
        /// crevasses, few enough to walk round and shallow enough to climb out of. The place is on the globe in metres; <paramref name="snow"/> and <paramref name="ice"/> are shares of the ground, 0..1.</summary>
        double Snowfield(double px, double py, double pz, double snow, double ice)
        {
            if (snow + ice <= 0) return 0; int drift = GenNoise.Stream(Plan.Seed, Drifts), crack = GenNoise.Stream(Plan.Seed, Crevasses);
            // The ridges run across a line through the equator, for the poles are where snow lies; along the axis they would vanish there.
            double at = (.8 * px + .6 * py + 22 * GenNoise.Fbm(drift, px / 90, py / 90, pz / 90, 2)) / 26, t = at - Math.Floor(at), high = GridTools.Smooth(-.25, .35, GenNoise.Gradient(drift + 1, px / 60, py / 60, pz / 60));
            double add = (snow + .6 * ice) * 1.5 * high * (t < .7 ? GridTools.Smooth(0, .7, t) : 1 - GridTools.Smooth(.7, 1, t));
            if (ice <= 0) return add; double field = GridTools.Smooth(.05, .3, GenNoise.Gradient(crack, px / 150, py / 150, pz / 150)); if (field <= 0) return add;
            return add - 2.3 * ice * field * (1 - GridTools.Smooth(.015, .13, Math.Abs(GenNoise.Gradient(crack + 1, px / 42, py / 42, pz / 42))));
        }

        /// <summary>Whether the sheet one sees and touches lies over a place. It is cut between points 4 m apart (see Ice), so near an edge <see cref="Frozen"/> itself can say otherwise.</summary>
        public bool UnderIce(double x, double z)
        {
            if (Plan.ice == null) return false; var f = surface.Fold(x, z); double x0 = Math.Floor(f.x / 4) * 4, z0 = Math.Floor(f.z / 4) * 4;
            Span<float> ice = stackalloc float[4]; Span<UnityEngine.Vector2> at = stackalloc UnityEngine.Vector2[4], cut = stackalloc UnityEngine.Vector2[8]; int n = 0;
            for (int k = 0; k < 4; k++)
            {
                at[k] = new UnityEngine.Vector2(k >= 2 ? 4 : 0, k == 1 || k == 2 ? 4 : 0); var c = surface.Fold(x0 + at[k].x, z0 + at[k].y);
                double h = Height(c.x, c.z, out double water); ice[k] = h < Washed || !double.IsNaN(water) ? Frozen(c.x, c.z, water) : -1;
            }
            for (int k = 0; k < 4; k++) { int m = (k + 1) & 3; if (ice[k] > 0) cut[n++] = at[k]; if (ice[k] > 0 != ice[m] > 0) cut[n++] = UnityEngine.Vector2.Lerp(at[k], at[m], ice[k] / (ice[k] - ice[m])); }
            var p = new UnityEngine.Vector2((float)(f.x - x0), (float)(f.z - z0)); if (n < 3) return false;
            for (int k = 0; k < n; k++) { var a = cut[k]; var b = cut[(k + 1) % n]; if ((b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x) > 1e-4f) return false; } // the points run clockwise
            return true;
        }

        /// <summary>
        /// What frozen surface covers a place, with wandering borders finer than a cell: and how completely, 0..1. <see cref="Surface.Ground"/> and 0 where
        /// nothing is frozen, and always so on planets that are not Overworld. <paramref name="height"/> is the ground's; under water the answer is the ice above.
        /// Snow, glaciers, sheets and frozen water bury everything, so nothing grows there; it thins out over whatever lies beside it. Bedrock is bare. Permafrost
        /// is frozen soil that only bears tundra, and no trees.
        /// </summary>
        public Surface FrozenGround(double x, double z, double height, out float amount)
        {
            amount = 0; if (Plan.cover == null) return Surface.Ground;
            var f = surface.Fold(x, z); x = f.x; z = f.z; int here = Plan.Index(x, z);
            if (height < 0) { float ice = Frozen(x, z, double.NaN); if (ice <= 0) return Surface.Ground; amount = Math.Min(1, ice * 5); return ice > 1 ? Surface.IceShelf : Surface.SeaIce; }
            if (Plan.water[here] != WorldPlan.Dry && height * WorldPlan.Steps < Plan.water[here]) { float ice = Frozen(x, z, height); amount = Math.Max(0, Math.Min(1, ice * 5)); return ice > 0 ? Surface.FrozenWater : Surface.Ground; }

            double gx = x / WorldPlan.Cell - .5, gz = z / WorldPlan.Cell - .5, fx = Math.Floor(gx), fz = Math.Floor(gz), u = gx - fx, v = gz - fz, all = 0, snow = 0, glacier = 0, sheet = 0, frost = 0, rock = 0;
            for (int j = -1; j <= 2; j++)
            {
                double wz = Spline(j - v);
                for (int i = -1; i <= 2; i++)
                {
                    int c = Plan.At((int)fx + i, (int)fz + j); var kind = (Surface)Plan.cover[c]; if (Plan.IsSea(c) || kind == Surface.FrozenWater) continue; // banks and beaches follow the land beside them
                    double w = wz * Spline(i - u); all += w;
                    switch (kind) { case Surface.Snow: snow += w; break; case Surface.Glacier: glacier += w; break; case Surface.IceSheet: sheet += w; break; case Surface.Permafrost: frost += w; break; case Surface.Bedrock: rock += w; break; }
                }
            }
            double white = snow + glacier + sheet;
            if (all < 1e-6) { bool cold = Plan.cover[here] == (byte)Surface.FrozenWater; amount = cold ? 1 : 0; return cold ? Surface.Snow : Surface.Ground; }
            if (white + frost + rock <= 0) return Surface.Ground;
            var d = surface.Direction(x, z); double s = globe / 23; int seed = GenNoise.Stream(Plan.Seed, Patches);
            double wander = GenNoise.Gradient(seed, d.x * s, d.y * s, d.z * s) + .5 * GenNoise.Gradient(seed + 1, d.x * s * 3.7, d.y * s * 3.7, d.z * s * 3.7);
            // More noise halfway than at either end: a whole cell stays whole, and patches break off along the border.
            double Share(double part) { part /= all; return GridTools.Smooth(.32, .68, part + 1.6 * part * (1 - part) * wander); }
            double lies = Share(white);
            if (lies > 0) { amount = (float)lies; double ice = glacier + sheet; return snow > ice + .3 * wander * Math.Min(snow, ice) ? Surface.Snow : glacier > sheet ? Surface.Glacier : Surface.IceSheet; }
            amount = (float)Share(frost + rock); return amount <= 0 ? Surface.Ground : rock > frost + .4 * wander * Math.Min(rock, frost) ? Surface.Bedrock : Surface.Permafrost;
        }
    }
}

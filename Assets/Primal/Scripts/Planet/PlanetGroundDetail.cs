using System;
using Primal.WorldGen;

namespace Primal.Planet
{
    /// <summary>Relief finer than the plan's 16 m cells.</summary>
    public sealed partial class PlanetGround
    {
        /// <summary>Metres added to the smoothed ground at a canonical place, given its height above the sea and its place on the globe in metres.</summary>
        double Detail(double x, double z, double height, double px, double py, double pz, double high)
        {
            return (.5 + 3.5 * high) * GenNoise.Fbm(rough, px / 46, py / 46, pz / 46, 2) + (.12 + .5 * high) * GenNoise.Gradient(rougher, px / 9, py / 9, pz / 9);
        }
    }
}

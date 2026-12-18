using System;

namespace Primal.WorldGen
{
    /// <summary>Where one biome likes to be. A place takes the rule that it strays from least, so some rule always fits.</summary>
    public sealed class BiomeRule
    {
        /// <summary>Index into <see cref="Biomes.All"/>: the ground paint, and so what grows there.</summary>
        public int paint;
        /// <summary>Climate, 0..1, as in <see cref="Biome.temperature"/> and <see cref="Biome.humidity"/>.</summary>
        public double tempMin, tempMax, wetMin, wetMax;
        /// <summary>Metres above the sea, and degrees.</summary>
        public double lowest, highest, slopeMin, slopeMax;
        /// <summary>Furthest from the sea in metres; 0 for anywhere.</summary>
        public double coast;
        public double weight;

        internal double Score(double temp, double wet, double metres, double slope, double shore) =>
            weight - 4 * (Over(temp, tempMin, tempMax) + Over(wet, wetMin, wetMax)) - Over(metres, lowest, highest) / 40 - Over(slope, slopeMin, slopeMax) / 15
            - (coast > 0 ? Math.Max(0, shore - coast) / 40 : 0);

        static double Over(double v, double min, double max) => v < min ? min - v : v > max ? v - max : 0;
    }

    /// <summary>The generator's biomes. To add one, add its ground to <see cref="Biomes"/> and a row here.</summary>
    public static class BiomeRules
    {
        static BiomeRule R(int paint, double tempMin, double tempMax, double wetMin, double wetMax, double lowest, double highest, double slopeMin, double slopeMax, double weight, double coast = 0) =>
            new BiomeRule { paint = paint, tempMin = tempMin, tempMax = tempMax, wetMin = wetMin, wetMax = wetMax, lowest = lowest, highest = highest, slopeMin = slopeMin, slopeMax = slopeMax, weight = weight, coast = coast };

        public static readonly BiomeRule[] All =
        {
            //                      temperature  moisture    metres    slope    weight
            R(Biomes.Grassland,     .35, .75,    .30, .65,   0, 140,   0, 25,   1.0),
            R(Biomes.DrySoil,       .65, .95,    .15, .35,   0, 140,   0, 25,   .8),
            R(Biomes.Woodland,      .35, .70,    .52, .85,   0, 150,   0, 30,   .95),
            R(Biomes.Taiga,         .12, .38,    .35, 1,     0, 170,   0, 32,   .95),
            R(Biomes.Rainforest,    .68, 1,      .75, 1,     0, 140,   0, 32,   .9),
            R(Biomes.Swamp,         .35, .90,    .78, 1,     0, 14,    0, 5,    1.2),
            R(Biomes.Savanna,       .70, 1,      .22, .48,   0, 140,   0, 25,   .95),
            R(Biomes.Desert,        .75, 1,      0, .22,     0, 140,   0, 25,   1.0),
            R(Biomes.Badlands,      .68, .95,    0, .25,     25, 160,  6, 40,   .9),
            R(Biomes.Tundra,        0, .22,      0, .55,     0, 170,   0, 30,   .9),
            R(Biomes.Snow,          0, .14,      .30, 1,     0, 999,   0, 38,   1.0),
            R(Biomes.AlpineMeadow,  .12, .45,    .35, 1,     90, 200,  0, 25,   1.05),
            R(Biomes.MountainRock,  0, 1,        0, 1,       60, 999,  24, 60,  .9),
            R(Biomes.Limestone,     .45, .75,    .25, .50,   40, 140,  12, 30,  .7),
            R(Biomes.Sand,          0, 1,        0, 1,       0, 3,     0, 12,   1.5, 40),
            R(Biomes.Cliff,         0, 1,        0, 1,       0, 999,   35, 90,  1.4),
        };

        /// <summary>Procedural planets: <see cref="All"/> with these rows in place of its own. Cold lands keep their snow on slopes and coasts,
        /// tundra gets a belt of its own below it, and the dry tropics reach a little further.</summary>
        public static readonly BiomeRule[] Planet = With(
            R(Biomes.Snow,          0, .11,      0, 1,       0, 999,   0, 48,   1.1),
            R(Biomes.Tundra,        .10, .21,    0, 1,       0, 170,   0, 34,   1.02),
            R(Biomes.Taiga,         .20, .38,    .30, 1,     0, 170,   0, 32,   .97),
            R(Biomes.Woodland,      .35, .72,    .47, .85,   0, 150,   0, 30,   1.0),
            R(Biomes.Desert,        .70, 1,      0, .26,     0, 140,   0, 25,   1.0),
            R(Biomes.MountainRock,  .10, 1,      0, 1,       70, 999,  26, 60,  .9),
            R(Biomes.Sand,          .15, 1,      0, 1,       0, 3,     0, 12,   1.5, 40),
            R(Biomes.Cliff,         .10, 1,      0, 1,       0, 999,   38, 90,  1.4));

        static BiomeRule[] With(params BiomeRule[] changed)
        {
            var rules = (BiomeRule[])All.Clone(); foreach (var rule in changed) rules[Array.FindIndex(rules, r => r.paint == rule.paint)] = rule; return rules;
        }
    }
}

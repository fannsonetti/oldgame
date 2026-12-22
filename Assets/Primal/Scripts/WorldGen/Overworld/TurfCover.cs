using System;

namespace Primal.WorldGen
{
    /// <summary>
    /// How much short turf each ground paint of an overworld planet carries, 0..1, and how tall it grows against a meadow's. It goes by the paint and not the biome,
    /// so grass ends exactly where bare soil, rock, litter, sand or snow begins.
    /// </summary>
    public static class TurfCover
    {
        static readonly (int paint, float cover, float tall)[] rows =
        {
            (Biomes.Grassland, 1, 1), (Biomes.Woodland, 1, 1.05f), (Biomes.Savanna, .92f, 1.35f), (Biomes.AlpineMeadow, .85f, .6f), (Biomes.Rainforest, .5f, .9f), (Biomes.Swamp, .6f, 1.1f),
            (Biomes.Taiga, .4f, .65f), (Biomes.Tundra, .45f, .5f), (Biomes.DrySoil, .1f, .7f), (Biomes.Limestone, .12f, .7f),
        };
        static readonly float[] cover = new float[Biomes.Count], tall = new float[Biomes.Count];
        static TurfCover() { Array.Fill(tall, 1); foreach (var r in rows) { cover[r.paint] = r.cover; tall[r.paint] = r.tall; } }
        public static float Of(int paint) => cover[paint];
        public static float Tall(int paint) => tall[paint];
    }
}

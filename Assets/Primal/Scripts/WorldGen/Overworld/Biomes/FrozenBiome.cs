namespace Primal.WorldGen
{
    /// <summary>Permanent snow, glaciers and ice sheets. It lies where WorldPlan.cover says so and nowhere else; nothing grows on it, only rock breaks through.</summary>
    static class FrozenBiome
    {
        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Frozen waste", paints = new[] { (byte)Biomes.Snow },
            cliffFrom = 40, cliffTo = 50,
            plants = new[]
            {
                new Plant("Bedrock", 0, 0, .05f) { min = .3f, max = 3, skew = 1.8f, where = s => 3.5f * s.stone }, new Plant("Flint", 0, 0, .01f) { where = s => 2 * s.stone },
            },
        };
    }
}

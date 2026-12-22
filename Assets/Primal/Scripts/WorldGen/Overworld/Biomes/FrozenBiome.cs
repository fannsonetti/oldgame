using System;

namespace Primal.WorldGen
{
    /// <summary>Permanent snow, glaciers and ice sheets. It lies where WorldPlan.cover says so and nowhere else. Nothing lives on it: wind-swept rock breaks through, stones gather where the ice ends, and dead wood lies only along that outermost edge.</summary>
    static class FrozenBiome
    {
        /// <summary>1 where the snow gives out, 0 a few metres further in.</summary>
        static float Rim(Spot s) => 1 - Spot.Ramp(.55f, .85f, s.frozen);
        /// <summary>Ground that the wind keeps clear of snow: ragged patches on hard, stony rises, and more of them the steeper it gets.</summary>
        static float Swept(Spot s) => Spot.Ramp(.5f, .85f, .8f * s.stone + .5f * s.patch + .45f * Spot.Ramp(16, 38, s.steep) - .12f);

        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Frozen waste", paints = new[] { (byte)Biomes.Snow },
            cliffFrom = 36, cliffTo = 46,
            skins = new[]
            {
                new Skin(Skin.Bedrock, .9f, Swept),
                new Skin(Biomes.Ash, .3f, s => Rim(s) * s.patch + .3f * Spot.Ramp(.55f, .75f, s.broad) * Spot.Ramp(.45f, .7f, s.patch)), // grit that the ice melts out at its edge, and faint grey bands of old ice
            },
            plants = new[]
            {
                // Frost-split stones about the bare rock and along the end of the ice, and single boulders that the ice carried and left.
                new Plant("Bedrock", 0, 0, .3f) { min = .25f, max = 1.7f, skew = 2, span = 45, clump = .5f, where = s => .02f + 1.6f * s.stone * s.stone + 2 * Swept(s) + 2 * Rim(s) },
                new Plant("Bedrock", 0, 0, .012f) { min = 1.4f, max = 3.2f, skew = 1.6f, where = s => 1 + 3 * s.stone },
                new Plant("DeadTree", 0, 0, .7f) { min = .9f, max = 1.6f, // halved again at the treeline: snow-stunted
                    where = s => Rim(s) * Spot.Ramp(.07f, .12f, s.temperature) },
                new Plant("Flint", 0, 0, .05f) { where = s => .1f + 1.5f * s.stone + Swept(s) + Rim(s) },
                new Plant("Stick", 0, 0, 1) { where = Rim }, new Plant("Bone", 0, 0, .002f),
            },
        };
    }
}

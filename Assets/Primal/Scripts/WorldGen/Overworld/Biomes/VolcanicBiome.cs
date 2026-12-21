using System;

namespace Primal.WorldGen
{
    /// <summary>Black broken basalt and grey ash with charred trees; life creeps back in only where water stands. The hearts of basalt country.</summary>
    static class VolcanicBiome
    {
        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Volcanic waste", paints = new[] { (byte)Biomes.Volcanic, (byte)Biomes.Ash },
            tempMin = .12, wetMax = .6, weight = .98, wander = .22,
            suits = c => c.rock != Rock.Basalt ? -9 : (c.landform == Landform.Plateau || c.landform == Landform.Ridge || c.landform == Landform.Mountain ? .1 : 0) - .1 * c.wetness,
            paint = c => c.slope < 14 && c.wander > .15 ? (byte)Biomes.Ash : (byte)Biomes.Volcanic, // ash settles on level ground

            closed = .3, clearing = .9, grove = 70, corridor = .5, moistEnough = .3, tooDry = .1,

            cliffFrom = 28, cliffTo = 38,
            skins = new[]
            {
                new Skin(Biomes.Volcanic, .9f, s => Math.Max(s.stone, Spot.Ramp(12, 24, s.steep))),
                new Skin(Biomes.Ash, .85f, s => Spot.Ramp(.45f, .7f, .6f * s.broad + .4f * s.patch)),
                new Skin(Biomes.DrySoil, .3f, s => s.bank),
            },
            grassInterior = .05f, grassEdge = .04f, grassOpen = .004f, grassHeight = .7f, grassTint = new UnityEngine.Color(.40f, .38f, .26f),

            plants = new[]
            {
                new Plant("CharredTree", .9f, .4f, .025f) { min = .6f, max = 1.15f, span = 90, clump = .8f }, new Plant("Bush_Dead", .05f, .06f, .015f) { min = .5f, max = .9f, clump = .6f }, new Plant("Shrub", .04f, .06f, .015f) { clump = .7f },
                new Plant("Fern_Small", .1f, .05f, 0) { bank = .25f, clump = .7f }, new Plant("Sedge", 0, 0, 0) { bank = .15f, clump = .6f },
                new Plant("Bedrock", .25f, .3f, .4f) { min = .25f, max = 3.2f, skew = 2, where = s => .4f + 2.2f * s.stone },
                new Plant("Stick", .12f, .08f, .012f), new Plant("Flint", .06f, .06f, .09f) { where = s => .5f + 2 * s.stone },
            },
        };
    }
}

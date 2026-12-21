using System;

namespace Primal.WorldGen
{
    /// <summary>Hot, wet and closed: tall emergents over a lower canopy over ferns, down to dark water.</summary>
    static class RainforestBiome
    {
        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Rainforest", paints = new[] { (byte)Biomes.Rainforest },
            tempMin = .65, wetMin = .56, steepest = 40, weight = 1, wander = .08,

            closed = 1, clearing = .06, grove = 130, corridor = .3, warmEnough = .5, tooCold = .38, moistEnough = .5, tooDry = .32,

            skins = new[]
            {
                new Skin(Skin.Bedrock, .4f, s => s.stone * s.stone),
                new Skin(Biomes.Riverbed, .55f, s => s.bank * s.bank * (.4f + .6f * s.patch)),
                new Skin(Biomes.Woodland, .6f, s => Math.Max(s.open, .6f * s.scrub)),
                new Skin(Biomes.Swamp, .35f, s => s.soil * s.moisture),
            },
            cliffFrom = 38, cliffTo = 48, // it clings to slopes
            grassInterior = .06f, grassEdge = .2f, grassOpen = .26f, grassHeight = 1.2f,

            plants = new[]
            {
                new Plant("Emergent", 1.05f, .5f, .04f) { min = .8f, max = 1.4f, steepest = 44 }, new Plant("Oak", .8f, .7f, .06f) { min = .7f, max = 1.1f, steepest = 44 }, // the lower storey
                new Plant("Palm", .35f, .45f, .08f) { bank = .4f, min = .7f, max = 1.2f, clump = .7f, span = 60 },
                new Plant("Bush_Tall", .5f, .8f, .2f) { max = 1.4f, clump = .4f }, new Plant("Berry_Black", .14f, .12f, .03f) { clump = .5f },
                new Plant("Fern_Large", 1.8f, 1.4f, .5f) { bank = 1.8f, min = 1, max = 1.7f, clump = .35f }, new Plant("Fern_Upright", .8f, .5f, .2f) { min = .9f, max = 1.5f, clump = .5f },
                new Plant("Roots", .12f, .05f, 0) { bank = .3f, min = .8f, max = 1.4f }, new Plant("Lily", 0, 0, 0) { shallows = .6f, clump = .8f }, new Plant("Reed", 0, 0, 0) { bank = .3f, shallows = .5f, clump = .7f },
                new Plant("Comfrey", .02f, .03f, .02f), new Plant("Mushroom", .2f, .1f, .02f) { clump = .5f },
                new Plant("Stump", .06f, .04f, 0) { min = .9f, max = 1.3f }, new Plant("Log", .14f, .08f, 0) { min = .9f, max = 1.5f },
                new Plant("Bedrock", .04f, .04f, .04f) { min = .25f, max = 2.4f, skew = 2.2f, where = s => .4f + 4 * s.stone },
                new Plant("Stick", .6f, .45f, .15f), new Plant("Flint", .015f, .015f, .02f) { where = s => .6f + 3 * s.stone },
            },
        };
    }
}

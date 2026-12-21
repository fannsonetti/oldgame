using System;

namespace Primal.WorldGen
{
    /// <summary>Dense dark spruce over moss and stone, thinning into birch, stunted pine and tundra.</summary>
    static class BorealForestBiome
    {
        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Boreal forest", paints = new[] { (byte)Biomes.Taiga },
            tempMin = .205, tempMax = .355, wetMin = .24, steepest = 36, weight = 1, wander = .08,

            closed = 1, clearing = .16, grove = 150, corridor = .25, warmEnough = .27, tooCold = .175, moistEnough = .26, tooDry = .14,

            skins = new[]
            {
                new Skin(Skin.Bedrock, .65f, s => s.stone * s.stone),
                new Skin(Biomes.Riverbed, .5f, s => s.bank * s.bank * (.4f + .6f * s.patch)),
                new Skin(Biomes.Woodland, .5f, s => s.interior * s.scrub),
                new Skin(Biomes.Tundra, .75f, s => Math.Max(s.open * s.patch, 1 - s.stand)),
                new Skin(Biomes.DrySoil, .25f, s => s.soil),
            },
            grassInterior = .03f, grassEdge = .1f, grassOpen = .16f, grassHeight = .85f,

            plants = new[]
            {
                new Plant("Spruce", 2.1f, 1.1f, .07f) { min = .7f, max = 1.35f },
                new Plant("MountainPine", .1f, .3f, .06f) { min = .6f, max = 1.1f, where = s => .4f + 2 * (1 - s.stand) + s.stone },
                new Plant("ScotsPine", .3f, .2f, .02f) { min = .85f, max = 1.2f, span = 120, clump = .9f },
                new Plant("Birch", .1f, .35f, .03f) { min = .65f, max = 1, span = 80, clump = .9f },
                new Plant("DeadTree", .07f, .06f, .01f) { min = .6f, max = 1 },
                new Plant("Bush_Tall", .06f, .2f, .05f) { min = .6f, max = 1 }, new Plant("Berry_Blue", .1f, .22f, .12f) { min = .6f, max = .95f, clump = .7f },
                new Plant("Fern_Small", .55f, .3f, .05f) { bank = .7f, clump = .6f }, new Plant("Fern_Upright", .25f, .1f, 0) { bank = .3f, clump = .6f },
                new Plant("Sedge", 0, .02f, .12f) { bank = .9f, shallows = .5f, clump = .6f }, new Plant("Reed", 0, 0, 0) { bank = .1f, shallows = .5f, clump = .8f },
                new Plant("Harebell", 0, .05f, .2f) { clump = 1, span = 36 },
                new Plant("MedicinalHerb", .03f, .03f, .02f), new Plant("Mushroom", .2f, .1f, .02f) { clump = .6f },
                new Plant("Stump", .1f, .08f, .02f) { min = .7f, max = 1.1f }, new Plant("Log", .14f, .08f, .02f) { min = .8f, max = 1.3f },
                new Plant("Bedrock", .12f, .12f, .12f) { min = .25f, max = 2.7f, skew = 2.2f, where = s => .4f + 4 * s.stone },
                new Plant("Stick", .6f, .4f, .1f), new Plant("Flint", .03f, .03f, .04f) { where = s => .6f + 3 * s.stone },
            },
        };
    }
}

namespace Primal.WorldGen
{
    /// <summary>Continuous oak and birch woods, dark and mossy inside, with ferny streams under willows and small clearings. The natural state of
    /// mild, damp land. It covers more land than any other biome, so stands of different age keep it from looking the same everywhere.</summary>
    static class TemperateForestBiome
    {
        /// <summary>Old wood, 0..1: few, large oaks over ferns, with fallen and rotting timber. Where it is 0 the wood is young: many slim birches and oaks over thickets.</summary>
        static float Old(Spot s) => Spot.Ramp(.38f, .62f, s.broad);
        /// <summary>Under trees, 0..1, from the first ones at the edge.</summary>
        static float Shade(Spot s) => s.interior + .5f * s.edge;

        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Temperate forest", paints = new[] { (byte)Biomes.Woodland },
            tempMin = .345, tempMax = .74, wetMin = .4, wetMax = .9, steepest = 36, weight = 1, wander = .1,

            closed = 1, clearing = .14, grove = 170, corridor = .4, warmEnough = .3, tooCold = .2, moistEnough = .32, tooDry = .18,

            // The biome's own paint bleaches in dry drifts, and limestone and dry soil are paler still. So the forest floor is laid in the dark paints, which do not.
            skins = new[]
            {
                new Skin(Skin.Bedrock, .5f, s => s.stone * s.stone * (1 - .85f * Shade(s))),       // under trees soil covers the rock
                new Skin(Biomes.Riverbed, .55f, s => s.bank * s.bank * (.4f + .6f * s.patch)),
                new Skin(Biomes.Rainforest, .5f, s => Shade(s) * s.scrub * (.5f + .5f * Old(s))),  // moss
                new Skin(Biomes.Riverbed, .6f, s => Shade(s) * System.Math.Max(s.soil, Spot.Ramp(.5f, .75f, s.patch))), // brown leaf litter, and earth between roots
                new Skin(Biomes.Swamp, .7f, Shade),                                                // old leaves with moss growing through
                new Skin(Biomes.Grassland, .7f, s => s.open),
            },
            grassInterior = .13f, grassEdge = .24f, grassOpen = .27f,

            plants = new[]
            {
                new Plant("Oak", .85f, .35f, .05f) { bank = .3f, min = 1.1f, max = 1.65f, span = 60, clump = .25f, where = Old },
                new Plant("Oak", .68f, .48f, .03f) { bank = .2f, min = .6f, max = 1.15f, span = 60, clump = .25f, where = s => 1 - .8f * Old(s) },
                new Plant("Birch", .7f, .65f, .05f) { bank = .3f, min = .7f, max = 1.25f, span = 80, clump = .7f, where = s => 1 - .75f * Old(s) },
                new Plant("ScotsPine", .16f, .1f, .02f) { min = .85f, max = 1.3f, span = 120, clump = .85f, where = s => .5f + 1.5f * s.stone },
                new Plant("Willow", 0, 0, 0) { bank = .55f, min = .75f, max = 1.25f, span = 40, clump = .3f },
                new Plant("DeadTree", .05f, .02f, 0) { min = .7f, max = 1.1f, where = s => .4f + 1.2f * Old(s) },
                new Plant("Stump", .13f, .1f, .03f) { min = .8f, max = 1.25f }, new Plant("Log", .2f, .08f, .02f) { min = .8f, max = 1.5f, where = s => .5f + Old(s) },
                new Plant("Bedrock", .07f, .05f, .04f) { min = .25f, max = 2.4f, skew = 2.4f, where = s => .4f + 5 * s.stone },

                new Plant("Bush_Tall", .45f, .9f, .06f) { span = 24, clump = .6f, where = s => 1.3f - .6f * Old(s) },
                new Plant("Bush_Mound", .15f, .45f, .12f) { clump = .5f },
                new Plant("Berry_Black", .14f, .16f, 0) { clump = .5f }, new Plant("Berry_Blue", .06f, .16f, .05f) { clump = .5f },
                new Plant("Fern_Large", 1.15f, .35f, .03f) { bank = 1.5f, max = 1.5f, clump = .6f, where = s => .4f + s.moisture },
                new Plant("Fern_Upright", .9f, .3f, .02f) { bank = .8f, clump = .5f, where = s => .4f + s.moisture }, new Plant("Fern_Small", .85f, .4f, .05f) { bank = .5f, clump = .3f },
                new Plant("Roots_Small", .06f, .02f, 0) { bank = .12f, min = .6f, max = 1 },
                new Plant("Foxglove", .06f, .3f, .25f) { clump = 1, span = 34 }, new Plant("Buttercup", 0, .1f, .6f) { clump = 1, span = 40 },
                new Plant("TallGrass", .08f, .3f, .45f) { clump = .8f },
                new Plant("Reed", 0, 0, 0) { bank = .2f, shallows = .7f, clump = .8f }, new Plant("Sedge", .05f, 0, 0) { bank = .6f, shallows = .4f, clump = .6f },
                new Plant("MedicinalHerb", .06f, .06f, .04f), new Plant("Comfrey", .01f, .02f, .01f) { bank = .06f },
                new Plant("Mushroom", .3f, .12f, .02f) { span = 18, clump = .7f, where = s => .6f + .8f * Old(s) },
                new Plant("Stick", .65f, .45f, .12f), new Plant("Flint", .025f, .025f, .03f) { where = s => .6f + 3 * s.stone },
            },
        };
    }
}

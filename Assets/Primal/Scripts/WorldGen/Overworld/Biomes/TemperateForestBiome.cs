namespace Primal.WorldGen
{
    /// <summary>Continuous oak and birch woods, dark and mossy inside, with ferny streams and small clearings. The natural state of mild, damp land.</summary>
    static class TemperateForestBiome
    {
        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Temperate forest", paints = new[] { (byte)Biomes.Woodland },
            tempMin = .345, tempMax = .74, wetMin = .4, wetMax = .9, steepest = 36, weight = 1, wander = .1,

            closed = 1, clearing = .14, grove = 170, corridor = .4, warmEnough = .3, tooCold = .2, moistEnough = .32, tooDry = .18,

            skins = new[]
            {
                new Skin(Skin.Bedrock, .5f, s => s.stone * s.stone),
                new Skin(Biomes.Riverbed, .5f, s => s.bank * s.bank * (.4f + .6f * s.patch)),
                new Skin(Biomes.Taiga, .55f, s => s.canopy * s.scrub),                  // moss and shade
                new Skin(Biomes.DrySoil, .35f, s => s.soil * (.3f + .7f * s.interior)), // leaf litter and roots
                new Skin(Biomes.Grassland, .7f, s => s.open),
            },
            grassInterior = .07f, grassEdge = .2f, grassOpen = .28f,

            plants = new[]
            {
                new Plant("Oak", 1.05f, .6f, .05f) { min = .85f, max = 1.4f, span = 110, clump = .35f },
                new Plant("Birch", .5f, .6f, .05f) { min = .75f, max = 1.2f, span = 80, clump = .75f },
                new Plant("ScotsPine", .25f, .12f, .02f) { min = .85f, max = 1.25f, span = 120, clump = .85f, where = s => .5f + 1.5f * s.stone },
                new Plant("Willow", 0, 0, 0) { bank = .22f },
                new Plant("DeadTree", .05f, .02f, 0) { min = .7f, max = 1.1f },
                new Plant("Bush_Tall", .25f, .6f, .06f) { clump = .5f },
                new Plant("Bush_Mound", .08f, .3f, .12f) { clump = .5f },
                new Plant("Berry_Black", .14f, .08f, 0) { clump = .5f }, new Plant("Berry_Blue", .03f, .16f, .05f) { clump = .5f },
                new Plant("Fern", 1.2f, .5f, .05f) { bank = 1.6f, clump = .6f, where = s => .4f + s.moisture },
                new Plant("Foxglove", .06f, .3f, .25f) { clump = 1, span = 34 }, new Plant("Buttercup", 0, .1f, .6f) { clump = 1, span = 40 },
                new Plant("TallGrass", 0, .2f, .4f) { clump = .8f },
                new Plant("Reed", 0, 0, 0) { bank = .2f, shallows = .7f, clump = .8f }, new Plant("Sedge", 0, 0, 0) { bank = .6f, shallows = .4f, clump = .6f },
                new Plant("MedicinalHerb", .06f, .06f, .04f), new Plant("Comfrey", .01f, .02f, .01f) { bank = .06f },
                new Plant("Mushroom", .2f, .1f, .02f) { clump = .6f },
                new Plant("Stump", .12f, .08f, .03f) { min = .8f, max = 1.25f }, new Plant("Log", .12f, .06f, .02f) { min = .8f, max = 1.4f },
                new Plant("Bedrock", .06f, .05f, .04f) { min = .25f, max = 2.4f, skew = 2.4f, where = s => .4f + 5 * s.stone },
                new Plant("Stick", .65f, .45f, .12f), new Plant("Flint", .025f, .025f, .03f) { where = s => .6f + 3 * s.stone },
            },
        };
    }
}

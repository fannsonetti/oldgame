namespace Primal.WorldGen
{
    /// <summary>Flooded lowland where drainage stalls: mud, pools, reeds and dark trees with their roots in the water, round dry hummocks.</summary>
    static class SwampBiome
    {
        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Swamp", paints = new[] { (byte)Biomes.Swamp },
            tempMin = .3, wetMin = .45, steepest = 5, weight = 1, wander = .08, smallest = 10,
            // Drainage alone makes a swamp: flat ground that stays full of water.
            suits = c => c.wetness < .72 || c.slope > 6 ? -9 : .1 + 1.2 * (c.wetness - .72) + (c.landform == Landform.Delta || c.landform == Landform.Basin ? .15 : c.landform == Landform.Floodplain ? .06 : 0),

            closed = .8, clearing = .34, grove = 80, corridor = 0, moistEnough = .3, tooDry = .2,

            skins = new[]
            {
                new Skin(Biomes.Riverbed, .85f, s => Spot.Ramp(.45f, .8f, s.patch + .3f * s.bank + .25f * (s.wetness - .8f))),
                new Skin(Biomes.Woodland, .5f, s => s.interior * s.scrub),
                new Skin(Biomes.Grassland, .4f, s => s.open * (1 - s.patch)),
            },
            grassInterior = .12f, grassEdge = .2f, grassOpen = .24f, grassHeight = 1.25f,

            plants = new[]
            {
                new Plant("Cypress", .75f, .45f, .05f) { shallows = .35f, min = .75f, max = 1.25f, where = s => s.temperature > .48f ? 1 : .25f },
                new Plant("Willow", .55f, .5f, .08f) { shallows = .15f, min = .7f, max = 1.15f },
                new Plant("DeadTree", .22f, .2f, .1f) { shallows = .12f, min = .6f, max = 1.1f },
                new Plant("Roots", .3f, .3f, .05f) { bank = .7f, shallows = .7f, min = .8f, max = 1.5f },
                new Plant("Reed", .2f, .6f, .9f) { bank = 1.4f, shallows = 1.6f, clump = .7f }, new Plant("Cattail", .1f, .5f, .7f) { bank = 1.1f, shallows = 1.2f, clump = .7f },
                new Plant("Sedge", .5f, .7f, .8f) { bank = .8f, shallows = .5f, clump = .5f }, new Plant("Lily", 0, 0, 0) { shallows = 1.1f, clump = .8f },
                new Plant("Fern", .7f, .5f, .15f) { clump = .6f }, new Plant("Bush_Mound", .12f, .22f, .08f) { clump = .5f }, new Plant("Berry_White", .1f, .15f, .06f) { clump = .5f },
                new Plant("Comfrey", .03f, .05f, .05f), new Plant("Mushroom", .16f, .1f, .03f) { clump = .6f },
                new Plant("Stump", .08f, .06f, .02f) { min = .8f, max = 1.2f }, new Plant("Log", .14f, .1f, .03f) { min = .8f, max = 1.3f },
                new Plant("Stick", .4f, .3f, .1f), new Plant("Bedrock", .01f, .01f, .01f) { min = .25f, max = .9f, skew = 2 }, new Plant("Flint", .008f, .008f, .008f),
            },
        };
    }
}

using System;

namespace Primal.WorldGen
{
    /// <summary>Open rolling grass with flowers, groves and streams: the openings in temperate forest, on floodplains, dry sunny slopes and round the arrival.</summary>
    static class MeadowBiome
    {
        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Meadow", paints = new[] { (byte)Biomes.Grassland },
            tempMin = .31, tempMax = .74, wetMin = .22, wetMax = .56, steepest = 26, weight = .95, wander = .2,
            // It stays open where floods, drought or sun keep trees down.
            suits = c => (c.landform == Landform.Floodplain ? .12 : c.landform == Landform.Valley ? .04 : 0) + .1 * Math.Max(0, c.sunny) * (c.moisture < .5 ? 1 : .3),

            closed = .8, clearing = .84, grove = 120, corridor = .75, moistEnough = .3, tooDry = .14,

            skins = new[]
            {
                new Skin(Skin.Bedrock, .6f, s => s.stone * s.stone),
                new Skin(Biomes.Riverbed, .5f, s => s.bank * s.bank * (.4f + .6f * s.patch)),
                new Skin(Biomes.DrySoil, .42f, s => s.soil * (1 - s.moisture)),
                new Skin(Biomes.Woodland, .7f, s => Math.Max(s.canopy, .5f * s.scrub * s.bank)),
            },
            grassInterior = .1f, grassEdge = .22f, grassOpen = .26f,

            plants = new[]
            {
                new Plant("Oak", .85f, .5f, .035f) { min = .85f, max = 1.35f },
                new Plant("Birch", .3f, .4f, .015f) { min = .75f, max = 1.15f, span = 90, clump = .7f },
                new Plant("Willow", .05f, .02f, 0) { bank = .22f },
                new Plant("Bush_Mound", .15f, .45f, .07f) { clump = .6f },
                new Plant("Bush_Wispy", .02f, .1f, .05f) { clump = .7f, span = 45 },
                new Plant("Berry_Red", .02f, .12f, .05f) { clump = .5f },
                new Plant("Berry_Blue", .1f, .16f, .01f) { clump = .5f },
                new Plant("Fern", .5f, .25f, 0) { bank = .3f },
                new Plant("Daisy", 0, .1f, .75f) { bank = .3f, clump = 1, span = 46, where = s => .3f + 1.4f * s.bloom },
                new Plant("Buttercup", 0, .1f, .75f) { bank = .7f, clump = 1, span = 52, where = s => .3f + 1.4f * s.bloom },
                new Plant("Foxglove", .05f, .3f, .15f) { clump = 1, span = 34, where = s => .3f + 1.4f * s.bloom },
                new Plant("Harebell", 0, .05f, .5f) { bank = 0, clump = 1, span = 40, where = s => .3f + 1.4f * s.bloom },
                new Plant("TallGrass", 0, .3f, .5f) { clump = .85f, span = 38 },
                new Plant("Reed", 0, 0, 0) { bank = .5f, shallows = 1.2f, clump = .8f },
                new Plant("Cattail", 0, 0, 0) { bank = .4f, shallows = .8f, clump = .8f },
                new Plant("Sedge", 0, 0, .02f) { bank = .8f, shallows = .5f, clump = .6f },
                new Plant("MedicinalHerb", .03f, .04f, .03f), new Plant("Plantain", 0, .02f, .03f), new Plant("Comfrey", 0, .01f, .005f) { bank = .06f },
                new Plant("Mushroom", .1f, .05f, .01f) { clump = .6f },
                new Plant("Stump", .06f, .05f, 0) { min = .8f, max = 1.2f }, new Plant("Log", .05f, .04f, 0) { min = .8f, max = 1.2f },
                new Plant("Bedrock", .04f, .05f, .05f) { min = .25f, max = 2.2f, skew = 2.4f, where = s => .4f + 5 * s.stone },
                new Plant("Stick", .5f, .32f, .06f), new Plant("Flint", .03f, .03f, .035f) { where = s => .6f + 3 * s.stone },
            },
        };
    }
}

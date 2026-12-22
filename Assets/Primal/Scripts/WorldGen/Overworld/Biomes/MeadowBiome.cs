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

            // Three kinds of open ground, by the broad patches: short pale turf on the low side, plain grass between, and drifts of tall deep-green grass.
            skins = new[]
            {
                new Skin(Skin.Bedrock, .75f, s => s.stone * s.stone),
                new Skin(Biomes.Riverbed, .5f, s => s.bank * s.bank * (.4f + .6f * s.patch)),
                new Skin(Biomes.DrySoil, .42f, s => s.soil * (1 - s.moisture)),
                new Skin(Biomes.Woodland, .75f, s => Math.Max(Math.Max(s.canopy, .5f * s.scrub * s.bank), Tall(s) * (.5f + .5f * s.patch))),
                new Skin(Biomes.AlpineMeadow, .75f, s => Turf(s) * (.35f + .65f * s.patch)),
                new Skin(Biomes.Savanna, .3f, s => Turf(s) * (1 - s.patch) * (1 - s.bank) * (1 - Spot.Ramp(.35f, .6f, s.moisture))), // straw where it is driest
            },
            // More than can be drawn, so that drifts are full and only worn soil, stones and short turf thin it out.
            grassInterior = .12f, grassEdge = .32f, grassOpen = .46f, grassHeight = 1.15f,

            plants = new[]
            {
                new Plant("Oak", .85f, .5f, .03f) { min = .85f, max = 1.4f },
                new Plant("Birch", .3f, .45f, .015f) { min = .75f, max = 1.15f, span = 90, clump = .7f },
                new Plant("Willow", .05f, .02f, 0) { bank = .3f, span = 40, clump = .5f },
                new Plant("Bush_Mound", .15f, .5f, .05f) { bank = .45f, clump = .7f },
                new Plant("Bush_Tall", .08f, .3f, 0) { bank = .35f, clump = .7f, span = 40 },
                new Plant("Bush_Wispy", .02f, .1f, .05f) { clump = .7f, span = 45 },
                new Plant("Berry_Red", .02f, .14f, .05f) { bank = .1f, clump = .5f },
                new Plant("Berry_Blue", .1f, .16f, .01f) { bank = .12f, clump = .5f },
                new Plant("Fern", .5f, .25f, 0) { bank = .4f, clump = .4f },
                // Flowers stand close together in their drifts, one kind leading in each, and hardly anywhere else.
                new Plant("Daisy", 0, .3f, 2.6f) { bank = .5f, clump = .85f, span = 64, max = 1.5f, where = Bloom },
                new Plant("Buttercup", 0, .3f, 2.6f) { bank = 1.4f, clump = .85f, span = 70, max = 1.5f, where = Bloom },
                new Plant("Foxglove", .05f, .5f, .4f) { clump = 1, span = 34, where = Bloom },
                new Plant("Harebell", 0, .15f, 1.4f) { bank = 0, clump = .85f, span = 58, max = 1.5f, where = Bloom },
                new Plant("TallGrass", 0, .5f, 1.1f) { bank = .8f, clump = .6f, span = 38, max = 1.35f, where = s => .15f + 2.2f * Tall(s) + .5f * s.bank },
                new Plant("Reed", 0, 0, 0) { bank = .5f, shallows = 1.2f, clump = .8f },
                new Plant("Cattail", 0, 0, 0) { bank = .4f, shallows = .8f, clump = .8f },
                new Plant("Sedge", 0, 0, .02f) { bank = .8f, shallows = .5f, clump = .6f },
                new Plant("MedicinalHerb", .03f, .04f, .03f), new Plant("Plantain", 0, .02f, .03f), new Plant("Comfrey", 0, .01f, .005f) { bank = .06f },
                new Plant("Mushroom", .1f, .05f, .01f) { clump = .6f },
                new Plant("Stump", .06f, .05f, 0) { min = .8f, max = 1.2f }, new Plant("Log", .05f, .04f, 0) { min = .8f, max = 1.2f },
                new Plant("Bedrock", .04f, .08f, .08f) { min = .25f, max = 2.4f, skew = 2, span = 24, clump = .7f, where = s => .2f + 14 * s.stone * s.stone }, // heaps on the stony knolls, a rare one elsewhere
                new Plant("Stick", .5f, .32f, .06f), new Plant("Flint", .03f, .03f, .035f) { where = s => .6f + 4 * s.stone },
            },
        };

        /// <summary>Where the grass stands tall, where it is short turf, and the flower drifts, which keep out of the tall grass.</summary>
        static float Tall(Spot s) => Spot.Ramp(.5f, .64f, s.broad + .12f * (s.patch - .5f)) * (1 - s.stone);
        static float Turf(Spot s) => 1 - Spot.Ramp(.36f, .49f, s.broad + .12f * (s.patch - .5f));
        static float Bloom(Spot s) => .04f + 2.4f * s.bloom * (1 - .7f * Tall(s));
    }
}

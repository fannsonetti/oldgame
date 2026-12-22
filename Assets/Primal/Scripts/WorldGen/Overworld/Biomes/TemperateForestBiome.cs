namespace Primal.WorldGen
{
    /// <summary>Oak woods and birch woods, each a stand of its own some 130 m wide, in clusters with open aisles between them, over leaf litter, moss and ferns, with
    /// grassy clearings. Willows stand only at the water and pines only on stony ground and crests. The natural state of mild, damp land; it covers more than any other biome.</summary>
    static class TemperateForestBiome
    {
        /// <summary>1 in an oak wood, 0 in a birch wood; they meet along a short, ragged border.</summary>
        static float Oaks(Spot s) => Spot.Ramp(.46f, .54f, s.broad + .1f * (s.patch - .5f));
        /// <summary>The heart of an oak wood, 0..1: few, large trees, with fallen and rotting timber.</summary>
        static float Old(Spot s) => Spot.Ramp(.54f, .7f, s.broad);
        /// <summary>1 where the soil is too thin for either, and pines stand.</summary>
        static float Thin(Spot s) => System.Math.Max(Spot.Ramp(.22f, .5f, s.stone), s.landform == Landform.Ridge || s.landform == Landform.Escarpment ? Spot.Ramp(.45f, .6f, s.patch) : 0) * (1 - s.bank);
        /// <summary>Under trees, 0..1, from the first ones at the edge.</summary>
        static float Shade(Spot s) => s.interior + .5f * s.edge;

        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Temperate forest", paints = new[] { (byte)Biomes.Woodland },
            tempMin = .345, tempMax = .74, wetMin = .4, wetMax = .9, steepest = 36, weight = 1, wander = .1,

            closed = 1, clearing = .27, grove = 170, corridor = .4, warmEnough = .3, tooCold = .2, moistEnough = .32, tooDry = .18,

            // The biome's own paint bleaches in dry drifts, and limestone and dry soil are paler still. So the forest floor is laid in paints which do not:
            // brown earth and olive litter, with little of the darkest green, which turns black in the shade.
            skins = new[]
            {
                new Skin(Skin.Bedrock, .5f, s => s.stone * s.stone * (1 - .85f * Shade(s))),       // under trees soil covers the rock
                new Skin(Biomes.Riverbed, .55f, s => s.bank * s.bank * (.4f + .6f * s.patch)),
                new Skin(Biomes.Rainforest, .35f, s => Shade(s) * s.scrub * (.4f + .6f * Old(s))), // moss
                new Skin(Biomes.Riverbed, .75f, s => Shade(s) * (.55f + .45f * Oaks(s)) * System.Math.Max(s.soil, Spot.Ramp(.3f, .58f, s.patch))), // fallen leaves, thick under oaks and thin under birches
                new Skin(Biomes.Swamp, .78f, Shade),                                               // old leaves with moss and grass growing through
                new Skin(Biomes.Grassland, .7f, s => s.open),
            },
            grassInterior = .09f, grassEdge = .24f, grassOpen = .27f,

            plants = new[]
            {
                // Trees gather in clusters whose crowns close, and leave aisles to look through: fewer trunks, not thinner woods.
                new Plant("Oak+Beech", .2f, .08f, .005f) { min = .85f, max = 1.15f, apart = true, span = 60, clump = .3f, where = s => Old(s) * (1 - Thin(s)) },
                new Plant("Oak+Beech", .33f, .16f, .01f) { min = .6f, max = 1, apart = true, span = 60, clump = .4f, where = s => (.05f + .95f * Oaks(s)) * (1 - .9f * Old(s)) * (1 - Thin(s)) },
                new Plant("Birch", 1.3f, .7f, .04f) { min = .75f, max = 1.1f, span = 36, clump = .85f, where = s => (1 - .96f * Oaks(s)) * (1 - Thin(s)) },
                new Plant("Pine", .5f, .35f, .025f) { min = .7f, max = 1.05f, apart = true, span = 50, clump = .4f, where = Thin },
                new Plant("Willow", 0, 0, 0) { bank = .6f, min = .75f, max = 1.25f, span = 40, clump = .6f, where = s => Spot.Ramp(.6f, .9f, s.bank) },
                new Plant("DeadTree", .05f, .02f, 0) { min = .7f, max = 1.1f, where = s => .4f + 1.2f * Old(s) },
                new Plant("Stump", .09f, .08f, .02f) { min = .8f, max = 1.25f }, new Plant("Log", .2f, .08f, .02f) { min = .8f, max = 1.5f, where = s => .5f + Old(s) },
                new Plant("Bedrock", .07f, .05f, .04f) { min = .25f, max = 2.4f, skew = 2.4f, where = s => .4f + 5 * s.stone },

                new Plant("Bush_Tall", .35f, .95f, .06f) { span = 24, clump = .8f, where = s => 1.2f - .6f * Oaks(s) },
                new Plant("Bush_Mound", .15f, .45f, .12f) { clump = .5f },
                new Plant("Berry_Black", .14f, .16f, 0) { clump = .5f }, new Plant("Berry_Blue", .06f, .16f, .05f) { clump = .5f },
                new Plant("Fern_Large", 1.15f, .35f, .02f) { bank = 1.5f, max = 1.5f, clump = .8f, where = s => .4f + s.moisture },
                new Plant("Fern_Upright", .9f, .3f, .01f) { bank = .8f, clump = .7f, where = s => .4f + s.moisture }, new Plant("Fern_Small", .85f, .4f, .05f) { bank = .5f, clump = .3f },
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

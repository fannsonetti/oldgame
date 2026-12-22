namespace Primal.WorldGen
{
    /// <summary>Flooded lowland where drainage stalls: mud, pools, reeds and dark trees with their roots in the water, round dry hummocks.</summary>
    static class SwampBiome
    {
        /// <summary>1 on the dry islands: ground some 20 to 100 m across with a ragged edge, away from water and rarer the wetter the place.</summary>
        static float Island(Spot s) => Spot.Ramp(.5f, .64f, .62f * s.broad + .38f * s.patch - .35f * (s.wetness - .8f)) * (1 - Spot.Ramp(.25f, .7f, s.bank));
        /// <summary>1 on bare mud: along the water, and in hollows between the islands.</summary>
        static float Mud(Spot s) => Spot.Ramp(.42f, .74f, s.patch + .32f * s.bank + .5f * (s.wetness - .8f)) * (1 - Island(s));

        /// <summary>Where water gathers a lower wetness is enough.</summary>
        static bool Gathers(Landform f) => f == Landform.Delta || f == Landform.Basin || f == Landform.Floodplain || f == Landform.Valley;

        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Swamp", paints = new[] { (byte)Biomes.Swamp },
            tempMin = .33, wetMin = .45, steepest = 5, weight = 1, wander = .08, smallest = 14,
            // Drainage alone makes a swamp: flat ground that stays full of water. Valley floors, deltas and basins hold it longer.
            suits = c =>
            {
                double full = Gathers(c.landform) ? .6 : .68; if (c.wetness < full || c.slope > 6 || c.temperature < .3) return -9; // cold bogs are the taiga's and the tundra's
                return .08 + 1.1 * (c.wetness - full) + (c.landform == Landform.Delta || c.landform == Landform.Basin ? .15 : c.landform == Landform.Floodplain ? .06 : 0);
            },

            closed = .85, clearing = .34, grove = 80, corridor = .15, moistEnough = .3, tooDry = .2,

            skins = new[]
            {
                new Skin(Biomes.Grassland, .5f, s => Island(s) * (1 - .7f * s.canopy)), // lighter and greener: a dry place shows from afar
                new Skin(Biomes.Woodland, .75f, Island),
                new Skin(Biomes.Riverbed, .62f, Mud),                                   // the sun bleaches this paint, so some green stays in it
                new Skin(Biomes.Taiga, .45f, s => s.interior * s.scrub),                // moss in the shade
            },
            grassInterior = .12f, grassEdge = .22f, grassOpen = .26f, grassHeight = 1.3f,

            plants = new[]
            {
                // in the wet: cypress where it is warm, willow where it is mild, and what the water killed
                new Plant("Cypress", .8f, .4f, .06f) { bank = .5f, shallows = .5f, min = .75f, max = 1.3f, where = s => (s.temperature > .48f ? 1 : .3f) * (1 - .85f * Island(s)) },
                new Plant("Willow", .4f, .4f, .06f) { bank = .4f, shallows = .16f, min = .7f, max = 1.15f, where = s => (s.temperature > .48f ? .7f : 1.4f) * (1 - .7f * Island(s)) },
                new Plant("DeadTree", .16f, .24f, .2f) { shallows = .2f, min = .6f, max = 1.15f, span = 60, clump = .55f, where = s => 1 - .9f * Island(s) },
                new Plant("Roots", .3f, .3f, .08f) { bank = .7f, shallows = .7f, min = .8f, max = 1.5f, where = s => 1 - .8f * Island(s) },
                // on the islands: ordinary woods, berries and firewood
                new Plant("Oak", .9f, .6f, .1f) { bank = 0, min = .7f, max = 1.1f, where = Island }, new Plant("Birch", .25f, .4f, .12f) { bank = 0, min = .7f, max = 1.05f, where = s => s.temperature < .6f ? Island(s) : 0 },
                new Plant("Bush_Mound", .4f, .7f, .4f) { bank = .06f, clump = .5f, where = s => .15f + Island(s) }, new Plant("Berry_Black", .2f, .35f, .2f) { bank = 0, clump = .5f, where = Island }, new Plant("Berry_White", .1f, .15f, .06f) { clump = .5f },
                // at the water: belts of reed and cattail, then sedge
                new Plant("Reed", .2f, .6f, 1) { bank = 1.7f, shallows = 1.8f, clump = .7f, where = s => 1 - .9f * Island(s) }, new Plant("Cattail", .1f, .4f, .7f) { bank = 1.1f, shallows = 1.2f, clump = .7f, where = s => 1 - .9f * Island(s) },
                new Plant("Sedge", .6f, .9f, 1.1f) { bank = 1, shallows = .5f, clump = .5f, where = s => 1 - .7f * Island(s) }, new Plant("Lily", 0, 0, 0) { shallows = 1.2f, clump = .8f },
                new Plant("Fern", .8f, .5f, .15f) { bank = .3f, clump = .6f }, new Plant("Comfrey", .04f, .06f, .06f), new Plant("Mushroom", .18f, .1f, .03f) { clump = .6f },
                new Plant("Stump", .08f, .06f, .03f) { min = .8f, max = 1.2f }, new Plant("Log", .16f, .12f, .05f) { min = .8f, max = 1.3f },
                new Plant("Stick", .4f, .3f, .15f), new Plant("Bedrock", .02f, .02f, .02f) { bank = .01f, min = .25f, max = .9f, skew = 2, where = s => .5f + 2 * Island(s) }, new Plant("Flint", .015f, .015f, .015f),
            },
        };
    }
}

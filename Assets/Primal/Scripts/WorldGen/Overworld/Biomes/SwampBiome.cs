namespace Primal.WorldGen
{
    /// <summary>Flooded lowland where drainage stalls: mud, pools, reeds and dark trees with their roots in the water, round dry hummocks.</summary>
    static class SwampBiome
    {
        /// <summary>1 on the dry islands: ground some 20 to 100 m across with a ragged edge, away from water and rarer the wetter the place.</summary>
        static float Island(Spot s) => Spot.Ramp(.5f, .64f, .62f * s.broad + .38f * s.patch - .35f * (s.wetness - .8f)) * (1 - Spot.Ramp(.25f, .7f, s.bank));
        /// <summary>1 on bare mud: along the water, and in hollows between the islands.</summary>
        static float Mud(Spot s) => Spot.Ramp(.42f, .74f, s.patch + .32f * s.bank + .5f * (s.wetness - .8f)) * (1 - Island(s));

        /// <summary>1 where roots stand wet: banks, muddy hollows and soaked ground, but not the islands. Wetland trees keep to it.</summary>
        static float Soaked(Spot s) => System.Math.Min(1, System.Math.Max(System.Math.Max(s.bank, Mud(s)), Spot.Ramp(.62f, .86f, s.wetness))) * (1 - Island(s));

        /// <summary>Where water gathers a lower wetness is enough.</summary>
        static bool Gathers(Landform f) => f == Landform.Delta || f == Landform.Basin || f == Landform.Floodplain || f == Landform.Valley;

        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Swamp", paints = new[] { (byte)Biomes.Swamp },
            tempMin = .33, wetMin = .45, steepest = 5, weight = 1, wander = .08, smallest = 14,
            // Drainage alone makes a swamp: flat ground that stays full of water. Valley floors, deltas and basins hold it longer.
            suits = c =>
            {
                double full = Gathers(c.landform) ? .64 : .72; if (c.wetness < full || c.slope > 6 || c.temperature < .3) return -9; // cold bogs are the taiga's and the tundra's
                return .08 + 1.1 * (c.wetness - full) + (c.landform == Landform.Delta || c.landform == Landform.Basin ? .15 : c.landform == Landform.Floodplain ? .06 : 0);
            },

            closed = .85, clearing = .34, grove = 80, corridor = .15, moistEnough = .3, tooDry = .2,

            skins = new[]
            {
                new Skin(Biomes.Grassland, .4f, s => Island(s) * (1 - .7f * s.canopy)), // lighter and greener: a dry place shows from afar
                new Skin(Biomes.Woodland, .55f, Island),
                new Skin(Biomes.Volcanic, .24f, Mud),                                   // black peat in the mud, which alone the sun would bleach to sand
                new Skin(Biomes.Riverbed, .55f, Mud),
                new Skin(Biomes.Taiga, .45f, s => s.interior * s.scrub),                // moss in the shade
            },
            grassInterior = .12f, grassEdge = .22f, grassOpen = .26f, grassHeight = 1.3f,

            plants = new[]
            {
                // in the wet: cypress where it is warm, willow where it is mild, and what the water killed
                new Plant("Cypress", 1.1f, .55f, .08f) { bank = .7f, shallows = .6f, min = .75f, max = 1.3f, span = 60, clump = .5f, where = s => (s.temperature > .48f ? 1 : .25f) * Soaked(s) },
                new Plant("Willow", .6f, .6f, .1f) { bank = .5f, shallows = .16f, min = .7f, max = 1.15f, span = 60, clump = .5f, where = s => (s.temperature > .48f ? .6f : 1.4f) * Soaked(s) },
                new Plant("DeadTree", .18f, .28f, .26f) { shallows = .22f, min = .6f, max = 1.15f, span = 60, clump = .7f, where = Soaked },
                new Plant("Roots", .4f, .4f, .1f) { bank = .7f, shallows = .7f, min = .8f, max = 1.5f, where = Soaked },
                // on the hummocks: thickets and ferns, palms where it is hot, a few birches where it is cool. No oaks: they do not stand wet.
                new Plant("Palm", .7f, .6f, .16f) { bank = .1f, min = .5f, max = 1, where = s => Island(s) * Spot.Ramp(.6f, .68f, s.temperature) },
                new Plant("Birch", .35f, .35f, .08f) { bank = 0, min = .6f, max = .95f, clump = .6f, where = s => Island(s) * (1 - Spot.Ramp(.46f, .54f, s.temperature)) },
                new Plant("Willow", .3f, .3f, .1f) { bank = 0, min = .5f, max = .8f, where = s => Island(s) * (1 - Spot.Ramp(.6f, .68f, s.temperature)) }, // low scrub
                new Plant("Bush_Tall", .7f, .9f, .4f) { bank = .1f, clump = .5f, where = s => .1f + Island(s) }, new Plant("Bush_Mound", .5f, .8f, .4f) { bank = .06f, clump = .5f, where = s => .1f + Island(s) },
                new Plant("Berry_Black", .2f, .35f, .2f) { bank = 0, clump = .5f, where = Island }, new Plant("Berry_White", .1f, .15f, .06f) { clump = .5f },
                // at the water: belts of reed and cattail, then sedge
                new Plant("Reed", .2f, .6f, 1) { bank = 2.4f, shallows = 1.8f, clump = .7f, where = s => 1 - .9f * Island(s) }, new Plant("Cattail", .1f, .4f, .7f) { bank = 1.7f, shallows = 1.2f, clump = .7f, where = s => 1 - .9f * Island(s) },
                new Plant("Sedge", .6f, .9f, 1.1f) { bank = 1.5f, shallows = .5f, clump = .5f, where = s => 1 - .7f * Island(s) }, new Plant("Lily", 0, 0, 0) { shallows = 1.2f, clump = .8f },
                new Plant("Fern", .8f, .5f, .15f) { bank = .3f, clump = .6f }, new Plant("Comfrey", .04f, .06f, .06f), new Plant("Mushroom", .18f, .1f, .03f) { clump = .6f },
                new Plant("Stump", .08f, .06f, .03f) { min = .8f, max = 1.2f }, new Plant("Log", .16f, .12f, .05f) { min = .8f, max = 1.3f },
                new Plant("Stick", .4f, .3f, .15f), new Plant("Bedrock", .02f, .02f, .02f) { bank = .01f, min = .25f, max = .9f, skew = 2, where = s => .5f + 2 * Island(s) }, new Plant("Flint", .015f, .015f, .015f),
            },
        };
    }
}

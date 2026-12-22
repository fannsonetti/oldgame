namespace Primal.WorldGen
{
    /// <summary>
    /// Beaches, the shores that overlay other biomes, and the sea floor. No cell of WorldPlan.region is a beach: this biome is what stands on the sand of a Coast.Sand shore. <see cref="Shores"/> says what the
    /// other kinds of coast change about the land beside them, and <see cref="Seabeds"/> what lies under each marine biome.
    /// </summary>
    static class CoastalBiome
    {
        static float Ramp(float from, float to, float v) => Spot.Ramp(from, to, v);
        static float Warm(Spot s) => Ramp(.5f, .62f, s.temperature);
        static float Cold(Spot s) => 1 - Ramp(.24f, .36f, s.temperature);
        /// <summary>1 in a line along the shore, between two heights above the sea.</summary>
        static float Line(Spot s, float from, float to) => Ramp(from - .3f, from, s.metres) * (1 - Ramp(to, to + .5f, s.metres));
        /// <summary>Above the reach of the waves, where dunes hold.</summary>
        static float Dune(Spot s) => Ramp(1.4f, 2.6f, s.metres);

        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Beach", paints = new[] { (byte)Biomes.Sand },
            closed = .5, clearing = .7, grove = 60, corridor = .2, warmEnough = .7, tooCold = .56, moistEnough = .35, tooDry = .15, // palms on warm beaches only
            skins = new[]
            {
                new Skin(Skin.Bedrock, .9f, s => s.rock == Rock.Basalt ? .6f + .4f * s.patch : s.stone * s.stone), // black sand under volcanoes, elsewhere ledges
                new Skin(Biomes.Riverbed, .6f, s => Cold(s) * (.4f + .6f * s.patch)), // cold beaches are shingle
                new Skin(Biomes.DrySoil, .4f, s => Ramp(2, 5, s.metres) * s.patch),
            },
            grassInterior = .05f, grassEdge = .06f, grassOpen = .05f, grassHeight = .9f, grassTint = new UnityEngine.Color(.58f, .56f, .32f),
            plants = new[]
            {
                new Plant("Palm", .7f, .6f, .3f) { min = .75f, max = 1.25f, span = 45, clump = .6f, where = s => s.stand * Ramp(.9f, 1.9f, s.metres) },
                new Plant("TallGrass", .4f, .6f, .6f) { clump = .85f, where = Dune }, new Plant("Shrub", .03f, .08f, .06f) { clump = .7f, where = Dune },
                new Plant("Log", .06f, .06f, .06f) { min = .7f, max = 1.1f, clump = .5f, where = s => .3f + 2 * Line(s, .9f, 1.9f) }, new Plant("Stick", .14f, .14f, .12f) { where = s => .5f + 1.5f * Line(s, .7f, 1.9f) }, // driftwood lies where the highest waves leave it
                new Plant("Bedrock", .04f, .04f, .04f) { min = .25f, max = 1.6f, skew = 2.4f, where = s => .5f + 4 * s.stone + 6 * Cold(s) }, new Plant("Flint", .03f, .03f, .03f) { where = s => 1 + 2 * Cold(s) },
            },
        };

        /// <summary>By <see cref="Coast"/>.</summary>
        public static ShoreProfile[] Shores() => new[]
        {
            // None: grass and trees down to a muddy edge
            new ShoreProfile { layer = Biomes.Riverbed, reach = .9f },
            // Sand: the wood behind a beach is thin
            new ShoreProfile { layer = Biomes.Sand, reach = 3.6f, trees = .4f },
            // Rocky: cobbles along the tide line, boulders above it, a little wood and tough grass between them
            new ShoreProfile { layer = Skin.Bedrock, reach = 2.6f, trees = .3f, low = .4f, plants = new[]
            {
                new Plant("Bedrock", 0, 0, 1.3f) { min = .22f, max = .5f, span = 24, clump = .6f, where = s => 1 - Ramp(1, 2.2f, s.metres) },
                new Plant("Bedrock", 0, 0, .5f) { min = .5f, max = 2.8f, skew = 1.9f, span = 41, clump = .7f },
                new Plant("Flint", 0, 0, .07f), new Plant("Stick", 0, 0, .06f), new Plant("Log", 0, 0, .025f) { min = .7f, max = 1, where = s => Line(s, .8f, 2) },
                new Plant("Sedge_Low", 0, 0, .3f) { clump = .8f, where = s => Ramp(1, 2, s.metres) * (1 - Warm(s)) }, new Plant("TallGrass_Low", 0, 0, .25f) { clump = .8f, where = s => Ramp(1.2f, 2.4f, s.metres) * Warm(s) },
            } },
            // Cliff: blocks and rubble that fell from it lie at its foot
            new ShoreProfile { layer = Skin.Bedrock, reach = 3.5f, trees = .25f, low = .5f, plants = new[]
            {
                new Plant("Bedrock", 0, 0, 1.1f) { min = .7f, max = 3.2f, skew = 1.6f, span = 33, clump = .5f }, new Plant("Bedrock", 0, 0, 1.2f) { min = .25f, max = .6f, span = 33, clump = .5f }, new Plant("Flint", 0, 0, .08f), new Plant("Stick", 0, 0, .04f),
            } },
            // Wetland: beds of reed in the shallows, sedge behind them, and driftwood on the mud
            new ShoreProfile { layer = Biomes.Riverbed, reach = 1.2f, trees = .3f, low = .6f, plants = new[]
            {
                new Plant("Reed", 0, 0, 2) { shallows = 2.6f, span = 26, clump = .8f }, new Plant("Sedge", 0, 0, 2.6f) { shallows = .7f, clump = .6f }, new Plant("Cattail", 0, 0, .6f) { shallows = .5f, clump = .9f },
                new Plant("Stick", 0, 0, .1f), new Plant("Log", 0, 0, .03f) { min = .7f, max = 1 },
            } },
            // Ice: bare stone and ice, and wood that the currents bring
            new ShoreProfile { layer = Skin.Bedrock, reach = 4, trees = 0, low = 0, plants = new[]
            {
                new Plant("Bedrock", 0, 0, .7f) { min = .25f, max = .6f, clump = .8f }, new Plant("Bedrock", 0, 0, .25f) { min = .6f, max = 2.4f, skew = 2, clump = .8f }, new Plant("Flint", 0, 0, .06f), new Plant("Stick", 0, 0, .05f),
            } },
        };

        // Sea floors. The patches of the Spot are shared by everything that asks for them, so sand channels stay free of all kinds at once.
        /// <summary>1 on the heads of a reef or a stony bed, 0 in the sand channels between: about half each.</summary>
        static float Heads(Spot s) => Ramp(.45f, .55f, .6f * s.patch + .4f * s.broad);
        /// <summary>Narrow winding bands, some 5 m wide.</summary>
        static float Ripples(Spot s) => Ramp(.38f, .46f, s.patch) * (1 - Ramp(.56f, .64f, s.patch));
        /// <summary>Seagrass, away from the holes in its meadow.</summary>
        static float Meadow(Spot s) => Ramp(.3f, .42f, s.patch);
        /// <summary>The stands of a kelp forest.</summary>
        static float Stand(Spot s) => Ramp(.38f, .5f, .5f * s.patch + .5f * s.broad);
        /// <summary>Weed thins with the light.</summary>
        static float Light(Spot s) => 1 - Ramp(7, 16, s.depth);
        /// <summary>Stones gather on the heads, and below cliffs and rocky shores.</summary>
        static float Fallen(Spot s) => .4f + 1.2f * Heads(s) + (s.coast == Coast.Cliff ? 2 : s.coast == Coast.Rocky ? 1 : 0);

        /// <summary>A sea floor's own things, over stones and flint: <paramref name="stones"/> in all on 100 m².</summary>
        static Plant[] Bed(float stones, params Plant[] own)
        {
            var all = new Plant[own.Length + 3]; own.CopyTo(all, 3);
            all[0] = new Plant("Bedrock", 0, 0, .6f * stones) { min = .3f, max = .5f, span = 37, clump = .8f, where = Fallen }; all[1] = new Plant("Flint", 0, 0, .4f * stones) { span = 37, clump = .8f };
            all[2] = new Plant("Bedrock", 0, 0, .4f * stones) { min = .6f, max = 2.6f, skew = 2, span = 37, clump = .8f, where = Fallen };
            return all;
        }

        /// <summary>By row of <see cref="MarineRules.All"/>.</summary>
        public static SeabedProfile[] Seabeds() => new[]
        {
            // Sandy Shallows: bare sand, with ripples of short seagrass
            new SeabedProfile { plants = Bed(.2f, new Plant("Seagrass_ShortSparse", 0, 0, 2.6f) { span = 60, clump = .6f, where = Ripples }, new Plant("Seagrass_ShortDense", 0, 0, 1.2f) { span = 60, clump = .7f, where = Ripples },
                new Plant("Seaweed_Bladderwrack", 0, 0, .5f) { clump = .8f, where = s => s.stone * (1 - Warm(s)) }, new Plant("Anemone_Tuft", 0, 0, .03f)) },
            // Seagrass Meadow: tall and close, with holes of sand
            new SeabedProfile { plants = Bed(.12f, new Plant("Seagrass_TallBroad", 0, 0, 3.2f) { min = .9f, max = 1.6f, where = s => Meadow(s) * Ramp(.35f, .6f, s.broad) }, new Plant("Seagrass_TallNarrow", 0, 0, 3.2f) { min = .9f, max = 1.5f, where = s => Meadow(s) * (1 - Ramp(.35f, .6f, s.broad)) },
                new Plant("Seagrass_ShortDense", 0, 0, 2.2f) { min = .9f, max = 1.3f, where = s => Ramp(.12f, .3f, s.patch) }, new Plant("Anemone_Tuft", 0, 0, .04f)) },
            // Coral Reef: heads of stony coral and thickets of staghorn between channels of sand; plates and fans where it is deeper
            new SeabedProfile { skins = new[] { new Skin(Biomes.Limestone, .85f, Heads) }, plants = Bed(.1f,
                new Plant("Limestone", 0, 0, .5f) { min = .5f, max = 1.8f, skew = 1.6f, where = Heads },
                new Plant("Coral_Boulder", 0, 0, .8f) { max = 2.2f, skew = 1.6f, clump = .4f, where = Heads }, new Plant("Coral_Brain", 0, 0, .5f) { max = 1.9f, skew = 1.5f, clump = .4f, where = Heads }, new Plant("Coral_Domes", 0, 0, .5f) { max = 1.8f, clump = .5f, where = Heads },
                new Plant("Coral_Staghorn", 0, 0, 1.5f) { max = 1.7f, span = 18, clump = .95f, where = Heads }, new Plant("Coral_Spreading", 0, 0, .5f) { max = 1.6f, clump = .6f, where = Heads }, new Plant("Coral_Compact", 0, 0, .5f) { max = 1.4f, clump = .5f, where = Heads },
                new Plant("Plate", 0, 0, .9f) { max = 1.8f, clump = .6f, where = s => Heads(s) * Ramp(2.5f, 7, s.depth) }, new Plant("Fan", 0, 0, .8f) { max = 1.5f, clump = .6f, where = s => Heads(s) * Ramp(3, 8, s.depth) },
                new Plant("Sponge", 0, 0, .6f) { clump = .5f, where = Heads }, new Plant("Anemone", 0, 0, 1.6f) { clump = .6f, where = Heads },
                new Plant("Seagrass_ShortSparse", 0, 0, .6f) { clump = .9f, where = s => 1 - Heads(s) }) },
            // Kelp Forest: close stands with lit clearings, red algae under them, brown weed where it is too shallow for kelp
            new SeabedProfile { layer = Skin.Bedrock, plants = Bed(.5f,
                new Plant("Kelp", 0, 0, 2.6f) { min = .8f, max = 1.25f, where = s => .12f + Stand(s) },
                new Plant("RedAlgae", 0, 0, 2.2f) { clump = .5f, where = s => .2f + Stand(s) }, new Plant("Seaweed_Branching", 0, 0, .7f) { clump = .6f }, new Plant("Seaweed_Ribbon", 0, 0, .8f) { max = 1.5f, clump = .6f },
                new Plant("Seaweed_Bladderwrack", 0, 0, 1.6f) { clump = .5f, where = s => 1 - Ramp(3, 6, s.depth) }, new Plant("Anemone", 0, 0, .35f) { clump = .7f, where = Heads }, new Plant("Sponge_Crust", 0, 0, .12f) { clump = .5f, where = Heads }) },
            // Rocky Reef: weed in the light, sponges, anemones and fans below it; the warm ones carry some coral
            new SeabedProfile { layer = Skin.Bedrock, skins = new[] { new Skin(Biomes.Sand, .8f, s => 1 - Heads(s)) }, plants = Bed(.8f,
                new Plant("Seaweed", 0, 0, 2.2f) { clump = .6f, where = s => Heads(s) * Light(s) * (1 - .7f * Warm(s)) }, new Plant("RedAlgae", 0, 0, 1.6f) { clump = .6f, where = s => Heads(s) * (1 - Ramp(12, 22, s.depth)) },
                new Plant("Sponge", 0, 0, .8f) { max = 1.5f, clump = .6f, where = s => Heads(s) * (.3f + Ramp(4, 12, s.depth)) }, new Plant("Anemone", 0, 0, 1.6f) { clump = .7f, where = s => .15f + Heads(s) },
                new Plant("Coral_Compact", 0, 0, .5f) { clump = .6f, where = s => Heads(s) * Warm(s) }, new Plant("Fan", 0, 0, .4f) { clump = .7f, where = s => Heads(s) * Warm(s) * Ramp(4, 10, s.depth) }) },
            // Continental Shelf: open sand, a sponge or a stone here and there
            new SeabedProfile { plants = Bed(.18f, new Plant("Sponge", 0, 0, .08f) { clump = .8f, where = Heads }, new Plant("RedAlgae", 0, 0, .25f) { clump = .9f, where = s => 1 - Ramp(13, 20, s.depth) }, new Plant("Anemone", 0, 0, .1f) { clump = .8f }) },
            // Underwater Cliff: sponges and anemones hold on to the rock as deep as some light falls
            new SeabedProfile { layer = Skin.Bedrock, plants = Bed(.4f, new Plant("Sponge", 0, 0, .7f) { max = 1.5f, clump = .7f, where = s => 1 - Ramp(22, 40, s.depth) }, new Plant("Anemone", 0, 0, 1) { clump = .8f, where = s => 1 - Ramp(25, 45, s.depth) },
                new Plant("RedAlgae", 0, 0, 1) { clump = .7f, where = s => 1 - Ramp(10, 20, s.depth) }, new Plant("Fan", 0, 0, .3f) { max = 1.6f, clump = .7f, where = s => Warm(s) * (1 - Ramp(20, 32, s.depth)) }) },
            // Continental Slope
            new SeabedProfile { layer = Biomes.Riverbed, plants = Bed(.15f, new Plant("Sponge_Barrel", 0, 0, .04f) { clump = .9f, where = s => 1 - Ramp(30, 42, s.depth) }) },
            // Abyssal Plain: mud, and a stone now and then
            new SeabedProfile { layer = Biomes.Riverbed, plants = Bed(.06f) },
            // Ocean Ridge: fresh basalt
            new SeabedProfile { layer = Biomes.Volcanic, plants = new[] { new Plant("Basalt", 0, 0, .7f) { min = .5f, max = 3, skew = 1.8f, clump = .7f }, new Plant("Sponge_Antler", 0, 0, .06f) { clump = .9f } } },
            // Trench
            new SeabedProfile { layer = Biomes.Riverbed, plants = Bed(.1f) },
            // Polar Shallows: stones that the ice dropped, with anemones and sponges on them
            new SeabedProfile { layer = Biomes.Riverbed, plants = Bed(.6f, new Plant("Seaweed_Ribbon", 0, 0, .3f) { clump = .8f, where = Light }, new Plant("Anemone", 0, 0, .6f) { clump = .8f, where = Heads }, new Plant("Sponge", 0, 0, .25f) { clump = .8f, where = Heads }) },
            // Polar Deep
            new SeabedProfile { layer = Biomes.Riverbed, plants = Bed(.1f) },
        };
    }
}

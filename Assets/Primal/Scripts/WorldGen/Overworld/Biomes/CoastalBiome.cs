namespace Primal.WorldGen
{
    /// <summary>
    /// Beaches, the shores that overlay other biomes, and the sea floor. No cell of WorldPlan.region is a beach: this biome is what stands on the sand of a Coast.Sand shore. <see cref="Shores"/> says what the
    /// other kinds of coast change about the land beside them, and <see cref="Seabeds"/> what lies under each marine biome.
    /// </summary>
    static class CoastalBiome
    {
        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Beach", paints = new[] { (byte)Biomes.Sand },
            closed = .5, clearing = .7, grove = 60, corridor = .2, warmEnough = .7, tooCold = .56, moistEnough = .35, tooDry = .15, // palms on warm beaches only
            skins = new[] { new Skin(Skin.Bedrock, .5f, s => s.stone * s.stone), new Skin(Biomes.DrySoil, .4f, s => Spot.Ramp(2, 5, s.metres) * s.patch) },
            grassInterior = .03f, grassEdge = .05f, grassOpen = .03f, grassHeight = .9f, grassTint = new UnityEngine.Color(.58f, .56f, .32f),
            plants = new[]
            {
                new Plant("Palm", .6f, .4f, .02f) { min = .75f, max = 1.25f, where = s => s.stand },
                new Plant("TallGrass", .1f, .3f, .3f) { clump = .85f, where = s => Spot.Ramp(1.4f, 2.6f, s.metres) }, new Plant("Shrub", 0, .05f, .03f) { clump = .7f, where = s => Spot.Ramp(1.4f, 2.6f, s.metres) },
                new Plant("Log", 0, .015f, .02f) { min = .7f, max = 1.1f }, new Plant("Stick", .1f, .1f, .07f), // driftwood
                new Plant("Bedrock", .02f, .02f, .03f) { min = .25f, max = 1.6f, skew = 2.4f, where = s => .5f + 4 * s.stone }, new Plant("Flint", .02f, .02f, .03f),
            },
        };

        /// <summary>By <see cref="Coast"/>.</summary>
        public static ShoreProfile[] Shores() => new[]
        {
            // None: grass and trees down to a muddy edge
            new ShoreProfile { layer = Biomes.Riverbed, reach = .9f },
            // Sand
            new ShoreProfile { layer = Biomes.Sand, reach = 3.6f },
            // Rocky
            new ShoreProfile { layer = Skin.Bedrock, reach = 2.6f, trees = .6f, low = .5f, plants = new[] { new Plant("Bedrock", 0, 0, .55f) { min = .25f, max = 2.6f, skew = 1.9f }, new Plant("Flint", 0, 0, .05f), new Plant("Stick", 0, 0, .04f) } },
            // Cliff
            new ShoreProfile { layer = Skin.Bedrock, reach = 3.5f, trees = .5f, low = .7f, plants = new[] { new Plant("Bedrock", 0, 0, .3f) { min = .4f, max = 3, skew = 1.6f } } },
            // Wetland
            new ShoreProfile { layer = Biomes.Riverbed, reach = 1.2f, trees = .3f, low = .6f, plants = new[] { new Plant("Reed", 0, 0, 1.4f) { shallows = 1.4f, clump = .7f }, new Plant("Sedge", 0, 0, 1.2f) { shallows = .5f, clump = .5f }, new Plant("Cattail", 0, 0, .4f) { shallows = .3f, clump = .8f } } },
            // Ice
            new ShoreProfile { layer = Skin.Bedrock, reach = 4, trees = 0, low = 0 },
        };

        static Plant[] Bed(params Plant[] own)
        {
            // Stones and flint lie in patches on every sea floor.
            var all = new Plant[own.Length + 3]; own.CopyTo(all, 3);
            all[0] = new Plant("Bedrock", 0, 0, .55f) { min = .3f, max = .44f, span = 37, clump = .8f }; all[1] = new Plant("Flint", 0, 0, .35f) { span = 37, clump = .8f }; all[2] = new Plant("Bedrock", 0, 0, .2f) { min = .6f, max = 2.1f, skew = 2, span = 37, clump = .8f };
            return all;
        }

        /// <summary>By row of <see cref="MarineRules.All"/>.</summary>
        public static SeabedProfile[] Seabeds() => new[]
        {
            // Sandy Shallows, Seagrass Meadow
            new SeabedProfile { plants = Bed(new Plant("Seagrass_ShortSparse", 0, 0, .5f) { clump = .9f }, new Plant("Seaweed_Bladderwrack", 0, 0, .15f) { clump = .8f }) },
            new SeabedProfile { plants = Bed(new Plant("Seagrass", 0, 0, 5) { min = .9f, max = 1.6f, clump = .5f }) },
            // Coral Reef
            new SeabedProfile { layer = Biomes.Limestone, plants = Bed(new Plant("Coral", 0, 0, 2) { min = .8f, max = 1.8f, clump = .5f }, new Plant("Plate", 0, 0, .6f) { clump = .6f, max = 1.6f }, new Plant("Fan", 0, 0, .4f) { clump = .5f }, new Plant("Sponge", 0, 0, .5f) { clump = .5f }, new Plant("Anemone", 0, 0, .8f) { clump = .6f }) },
            // Kelp Forest
            new SeabedProfile { layer = Skin.Bedrock, plants = Bed(new Plant("Kelp", 0, 0, 1.4f) { min = .8f, max = 1.2f, clump = .5f, span = 40 }, new Plant("Seaweed", 0, 0, 1) { clump = .6f }, new Plant("RedAlgae", 0, 0, .8f) { clump = .6f }) },
            // Rocky Reef
            new SeabedProfile { layer = Skin.Bedrock, plants = Bed(new Plant("Seaweed", 0, 0, .9f) { clump = .6f }, new Plant("RedAlgae", 0, 0, .7f) { clump = .6f }, new Plant("Sponge", 0, 0, .3f) { clump = .6f }, new Plant("Anemone", 0, 0, .6f) { clump = .6f }) },
            // Continental Shelf, Underwater Cliff, Continental Slope, Abyssal Plain, Ocean Ridge, Trench
            new SeabedProfile { plants = Bed() }, new SeabedProfile { layer = Skin.Bedrock, plants = Bed() }, new SeabedProfile { layer = Biomes.Riverbed, plants = Bed() },
            new SeabedProfile { layer = Biomes.Riverbed, plants = Bed() }, new SeabedProfile { layer = Skin.Bedrock, plants = Bed() }, new SeabedProfile { layer = Biomes.Riverbed, plants = Bed() },
            // Polar Shallows, Polar Deep
            new SeabedProfile { plants = Bed(new Plant("Seaweed_Ribbon", 0, 0, .1f) { clump = .8f }) }, new SeabedProfile { layer = Biomes.Riverbed, plants = Bed() },
        };
    }
}

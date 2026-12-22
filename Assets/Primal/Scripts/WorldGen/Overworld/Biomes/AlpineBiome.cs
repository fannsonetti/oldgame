using System;

namespace Primal.WorldGen
{
    /// <summary>High ground above the woods: flowering meadows on the shelves, bare crags with scree at their feet, and dwarf pines that end at a treeline.</summary>
    static class AlpineBiome
    {
        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Alpine", paints = new[] { (byte)Biomes.AlpineMeadow, (byte)Biomes.MountainRock, (byte)Biomes.Limestone },
            tempMin = .1, tempMax = .44, lowest = 58, weight = 1.03, wander = .1,
            // Height stands in for cold: a tall mountain in a mild country is alpine too, a hot one only on its crags.
            suits = c => (c.landform == Landform.Ridge || c.landform == Landform.Mountain ? .06 : 0) + .5 * GridTools.Smooth(64, 110, c.metres) - (c.landform == Landform.Valley ? .08 : 0),
            // Steep faces, crests and the highest and coldest ground are bare, and so are fields of scree here and there; the gentle shelves carry the meadows.
            paint = c => c.slope > 26 || c.landform == Landform.Ridge && c.slope > 12 || c.temperature < .15 || c.metres > 125 && c.slope > 11 || c.wander > .45 && c.slope > 13 ? c.rock == Rock.Limestone ? (byte)Biomes.Limestone : (byte)Biomes.MountainRock : (byte)Biomes.AlpineMeadow,

            closed = .7, clearing = .5, grove = 60, corridor = .15, warmEnough = .33, tooCold = .19, lowEnough = 78, tooHigh = 128,

            cliffFrom = 25, cliffTo = 35,
            skins = new[]
            {
                new Skin(Biomes.AlpineMeadow, .7f, s => s.scrub * (1 - s.stone) * (1 - Spot.Ramp(20, 31, s.steep)) * Spot.Ramp(.12f, .2f, s.temperature)), // turf in the pockets of the bare ground
                new Skin(Skin.Bedrock, .85f, s => Math.Max(s.stone, Spot.Ramp(18, 30, s.steep) * (.5f + .5f * s.patch))),
                new Skin(Biomes.Cliff, .5f, s => Bare(s) * Spot.Ramp(.5f, .8f, s.patch)), // dark weathered stone, so that no slope is one colour
                new Skin(Biomes.Riverbed, .4f, s => s.bank * s.bank * s.patch),
                new Skin(Biomes.Tundra, .5f, s => Spot.Ramp(.5f, .8f, s.broad)),
                new Skin(Biomes.DrySoil, .2f, s => s.soil * (1 - Bare(s))),
            },
            grassInterior = .1f, grassEdge = .16f, grassOpen = .2f, grassHeight = .6f, grassWhere = Turf, grassTint = new UnityEngine.Color(.41f, .48f, .27f), // turf stays green where it grows between stones

            plants = new[]
            {
                // krummholz: low, in small stands, smaller still towards the treeline
                new Plant("MountainPine", 1.1f, .7f, .16f) { min = .4f, max = .95f, skew = 1.4f, steepest = 42, span = 22, clump = .6f, where = s => s.stand }, new Plant("Spruce", .25f, .1f, 0) { min = .45f, max = .8f, where = s => s.stand * s.stand },
                new Plant("DeadTree", .03f, .05f, .008f) { min = .45f, max = .7f, where = s => s.stand },
                new Plant("Bush_Mound", .05f, .12f, .06f) { min = .45f, max = .75f, clump = .7f, where = s => (.3f + .7f * s.stand) * Turf(s) }, new Plant("Berry_Blue", .05f, .1f, .05f) { min = .45f, max = .75f, clump = .7f, where = s => (.3f + .7f * s.stand) * Turf(s) },
                new Plant("Harebell", 0, .8f, 1.9f) { clump = .9f, span = 34, where = Turf }, new Plant("Daisy", 0, .5f, 1.5f) { clump = .9f, span = 40, where = Turf }, new Plant("Buttercup", 0, .3f, .9f) { bank = .9f, clump = .85f, span = 26, where = Turf },
                new Plant("Sedge", 0, .06f, .14f) { bank = .6f, shallows = .3f, min = .55f, max = .9f, clump = .6f }, new Plant("Fern_Small", .15f, .1f, 0) { clump = .6f },
                new Plant("MedicinalHerb", .02f, .04f, .045f) { where = Turf },
                // scree: many small stones below and between the crags; and the boulders that came down with it
                new Plant("Bedrock", .2f, .4f, .75f) { min = .2f, max = .75f, skew = 1.6f, span = 28, clump = .6f, where = s => .2f + 2.2f * Math.Max(Bare(s) * Spot.Ramp(8, 20, s.steep), s.stone) },
                new Plant("Bedrock", .12f, .18f, .28f) { min = .8f, max = 3.2f, skew = 2.4f, span = 45, clump = .5f, where = s => .4f + 1.6f * Math.Max(Bare(s), s.stone) },
                new Plant("Stump", .03f, .02f, 0) { min = .5f, max = .8f }, new Plant("Log", .04f, .03f, 0) { min = .5f, max = .9f },
                new Plant("Stick", .35f, .25f, .02f), new Plant("Flint", .05f, .05f, .06f) { where = s => .6f + 2.5f * s.stone },
            },
        };

        /// <summary>1 on the biome's bare paints, 0 on its meadow.</summary>
        static float Bare(Spot s) => s.paint == Biomes.AlpineMeadow ? 0 : 1;
        /// <summary>What needs soil: all of the meadow, and little of the bare ground.</summary>
        static float Turf(Spot s) => Bare(s) > 0 ? .15f + .3f * s.scrub : 1;
    }
}

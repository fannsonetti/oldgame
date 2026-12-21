using System;

namespace Primal.WorldGen
{
    /// <summary>High ground above the woods: short meadows between crags, scree under the cliffs, and dwarf pines at the treeline.</summary>
    static class AlpineBiome
    {
        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Alpine", paints = new[] { (byte)Biomes.AlpineMeadow, (byte)Biomes.MountainRock, (byte)Biomes.Limestone },
            tempMin = .1, tempMax = .44, lowest = 88, weight = 1.03, wander = .1,
            suits = c => (c.landform == Landform.Ridge || c.landform == Landform.Mountain ? .06 : 0) + (c.metres > 170 ? .15 : 0) - (c.landform == Landform.Valley ? .08 : 0),
            // Crests and steep faces are bare; the shelves between them carry grass.
            paint = c => c.slope > 27 || c.landform == Landform.Ridge && c.slope > 15 || c.temperature < .15 || c.metres > 190 && c.slope > 14 ? c.rock == Rock.Limestone ? (byte)Biomes.Limestone : (byte)Biomes.MountainRock : (byte)Biomes.AlpineMeadow,

            closed = .75, clearing = .72, grove = 80, corridor = .2, warmEnough = .33, tooCold = .19, lowEnough = 130, tooHigh = 210,

            cliffFrom = 28, cliffTo = 38,
            skins = new[]
            {
                new Skin(Skin.Bedrock, .85f, s => Math.Max(s.stone, Spot.Ramp(17, 30, s.steep) * (.5f + .5f * s.patch))),
                new Skin(Biomes.Riverbed, .4f, s => s.bank * s.bank * s.patch),
                new Skin(Biomes.Tundra, .55f, s => Spot.Ramp(.45f, .75f, s.broad)),
                new Skin(Biomes.DrySoil, .3f, s => s.soil),
            },
            grassInterior = .08f, grassEdge = .14f, grassOpen = .17f, grassHeight = .7f,

            plants = new[]
            {
                new Plant("MountainPine", 1.3f, .7f, .03f) { min = .55f, max = 1.15f, steepest = 42 }, new Plant("Spruce", .4f, .2f, 0) { min = .5f, max = .95f, where = s => s.stand },
                new Plant("DeadTree", .03f, .05f, .008f) { min = .5f, max = .8f },
                new Plant("Bush_Mound", .05f, .12f, .05f) { min = .5f, max = .8f, clump = .7f, where = s => .3f + .7f * s.stand }, new Plant("Berry_Blue", .04f, .08f, .03f) { min = .5f, max = .8f, clump = .7f, where = s => s.stand },
                new Plant("Harebell", 0, .2f, .5f) { clump = .95f, span = 34 }, new Plant("Daisy", 0, .1f, .35f) { clump = .95f, span = 40 }, new Plant("Buttercup", 0, 0, .1f) { bank = .4f, clump = .9f },
                new Plant("Sedge", 0, .05f, .12f) { bank = .6f, shallows = .3f, min = .6f, max = 1, clump = .6f }, new Plant("Fern_Small", .15f, .1f, 0) { clump = .6f },
                new Plant("MedicinalHerb", .02f, .03f, .035f),
                new Plant("Bedrock", .15f, .2f, .26f) { min = .25f, max = 3, skew = 2.1f, where = s => .3f + 2.2f * s.stone + 1.2f * Spot.Ramp(16, 32, s.steep) }, // scree
                new Plant("Stump", .03f, .02f, 0) { min = .6f, max = .9f }, new Plant("Log", .04f, .03f, 0) { min = .6f, max = 1 },
                new Plant("Stick", .35f, .2f, .015f), new Plant("Flint", .05f, .05f, .06f) { where = s => .6f + 2.5f * s.stone },
            },
        };
    }
}

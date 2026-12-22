using System;

namespace Primal.WorldGen
{
    /// <summary>High ground above the woods: flowering meadows on the shelves, bare crags with scree at their feet, and dwarf pines that end at a treeline.</summary>
    static class AlpineBiome
    {
        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Alpine", paints = new[] { (byte)Biomes.AlpineMeadow, (byte)Biomes.MountainRock, (byte)Biomes.Limestone },
            tempMin = .1, tempMax = .44, lowest = 48, weight = 1.03, wander = .1,
            // Height stands in for cold: a tall mountain in a mild country is alpine too, a hot one only on its crags.
            suits = c => (c.landform == Landform.Ridge || c.landform == Landform.Mountain ? .06 : 0) + .5 * GridTools.Smooth(58, 110, c.metres) + .22 * GridTools.Smooth(40, 60, c.metres) * (1 - GridTools.Smooth(18, 28, c.slope)) * (1 - GridTools.Smooth(.6, .75, c.temperature))
                + 4 * Math.Min(Math.Max(0, c.temperature - .44), .14 * GridTools.Smooth(50, 95, c.metres)) - (c.landform == Landform.Valley ? .08 : 0),
            // Steep faces, crests and the highest and coldest ground are bare, and so are fields of scree here and there; the gentle shelves carry the meadows.
            paint = c => c.slope > 26 || c.landform == Landform.Ridge && c.slope > 19 + 5 * c.wander || c.temperature < .15 || c.metres + 16 * c.wander > 130 && c.slope > 16 || c.wander > .6 && c.slope > 13 ? c.rock == Rock.Limestone ? (byte)Biomes.Limestone : (byte)Biomes.MountainRock : (byte)Biomes.AlpineMeadow,

            closed = .7, clearing = .5, grove = 60, corridor = .15, warmEnough = .33, tooCold = .19, lowEnough = 78, tooHigh = 128,

            // The skins below make steep ground grey stone; only real faces show the bedrock's own colour.
            cliffFrom = 33, cliffTo = 45,
            skins = new[]
            {
                new Skin(Biomes.Snow, .7f, Pocket),
                // Stone and turf meet at an edge: blended they come out as brown earth in the warm light. Ash and cliff are the greyest paints.
                new Skin(Biomes.AlpineMeadow, .85f, s => Bare(s) * Spot.Ramp(.45f, .7f, s.scrub) * (1 - Spot.Ramp(.1f, .3f, s.stone)) * (1 - Spot.Ramp(17, 25, s.steep)) * Spot.Ramp(.12f, .2f, s.temperature)), // turf in the pockets of the bare ground
                new Skin(Biomes.Cliff, .8f, s => Stony(s) * Pale(s) * Math.Max(Spot.Ramp(20, 29, s.steep) * (.55f + .45f * s.patch), Spot.Ramp(.55f, .72f, s.patch))), // dark weathered stone
                new Skin(Biomes.Ash, .85f, s => Stony(s) * Pale(s) * Spot.Ramp(.2f, .42f, .6f * s.broad + .4f * (1 - s.scrub))), // grey gravel
                new Skin(Skin.Bedrock, 1, Stony),
                new Skin(Biomes.Riverbed, .3f, s => s.bank * s.bank * s.patch),
                new Skin(Biomes.Tundra, .35f, s => Spot.Ramp(.55f, .8f, s.broad)),
                new Skin(Biomes.DrySoil, .15f, s => s.soil * s.patch),
            },
            grassInterior = .12f, grassEdge = .2f, grassOpen = .25f, grassHeight = .6f, grassWhere = s => Turf(s) * (1 - Spot.Ramp(20, 28, s.steep)), grassTint = new UnityEngine.Color(.41f, .48f, .27f), // turf stays green where it grows between stones

            plants = new[]
            {
                // krummholz: low, in small stands, smaller still towards the treeline, with mounds like juniper round and a little above them
                new Plant("MountainPine", 1.2f, 1, .32f) { min = .35f, max = .85f, skew = 1.5f, steepest = 42, span = 26, clump = .85f, where = s => s.stand }, new Plant("Spruce", .12f, .05f, 0) { min = .2f, max = .4f, where = s => s.stand * s.stand },
                new Plant("DeadTree", .03f, .05f, .015f) { min = .4f, max = .7f, where = s => s.stand },
                new Plant("Bush_Mound", .6f, 1, .7f) { min = .35f, max = .75f, span = 24, clump = .85f, where = s => (.25f + .75f * Spot.Ramp(0, .3f, s.stand)) * Math.Max(.4f * Spot.Ramp(.1f, .17f, s.temperature), Turf(s)) },
                new Plant("Berry_Blue", .15f, .3f, .28f) { min = .4f, max = .7f, clump = .8f, where = Turf },
                new Plant("Harebell", 0, 1.3f, 3) { clump = .75f, span = 34, where = Turf }, new Plant("Daisy", 0, 1, 2.6f) { clump = .75f, span = 40, where = Turf }, new Plant("Buttercup", 0, .7f, 1.8f) { bank = 1.2f, clump = .7f, span = 26, where = Turf },
                new Plant("Sedge", 0, .15f, .35f) { bank = .6f, shallows = .3f, min = .5f, max = .85f, clump = .6f, where = s => s.depth > 0 ? 1 : Turf(s) }, new Plant("Fern_Small", .15f, .1f, 0) { clump = .6f },
                new Plant("MedicinalHerb", .02f, .04f, .045f) { where = Turf },
                // small scree in dense fields under the steep parts and on crests, groups of boulders, and a large block here and there
                new Plant("Bedrock", .5f, 1.4f, 3) { min = .16f, max = .6f, skew = 1.5f, span = 30, clump = .75f, steepest = 41, where = s => .04f + Rubble(s) },
                new Plant("Bedrock", .16f, .36f, .65f) { min = .6f, max = 1.8f, skew = 1.6f, span = 52, clump = .85f, steepest = 36, where = s => .2f + Rubble(s) },
                new Plant("Bedrock", .03f, .06f, .09f) { min = 1.9f, max = 3.8f, skew = 1.8f, where = s => .5f + Rubble(s) },
                new Plant("Stump", .03f, .02f, 0) { min = .5f, max = .8f }, new Plant("Log", .04f, .03f, 0) { min = .5f, max = .9f },
                new Plant("Stick", .35f, .25f, .02f), new Plant("Flint", .05f, .05f, .06f) { where = s => .6f + 2.5f * s.stone },
            },
        };

        /// <summary>Snow that outlasts the summer in cold or high hollows, in ragged beds that no contour line bounds.</summary>
        static float Pocket(Spot s) => Spot.Ramp(.36f, .62f, (.5f * s.soil + .5f * s.patch + .25f * (1 - s.broad)) * Spot.Ramp(.42f, .24f, s.temperature - Math.Max(0, s.metres - 80) / 400)) * (1 - Spot.Ramp(26, 36, s.steep)) * (1 - s.bank);
        /// <summary>1 on the biome's bare paints, 0 on its meadow.</summary>
        static float Bare(Spot s) => s.paint == Biomes.AlpineMeadow ? 0 : 1;
        /// <summary>Where stone covers the ground: all that is bare, and the stony or steeper parts of the meadow.</summary>
        static float Stony(Spot s) => Math.Max(Bare(s), Spot.Ramp(.3f, .55f, Math.Max(s.stone, Spot.Ramp(17, 27, s.steep) * (.6f + .4f * s.patch))));
        /// <summary>Limestone stays mostly pale: less dark stone and gravel lies on it.</summary>
        static float Pale(Spot s) => s.rock == Rock.Limestone ? .45f : 1;
        /// <summary>What needs soil: all of the meadow, and little of the bare ground; less and less towards the lasting snow.</summary>
        static float Turf(Spot s) => (Bare(s) > 0 ? .05f + .4f * s.scrub * (1 - s.stone) : 1 - .85f * Stony(s)) * Spot.Ramp(.1f, .17f, s.temperature) * (1 - Pocket(s));
        /// <summary>How thickly fallen stone lies, 0 to 2. Loose stone comes to rest at up to some 38 degrees, most of it on the steeper half of that.</summary>
        static float Rubble(Spot s)
        {
            bool crest = s.landform == Landform.Ridge || s.landform == Landform.Escarpment || s.metres > 112;
            return Stony(s) * (.3f + .7f * Math.Max(crest ? 1 : 0, Math.Max(s.stone, Spot.Ramp(9, 19, s.steep)))) * (1 + Spot.Ramp(20, 30, s.steep));
        }
    }
}

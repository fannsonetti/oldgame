using System;

namespace Primal.WorldGen
{
    /// <summary>Golden grass to the horizon, flat-topped acacias in groups, a rare baobab, kopjes of heaped boulders, worn red earth, and green in the hollows where water gathers.</summary>
    static class SavannaBiome
    {
        /// <summary>1 on the few stony rises where bedrock stands up as a kopje.</summary>
        static float Kopje(Spot s) => Spot.Ramp(.6f, .9f, MeadowBiome.Stony(s)) * Spot.Ramp(.56f, .68f, s.broad);
        /// <summary>1 in the hollows where water gathers or runs after rain.</summary>
        static float Hollow(Spot s) => Math.Max(Math.Max(s.bank, .7f * Wash(s) * Spot.Ramp(.3f, .6f, s.patch)), Spot.Ramp(.22f, .5f, s.wetness));
        /// <summary>1 along channels that are dry most of the year: valley floors without a stream, see HydrologyStage's washes.</summary>
        static float Wash(Spot s) => s.landform == Landform.Valley || s.landform == Landform.Ravine ? 1 - s.bank : 0;

        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Savanna", paints = new[] { (byte)Biomes.Savanna },
            tempMin = .67, wetMin = .29, wetMax = .54, steepest = 19, weight = 1, wander = .09, smallest = 40,
            suits = c => .08 * (1 - GridTools.Smooth(6, 14, c.slope)), // plains before hillsides

            // Groves lie far apart, with plains between them that the eye can cross.
            closed = .65, clearing = .86, grove = 150, corridor = .55, moistEnough = .26, tooDry = .12,

            skins = new[]
            {
                new Skin(Skin.Bedrock, .7f, Kopje), new Skin(Skin.Bedrock, .1f, s => s.stone * s.patch),
                new Skin(Biomes.Riverbed, .55f, s => Wash(s) * Spot.Ramp(.52f, .72f, s.patch) * (1 - Spot.Ramp(8, 18, s.steep))), // sand and gravel left by the last flood
                new Skin(Biomes.Grassland, .6f, s => Hollow(s) * (.35f + .65f * s.scrub)),
                new Skin(Biomes.DrySoil, .6f, s => s.soil * Spot.Ramp(.35f, .55f, s.broad)), // termite ground: small worn patches in some parts, not whole slopes, which look like desert
                new Skin(Biomes.Grassland, .3f, s => s.edge * s.scrub),
            },
            // Asked for well above the .27 that can be drawn: thinner spots between thickets still fill up, and only worn and stony ground shows through.
            grassInterior = .32f, grassEdge = .45f, grassOpen = .5f, grassHeight = 1.6f, grassTint = new UnityEngine.Color(.77f, .69f, .38f), // golden straw, never the lemon green of a meadow

            plants = new[]
            {
                new Plant("Acacia", 1.3f, .7f, .022f) { span = 40, clump = .5f, min = .75f, max = 1.3f, where = s => 1 + 2 * s.open * Wash(s) }, new Plant("Baobab", .01f, .015f, .006f) { min = .85f, max = 1.15f },
                new Plant("DeadTree", .03f, .04f, .006f) { min = .6f, max = 1 },
                new Plant("Bush_Wispy", .15f, .2f, .05f) { clump = .7f }, new Plant("Shrub", .06f, .08f, .06f) { clump = .7f, min = .8f, max = 1.4f },
                new Plant("Berry_Red", .03f, .06f, .02f) { bank = .08f, clump = .5f }, new Plant("TallGrass", .1f, .25f, .25f) { bank = .7f, clump = .75f, span = 45, max = 1.4f, where = s => .4f + 2 * Hollow(s) },
                new Plant("Reed", 0, 0, 0) { bank = .5f, shallows = 1, clump = .7f }, new Plant("Sedge", 0, 0, 0) { bank = .6f, shallows = .3f, clump = .6f },
                new Plant("Plantain", .01f, .02f, .02f),
                new Plant("Bedrock", .03f, .04f, .04f) { min = .25f, max = 1.6f, skew = 2.4f, where = s => .4f + 3 * s.stone }, new Plant("Bedrock", 1.8f, 1.8f, 1.8f) { min = .8f, max = 3.4f, skew = 1.3f, where = Kopje },
                new Plant("Stick", .3f, .22f, .04f), new Plant("Flint", .03f, .03f, .035f) { where = s => .6f + 3 * s.stone }, new Plant("Bone", 0, 0, .004f),
            },
        };
    }
}

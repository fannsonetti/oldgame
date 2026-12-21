using System;

namespace Primal.WorldGen
{
    /// <summary>Golden grass to the horizon, flat-topped acacias in loose groups, a rare baobab, and green threads along the watercourses.</summary>
    static class SavannaBiome
    {
        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Savanna", paints = new[] { (byte)Biomes.Savanna },
            tempMin = .67, wetMin = .29, wetMax = .54, steepest = 28, weight = 1, wander = .09,

            closed = .55, clearing = .74, grove = 95, corridor = .8, moistEnough = .26, tooDry = .12,

            skins = new[]
            {
                new Skin(Skin.Bedrock, .65f, s => s.stone * s.stone),
                new Skin(Biomes.Grassland, .65f, s => s.bank * (.4f + .6f * s.scrub)),
                new Skin(Biomes.DrySoil, .6f, s => Math.Max(s.soil, .8f * Spot.Ramp(.6f, .85f, s.broad))),
                new Skin(Biomes.Grassland, .3f, s => s.edge * s.scrub),
            },
            grassInterior = .18f, grassEdge = .24f, grassOpen = .27f, grassHeight = 1.25f, grassTint = new UnityEngine.Color(.57f, .53f, .31f), // straw, as the ground shader paints savanna on overworlds

            plants = new[]
            {
                new Plant("Acacia", 1, .55f, .03f) { min = .75f, max = 1.3f }, new Plant("Baobab", .01f, .015f, .006f) { min = .85f, max = 1.15f },
                new Plant("DeadTree", .03f, .04f, .006f) { min = .6f, max = 1 },
                new Plant("Bush_Wispy", .15f, .2f, .05f) { clump = .7f }, new Plant("Shrub", .06f, .08f, .06f) { clump = .7f, min = .8f, max = 1.4f },
                new Plant("Berry_Red", .03f, .06f, .02f) { bank = .08f, clump = .5f }, new Plant("TallGrass", .1f, .4f, .75f) { clump = .75f, span = 45, max = 1.4f },
                new Plant("Reed", 0, 0, 0) { bank = .5f, shallows = 1, clump = .7f }, new Plant("Sedge", 0, 0, 0) { bank = .6f, shallows = .3f, clump = .6f },
                new Plant("Plantain", .01f, .02f, .02f),
                new Plant("Bedrock", .03f, .04f, .04f) { min = .25f, max = 2.8f, skew = 2.4f, where = s => .3f + 6 * s.stone },
                new Plant("Stick", .3f, .22f, .04f), new Plant("Flint", .03f, .03f, .035f) { where = s => .6f + 3 * s.stone }, new Plant("Bone", 0, 0, .004f),
            },
        };
    }
}

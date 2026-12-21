using System;

namespace Primal.WorldGen
{
    /// <summary>Treeless, wind-swept frozen soil: sedge, low berries, stones and shallow pools, on the way to the ice.</summary>
    static class TundraBiome
    {
        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Tundra", paints = new[] { (byte)Biomes.Tundra },
            tempMin = .08, tempMax = .205, weight = 1.02, wander = .06,
            suits = c => c.cover == Surface.Permafrost ? .12 : 0,

            closed = .4, clearing = .9, grove = 60, corridor = .5, warmEnough = .24, tooCold = .165, moistEnough = .2, tooDry = .08, // the last stunted pines, never on permafrost

            skins = new[]
            {
                new Skin(Skin.Bedrock, .8f, s => s.stone),
                new Skin(Biomes.Riverbed, .55f, s => Math.Max(s.bank * s.bank, Spot.Ramp(.66f, .85f, s.patch) * s.wetness)),
                new Skin(Biomes.Taiga, .4f, s => s.scrub * Spot.Ramp(.14f, .2f, s.temperature)),
                new Skin(Biomes.DrySoil, .3f, s => s.soil),
            },
            grassInterior = .08f, grassEdge = .1f, grassOpen = .1f, grassHeight = .6f,

            plants = new[]
            {
                new Plant("MountainPine", .5f, .35f, .004f) { min = .45f, max = .8f },
                new Plant("Berry_Blue", .06f, .08f, .05f) { min = .45f, max = .7f, clump = .8f }, new Plant("Bush_Mound", .05f, .06f, .035f) { min = .4f, max = .65f, clump = .8f },
                new Plant("Shrub", .04f, .05f, .05f) { min = .5f, max = .9f, clump = .6f }, new Plant("Sedge", .1f, .15f, .25f) { bank = .8f, shallows = .5f, min = .6f, max = 1, clump = .7f },
                new Plant("Harebell", 0, .03f, .08f) { clump = 1, span = 30 }, new Plant("MedicinalHerb", 0, .01f, .012f),
                new Plant("Bedrock", .15f, .15f, .2f) { min = .25f, max = 2.4f, skew = 2.2f, where = s => .35f + 3 * s.stone },
                new Plant("Stick", .1f, .08f, .015f), new Plant("Flint", .04f, .04f, .05f) { where = s => .6f + 2.5f * s.stone }, new Plant("Bone", 0, 0, .004f),
            },
        };
    }
}

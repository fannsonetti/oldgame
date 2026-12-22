using System;
using UnityEngine;

namespace Primal.WorldGen
{
    /// <summary>Hot, wet and closed: emergents over a broad canopy over palms, shrubs and ferns, on dark ground of litter, mud and roots.</summary>
    static class RainforestBiome
    {
        /// <summary>1 on ground so gentle that litter stays; the rock layers would draw their beds on anything steeper.</summary>
        static float Lies(Spot s) => 1 - Spot.Ramp(18, 28, s.steep);
        /// <summary>Damp valley floors and banks, where everything grows thicker.</summary>
        static float Lush(Spot s) => Math.Max(s.bank, Spot.Ramp(.4f, .75f, s.wetness));

        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Rainforest", paints = new[] { (byte)Biomes.Rainforest },
            tempMin = .65, wetMin = .56, steepest = 40, weight = 1, wander = .08,

            closed = 1, clearing = .06, grove = 130, corridor = .3, warmEnough = .5, tooCold = .38, moistEnough = .5, tooDry = .32,

            skins = new[]
            {
                new Skin(Skin.Bedrock, .3f, s => s.stone * s.stone),
                new Skin(Biomes.Riverbed, .5f, s => s.bank * s.bank * (.2f + .8f * s.patch)),                                        // mud along the water
                new Skin(Biomes.Woodland, .6f, s => s.open),                                                                          // grass only where the sky shows
                new Skin(Biomes.Volcanic, .6f, s => (1 - s.open) * Lies(s) * (.55f + .45f * Math.Max(s.soil, 1 - s.patch))),         // black humus: the darkest paint there is
                new Skin(Biomes.Riverbed, .6f, s => (1 - s.open) * (.4f + .6f * Lies(s)) * (.35f + .65f * Math.Max(s.soil, Spot.Ramp(.4f, .7f, s.broad)))),   // brown litter and bared roots
                new Skin(Biomes.Swamp, .4f, s => 1 - .6f * s.scrub),                                                                  // moss, which takes the glare out of the green
            },
            cliffFrom = 38, cliffTo = 48, // it clings to slopes
            grassInterior = .13f, grassEdge = .22f, grassOpen = .26f, grassHeight = 1.25f, grassTint = new Color(.17f, .29f, .11f),

            plants = new[]
            {
                // Three storeys of trees. Broad crowns, not many trunks, close the roof: an oak at 1.8 is 13 m high and 10 m across.
                new Plant("Emergent", .42f, .28f, .03f) { min = 1.05f, max = 1.6f, steepest = 44 },
                new Plant("Oak", 1.05f, .7f, .06f) { min = 1.4f, max = 2.1f, steepest = 44 },
                new Plant("Palm", .2f, .4f, .1f) { bank = .45f, min = .9f, max = 1.35f, clump = .6f, span = 60, steepest = 42 },
                new Plant("Palm", .32f, .35f, .08f) { bank = .4f, min = .35f, max = .6f, clump = .6f, span = 24, steepest = 42 }, // young ones: fans of leaves at head height
                new Plant("Willow", 0, 0, 0) { bank = .16f, min = 1.2f, max = 1.6f }, // hangs over the water
                // Undergrowth, head high down to the ankle.
                new Plant("Bush_Tall", .85f, 1.1f, .25f) { min = 1.1f, max = 1.9f, clump = .4f, where = s => .85f + .4f * Lush(s) },
                new Plant("Bush_Mound", .4f, .6f, .2f) { min = 1, max = 1.6f, clump = .5f }, new Plant("Berry_Black", .16f, .16f, .04f) { clump = .5f },
                new Plant("Fern_Large", 2.6f, 2, .6f) { min = 1.3f, max = 2.5f, clump = .3f, where = s => .85f + .5f * Lush(s) },
                new Plant("Fern_Upright", 1.4f, .9f, .3f) { min = 1.1f, max = 2, clump = .5f }, new Plant("TallGrass", 0, .25f, .8f) { clump = .6f },
                new Plant("Roots", .4f, .15f, 0) { bank = .5f, min = .9f, max = 1.8f }, new Plant("Plantain", .1f, .1f, .04f) { min = 1.2f, max = 1.9f, clump = .7f }, new Plant("Comfrey", .02f, .03f, .02f) { bank = .06f },
                new Plant("Mushroom", .32f, .14f, .02f) { min = .9f, max = 1.5f, clump = .6f },
                new Plant("Lily", 0, 0, 0) { shallows = .9f, clump = .7f }, new Plant("Reed", 0, 0, 0) { bank = .25f, shallows = .5f, clump = .7f },
                new Plant("Stump", .06f, .04f, 0) { min = .9f, max = 1.3f }, new Plant("Log", .2f, .12f, .02f) { min = 1, max = 1.7f },
                new Plant("Bedrock", .04f, .04f, .04f) { min = .25f, max = 2.4f, skew = 2.2f, where = s => .4f + 4 * s.stone },
                new Plant("Stick", .6f, .45f, .15f), new Plant("Flint", .015f, .015f, .02f) { where = s => .6f + 3 * s.stone },
            },
        };
    }
}

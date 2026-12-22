using System;
using UnityEngine;

namespace Primal.WorldGen
{
    /// <summary>Hot, wet and closed: slender trees and palms close the roof, ferns and thickets lie in patches under them, giants stand in groups in the damp hollows; moss and litter underfoot.</summary>
    static class RainforestBiome
    {
        /// <summary>1 on ground so gentle that litter stays; the rock layers would draw their beds on anything steeper.</summary>
        static float Lies(Spot s) => 1 - Spot.Ramp(18, 28, s.steep);
        /// <summary>1 where leaves and bared roots cover the soil, .3 where moss does.</summary>
        static float Litter(Spot s) => Lies(s) * (.3f + .7f * Math.Max(s.soil, Spot.Ramp(.38f, .62f, .6f * s.patch + .4f * s.broad)));
        /// <summary>Damp valley floors and banks, where everything grows thicker.</summary>
        static float Lush(Spot s) => Math.Max(s.bank, Spot.Ramp(.4f, .75f, s.wetness));

        /// <summary>Where giants find deep damp soil: gentle valley ground and banks.</summary>
        static float Deep(Spot s) => Math.Max(.25f * s.bank, Spot.Ramp(.58f, .78f, s.wetness)) * (1 - Spot.Ramp(9, 17, s.steep)) * (1 - s.stone) * (1 - Spot.Ramp(.4f, .5f, s.broad)); // and in some valleys only
        /// <summary>1 in stands where palms rule, 0 where the slender trees do.</summary>
        static float Palms(Spot s) => Spot.Ramp(.46f, .62f, .75f * s.broad + .25f * s.patch + .12f * s.bank);
        // Undergrowth: ferns in one half of the patches, thickets in the lowest quarter, and between them ground to walk on.
        static float Ferns(Spot s) => .15f + 1.6f * Spot.Ramp(.44f, .6f, s.patch + .1f * Lush(s));
        static float Thicket(Spot s) => .12f + 2.6f * (1 - Spot.Ramp(.3f, .42f, s.patch));

        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Rainforest", paints = new[] { (byte)Biomes.Rainforest },
            tempMin = .65, wetMin = .56, steepest = 40, weight = 1, wander = .08,

            closed = 1, clearing = .06, grove = 130, corridor = .3, warmEnough = .5, tooCold = .38, moistEnough = .5, tooDry = .32,

            skins = new[]
            {
                new Skin(Skin.Bedrock, .3f, s => s.stone * s.stone),
                new Skin(Biomes.Riverbed, .45f, s => s.bank * s.bank * (.2f + .8f * s.patch)),                                     // mud along the water
                new Skin(Biomes.Woodland, .4f, s => s.open),                                                                       // grass only where the sky shows
                // Litter is mud and humus together: alone the first bleaches to sand in the sun, and the second is black in the shade.
                new Skin(Biomes.Volcanic, .2f, s => (1 - s.open) * (.4f + .6f * Litter(s))),
                new Skin(Biomes.Riverbed, .42f, s => (1 - s.open) * Litter(s)),
                new Skin(Biomes.Swamp, .3f, s => 1 - .6f * s.scrub),                                                               // moss; the biome's own green keeps the rest
            },
            cliffFrom = 38, cliffTo = 48, // it clings to slopes
            grassInterior = .13f, grassEdge = .22f, grassOpen = .26f, grassHeight = 1.25f, grassTint = new Color(.17f, .29f, .11f),

            plants = new[]
            {
                // Three storeys of trees and no temperate ones. The smallest emergent, 14 to 20 m high and 8 m across, makes the roof; its trunk is thinner than that of an oak with such a crown.
                new Plant("Emergent_A", 1.35f, .8f, .06f) { min = 1.1f, max = 1.55f, steepest = 44, where = s => 1.25f - .75f * Palms(s) },
                new Plant("Emergent_B", .55f, .2f, 0) { min = 1.1f, max = 1.5f, steepest = 20, span = 110, clump = 1, where = Deep }, // the giants
                new Plant("Emergent_C", .4f, .1f, 0) { min = 1.05f, max = 1.5f, steepest = 20, span = 110, clump = 1, where = Deep },
                new Plant("Palm", .85f, .8f, .12f) { min = 1.1f, max = 1.6f, steepest = 42, where = s => .4f + 1.3f * Palms(s) },
                new Plant("Palm", .33f, .4f, .1f) { min = .35f, max = .65f, clump = .6f, span = 24, steepest = 42 }, // young ones: fans of leaves at head height
                // Undergrowth, head high down to the ankle.
                new Plant("Bush_Tall", .95f, 1.2f, .25f) { min = 1.1f, max = 1.8f, where = Thicket }, new Plant("Bush_Mound", .5f, .7f, .2f) { min = 1, max = 1.6f, where = Thicket },
                new Plant("Berry_Black", .16f, .16f, .04f) { clump = .5f },
                new Plant("Fern_Large", 3, 2.2f, .6f) { min = 1.3f, max = 2.5f, where = Ferns }, new Plant("Fern_Upright", 1.7f, 1.1f, .3f) { min = 1.1f, max = 2, where = Ferns },
                new Plant("TallGrass", 0, .25f, .8f) { clump = .6f },
                new Plant("Roots", .4f, .15f, 0) { bank = .5f, min = .9f, max = 1.8f }, new Plant("Plantain", .1f, .1f, .04f) { min = 1.2f, max = 1.9f, clump = .7f }, new Plant("Comfrey", .02f, .03f, .02f) { bank = .06f },
                new Plant("Mushroom", .32f, .14f, .02f) { min = .9f, max = 1.5f, clump = .6f },
                new Plant("Lily", 0, 0, 0) { shallows = .9f, clump = .7f },
                new Plant("Stump", .06f, .04f, 0) { min = .9f, max = 1.3f }, new Plant("Log", .2f, .12f, .02f) { min = 1, max = 1.7f },
                new Plant("Bedrock", .04f, .04f, .04f) { min = .25f, max = 2.4f, skew = 2.2f, where = s => .4f + 4 * s.stone },
                new Plant("Stick", .6f, .45f, .15f), new Plant("Flint", .015f, .015f, .02f) { where = s => .6f + 3 * s.stone },
            },
        };
    }
}

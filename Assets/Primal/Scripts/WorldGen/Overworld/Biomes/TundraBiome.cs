using System;
using UnityEngine;

namespace Primal.WorldGen
{
    /// <summary>Treeless frozen soil on the way to the ice: a low mosaic of heath, lichen, sedge and boulder fields, with snow left in the hollows.</summary>
    static class TundraBiome
    {
        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Tundra", paints = new[] { (byte)Biomes.Tundra },
            tempMin = .08, tempMax = .205, weight = 1.02, wander = .06,
            suits = c => c.cover == Surface.Permafrost ? .12 : 0,

            closed = .4, clearing = .9, grove = 60, corridor = .5, warmEnough = .24, tooCold = .165, moistEnough = .2, tooDry = .08, // the last stunted pines, never on permafrost

            // No bare soil: snow beds towards the ice, frost-split rubble, dark wet sedge, straw, rust heath, pale lichen, and the grey-green paint between.
            skins = new[]
            {
                new Skin(Biomes.Snow, .92f, Drift),
                new Skin(Biomes.MountainRock, .85f, s => Math.Max(s.stone * (.55f + .45f * s.patch), Raw(s))), // grey on every bedrock: the ice brought it
                new Skin(Biomes.Swamp, .7f, s => Math.Max(s.bank, Wet(s))),
                new Skin(Biomes.Savanna, .25f, s => Spot.Ramp(.42f, .72f, s.broad) * (.45f + .55f * s.patch)),
                new Skin(Biomes.DrySoil, .4f, Heath),
                new Skin(Biomes.Limestone, .3f, Lichen),
                new Skin(Biomes.Taiga, .45f, s => Math.Max(.6f * Spot.Ramp(.6f, .35f, s.broad), s.scrub * Spot.Ramp(.17f, .205f, s.temperature))), // moss on the damper half of the plain, crowberry and moss at the boreal edge
            },
            grassInterior = .14f, grassEdge = .2f, grassOpen = .24f, grassHeight = .55f, grassTint = new Color(.46f, .46f, .30f), grassWhere = s => 1 - Bed(s),

            // Knee-high or lower, and gathered: heath in its patches, sedge round the pools, boulders in fields.
            plants = new[]
            {
                new Plant("MountainPine", .5f, .35f, .004f) { min = .45f, max = .8f },
                new Plant("Berry_Blue", .3f, .6f, .6f) { bank = .1f, min = .35f, max = .6f, where = s => (.55f + 3 * Heath(s)) * (1 - Bed(s)) }, new Plant("Bush_Mound", .3f, .7f, .7f) { bank = .25f, min = .3f, max = .55f, where = s => (.55f + 3 * Heath(s)) * (1 - Bed(s)) },
                new Plant("Shrub", .2f, .4f, .5f) { bank = .1f, min = .35f, max = .65f, clump = .7f, where = s => 1 - Bed(s) },
                new Plant("Sedge_Low", .4f, .8f, 1.1f) { bank = 2, shallows = 1.4f, min = .55f, max = .95f, clump = .6f, where = s => (.85f + 2 * Wet(s)) * (1 - Bed(s)) },
                new Plant("Sedge_Tussock", .2f, .4f, .5f) { bank = 1.6f, shallows = .9f, min = .55f, max = 1, clump = .7f, span = 22, where = s => (.7f + 3 * Wet(s)) * (1 - Bed(s)) },
                new Plant("Harebell", 0, .05f, .2f) { clump = 1, span = 30, where = s => 1 - Bed(s) }, new Plant("Daisy", 0, .05f, .2f) { bank = .4f, min = .6f, max = .9f, clump = 1, span = 34, where = s => 1 - Bed(s) }, new Plant("MedicinalHerb", 0, .015f, .02f) { where = s => 1 - Bed(s) },
                new Plant("Boulder", .25f, .3f, .35f) { min = .18f, max = 1, skew = 1.8f, where = s => .3f + 9 * Math.Max(s.stone, .6f * Raw(s)) }, // boulder fields
                new Plant("Boulder", .01f, .015f, .02f) { min = 1.2f, max = 2.6f, skew = 1.6f }, // erratics, alone on the plain
                new Plant("Stick", .12f, .1f, .04f), new Plant("Flint", .04f, .04f, .05f) { where = s => .6f + 2.5f * s.stone }, new Plant("Bone", 0, 0, .008f),
            },
        };

        /// <summary>Snow that outlasts the summer in hollows, more of it the colder the place; none at the boreal edge.</summary>
        static float Drift(Spot s) => Spot.Ramp(.35f, .6f, s.soil * (.55f + .8f * s.patch) * (1 - Spot.Ramp(.12f, .175f, s.temperature)));
        /// <summary>Frost-shattered gravel of the coldest valleys, where hardly anything lives; none in ordinary tundra.</summary>
        static float Raw(Spot s) => Spot.Ramp(.1f, .05f, s.temperature) * (.55f + .45f * s.patch);
        /// <summary>Ground that bears nothing: snow beds and raw gravel.</summary>
        static float Bed(Spot s) => Math.Max(Drift(s), Raw(s));
        /// <summary>Waterlogged ground over the frozen soil.</summary>
        static float Wet(Spot s) => Spot.Ramp(.62f, .85f, s.wetness) * (.4f + .6f * s.patch);
        /// <summary>Dwarf shrubs, red with autumn. Lichen takes the dry ground that they leave.</summary>
        static float Heath(Spot s) => s.scrub * Spot.Ramp(.4f, .65f, s.patch) * (1 - s.bank);
        static float Lichen(Spot s) => (1 - Spot.Ramp(.25f, .5f, s.patch + .3f * s.scrub - .12f * s.soil)) * (1 - s.bank);
    }
}

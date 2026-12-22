using System;

namespace Primal.WorldGen
{
    /// <summary>Black broken basalt and grey ash with charred trees; moss and shrubs creep back in only where it is damp and along the margins. Basalt country and its cones.</summary>
    static class VolcanicBiome
    {
        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Volcanic waste", paints = new[] { (byte)Biomes.Volcanic, (byte)Biomes.Ash },
            tempMin = .12, wetMax = .6, weight = 1.01, wander = .17, smallest = 40, // a scrap of black ground in a meadow explains nothing
            suits = c => c.rock != Rock.Basalt ? -9 : (c.landform == Landform.Plateau || c.landform == Landform.Ridge || c.landform == Landform.Mountain ? .1 : 0) - .1 * c.wetness,
            paint = c => c.slope < 17 && c.wander > -.05 ? (byte)Biomes.Ash : (byte)Biomes.Volcanic, // ash settles on level ground

            closed = .3, clearing = .86, grove = 70, corridor = .5, moistEnough = .3, tooDry = .1,

            cliffFrom = 28, cliffTo = 38,
            skins = new[]
            {
                // Tongues of broken rock through the ash, and ash in the hollows of the rock.
                new Skin(Biomes.Volcanic, .92f, s => Math.Max(Math.Max(s.stone, Spot.Ramp(12, 24, s.steep)), .8f * Spot.Ramp(.6f, .72f, s.patch))),
                new Skin(Biomes.Ash, .85f, s => Spot.Ramp(.48f, .64f, .6f * s.broad + .4f * (1 - s.patch))),
                new Skin(Biomes.Taiga, .55f, s => s.scrub * Damp(s)), // moss
                new Skin(Biomes.DrySoil, .3f, s => s.bank),
            },
            grassInterior = .05f, grassEdge = .05f, grassOpen = .008f, grassHeight = .7f, grassTint = new UnityEngine.Color(.36f, .36f, .22f),

            plants = new[]
            {
                // burnt woods, and single trunks on the open ground
                new Plant("CharredTree", .9f, .55f, .11f) { min = .6f, max = 1.15f, span = 90, clump = .6f }, new Plant("DeadTree", .1f, .08f, .02f) { min = .5f, max = .9f },
                new Plant("Log", .06f, .04f, .008f) { min = .6f, max = 1 }, new Plant("Stump", .04f, .03f, .005f) { min = .6f, max = .9f },
                // pioneers
                new Plant("Bush_Dead", .05f, .06f, .02f) { min = .5f, max = .9f, clump = .6f }, new Plant("Shrub", .12f, .14f, .12f) { min = .6f, max = 1.1f, clump = .7f, where = s => .15f + Damp(s) },
                new Plant("Fern_Small", .15f, .12f, .1f) { bank = .3f, clump = .8f, where = Damp }, new Plant("Sedge", .05f, .08f, .08f) { bank = .25f, clump = .7f, where = s => Math.Max(s.bank, Damp(s)) },
                new Plant("Berry_Black", .05f, .08f, .05f) { bank = .08f, min = .5f, max = .8f, clump = .7f, where = Damp },
                // Always basalt: along its border the plan may give a cell the neighbour's rock.
                new Plant("Basalt", .3f, .4f, .5f) { min = .25f, max = 3.2f, skew = 2, where = s => .4f + 2.2f * s.stone },
                new Plant("Stick", .2f, .14f, .035f), new Plant("Flint", .06f, .06f, .09f) { where = s => .5f + 2 * s.stone },
            },
        };

        /// <summary>Where life takes hold on young rock: 1 in damp air and towards the border, 0 in the dry heart.</summary>
        static float Damp(Spot s) => Math.Max(Spot.Ramp(.04f, .3f, s.blend), .6f * Spot.Ramp(.35f, .6f, s.moisture)) * (1 - .7f * s.stone);
    }
}

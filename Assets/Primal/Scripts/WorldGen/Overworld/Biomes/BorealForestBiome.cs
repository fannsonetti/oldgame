using System;

namespace Primal.WorldGen
{
    /// <summary>
    /// Dark spruce in thick, uneven stands over moss, with pines on the dry stony rises, windthrown trunks, boggy glades and birches along the lakes.
    /// Towards the tundra and up the mountains the glades widen and the trees shrink to scattered dwarfs.
    /// </summary>
    static class BorealForestBiome
    {
        /// <summary>1 on stony ground, crests and well-drained slopes, where pines take over from spruces.</summary>
        static float Dry(Spot s) => Math.Max(Spot.Ramp(.1f, .6f, s.stone), (1 - Spot.Ramp(.04f, .2f, s.wetness)) * Spot.Ramp(.35f, .6f, s.broad) * (s.landform == Landform.Ridge || s.landform == Landform.Escarpment ? 1 : Spot.Ramp(5, 16, s.steep)));
        /// <summary>1 in hollows where water stands in the moss.</summary>
        static float Bog(Spot s) => Spot.Ramp(.5f, .8f, s.wetness) * (1 - s.stone);

        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Boreal forest", paints = new[] { (byte)Biomes.Taiga },
            tempMin = .205, tempMax = .355, wetMin = .24, steepest = 36, weight = 1, wander = .08,

            // the treelines are wide, so that the forest thins over a long walk and not at a wall
            closed = 1, clearing = .2, grove = 130, corridor = .25, warmEnough = .275, tooCold = .17, moistEnough = .26, tooDry = .14, lowEnough = 70, tooHigh = 150,

            skins = new[]
            {
                new Skin(Skin.Bedrock, .65f, s => s.stone * s.stone * (1 - .55f * s.interior)), // moss covers most stone under trees
                new Skin(Biomes.Riverbed, .5f, s => s.bank * s.bank * (.4f + .6f * s.patch)),
                new Skin(Biomes.Swamp, .6f, s => Bog(s) * (1 - s.interior) * (.4f + .6f * s.patch)), // peat moss
                new Skin(Biomes.Rainforest, .42f, s => (s.interior + .5f * s.edge) * Math.Max(s.scrub, Spot.Ramp(.5f, .8f, s.patch)) * (1 - .8f * Dry(s))), // cushions of deep green moss; more of it turns black in the shade
                new Skin(Biomes.Riverbed, .55f, s => (s.interior + .5f * s.edge) * Math.Max(s.soil, 1 - Spot.Ramp(.24f, .5f, s.patch))), // brown needles
                new Skin(Biomes.Tundra, .5f, s => Dry(s) * (.4f + .6f * s.patch)), // pale lichen under the pines
                new Skin(Biomes.DrySoil, .25f, s => s.soil * s.open), // thin soil
                new Skin(Biomes.Tundra, .7f, s => Math.Max(s.open * Spot.Ramp(.35f, .7f, s.patch), 1 - s.stand)), // lichen and heath
            },
            grassInterior = .025f, grassEdge = .1f, grassOpen = .17f, grassHeight = .8f,

            plants = new[]
            {
                // tall stands with open aisles between them, and thickets of young trees along the edges and in the glades, not in the aisles
                new Plant("Spruce", .95f, .45f, .01f) { min = .65f, max = 1.1f, span = 44, clump = .55f, where = s => (1 - .9f * Dry(s)) * (.25f + .75f * s.stand) },
                new Plant("Spruce", .25f, .6f, .08f) { min = .18f, max = .4f, skew = 1.4f, span = 21, clump = .95f, where = s => (1 - .7f * Dry(s)) * (.25f + .75f * s.stand) },
                new Plant("Pine", .6f, .45f, .03f) { min = .7f, max = 1.05f, apart = true, span = 50, clump = .4f, where = s => (.02f + .98f * Dry(s)) * s.stand },
                new Plant("MountainPine", .08f, .25f, .06f) { min = .5f, max = 1, where = s => .3f + 2 * (1 - s.stand) + s.stone },
                new Plant("Birch", .01f, .09f, .015f) { bank = .2f, min = .5f, max = .8f, span = 60, clump = .8f, where = s => s.stand },
                new Plant("DeadTree", .07f, .07f, .025f) { min = .6f, max = 1.1f, span = 55, clump = .75f, where = s => .8f + Bog(s) },
                new Plant("Bush_Tall", .03f, .1f, .03f) { min = .5f, max = .85f },
                new Plant("Berry_Blue", .2f, .4f, .2f) { min = .45f, max = .8f, span = 26, clump = .85f }, new Plant("Berry_Red", .06f, .14f, .1f) { min = .4f, max = .65f, span = 22, clump = .9f, where = s => .4f + Dry(s) },
                new Plant("Fern_Small", .4f, .2f, .02f) { bank = .6f, clump = .7f }, new Plant("Fern_Upright", .2f, .08f, 0) { bank = .3f, clump = .7f },
                new Plant("Sedge", 0, .05f, .2f) { bank = .9f, shallows = .5f, clump = .6f, where = s => .6f + 2 * Bog(s) }, new Plant("Reed", 0, 0, 0) { bank = .1f, shallows = .5f, clump = .8f },
                new Plant("Lily_Pads", 0, 0, 0) { shallows = .12f, clump = .8f },
                new Plant("Harebell", 0, .04f, .14f) { clump = 1, span = 36 },
                new Plant("MedicinalHerb", .03f, .03f, .02f), new Plant("Mushroom", .22f, .1f, .02f) { clump = .6f },
                // broken by wind, not felled
                new Plant("Stump_I", .05f, .04f, .01f) { min = .7f, max = 1.1f }, new Plant("Stump_J", .05f, .04f, .01f) { min = .7f, max = 1.1f }, new Plant("Stump_C", .015f, .005f, 0) { min = .7f, max = 1 },
                new Plant("Log", .2f, .14f, .03f) { min = .8f, max = 1.35f, span = 42, clump = .7f },
                new Plant("Bedrock", .13f, .16f, .15f) { min = .25f, max = 2.7f, skew = 2.1f, span = 40, clump = .55f, where = s => .4f + 3.5f * s.stone },
                new Plant("Stick", .6f, .4f, .1f), new Plant("Flint", .03f, .03f, .04f) { where = s => .6f + 3 * s.stone },
            },
        };
    }
}

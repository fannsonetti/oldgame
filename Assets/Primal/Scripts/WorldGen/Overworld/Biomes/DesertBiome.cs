using System;

namespace Primal.WorldGen
{
    /// <summary>Dune fields, gravel plains, rocky hills and dry valleys under a hard sun: cactus on the stony ground, thorn scrub in the washes, palms and grass only where water comes up.</summary>
    static class DesertBiome
    {
        /// <summary>Cactus country: stony ground and gravel. Sand carries little, and salt nothing.</summary>
        static float Stony(Spot s) => s.paint == Biomes.SaltFlat ? 0 : (s.paint == Biomes.Desert ? .25f : .9f) + 2 * s.stone;
        /// <summary>1 in general, more along the floors of dry valleys, where the rare rain gathers, but not in an oasis; nothing on salt.</summary>
        static float Wash(Spot s, float more) => s.paint == Biomes.SaltFlat ? 0 : 1 + (s.landform == Landform.Valley || s.landform == Landform.Ravine ? more * s.open * (1 - s.bank) * (1 - Spot.Ramp(10, 22, s.steep)) : 0);
        /// <summary>Level ground, where springs and slow water make an oasis; a gully keeps its thorns.</summary>
        static float Level(Spot s) => 1 - .9f * Spot.Ramp(10, 22, s.steep);

        /// <summary>0 in a dune field: rock and gravel lie under the sand there, and its slip faces are sand however steep.</summary>
        static float Firm(Spot s) => s.paint == Biomes.Desert ? 0 : 1;

        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Desert", paints = new[] { (byte)Biomes.Desert, (byte)Biomes.DrySoil, (byte)Biomes.SaltFlat },
            tempMin = .5, wetMax = .3, steepest = 40, weight = 1, wander = .08,
            // Rain decides, not the damp of a stream: its banks stay desert and become an oasis, or the woods of wetter lands would line them.
            // The driest land is desert for certain; towards rain it soon gives way to grass. Level sandstone is desert too: the badlands keep its scarps and tables.
            suits = c => { double damp = .14 * c.wetness; return Math.Min(4 * damp, 4 * Math.Max(0, c.moisture - .3)) + 2 * Math.Max(-.15, Math.Min(.1, .25 - (c.moisture - damp))) + (c.rock == Rock.Sandstone ? .2 * (1 - GridTools.Smooth(6, 14, c.slope)) : 0); },
            // Sand gathers in a few wide fields, which bury all but steep ground (PlanetGround.Sand); between them and on cooler land lie bare soil and gravel; level hollows dry to salt.
            paint = c => c.landform == Landform.Basin && c.slope < 3 && c.fresh > 40 ? (byte)Biomes.SaltFlat
                : c.temperature < .52 || c.slope > 27 || c.landform == Landform.Ravine || c.landform == Landform.Mountain || c.wander + (c.rock == Rock.Sandstone || c.rock == Rock.Sediment ? -.1 : 0) > .45 ? (byte)Biomes.DrySoil : (byte)Biomes.Desert,

            closed = .7, clearing = 1, grove = 60, corridor = .9, moistEnough = .12, tooDry = .02, // an oasis is a stream or lake with its trees

            cliffFrom = 40, cliffTo = 50, // a slip face stands at 33
            skins = new[]
            {
                new Skin(Biomes.Grassland, .8f, s => Math.Max(s.bank, .7f * s.canopy) * (.45f + .55f * s.scrub) * Level(s)),
                new Skin(Skin.Bedrock, .7f, s => Firm(s) * Math.Max(s.stone, .85f * Spot.Ramp(15, 27, s.steep) * (.35f + .65f * s.patch))), // hills are rock, not heaps of sand
                new Skin(Biomes.MountainRock, .42f, s => Firm(s) * Spot.Ramp(.35f, .7f, s.patch) * Spot.Ramp(.3f, .55f, s.broad) * (1 - Spot.Ramp(6, 13, s.steep))), // gravel flats
                new Skin(Biomes.DrySoil, .4f, s => Spot.Ramp(.5f, .75f, s.patch) * (1 - Spot.Ramp(3, 8, s.steep))), // the floor between dunes
                new Skin(Biomes.Desert, .6f, s => Spot.Ramp(.5f, .75f, 1 - s.broad) * (1 - Spot.Ramp(12, 22, s.steep))),
            },
            grassInterior = .24f, grassEdge = .15f, grassOpen = .008f, grassHeight = .8f, grassTint = new UnityEngine.Color(.62f, .55f, .30f),

            plants = new[]
            {
                new Plant("Palm", .75f, .5f, 0) { bank = .4f, min = .75f, max = 1.25f, where = Level },
                new Plant("Acacia", .1f, .1f, .003f) { min = .6f, max = .95f, bank = .06f, where = s => Wash(s, 12) },
                new Plant("DeadTree", 0, .02f, .006f) { min = .5f, max = .9f, where = s => Wash(s, 2) },
                new Plant("Saguaro", 0, 0, .06f) { bank = 0, min = .7f, max = 1.25f, span = 140, clump = .9f, where = Stony },
                new Plant("OrganPipe", 0, 0, .015f) { bank = 0, min = .8f, max = 1.2f, clump = .7f, where = Stony },
                new Plant("BarrelCactus", 0, 0, .03f) { bank = 0, min = .7f, max = 1.3f, clump = .7f, where = Stony }, new Plant("PricklyPear", 0, .02f, .035f) { bank = 0, min = .7f, max = 1.3f, clump = .8f, where = Stony },
                new Plant("Shrub", 0, .05f, .08f) { min = .7f, max = 1.3f, clump = .8f, span = 60, where = s => Wash(s, 3) }, new Plant("Bush_Dead", 0, .04f, .03f) { min = .6f, max = 1, clump = .5f, where = s => Wash(s, 2) },
                new Plant("Bush_Wispy", .1f, .06f, 0) { bank = .15f, clump = .5f, where = Level }, new Plant("Berry_White", 0, .05f, 0) { bank = .12f }, new Plant("TallGrass", .2f, .1f, 0) { bank = .4f, clump = .6f, where = Level },
                new Plant("Reed", 0, 0, 0) { bank = .6f, shallows = 1.1f, clump = .7f }, new Plant("Sedge", .1f, .1f, 0) { bank = .5f, clump = .5f },
                new Plant("Bedrock", .02f, .05f, .05f) { min = .25f, max = 3, skew = 2.6f, where = s => s.paint == Biomes.DrySoil ? .7f + 6 * s.stone : .12f + .8f * s.stone },
                new Plant("Stick", .2f, .1f, .015f) { where = s => Wash(s, 2) }, new Plant("Flint", .03f, .03f, .035f) { where = s => .5f + 3 * s.stone }, new Plant("Bone", 0, 0, .006f),
            },
        };
    }
}

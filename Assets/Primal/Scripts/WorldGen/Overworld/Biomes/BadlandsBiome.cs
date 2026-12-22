using System;

namespace Primal.WorldGen
{
    /// <summary>Banded sandstone cut into tables, scarps and dry gullies, with next to nothing growing on it. Rock, drought and erosion make it, not sand.</summary>
    static class BadlandsBiome
    {
        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Badlands", paints = new[] { (byte)Biomes.Badlands },
            tempMin = .48, wetMax = .28, weight = .95, wander = .1,
            // Bare rock needs drought and running water that cuts faster than soil forms: broken ground on soft beds. The less dry it is, the more broken it must be.
            suits = c => (c.rock == Rock.Sandstone ? .2 : c.rock == Rock.Sediment ? -.05 : -1.2) + Math.Min(.14, c.slope / 90) - .6 * Math.Max(0, c.moisture - .18)
                + (c.landform == Landform.Escarpment || c.landform == Landform.Ravine || c.landform == Landform.Plateau || c.landform == Landform.Ridge ? .12 : c.landform == Landform.Foothill ? .06
                    : c.landform == Landform.Plain || c.landform == Landform.Floodplain || c.landform == Landform.Basin || c.landform == Landform.Delta ? -.2 : 0),

            closed = .35, clearing = .97, grove = 60, corridor = .6, moistEnough = .26, tooDry = .1,

            cliffFrom = 44, cliffTo = 58, // its slopes are bedrock already, and plain cliff would hide their beds
            skins = new[]
            {
                // Towards damper or greener land soil gathers and scrub takes hold, so that meadow never begins on bare rock.
                new Skin(Biomes.DrySoil, .9f, s => Margin(s) * (1 - Spot.Ramp(16, 28, s.steep))),
                // Beds of pale marl, buff sand, brown silt and grey ash between the red ones.
                new Skin(Biomes.Limestone, .72f, s => Beds(s, 0, .22f)),
                new Skin(Biomes.Desert, .6f, s => Beds(s, .22f, .36f)),
                new Skin(Biomes.DrySoil, .75f, s => Beds(s, .36f, .52f)),
                new Skin(Biomes.Ash, .5f, s => Beds(s, .52f, .66f)),
                // Level ground: worn soil, and pale sand in the beds of dry washes.
                new Skin(Biomes.Desert, .7f, s => Math.Max(Spot.Ramp(.5f, .75f, s.wetness), s.landform == Landform.Valley || s.landform == Landform.Ravine ? .9f : 0) * Spot.Ramp(.25f, .55f, s.patch) * (1 - Spot.Ramp(4, 10, s.steep))),
                new Skin(Biomes.DrySoil, .7f, s => Math.Max(s.soil, Spot.Ramp(.5f, .75f, s.broad)) * (1 - Spot.Ramp(8, 18, s.steep))),
            },
            grassInterior = .08f, grassEdge = .08f, grassOpen = .02f, grassHeight = .7f, grassTint = new UnityEngine.Color(.60f, .47f, .26f),

            plants = new[]
            {
                new Plant("DeadTree", .1f, .1f, .03f) { min = .5f, max = 1, clump = .5f, span = 60 }, new Plant("Acacia", .25f, .12f, .003f) { min = .5f, max = .85f, bank = .08f },
                new Plant("PricklyPear", 0, .02f, .02f) { min = .7f, max = 1.2f, clump = .8f }, new Plant("BarrelCactus", 0, 0, .006f) { min = .7f, max = 1.1f, clump = .6f },
                new Plant("Shrub", .15f, .2f, .13f) { min = .6f, max = 1.3f, clump = .7f, where = s => .5f + 2.5f * Margin(s) }, new Plant("Bush_Dead", .06f, .08f, .05f) { min = .6f, max = 1, clump = .4f, where = s => .7f + 1.5f * Margin(s) },
                new Plant("Bush_Wispy", .05f, .08f, .08f) { min = .6f, max = 1, clump = .6f, where = Margin }, new Plant("TallGrass", 0, .1f, .3f) { max = 1.1f, clump = .7f, where = Margin },
                // Single blocks on the flats, and rubble that has come down where the ground is broken.
                new Plant("Bedrock", .08f, .1f, .12f) { min = .3f, max = 3.2f, skew = 2.2f, where = s => .4f + 3 * s.stone },
                new Plant("Bedrock", .3f, .35f, .4f) { min = .2f, max = .8f, skew = 1.5f, clump = .6f, span = 24, where = s => (s.landform == Landform.Ravine || s.landform == Landform.Escarpment ? 1 : .5f) * Spot.Ramp(8, 18, s.steep) },
                new Plant("Stick", .1f, .1f, .03f), new Plant("Flint", .05f, .05f, .07f) { where = s => .5f + 2.5f * s.stone }, new Plant("Bone", 0, 0, .006f),
            },
        };

        /// <summary>1 at the edge towards damper or green land, 0 in the dry heart.</summary>
        static float Margin(Spot s)
        {
            bool green = s.second == Biomes.Grassland || s.second == Biomes.Woodland || s.second == Biomes.Rainforest || s.second == Biomes.Swamp || s.second == Biomes.Taiga;
            return Math.Max(Spot.Ramp(.24f, .33f, s.moisture + .06f * (s.patch - .5f)), green ? Spot.Ramp(.02f, .25f, s.blend) : 0);
        }

        /// <summary>How fully a slope shows those beds whose number, drawn once for each, lies between from and to. Beds run level through a whole country, 4 m thick, and dip a little.</summary>
        static float Beds(Spot s, float from, float to)
        {
            double at = (s.metres + 5 * s.broad + .8f * s.patch) / 4, bed = Math.Floor(at), t = at - bed; double n = GenNoise.Unit(1700, (int)bed, 0);
            return n < from || n >= to ? 0 : Spot.Ramp(5, 11, s.steep) * (float)(GridTools.Smooth(0, .3, t) * GridTools.Smooth(1, .7, t)); // soft edges: the ground is painted by points 4 m apart
        }
    }
}

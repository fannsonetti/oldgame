using System;

namespace Primal.WorldGen
{
    /// <summary>Banded sandstone cut into tables, scarps and dry gullies, with next to nothing growing on it. Rock and erosion make it, not sand.</summary>
    static class BadlandsBiome
    {
        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Badlands", paints = new[] { (byte)Biomes.Badlands },
            tempMin = .46, wetMax = .37, weight = .88, wander = .12,
            suits = c => (c.rock == Rock.Sandstone ? .2 : c.rock == Rock.Sediment ? -.05 : -.5) + Math.Min(.14, c.slope / 90)
                + (c.landform == Landform.Escarpment || c.landform == Landform.Ravine || c.landform == Landform.Plateau || c.landform == Landform.Ridge ? .12 : 0),

            closed = .35, clearing = .97, grove = 60, corridor = .6, moistEnough = .26, tooDry = .1,

            cliffFrom = 26, cliffTo = 38,
            skins = new[]
            {
                new Skin(Skin.Bedrock, .7f, s => s.stone),
                new Skin(Biomes.DrySoil, .75f, s => Math.Max(s.soil, Spot.Ramp(.5f, .75f, s.broad))),
                new Skin(Biomes.Desert, .5f, s => Spot.Ramp(.62f, .82f, s.patch) * (1 - Spot.Ramp(4, 12, s.steep))),
            },
            grassInterior = .08f, grassEdge = .06f, grassOpen = .012f, grassHeight = .7f, grassTint = new UnityEngine.Color(.60f, .47f, .26f),

            plants = new[]
            {
                new Plant("DeadTree", .1f, .06f, .01f) { min = .5f, max = 1 }, new Plant("Acacia", .25f, .12f, .003f) { min = .5f, max = .85f, bank = .08f },
                new Plant("PricklyPear", 0, .02f, .03f) { min = .7f, max = 1.2f, clump = .8f }, new Plant("BarrelCactus", 0, 0, .012f) { min = .7f, max = 1.1f, clump = .6f },
                new Plant("Shrub", .1f, .12f, .1f) { min = .6f, max = 1.2f, clump = .7f }, new Plant("Bush_Dead", .05f, .06f, .045f) { min = .6f, max = 1, clump = .4f },
                new Plant("Bedrock", .1f, .15f, .2f) { min = .25f, max = 3.2f, skew = 2.2f, where = s => .4f + 3.5f * s.stone },
                new Plant("Stick", .1f, .06f, .02f), new Plant("Flint", .05f, .05f, .07f) { where = s => .5f + 2.5f * s.stone }, new Plant("Bone", 0, 0, .005f),
            },
        };
    }
}

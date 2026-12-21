namespace Primal.WorldGen
{
    /// <summary>Sand, gravel plains and dry valleys under a hard sun; cactus on the stony ground, palms where water comes up.</summary>
    static class DesertBiome
    {
        public static BiomeProfile Make() => new BiomeProfile
        {
            name = "Desert", paints = new[] { (byte)Biomes.Desert, (byte)Biomes.DrySoil, (byte)Biomes.SaltFlat },
            tempMin = .5, wetMax = .25, steepest = 40, weight = 1, wander = .08,
            // Sand gathers on level ground; hard rock, slopes and cooler land keep bare soil and gravel; basins without an outlet dry to salt.
            paint = c => c.landform == Landform.Basin && c.wetness > .6 && c.slope < 2 ? (byte)Biomes.SaltFlat
                : c.temperature < .6 || c.slope > 13 || c.wander + (c.rock == Rock.Sandstone ? -.25 : c.rock == Rock.Sediment ? -.1 : .25) > .45 ? (byte)Biomes.DrySoil : (byte)Biomes.Desert,

            closed = .7, clearing = 1, grove = 60, corridor = .9, moistEnough = .12, tooDry = .02, // an oasis is a stream or lake with its trees

            skins = new[]
            {
                new Skin(Skin.Bedrock, .8f, s => s.stone),
                new Skin(Biomes.Grassland, .6f, s => s.bank * (.3f + .7f * s.scrub)),
                new Skin(Biomes.DrySoil, .55f, s => Spot.Ramp(.55f, .8f, s.broad) * (.5f + .5f * s.patch)),
                new Skin(Biomes.Desert, .5f, s => Spot.Ramp(.6f, .8f, 1 - s.broad)),
            },
            grassInterior = .16f, grassEdge = .1f, grassOpen = .008f, grassHeight = .8f, grassTint = new UnityEngine.Color(.62f, .55f, .30f),

            plants = new[]
            {
                new Plant("Palm", .7f, .5f, 0) { bank = .35f, min = .75f, max = 1.25f },
                new Plant("Acacia", .1f, .1f, .003f) { min = .6f, max = .95f, bank = .05f },
                new Plant("DeadTree", 0, .02f, .006f) { min = .5f, max = .9f },
                new Plant("Saguaro", 0, 0, .05f) { bank = 0, min = .7f, max = 1.25f, span = 140, clump = .9f, where = s => .3f + 2.2f * s.stone + s.patch },
                new Plant("OrganPipe", 0, 0, .012f) { bank = 0, min = .8f, max = 1.2f, clump = .7f, where = s => .3f + 3 * s.stone },
                new Plant("BarrelCactus", 0, 0, .03f) { bank = 0, min = .7f, max = 1.3f, clump = .7f }, new Plant("PricklyPear", 0, .02f, .035f) { bank = 0, min = .7f, max = 1.3f, clump = .8f },
                new Plant("Shrub", 0, .05f, .09f) { min = .7f, max = 1.3f, clump = .8f, span = 60 }, new Plant("Bush_Dead", 0, .04f, .035f) { min = .6f, max = 1, clump = .5f },
                new Plant("Berry_White", 0, .05f, 0) { bank = .12f }, new Plant("Reed", 0, 0, 0) { bank = .6f, shallows = 1.1f, clump = .7f }, new Plant("Sedge", .1f, .1f, 0) { bank = .5f, clump = .5f },
                new Plant("Bedrock", .02f, .05f, .05f) { min = .25f, max = 3, skew = 2.6f, where = s => .3f + 6 * s.stone },
                new Plant("Stick", .2f, .1f, .015f), new Plant("Flint", .03f, .03f, .035f) { where = s => .5f + 3 * s.stone }, new Plant("Bone", 0, 0, .006f),
            },
        };
    }
}

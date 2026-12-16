using UnityEngine;

namespace Primal
{
    /// <summary>
    /// One biome's identity: its terrain layer (splat channel and ground colour), what grows on it, what lies on it, and its
    /// climate. The world generator paints with these layers and WorldScatter/DenseGrass read the same rows, so a new biome is a
    /// new row here plus a region in the generator. Temperature and humidity are ready for weather and wildlife to read.
    /// </summary>
    public sealed class Biome
    {
        public string name; public Color color;
        /// <summary>Per 100 m2: trees, bushes, boulders. Then tree mix shares (pine/spruce, dead, acacia, tall), understory per 100 m2 (ferns, reeds, dry shrubs, cacti), grass tufts per m2.</summary>
        public float trees, bushes, rocks, pine, dead, acacia, tall, ferns, reeds, shrubs, cacti, grass;
        /// <summary>Loose finds per 100 m2 added to what trees and rocks shed.</summary>
        public float sticks, flint;
        /// <summary>Climate, 0..1: cold to hot, dry to wet. Not yet read by gameplay.</summary>
        public float temperature, humidity;
    }

    public static class Biomes
    {
        // Splat layer indices: the terrain's paint, the shader's _Color0.._Color19 and the rows below share this order.
        public const int Sand = 0, Grassland = 1, Savanna = 2, Woodland = 3, Rainforest = 4, Swamp = 5, Tundra = 6, MountainRock = 7, Snow = 8,
            Volcanic = 9, Riverbed = 10, Cliff = 11, Taiga = 12, Badlands = 13, Desert = 14, SaltFlat = 15, Ash = 16, Limestone = 17, AlpineMeadow = 18, DrySoil = 19;
        public const int Count = 20, ControlMaps = 5;

        static Biome B(string name, float r, float g, float b, float trees, float bushes, float rocks, float pine, float dead, float acacia, float tall,
            float ferns, float reeds, float shrubs, float cacti, float grass, float sticks, float flint, float temperature, float humidity) =>
            new Biome { name = name, color = new Color(r, g, b), trees = trees, bushes = bushes, rocks = rocks, pine = pine, dead = dead, acacia = acacia, tall = tall,
                ferns = ferns, reeds = reeds, shrubs = shrubs, cacti = cacti, grass = grass, sticks = sticks, flint = flint, temperature = temperature, humidity = humidity };

        public static readonly Biome[] All =
        {
            //  name                 colour               tree   bush  rock   pine  dead  acac  tall  fern  reed  shrub cact  grass sticks flint  temp  wet
            B("Sand",               .80f, .72f, .50f,   .005f, .01f, .02f,   0,    .4f,  0,    0,    0,    .04f, .06f, 0,    .02f, .01f, .03f,  .6f,  .3f),
            B("Grassland",          .33f, .48f, .20f,   .09f,  .2f,  .03f,   .2f,  .05f, 0,    0,    0,    0,    0,    0,    .22f, .04f, .025f, .55f, .5f),  // the starting meadow, as before the overhaul
            B("Savanna",            .71f, .62f, .30f,   .035f, .06f, .03f,   0,    .1f,  .85f, 0,    0,    0,    .05f, 0,    .2f,  .03f, .03f,  .8f,  .25f),
            B("Temperate Woodland", .26f, .46f, .18f,   .85f,  .4f,  .05f,   .35f, .08f, 0,    .1f,  .12f, 0,    0,    0,    .12f, .3f,  .02f,  .5f,  .6f),  // the old temperate forest: pines among the broadleaves
            B("Rainforest",         .12f, .33f, .16f,   1.3f,  .5f,  .05f,   .25f, .03f, 0,    .6f,  .7f,  0,    0,    0,    .1f,  .35f, .01f,  .5f,  .95f),
            B("Swamp",              .32f, .37f, .21f,   .95f,  .3f,  .01f,   0,    .3f,  0,    .15f, .1f,  .9f,  0,    0,    .16f, .12f, 0,     .6f,  1),  // flooded woodland: living trees among the snags
            B("Tundra",             .50f, .52f, .40f,   0,     .04f, .2f,    1,    0,    0,    0,    0,    0,    .05f, 0,    .07f, .01f, .05f,  .12f, .4f),
            B("Mountain Rock",      .47f, .44f, .41f,   .02f,  .01f, .45f,   1,    .2f,  0,    0,    0,    0,    0,    0,    .01f, 0,    .08f,  .2f,  .3f),
            B("Snow",               .92f, .94f, .97f,   0,     0,    .08f,   1,    0,    0,    0,    0,    0,    0,    0,    0,    0,    .01f,  0,    .5f),
            B("Volcanic Rock",      .17f, .15f, .15f,   .01f,  0,    .5f,    0,    1,    0,    0,    0,    0,    .01f, 0,    0,    0,    .12f,  .9f,  .2f),
            B("Riverbed",           .38f, .32f, .24f,   0,     0,    0,      0,    0,    0,    0,    0,    0,    0,    0,    0,    0,    0,     .5f,  1),
            B("Cliff",              .32f, .30f, .29f,   0,     0,    .2f,    1,    0,    0,    0,    0,    0,    0,    0,    0,    0,    .02f,  .4f,  .3f),
            B("Taiga",              .24f, .36f, .24f,   1.05f, .2f,  .1f,    .97f, .08f, 0,    0,    .25f, 0,    0,    0,    .06f, .28f, .02f,  .2f,  .65f),
            B("Badlands",           .62f, .34f, .21f,   .004f, .01f, .25f,   0,    1,    0,    0,    0,    0,    .07f, .01f, .01f, .01f, .06f,  .8f,  .1f),
            B("Desert Sand",        .84f, .63f, .37f,   .002f, 0,    .015f,  0,    1,    0,    0,    0,    0,    .025f,.02f, 0,    .004f,.02f,  1,    0),
            B("Salt Flat",          .90f, .88f, .82f,   0,     0,    0,      0,    0,    0,    0,    0,    0,    0,    0,    0,    0,    0,     .95f, 0),
            B("Ash",                .36f, .34f, .33f,   .01f,  0,    .12f,   0,    1,    0,    0,    0,    0,    .01f, 0,    0,    .01f, .06f,  .8f,  .2f),
            B("Limestone",          .74f, .72f, .64f,   .05f,  .08f, .3f,    .3f,  .1f,  0,    0,    .05f, 0,    .02f, 0,    .04f, .03f, .3f,   .55f, .4f),
            B("Alpine Meadow",      .43f, .51f, .31f,   .01f,  .03f, .12f,   1,    0,    0,    0,    0,    0,    0,    0,    .14f, .01f, .03f,  .2f,  .55f),
            B("Dry Soil",           .55f, .42f, .28f,   .01f,  .02f, .04f,   0,    .4f,  .6f,  0,    0,    0,    .06f, 0,    .02f, .01f, .03f,  .8f,  .15f),
        };

        /// <summary>Dominant biome under a world position on the given terrain (for climate, wildlife or sounds).</summary>
        public static Biome At(Terrain terrain, Vector3 world)
        {
            var data = terrain.terrainData; var local = world - terrain.transform.position;
            int x = Mathf.Clamp((int)(local.x / data.size.x * data.alphamapWidth), 0, data.alphamapWidth - 1);
            int z = Mathf.Clamp((int)(local.z / data.size.z * data.alphamapHeight), 0, data.alphamapHeight - 1);
            var w = data.GetAlphamaps(x, z, 1, 1); int best = 0;
            for (int l = 1; l < w.GetLength(2); l++) if (w[0, 0, l] > w[0, 0, best]) best = l;
            return All[Mathf.Min(best, All.Length - 1)];
        }

        /// <summary>Grass coverage weight per layer packed four to a vector, for the grass shaders (_GrassCover0..4).</summary>
        public static void BindGrassCover(Material m)
        {
            for (int c = 0; c < ControlMaps; c++)
            {
                var v = Vector4.zero;
                for (int k = 0; k < 4; k++) { int l = c * 4 + k; v[k] = l == Woodland ? 1 : Mathf.Clamp01(All[l].grass / .22f); } // woodland keeps the old temperate forest's full grass floor
                m.SetVector("_GrassCover" + c, v);
            }
        }
    }
}

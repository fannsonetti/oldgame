using System;
using System.Runtime.CompilerServices;
using System.Threading;
using Primal.Planet;
using UnityEngine;

namespace Primal.WorldGen
{
    /// <summary>
    /// What an overworld planet looks like from above. Every picture of one (maps, the creation preview, planets in the sky, the globe from
    /// orbit) takes its natural colours here, from the plan alone or from the plan and the ground at a place, so that they cannot disagree.
    /// Sand shows only where <see cref="WorldPlan.coast"/> says so or a sandy biome lies there; white only where <see cref="WorldPlan.cover"/>
    /// or <see cref="WorldPlan.ice"/> says so or the biome is snow. Safe on any thread. Pictures only: nothing here goes back into the plan.
    /// </summary>
    public static class Palette
    {
        static Color C(float r, float g, float b) => new Color(r, g, b);
        static readonly Color Straw = C(.60f, .53f, .32f), Lush = C(.20f, .39f, .15f), Needles = C(.12f, .21f, .15f), Leaves = C(.15f, .28f, .11f), Jungle = C(.07f, .23f, .10f), Marsh = C(.27f, .32f, .19f);
        static readonly Color Shore = C(.21f, .41f, .44f), Tropic = C(.20f, .49f, .50f), Shelf = C(.11f, .28f, .36f), Deep = C(.045f, .125f, .21f), Fresh = C(.25f, .45f, .53f), FreshDeep = C(.12f, .29f, .41f);
        static readonly Color Snow = C(.91f, .93f, .96f), Sheet = C(.84f, .90f, .95f), Glacier = C(.70f, .82f, .90f), ShelfIce = C(.77f, .87f, .93f), Pack = C(.83f, .88f, .91f), Slush = C(.50f, .64f, .70f), LakeIce = C(.66f, .77f, .83f), Ocean = C(.12f, .33f, .55f), Frost = C(.63f, .62f, .56f);
        /// <summary>Temperature under which rivers and lakes freeze; keep equal to the ground's own (PlanetGround.cs).</summary>
        const int Freezing = 52, Floe = 1501;
        /// <summary>By <see cref="Rock"/>.</summary>
        static readonly Color[] Rocks = { C(.49f, .42f, .33f), C(.62f, .43f, .29f), C(.69f, .67f, .60f), C(.49f, .46f, .44f), C(.24f, .23f, .24f) };

        static float Smooth(double from, double to, double v) => (float)GridTools.Smooth(from, to, v);
        static Color Bare(WorldPlan p, int i) => Rocks[Math.Min(p.rock[i], Rocks.Length - 1)];

        // ------------------------------------------------------------------ parts
        /// <summary>Level ground of a biome at a cell: its soil and grass by moisture, its trees, its shore and what lies on it.</summary>
        static Color Land(WorldPlan p, int i, int biome, double metres)
        {
            var c = Biomes.All[biome].color; double wet = p.moisture[i] / 255.0, warm = p.temperature[i] / 255.0;
            switch (biome)
            {
                case Biomes.MountainRock: case Biomes.Cliff: c = Color.Lerp(c, Bare(p, i), .7f); break;
                case Biomes.Grassland: case Biomes.Savanna: case Biomes.Woodland: case Biomes.Rainforest: case Biomes.Taiga: case Biomes.Tundra: case Biomes.AlpineMeadow: case Biomes.Swamp:
                    c = Color.Lerp(c, Straw, .5f * (1 - Smooth(.2, .5, wet))); c = Color.Lerp(c, Lush, .35f * Smooth(.55, .85, wet) * Smooth(.2, .4, warm));
                    c = Color.Lerp(c, Marsh, .3f * Smooth(.75, 1, p.wetness[i] / 255.0)); break;
            }
            if (p.canopy[i] != 0)
            {
                var leaves = Color.Lerp(Color.Lerp(Needles, Leaves, Smooth(.3, .46, warm)), Jungle, Smooth(.62, .78, warm) * Smooth(.5, .75, wet)); c = Color.Lerp(c, leaves, .9f * p.canopy[i] / 255f);
            }
            switch ((Coast)p.coast[i])
            {
                case Coast.Sand: c = Color.Lerp(c, Biomes.All[Biomes.Sand].color, .85f * (1 - Smooth(3, 7, metres))); break;
                case Coast.Rocky: c = Color.Lerp(c, Bare(p, i), .4f); break;
                case Coast.Cliff: c = Color.Lerp(c, Bare(p, i), .6f); break;
                case Coast.Wetland: c = Color.Lerp(c, Marsh, .6f); break;
                case Coast.Ice: c = Sheet; break;
            }
            switch ((Surface)p.cover[i])
            {
                case Surface.Snow: return Snow;
                case Surface.Glacier: return Glacier;
                case Surface.IceSheet: return Sheet;
                case Surface.IceShelf: return ShelfIce;
                case Surface.SeaIce: case Surface.FrozenWater: return LakeIce;
                case Surface.Permafrost: return Color.Lerp(c, Frost, .4f);
                case Surface.Bedrock: return Color.Lerp(c, Bare(p, i), .85f);
            }
            return c;
        }

        /// <summary>Bare rock on steep ground, given metres of rise per metre. Snow holds on longer than soil.</summary>
        static Color Steep(Color c, WorldPlan p, int i, double rise)
        {
            bool white = p.cover[i] == (byte)Surface.Snow || p.cover[i] == (byte)Surface.Glacier || p.cover[i] == (byte)Surface.IceSheet;
            return Color.Lerp(c, Bare(p, i), white ? .7f * Smooth(.8, 1.5, rise) : .85f * Smooth(.55, 1.0, rise));
        }

        static Color Sea(WorldPlan p, int i, double depth)
        {
            var c = Color.Lerp(Color.Lerp(Shore, Tropic, Smooth(.6, .85, p.temperature[i] / 255.0)), Shelf, Smooth(0, 12, depth)); return Color.Lerp(c, Deep, Smooth(10, 64, depth));
        }

        static Color Water(double depth) => Color.Lerp(Fresh, FreshDeep, Smooth(0, 7, depth));

        /// <summary>How much of a sea cell is under ice, 0..1. <see cref="PlanetGround.Frozen"/> breaks the edge of the pack into floes; this is their share.</summary>
        public static float Iced(WorldPlan p, int i) => p.ice == null || !p.IsSea(i) ? 0 : p.cover != null && p.cover[i] == (byte)Surface.IceShelf ? 1 : Smooth(.14, .46, p.ice[i] / 255.0);

        static Color Ice(WorldPlan p, int i, double firm) => p.cover[i] == (byte)Surface.IceShelf ? ShelfIce : Color.Lerp(Slush, Pack, Smooth(0, .4, firm));

        // ------------------------------------------------------------------ a whole cell
        /// <summary>A cell without the river that may cross it.</summary>
        static Color Ground(WorldPlan p, int i)
        {
            if (p.IsSea(i)) { var sea = Sea(p, i, -p.Metres(i)); float ice = Floes(p, i); return ice > 0 ? Color.Lerp(sea, Ice(p, i, p.ice[i] / 255.0 - .25), ice) : sea; }
            if (p.IsLake(i)) return Fluid(p, i);
            double dx = p.Metres(p.Step(i, 1, 0)) - p.Metres(p.Step(i, -1, 0)), dz = p.Metres(p.Step(i, 0, 1)) - p.Metres(p.Step(i, 0, -1));
            return Steep(Land(p, i, p.region[i], p.Metres(i)), p, i, Math.Sqrt(dx * dx + dz * dz) / (2 * WorldPlan.Cell));
        }

        /// <summary>The same share as whole floes: open water and ice side by side instead of a haze, as the pack looks from above.</summary>
        internal static float Floes(WorldPlan p, int i)
        {
            float share = Iced(p, i); if (share <= 0 || share >= 1) return share; double s = p.Globe / 85;
            return Smooth(.42, .58, share + .8 * GenNoise.Fbm(GenNoise.Stream(p.Seed, Floe), p.dirX[i] * s, p.dirY[i] * s, p.dirZ[i] * s, 2));
        }

        /// <summary>The lake or river of a cell.</summary>
        internal static Color Fluid(WorldPlan p, int i) => p.cover[i] == (byte)Surface.FrozenWater || p.temperature[i] < Freezing ? LakeIce : Water((p.water[i] - p.height[i]) / (double)WorldPlan.Steps);

        /// <summary>How strongly a river shows in a picture of 16 m cells, 0 to 1: its share of the cell, but never so little that the line is lost.</summary>
        internal static float Stream(WorldPlan p, int i) => p.river[i] == 0 ? 0 : .4f + .6f * Math.Min(1, p.river[i] / (float)WorldPlan.Cell);

        /// <summary>The natural colour of a plan cell, without relief.</summary>
        public static Color Cell(WorldPlan p, int i) { var c = Ground(p, i); return p.river[i] == 0 || p.IsSea(i) ? c : Color.Lerp(c, Fluid(p, i), Stream(p, i)); }

        static readonly ConditionalWeakTable<WorldPlan, Color32[]> painted = new ConditionalWeakTable<WorldPlan, Color32[]>();

        /// <summary>All cells without their rivers, kept as long as the plan lives, since the preview redraws it whenever it is turned.</summary>
        internal static Color32[] Cells(WorldPlan p) => painted.GetValue(p, plan =>
        {
            var made = new Color32[plan.Cells]; GridTools.Rows(plan.Rows, CancellationToken.None, z => { for (int i = z * plan.N; i < (z + 1) * plan.N; i++) made[i] = Ground(plan, i); }); return made;
        });

        /// <summary>The biome map's colour: one plain colour for each kind of land, sea and ice.</summary>
        public static Color Legend(WorldPlan p, int i)
        {
            if (p.IsSea(i)) return Iced(p, i) >= .5f ? p.cover[i] == (byte)Surface.IceShelf ? ShelfIce : Pack : Color.Lerp(MarineRules.All[p.marine[i]].color, Ocean, .5f); // kelp and reefs must not read as land
            if (p.water[i] != WorldPlan.Dry) return p.IsLake(i) || p.river[i] >= 6 ? Fluid(p, i) : Fresh;
            return p.cover[i] == (byte)Surface.Glacier ? Glacier : p.cover[i] == (byte)Surface.IceSheet ? Sheet : Biomes.All[p.region[i]].color;
        }

        // ------------------------------------------------------------------ one place
        /// <summary>
        /// The natural colour of a place on the walked ground: <paramref name="bed"/> and <paramref name="water"/> as <see cref="PlanetGround.Height"/>
        /// gives them, and the ground's rise in metres per metre. The mean over a cell comes out close to <see cref="Cell"/>.
        /// Alpha is how much it shines as sea, for OrbitalSurface.shader: 1 open sea, .6 sea ice, 0 land and fresh water.
        /// </summary>
        public static Color Place(PlanetGround ground, double x, double z, double bed, double water, double rise)
        {
            var p = ground.Plan; int i = p.Index(x, z); bool fresh = water > bed;
            if (fresh || bed < 0 && double.IsNaN(water))
            {
                float firm = ground.Frozen(x, z, water); if (firm > 0) return fresh ? With(LakeIce, 0) : With(Ice(p, i, firm), .6f);
                return fresh ? With(Color.Lerp(Biomes.All[Biomes.Riverbed].color, Water(water - bed), Smooth(0, .8, water - bed)), 0) : With(Sea(p, i, -bed), 1);
            }
            double gx = x / WorldPlan.Cell - .5, gz = z / WorldPlan.Cell - .5; int ix = (int)Math.Floor(gx), iz = (int)Math.Floor(gz); float u = (float)(gx - ix), v = (float)(gz - iz), all = 0, most = 0; var c = Color.clear;
            for (int k = 0; k < 4; k++)
            {
                int j = p.At(ix + (k & 1), iz + (k >> 1)); if (p.IsSea(j)) continue; // the shore belongs to the land beside it
                float w = ((k & 1) == 0 ? 1 - u : u) * ((k >> 1) == 0 ? 1 - v : v); all += w; if (w > most) { most = w; i = j; }
                c += Land(p, j, p.region[j], p.Metres(j)) * w;
            }
            if (all > 0) c /= all; else c = Biomes.All[Biomes.Sand].color;
            // the wandering border that is painted underfoot; its sand counts only where the plan has a sandy shore
            byte paint = ground.Paint(x, z, bed, water);
            if (all > 0 && paint != p.region[i] && paint != Biomes.Riverbed && (paint != Biomes.Sand || p.coast[i] == (byte)Coast.Sand)) c = Color.Lerp(c, Land(p, i, paint, bed), .35f);
            return With(Steep(c, p, i, rise), 0);
        }

        static Color With(Color c, float alpha) { c.a = alpha; return c; }
    }
}

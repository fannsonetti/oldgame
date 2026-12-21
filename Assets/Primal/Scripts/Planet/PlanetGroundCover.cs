using System;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>Which biome and which ground textures show at a place.</summary>
    public sealed partial class PlanetGround
    {
        /// <summary>The biome underfoot, with wandering borders: an index into <see cref="Biomes.All"/>. Beds and sea floors are riverbed and sand.</summary>
        public byte Paint(double x, double z, double height, double water)
        {
            if (Plan.Settings.Overworld) return Ecology.Paint(x, z, height, water);
            if (!double.IsNaN(water) && height < water) return Biomes.Riverbed;
            var d = surface.Direction(x, z); double s = globe / 30, wander = 14;
            int k = Plan.Index(x + wander * GenNoise.Gradient(edge, d.x * s, d.y * s, d.z * s), z + wander * GenNoise.Gradient(edge + 1, d.x * s, d.y * s, d.z * s));
            byte r = Plan.region[k]; return r == WorldPlan.SeaRegion || height < 0 ? (byte)Biomes.Sand : r;
        }

        /// <summary>Weighs the biomes at one point of a tile's 4 m lattice for the terrain shader, as GroundMaker does for a bounded world. Points on an edge come out the same for both tiles.</summary>
        void Cover(Tile t, double x0, double z0, int i, int j)
        {
            double H(int a, int b) => a >= 0 && b >= 0 && a < Samples && b < Samples ? t.Heights[b * Samples + a] : (float)Height(x0 + a, z0 + b, out _);
            int at = j * WaterSamples + i, mi = i * 4, mj = j * 4; double h = t.Heights[mj * Samples + mi], x = x0 + mi, z = z0 + mj;
            if (z == 0 || z == surface.Half) x = Math.Min(x, surface.Period - x); // the fold: both tiles ask about the same copy
            int biome = Plan.Settings.Overworld ? 0 : Paint(x, z, h, t.Water[at]); double gx = (H(mi + 1, mj) - H(mi - 1, mj)) / 2, gz = (H(mi, mj + 1) - H(mi, mj - 1)) / 2, steep = Math.Atan(Math.Sqrt(gx * gx + gz * gz)) * 180 / Math.PI;
            if (Plan.Settings.Overworld) { Overworld(t, at, x, z, h, steep, Edits.Any ? Edits.Bare((int)x0 + mi, (int)z0 + mj) : 0); return; }
            double cliff = h > .5 && biome != Biomes.Riverbed ? GridTools.Smooth(36, 43, steep) : 0, sand = biome == Biomes.Swamp || biome == Biomes.Riverbed || biome == Biomes.Snow ? 0 : 1 - GridTools.Smooth(.7, 1.7, h);
            // worked ground shows its soil; where soil is the biome's own layer there is nothing to add
            double bare = biome == Biomes.DrySoil || biome == Biomes.Riverbed ? 0 : Edits.Bare((int)x0 + mi, (int)z0 + mj);
            void Add(int layer, double part) { var c = t.Control[layer / 4][at]; byte b = (byte)(part * 255 + .5); switch (layer % 4) { case 0: c.r += b; break; case 1: c.g += b; break; case 2: c.b += b; break; default: c.a += b; break; } t.Control[layer / 4][at] = c; }
            if (Habitats != null && h > 1.7 && biome != Biomes.Riverbed && biome != Biomes.Snow && biome != Biomes.Sand)
            {
                var cover = Habitats.Sample(x, z);
                bool green = biome == Biomes.Grassland || biome == Biomes.Woodland || biome == Biomes.AlpineMeadow ||
                    biome == Biomes.Taiga || biome == Biomes.Swamp || biome == Biomes.Rainforest;
                // Allocate from the remaining surface, keeping gameplay biome ids separate from visual layers.
                double gravel = Math.Max(.64 * cover.stone, .55 * GridTools.Smooth(18, 35, steep));
                double soil = .48 * cover.soil, mud = .53 * cover.bank;
                double moss = green ? .52 * Math.Max(cover.grove, cover.bank * cover.scrub) : 0;
                // Don't write the base channel twice. Two rounded partial weights can overflow a byte.
                if (biome == Biomes.MountainRock) gravel = 0;
                if (biome == Biomes.DrySoil) soil = 0;
                gravel *= 1 - bare; mud *= 1 - bare; soil += (1 - soil) * bare;
                if (biome == Biomes.Woodland) moss = 0;
                double left = 1 - cliff;
                Add(Biomes.Cliff, cliff);
                Add(Biomes.MountainRock, left * gravel); left *= 1 - gravel;
                Add(Biomes.Riverbed, left * mud); left *= 1 - mud;
                Add(Biomes.DrySoil, left * soil); left *= 1 - soil;
                Add(Biomes.Woodland, left * moss); left *= 1 - moss;
                Add(biome, left);
                return;
            }
            Add(Biomes.Cliff, cliff); double rest = 1 - cliff;
            if (bare > 0) { Add(Biomes.DrySoil, rest * bare); rest *= 1 - bare; }
            if (biome == Biomes.Sand) Add(biome, rest); else { Add(Biomes.Sand, rest * sand); Add(biome, rest * (1 - sand)); }
        }

        [ThreadStatic] static double[] part;
        /// <summary>The same for an overworld planet, whose biomes say what lies where. The bytes of a point add up to 255.</summary>
        void Overworld(Tile t, int at, double x, double z, double height, double steep, double bare)
        {
            part ??= new double[Biomes.Count]; Ecology.Cover(x, z, height, t.Water[at], steep, bare, part);
            int left = 255, most = 0; for (int k = 0; k < part.Length; k++) { left -= (int)(part[k] * 255); if (part[k] > part[most]) most = k; }
            for (int map = 0; map < t.Control.Length; map++)
            {
                byte B(int k) => k >= part.Length ? (byte)0 : (byte)((int)(part[k] * 255) + (k == most ? left : 0));
                t.Control[map][at] = new Color32(B(map * 4), B(map * 4 + 1), B(map * 4 + 2), B(map * 4 + 3));
            }
        }
    }
}

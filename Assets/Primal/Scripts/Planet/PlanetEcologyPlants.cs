using System;
using System.Collections.Generic;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>One thing that the scatter places: a point of its chunk, what stands there and how large. Turned and lifted onto the shown ground by WorldScatter.</summary>
    public struct Picked
    {
        /// <summary>The point's number in its chunk, 0..506, which its id is made of.</summary>
        public int slot;
        /// <summary>Place in the canonical chunk, 0..1.</summary>
        public float u, v;
        public PlantKind kind; public byte variant; public float scale, yaw;
    }

    /// <summary>
    /// What grows and lies on an overworld planet, 64 m chunk by chunk, from the tables of <see cref="BiomeProfiles"/>. The same on every machine:
    /// it reads only the plan and the ground as the seed made them. Safe on any thread.
    /// A chunk has three grids of 13 × 13 points: one for trees, stones and other large things, two for everything small. So at most 4.1 large
    /// and 8.2 small things stand on 100 m²; tables that ask for more get their mixture at that density.
    /// </summary>
    public sealed class PlantPicker
    {
        public const int Side = 64, Grid = 13, Points = Grid * Grid, Lattice = 16;
        /// <summary>Hundreds of m² for each point of a grid.</summary>
        const float Share = Side * Side / 100f / Points;
        const int Draw = 1470, Clumps = 1471;
        /// <summary>Metres of the kelp models at scale 1, so that none stands out of the sea.</summary>
        static readonly float[] kelp = { 3, 5, 8, 12 };

        readonly PlanetGround ground; readonly WorldPlan plan; readonly PlanetSurface surface; readonly double homeX, homeZ; readonly float lush; readonly int draw, clumps, around;
        readonly OutcropField outcrops;

        /// <summary><paramref name="vegetation"/> is the world's setting, in percent.</summary>
        public PlantPicker(PlanetGround ground, double homeX, double homeZ, float vegetation)
        {
            this.ground = ground; plan = ground.Plan; surface = plan.Surface; this.homeX = homeX; this.homeZ = homeZ; lush = vegetation / Plant.Usual; around = surface.Period / Side;
            draw = GenNoise.Stream(plan.Seed, Draw); clumps = GenNoise.Stream(plan.Seed, Clumps); outcrops = new OutcropField(ground);
        }

        // What a newcomer needs lies round the arrival whatever the biome gives: per 100 m², from 12 to 62 m, and trees from 45 to 110 m.
        static readonly Plant[] starters = { new Plant("Stick", 0, 0, .22f), new Plant("Flint", 0, 0, .22f), new Plant("Bush_Mound", 0, 0, .3f) { span = 24, clump = .6f }, new Plant("Berry_Red", 0, 0, .2f) { span = 24, clump = .5f } };
        static readonly Plant[] stones = { new Plant("Bedrock", 0, 0, .16f) { min = .25f, max = 1.8f, skew = 2.4f } };
        static readonly Plant[] grove = { new Plant("Oak+Beech", 0, 0, .1f) { min = .55f, max = .95f, apart = true, span = 60, clump = .5f }, new Plant("Birch", 0, 0, .3f) { min = .7f, max = 1.05f, span = 40, clump = .85f } };

        /// <summary>The ground of a canonical chunk every 4 m, rows from south to north. Grass and plants both read it.</summary>
        public Spot[] Land(int cx, int cz)
        {
            const int n = Lattice + 2; const double step = Side / (double)Lattice; var h = new double[n * n]; var w = new double[n * n]; double x0 = cx * (double)Side, z0 = cz * (double)Side; var land = new Spot[Lattice * Lattice]; var ecology = ground.Ecology;
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) h[j * n + i] = ground.Generated(x0 + (i - .5) * step, z0 + (j - .5) * step, out w[j * n + i], out _);
            for (int j = 1; j <= Lattice; j++)
                for (int i = 1; i <= Lattice; i++)
                {
                    int k = j * n + i; double gx = (h[k + 1] - h[k - 1]) / (2 * step), gz = (h[k + n] - h[k - n]) / (2 * step);
                    land[(j - 1) * Lattice + i - 1] = ecology.Look(x0 + (i - .5) * step, z0 + (j - .5) * step, h[k], w[k], WorldPlan.Degrees(Math.Sqrt(gx * gx + gz * gz)), new Spot());
                }
            return land;
        }

        /// <summary>The rocks of bedrock that breaks through in a chunk, see <see cref="OutcropField"/>.</summary>
        public void Outcrops(int cx, int cz, List<OutcropRock> into) => outcrops.Chunk(cx, cz, into);

        /// <summary>How many points there are for each that <see cref="Apart"/> picks: 1/9 inside, 1/6 along the sides and 1/4 in the corners.</summary>
        const float Fewer = Points / (121 / 9f + 44 / 6f + 1);
        /// <summary>Whether broad trees may stand on a point: where it draws higher than the up to eight points round it. An uneven spread, never two side by side.
        /// Chunks do not see each other, so across their border two can still be close.</summary>
        bool Apart(int point, int cell)
        {
            double mine = GenNoise.Unit(draw, point, 8); int a = cell % Grid, b = cell / Grid;
            for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) if ((i != 0 || j != 0) && a + i >= 0 && a + i < Grid && b + j >= 0 && b + j < Grid && GenNoise.Unit(draw, point + j * Grid + i, 8) >= mine) return false;
            return true;
        }

        /// <summary>Adds what stands in a canonical chunk, leaving free the landmark and the outcrops.</summary>
        public void Chunk(int cx, int cz, Spot[] land, PlanetHabitats.Site site, List<OutcropRock> rocks, List<Picked> into)
        {
            var chance = new List<(Plant plant, float share)>(48); double x0 = cx * (double)Side, z0 = cz * (double)Side;
            bool close = surface.Distance(x0 + Side / 2, z0 + Side / 2, homeX, homeZ) < 170;
            for (int slot = 0; slot < 3 * Points; slot++)
            {
                int point = (cz * around + cx) * 512 + slot, cell = slot % Points; bool large = slot < Points;
                float U(int k) => (float)GenNoise.Unit(draw, point, k);
                float u = (cell % Grid + .1f + .8f * U(0)) / Grid, v = (cell / Grid + .1f + .8f * U(1)) / Grid; double x = x0 + u * Side, z = z0 + v * Side;
                // The nearest place that was looked at, give or take, so that borders do not follow its squares.
                int i = Math.Max(0, Math.Min(Lattice - 1, (int)(u * Lattice + U(2) - .5f))), j = Math.Max(0, Math.Min(Lattice - 1, (int)(v * Lattice + U(3) - .5f))); var s = land[j * Lattice + i];
                float home = close ? (float)surface.Distance(x, z, homeX, homeZ) : 999; if (home < 12 || site.Contains((float)x, (float)z, large ? 2 : .5f)) continue;

                chance.Clear(); float all = 0; bool alone = large && Apart(point, cell);
                void Table(Plant[] table, bool shore, float times)
                {
                    foreach (var p in table) { if (p.Large != large || p.apart && !alone) continue; float d = times * Density(p, s, shore) * (large ? Share : Share / 2) * (p.apart ? Fewer : 1); if (home < 45 && p.Tree || home < 18 && p.kind == PlantKind.Rock) continue; if (d > 0) { chance.Add((p, d)); all += d; } }
                }
                if (s.metres < 0) Table(BiomeProfiles.Seabeds[s.marine].plants, true, 1); else Table(BiomeProfiles.All[s.biome].plants, false, 1);
                if (s.coast != Coast.None && s.metres > -.6f && s.metres < BiomeProfiles.Shores[(int)s.coast].reach + 1.5f) Table(BiomeProfiles.Shores[(int)s.coast].plants, true, 1);
                if (home < 62) { Table(starters, true, 1); Table(stones, true, 1); } else if (home < 110) Table(grove, true, 1 - s.canopy);
                float roll = U(4) * Math.Max(1, all); int found = 0; while (found < chance.Count && (roll -= chance[found].share) >= 0) found++; if (found == chance.Count) continue;
                var plant = chance[found].plant;

                // The table was read up to a few metres away. Here is the very place.
                double h = ground.Generated(x, z, out double water, out _), deep = h < 0 ? -h : h < water ? water - h : 0;
                if (plant.Marine) { if (h > -1.2) continue; }
                else if (deep > 0) { if (plant.kind == PlantKind.Rock ? h >= 0 : s.metres < 0 && plant.Find ? h > -1 : plant.shallows <= 0 || deep > (plant.kind == PlantKind.Lily ? 1.4 : .55)) continue; }
                else if (h < (plant.shallows > 0 ? .05 : plant.kind == PlantKind.Rock && s.coast != Coast.None && s.coast != Coast.Sand ? -1 : plant.Find ? .4 : .7) || !double.IsNaN(water) && plant.shallows <= 0 && h < water + .12) continue;
                if ((plant.kind == PlantKind.Stick || !plant.Find && plant.kind != PlantKind.Rock) && (s.biome == BiomeProfiles.Tundra || s.biome == BiomeProfiles.BorealForest || s.biome == BiomeProfiles.Alpine || s.biome == BiomeProfiles.Frozen))
                {
                    var ice = ground.FrozenGround(x, z, h, out float white); if (white > (s.biome == BiomeProfiles.Frozen ? .9f : .6f) && (ice == Surface.Snow || ice == Surface.Glacier || ice == Surface.IceSheet)) continue; // deadwood lies along the snow's edge only
                }
                if (large)
                {
                    double gx = ground.Generated(x + 1, z, out _, out _) - h, gz = ground.Generated(x, z + 1, out _, out _) - h; if (WorldPlan.Degrees(Math.Sqrt(gx * gx + gz * gz)) > plant.Limit) continue;
                }
                bool free = true; if (rocks != null) foreach (var r in rocks) { double dx = r.x - x, dz = r.z - z, reach = r.size * (r.slot >= 5 && r.slot < 8 ? 2.6 : 1.3) + (plant.Tree ? .8 : 0); if (dx * dx + dz * dz < reach * reach) { free = false; break; } }
                if (!free) continue;

                float size = U(5), pick = U(6); size = plant.skew == 1 ? size : Mathf.Pow(size, plant.skew);
                var item = new Picked { slot = slot, u = u, v = v, kind = plant.kind, scale = plant.min + (plant.max - plant.min) * size, yaw = 360 * U(7), variant = plant.slots[Math.Min(plant.slots.Length - 1, (int)(pick * plant.slots.Length))] };
                if (plant.Tree) item.scale *= (.5f + .5f * (home < 110 ? 1 : Math.Min(1, s.stand * 1.3f))) * (.86f + .14f * s.interior); // small at the treeline, and a little at the forest's edge
                if (plant.bedrock) item.variant = PlantModels.Boulder(s.rock, item.scale, pick);
                if (plant.kind == PlantKind.Stick || plant.kind == PlantKind.Flint || plant.kind == PlantKind.Bone) item.scale = 1;
                if (plant.kind == PlantKind.Kelp)
                {
                    // Seven of ten reach for the surface, the others stay in their shade at half the height and less. Some stands are younger than others.
                    double age = GenNoise.Gradient(clumps - 1, s.px / 45, s.py / 45, s.pz / 45), room = deep - .4, aim = room * (pick < .7f ? (.76 + .21 * GridTools.Smooth(-.25, .15, age)) * (1 + .03 * size) : pick < .88f ? .5 + .2 * size : .28 + .2 * size);
                    if (room < kelp[0] * plant.min) continue; int tall = kelp.Length - 1; while (tall > 0 && kelp[tall] * plant.min > aim) tall--;
                    item.variant = (byte)tall; item.scale = (float)Math.Min(plant.max, Math.Max(plant.min, aim / kelp[tall]));
                }
                into.Add(item);
            }
        }

        /// <summary>How many of a plant 100 m² of a place carry. On shores and sea floors only the open column counts.</summary>
        float Density(Plant p, Spot s, bool shore)
        {
            float d;
            if (s.metres >= 0 && s.depth > 0) d = p.shallows;
            else if (shore) d = s.metres < 0 && !p.Marine && !p.Find ? p.shallows : p.open;
            else { d = p.interior * s.interior + p.edge * s.edge + p.open * s.open; if (p.bank >= 0) d += (p.bank - d) * s.bank; }
            if (d <= 0) return 0;
            if (p.where != null) d *= Math.Max(0, p.where(s));
            if (p.clump > 0)
            {
                // Patches cover about a third of the ground, so there three times as many grow.
                int which = (int)p.kind * 16 + p.slots[0]; double n = GenNoise.Gradient(clumps + which * 131, s.px / p.span, s.py / p.span, s.pz / p.span); d *= 1 + p.clump * (2.9f * Spot.Ramp(.02f, .34f, (float)n) - 1);
            }
            float limit = p.Limit; d *= 1 - Spot.Ramp(limit - 9, limit, s.steep);
            if (!p.Find)
            {
                d *= lush; if (s.metres >= 0) { d *= (s.biome == BiomeProfiles.Frozen ? 1 : Math.Max(0, 1 - 2 * s.frozen)) * (1 - s.swept); if (p.Tree) d *= Math.Max(0, 1 - 2 * s.frost); }
                if (p.Tree && s.biome != BiomeProfiles.Desert && BiomeProfiles.Of(s.second) == BiomeProfiles.Desert) d *= Math.Max(0, 1 - 2 * s.blend); // woods thin out before the sand
                if (!shore && s.coast != Coast.None && s.biome != BiomeProfiles.Coastal) { var c = BiomeProfiles.Shores[(int)s.coast]; d *= p.Tree ? c.trees : c.low; }
            }
            return d;
        }

        /// <summary>Grass tufts per m² at a place, their height, and their colour.</summary>
        public float Grass(Spot s, out float height, out Color tint)
        {
            var b = BiomeProfiles.All[s.biome]; height = 1; tint = b.grassTint; if (s.metres < .9f || s.depth > 0 || s.frozen >= .5f || s.steep > 38 || s.coast == Coast.Ice) return 0;
            height = b.grassHeight * (.76f + .45f * s.scrub + .27f * s.bank);
            if (tint.a == 0)
            {
                tint = Color.Lerp(Biomes.All[s.paint].color, Biomes.All[s.second].color, .5f * Spot.Ramp(.1f, .5f, s.blend)); float grey = tint.grayscale;
                tint = Color.Lerp(new Color(grey, grey, grey), tint * new Color(1.06f, .98f, .86f), .8f); // the ground shader mutes the turf in the same way (PrimalGroundAlbedo)
            }
            tint = Color.Lerp(tint, Biomes.All[Biomes.Woodland].color, .4f * s.canopy * Spot.Ramp(.2f, .4f, s.moisture)); tint.a = 1;
            float d = b.grassInterior * s.interior + b.grassEdge * s.edge + b.grassOpen * s.open; if (b.grassWhere != null) d *= b.grassWhere(s);
            return d * lush * (1 - 2 * s.frozen) * (1 - s.swept) * (1 - .8f * s.stone) * (1 - .75f * s.soil) * (.55f + .75f * s.scrub + .25f * s.bloom) * (1 - Spot.Ramp(b.cliffFrom - 5, b.cliffFrom + 3, s.steep));
        }
    }
}

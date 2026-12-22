using System;
using Primal.WorldGen;
using static Primal.WorldGen.GridTools;

namespace Primal.Planet
{
    /// <summary>
    /// An overworld planet's living ground at one metre: the plan's 16 m biomes, trees and shores with wandering borders and fine patches.
    /// Paint, grass, plants and pictures all read it, so they agree. It depends on the canonical place alone. Safe on any thread.
    /// </summary>
    public sealed class PlanetEcology
    {
        // Feature streams, 1450 to 1499. Append only; PlantPicker holds 1470 and up.
        const int Warp = 1450, Ragged = 1453, Tuft = 1454, Stones = 1455, Bloom = 1456, Broad = 1457, Patch = 1458, Trees = 1459;
        readonly PlanetGround ground; readonly WorldPlan plan; readonly PlanetSurface surface; readonly PlanetHabitats habitats; readonly double globe; readonly int seed;
        [ThreadStatic] static Spot scratch;
        /// <summary>One for each thread, for a caller that forgets the last place at once.</summary>
        internal static Spot Scratch => scratch ??= new Spot();

        public PlanetEcology(PlanetGround ground) { this.ground = ground; plan = ground.Plan; surface = plan.Surface; habitats = ground.Habitats ?? new PlanetHabitats(plan); globe = plan.Globe; seed = plan.Seed; }

        double Noise(Spot s, int stream, double span) => GenNoise.Gradient(GenNoise.Stream(seed, stream), s.px / span, s.py / span, s.pz / span);

        /// <summary>Everything about a place. Height and water as <see cref="PlanetGround.Height"/> gives them, slope in degrees.</summary>
        public Spot Look(double x, double z, double height, double water, double steep, Spot s)
        {
            Name(x, z, height, water, s); s.steep = (float)steep;
            double tuft = Noise(s, Tuft, 19), fine = Noise(s, Trees, 34);
            double hard = s.rock == Rock.Sediment ? -.1 : s.rock == Rock.Sandstone ? .02 : .1; if (s.landform == Landform.Ridge || s.landform == Landform.Escarpment || s.landform == Landform.Ravine) hard += .14;
            s.bank = (float)(1 - Smooth(7, 38, habitats.Fresh(s.x, s.z) + 6 * tuft));
            s.stone = (float)(Smooth(.19, .56, Noise(s, Stones, 73) + .25 * tuft + hard + .3 * Smooth(12, 30, steep)) * (1 - .8 * s.bank));
            // Where it is damp and mild, soil and plants have long covered the rock on all but steep ground.
            s.stone *= (float)(1 - .8 * Smooth(.3, .48, s.moisture) * Smooth(.2, .32, s.temperature) * (1 - Smooth(15, 29, steep)));
            // Trees: whole forests and open land stay as they are, and the border between them frays.
            double c = s.canopy; c = Clamp01(c + 1.5 * c * (1 - c) * (.75 * fine + .3 * tuft)); s.canopy = (float)c;
            s.interior = (float)Smooth(.5, .8, c); s.open = (float)(1 - Smooth(.12, .35, c)); s.edge = Math.Max(0, 1 - s.interior - s.open);
            s.scrub = (float)(Smooth(.02, .45, tuft + .2 * c + .15 * s.bank) * (1 - .8 * s.stone)); s.soil = (float)(Smooth(.22, .54, -tuft + .18 * s.stone) * (1 - s.bank));
            s.bloom = (float)(Smooth(.12, .45, Noise(s, Bloom, 48) + .25 * tuft) * (1 - c) * (1 - s.stone));
            s.patch = (float)Clamp01(.5 + .85 * Noise(s, Patch, 26)); s.broad = (float)Clamp01(.5 + .85 * Noise(s, Broad, 130));
            s.stand = (float)BiomeProfiles.All[s.biome].Stand(s.temperature, s.moisture, s.metres);
            return s;
        }

        /// <summary>The part of <see cref="Look"/> that names the biome and paint: borders, shores and snow.</summary>
        internal void Name(double x, double z, double height, double water, Spot s)
        {
            var f = surface.Fold(x, z); x = f.x; z = f.z; if (z == 0 || z == surface.Half) x = Math.Min(x, surface.Period - x); // on the fold both copies ask about one of them
            var d = surface.Direction(x, z); s.x = x; s.z = z; s.px = d.x * globe; s.py = d.y * globe; s.pz = d.z * globe;
            s.metres = (float)height; s.depth = height < 0 ? (float)-height : height < water ? (float)(water - height) : 0;
            // The plan's cells are read at a place that wanders by up to a cell, and through a round weight: neither steps nor straight lines are left.
            double wx = x + 15 * Noise(s, Warp, 47) + 5 * Noise(s, Warp + 1, 13), wz = z + 15 * Noise(s, Warp + 2, 47) + 5 * Noise(s, Ragged, 13);
            double u = wx / WorldPlan.Cell - .5, v = wz / WorldPlan.Cell - .5; int cx = (int)Math.Floor(u + .5), cz = (int)Math.Floor(v + .5); u -= cx; v -= cz;
            Span<double> part = stackalloc double[Biomes.Count]; part.Clear(); double land = 0, canopy = 0, most = 0, wettest = 0, shore = 0; int near = plan.At(cx, cz), sea = near; Span<double> coast = stackalloc double[6]; coast.Clear(); double sum = 0, warm = 0, damp = 0, wet = 0;
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    int c = plan.At(cx + i, cz + j); double w = Round(i, u) * Round(j, v); sum += w; warm += w * plan.temperature[c]; damp += w * plan.moisture[c]; if (plan.IsSea(c)) { if (w > wettest) { wettest = w; sea = c; } continue; }
                    land += w; part[plan.region[c]] += w; canopy += w * plan.canopy[c]; wet += w * plan.wetness[c]; coast[plan.coast[c]] += w; shore += w * plan.ShoreMetres(c); if (w > most) { most = w; near = c; }
                }
            s.temperature = (float)(warm / sum / 255); s.moisture = (float)(damp / sum / 255); s.rock = (Rock)plan.rock[near]; s.landform = (Landform)plan.landform[near]; s.marine = WorldPlan.NoMarine; s.coast = Coast.None; s.canopy = s.wetness = s.blend = s.frozen = s.frost = s.swept = 0;
            if (land > 0) { s.canopy = (float)(canopy / land / 255); s.wetness = (float)(wet / land / 255); shore /= land; }
            if (height < 0)
            {
                s.marine = plan.marine != null && plan.marine[sea] != WorldPlan.NoMarine ? plan.marine[sea] : (byte)0; if (wettest > most) s.rock = (Rock)plan.rock[sea];
                for (int k = 1; k < 6; k++) if (coast[k] > coast[(int)s.coast] || s.coast == 0 && coast[k] > 0) s.coast = (Coast)k;
                int bed = BiomeProfiles.Seabeds[s.marine].layer; s.paint = s.second = bed == Skin.Bedrock ? BiomeProfiles.Bare(s.rock) : (byte)bed; s.biome = BiomeProfiles.Coastal; return;
            }
            int best = 0, next = -1; for (int k = 1; k < part.Length; k++) if (part[k] > part[best]) best = k;
            for (int k = 0; k < part.Length; k++) if (k != best && part[k] > 0 && (next < 0 || part[k] > part[next])) next = k;
            if (land <= 0) best = Biomes.Sand;
            s.paint = s.second = (byte)best; s.biome = BiomeProfiles.Of(s.paint); if (next >= 0) { s.second = (byte)next; s.blend = (float)(part[next] / (part[next] + part[best])); }
            if (shore < 40)
            {
                for (int k = 1; k < 6; k++) if (coast[k] > (s.coast == 0 ? .3 * land : coast[(int)s.coast])) s.coast = (Coast)k;
                if (s.coast == Coast.Sand && Reach(s) > .5) { s.biome = BiomeProfiles.Coastal; s.paint = s.second = Biomes.Sand; s.blend = 0; }
            }
            else if (shore >= 40) s.coast = Coast.None;
            if (s.biome == BiomeProfiles.Volcanic) s.rock = Rock.Basalt; // whatever lies under the lava
            var ice = ground.FrozenGround(x, z, height, out float amount); if (ice == Surface.Snow || ice == Surface.Glacier || ice == Surface.IceSheet) s.frozen = amount;
            if (s.biome == BiomeProfiles.Frozen && s.frozen < .5f) { s.paint = Biomes.Tundra; s.biome = BiomeProfiles.Tundra; } // bare ground between the snow
            else if (s.frozen >= .5f) { s.paint = Biomes.Snow; s.biome = BiomeProfiles.Frozen; }
            s.frost = ice == Surface.Permafrost ? amount : 0; s.swept = ice == Surface.Bedrock ? amount : 0;
        }
        /// <summary>The quadratic B-spline of a cell i away from the nearest, u from its centre.</summary>
        static double Round(int i, double u) => i == 0 ? .75 - u * u : .5 * (.5 + i * u) * (.5 + i * u);

        /// <summary>How fully the shore's own ground lies here, 0..1, by height, with a ragged upper edge.</summary>
        internal double Reach(Spot s)
        {
            double reach = BiomeProfiles.Shores[(int)s.coast].reach * (1 + .5 * Noise(s, Ragged, 29)); return 1 - Smooth(.75 * reach, 1.2 * reach, s.metres);
        }

        /// <summary>The paint underfoot: an index into <see cref="Biomes.All"/>.</summary>
        internal byte Paint(double x, double z, double height, double water)
        {
            if (!double.IsNaN(water) && height < water && height >= 0) return Biomes.Riverbed;
            var s = Scratch; Name(x, z, height, water, s); if (height < 0 || s.frozen >= .5f || s.biome == BiomeProfiles.Coastal || s.coast == Coast.None || Reach(s) <= .5) return s.paint;
            int layer = BiomeProfiles.Shores[(int)s.coast].layer; return layer == Skin.Bedrock ? BiomeProfiles.Bare(s.rock) : (byte)layer;
        }

        /// <summary>Weighs the ground textures at a place; the shares add up to 1. <paramref name="bare"/> is soil that players laid open.</summary>
        internal void Cover(double x, double z, double height, double water, double steep, double bare, double[] part)
        {
            Array.Clear(part, 0, part.Length); double left = 1;
            void Lay(int layer, double share, Rock rock) { share = left * Clamp01(share); part[layer == Skin.Bedrock ? BiomeProfiles.Bare(rock) : layer] += share; left -= share; }
            if (height >= 0 && height < water) { Lay(Biomes.Riverbed, 1, 0); return; }
            var s = Look(x, z, height, water, steep, Scratch); var b = BiomeProfiles.All[s.biome];
            if (height < 0)
            {
                Lay(Skin.Bedrock, Smooth(30, 42, steep), s.rock);
                if (s.coast != Coast.None) Lay(BiomeProfiles.Shores[(int)s.coast].layer, Smooth(-1.6, -.1, height + .5 * (s.patch - .5)), s.rock); // the beach runs on under the waves
                foreach (var skin in BiomeProfiles.Seabeds[s.marine].skins) Lay(skin.layer, skin.share * Clamp01(skin.where(s)), s.rock);
                Lay(s.paint, 1, s.rock); return;
            }
            if (s.biome == BiomeProfiles.Frozen) foreach (var skin in b.skins) Lay(skin.layer, skin.share * Clamp01(skin.where(s)), s.rock); // rock the wind keeps bare
            if (s.frozen > 0) Lay(Biomes.Snow, s.frozen * (1 - Smooth(44, 58, steep)), s.rock); // snow holds on longer than soil
            Lay(Skin.Bedrock, Smooth(b.cliffFrom, b.cliffTo, steep + 5 * (s.patch - .5)), s.rock); Lay(Biomes.DrySoil, bare, s.rock);
            Lay(Skin.Bedrock, .85 * s.swept, s.rock); if (s.biome != BiomeProfiles.Tundra) Lay(Biomes.Tundra, .7 * s.frost * (1 - s.scrub * .5), s.rock);
            if (s.coast != Coast.None) Lay(BiomeProfiles.Shores[(int)s.coast].layer, Reach(s) * (s.coast == Coast.Sand ? 1 : .55 + .45 * s.patch), s.rock);
            else if (height < 2.5) Lay(BiomeProfiles.Shores[0].layer, Reach(s) * (1 - Smooth(12, 30, plan.ShoreMetres(plan.Index(s.x, s.z)))), s.rock);
            double own = BiomeProfiles.Of(s.second) == s.biome ? 1 : 1 - Smooth(.3, .5, s.blend); foreach (var skin in b.skins) if (skin.layer != s.paint) Lay(skin.layer, own * skin.share * Clamp01(skin.where(s)), s.rock);
            Lay(s.second, .5 * Smooth(.15, .5, s.blend), s.rock); Lay(s.paint, 1, s.rock);
        }
    }

    public sealed partial class PlanetGround
    {
        PlanetEcology ecology;
        /// <summary>Overworld planets only; null on others.</summary>
        public PlanetEcology Ecology => !Plan.Settings.Overworld ? null : ecology ?? System.Threading.Interlocked.CompareExchange(ref ecology, new PlanetEcology(this), null) ?? ecology;
    }
}

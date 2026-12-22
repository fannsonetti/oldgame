using System; using System.Collections.Generic; using System.Linq;
using Primal; using Primal.Planet; using Primal.WorldGen; using UnityEngine;

static partial class Program
{
    /// <summary>Plants from above: the painted ground of span metres round a cell (the arrival without cell=), a disc for each tree as wide as its crown, dots for the rest.</summary>
    static int Plants()
    {
        var s = Settings(); int span = Int("span", 384), px = Int("px", 4); foreach (int seed in Seeds())
        {
            var p = WorldGenerator.Build(seed, s); var g = new PlanetGround(p); int cell = Int("cell", p.start); var c = p.Centre(cell); int cx = (int)(c.x / 64), cz = (int)(c.z / 64), chunks = span / 64, w = chunks * 64 * px; var image = new Color32[w * w];
            var home = p.Centre(p.start); var picker = new PlantPicker(g, home.x, home.z, s.vegetation); var count = new Dictionary<PlantKind, int>(); long ticks = 0; var items = new List<(float x, float z, Color32 colour, float r)>(); var part = new double[Biomes.Count];
            for (int j = 0; j < chunks; j++) for (int i = 0; i < chunks; i++)
            {
                int kx = cx + i - chunks / 2, kz = cz + j - chunks / 2; if (kx < 0 || kz < 0 || kx * 64 >= p.Surface.Period || kz * 64 >= p.Surface.Half) continue; // the picture stops at the plane's seam
                for (int b = 0; b < 64 * px; b++) for (int a = 0; a < 64 * px; a++)
                {
                    double x = kx * 64 + (a + .5) / px, z = kz * 64 + (b + .5) / px, h = g.Height(x, z, out double water), e = g.Height(x + 1, z, out _) - h, n = g.Height(x, z + 1, out _) - h;
                    Color col = Color.black; g.Ecology.Cover(x, z, h, water, Math.Atan(Math.Sqrt(e * e + n * n)) * 57.3, 0, part); for (int k = 0; k < part.Length; k++) col += Biomes.All[k].color * (float)part[k];
                    if (h < water || h < 0) col = Color.Lerp(col, new Color(.12f, .32f, .5f), .35f + .5f * (float)Math.Min(1, (h < 0 ? -h : water - h) / 12)); col *= (float)Math.Clamp(1 - (e - n) * .5, .5, 1.4); col.a = 1; image[(j * 64 * px + b) * w + i * 64 * px + a] = col;
                }
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); var rocks = new List<OutcropRock>(); picker.Outcrops(kx, kz, rocks); var found = new List<Picked>(); picker.Chunk(kx, kz, picker.Land(kx, kz), g.Habitats?.Landmark(kx, kz) ?? default, rocks, found); ticks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
                foreach (var r in rocks) items.Add(((float)(r.x - kx * 64) + i * 64, (float)(r.z - kz * 64) + j * 64, new Color32(60, 60, 70, 255), r.size * (r.slot >= 5 && r.slot < 8 ? 2.4f : 1.2f)));
                foreach (var f in found) { count[f.kind] = count.TryGetValue(f.kind, out int m) ? m + 1 : 1; var (colour, r) = Mark(f); items.Add(((i + f.u) * 64, (j + f.v) * 64, colour, r)); }
            }
            foreach (var (x, z, colour, r) in items.OrderBy(k => k.r))
                for (int b = (int)((z - r) * px); b <= (z + r) * px; b++) for (int a = (int)((x - r) * px); a <= (x + r) * px; a++)
                { float dx = (a + .5f) / px - x, dz = (b + .5f) / px - z, d = dx * dx + dz * dz; if (a < 0 || b < 0 || a >= w || b >= w || d > r * r) continue; image[b * w + a] = Color.Lerp(colour, Color.black, r > 1 && d > r * r * .75f ? .45f : 0); }
            string file = Out($"plants-s{seed}-c{cell}{Get("tag", "")}"); Png.Save(file, image, w, w);
            var tile = System.Diagnostics.Stopwatch.StartNew(); for (int k = 0; k < 8; k++) g.Build((cx / 2 + k % 4) % g.TilesAround, Math.Min(cz / 2 + k / 4, g.TilesAround / 2 - 1)); tile.Stop();
            Console.WriteLine($"{file}  {(p.IsSea(cell) ? "sea, " + MarineRules.All[p.marine[cell]].name : BiomeProfiles.All[BiomeProfiles.Of(p.region[cell])].name)}, {1000.0 * ticks / System.Diagnostics.Stopwatch.Frequency / (chunks * chunks):0.0} ms a chunk, tiles {tile.ElapsedMilliseconds / 8.0:0} ms; per hectare: " + string.Join(", ", count.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value / (span * span / 10000.0):0}")));
        }
        return 0;
    }

    static (Color32, float) Mark(Picked f)
    {
        switch (f.kind)
        {
            case PlantKind.Pine: return (new Color32(22, 62, 48, 255), PlantModels.Crown(f.kind, f.variant) / 2 * f.scale); case PlantKind.Broadleaf: return (f.variant < 3 ? new Color32(50, 105, 32, 255) : f.variant < 6 ? new Color32(130, 165, 60, 255) : f.variant < 8 ? new Color32(110, 150, 100, 255) : new Color32(150, 190, 40, 255), PlantModels.Crown(f.kind, f.variant) / 2 * f.scale);
            case PlantKind.Tall: return (new Color32(15, 85, 45, 255), PlantModels.Crown(f.kind, f.variant) / 2 * f.scale); case PlantKind.Acacia: return (new Color32(120, 130, 35, 255), 3 * f.scale); case PlantKind.Dead: return (new Color32(110, 90, 75, 255), 1.3f * f.scale);
            case PlantKind.Rock: return (new Color32(150, 150, 150, 255), Math.Max(.4f, 1.1f * f.scale)); case PlantKind.Bush: return (new Color32(75, 130, 50, 255), .8f); case PlantKind.Berry: return (new Color32(200, 40, 60, 255), .8f); case PlantKind.Cactus: return (new Color32(20, 140, 90, 255), .9f);
            case PlantKind.Stick: return (new Color32(120, 70, 30, 255), .45f); case PlantKind.Flint: return (new Color32(20, 20, 20, 255), .45f); case PlantKind.Flower: return (new Color32(250, 235, 120, 255), .4f); case PlantKind.Kelp: return (new Color32(110, 100, 20, 255), 1.3f);
            case PlantKind.Coral: case PlantKind.Sponge: case PlantKind.Anemone: return (new Color32(240, 120, 110, 255), .9f); default: return (new Color32(120, 190, 70, 255), .4f);
        }
    }
}

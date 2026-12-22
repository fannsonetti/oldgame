using System; using System.Collections.Generic; using System.Linq;
using Primal; using Primal.Planet; using Primal.WorldGen; using UnityEngine;

static partial class Program
{
    /// <summary>What the ground is made of: the mean of its texture weights and grass at each of cells=, or without them for each biome of the whole planet, with the bedrock under it.</summary>
    static int GroundAt()
    {
        var s = Settings(); foreach (int seed in Seeds())
        {
            var p = WorldGenerator.Build(seed, s); var g = new PlanetGround(p); var home = p.Centre(p.start); var picker = new PlantPicker(g, home.x, home.z, s.vegetation); var part = new double[Biomes.Count]; bool some = opt.ContainsKey("cells");
            var cells = some ? Get("cells", "").Split(',').Select(int.Parse).ToArray() : Enumerable.Range(0, p.Cells).Where(i => !p.IsSea(i) && p.water[i] == WorldPlan.Dry && i * 7919L % 7 == 0).ToArray();
            var sums = new SortedDictionary<string, Sum>();
            foreach (int i in cells)
            {
                var c = p.Centre(i); int side = some ? 4 : 1;
                for (int k = 0; k < side * side; k++)
                {
                    double x = c.x + (k % side - (side - 1) / 2.0) * 4, z = c.z + (k / side - (side - 1) / 2.0) * 4, h = g.Generated(x, z, out double water, out _), e = g.Generated(x + 1, z, out _, out _) - h, n = g.Generated(x, z + 1, out _, out _) - h, steep = WorldPlan.Degrees(Math.Sqrt(e * e + n * n));
                    g.Ecology.Cover(x, z, h, water, steep, 0, part); var spot = g.Ecology.Look(x, z, h, water, steep, new Spot());
                    string key = some ? $"{i} {p.Metres(i):0} m, {BiomeProfiles.All[spot.biome].name}, {(Landform)p.landform[i]}, coast {(Coast)p.coast[i]}, warm {spot.temperature:0.00} damp {spot.moisture:0.00}" : BiomeProfiles.All[BiomeProfiles.Of(p.region[i])].name;
                    if (!sums.TryGetValue(key, out var r)) sums[key] = r = new Sum(); for (int b = 0; b < part.Length; b++) r.parts[b] += part[b]; r.rock[p.rock[i]]++; r.grass += picker.Grass(spot, out _, out _); r.canopy += spot.canopy; r.steep += steep; r.n++;
                }
            }
            Console.WriteLine($"seed {seed}"); foreach (var (key, r) in sums) Console.WriteLine($"  {key}: slope {r.steep / r.n:0}, canopy {r.canopy / r.n:0.00}, grass {r.grass / r.n:0.00} | {string.Join(", ", Enumerable.Range(0, 6).Where(k => r.rock[k] * 50 > r.n).Select(k => $"{(Rock)k} {100 * r.rock[k] / r.n}%"))} | " + string.Join(", ", Enumerable.Range(0, Biomes.Count).Where(k => r.parts[k] / r.n > .03).OrderByDescending(k => r.parts[k]).Select(k => $"{Biomes.All[k].name} {100 * r.parts[k] / r.n:0}")));
        }
        return 0;
    }
    sealed class Sum { public readonly double[] parts = new double[Biomes.Count]; public readonly int[] rock = new int[6]; public double grass, canopy, steep; public int n; }
}

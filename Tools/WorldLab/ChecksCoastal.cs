using System; using System.Collections.Generic; using System.Linq; using Primal; using Primal.Planet; using Primal.WorldGen;

/// <summary>The sea floors: coral in warm water and kelp in cold, crowded shallows and a bare deep.</summary>
static class ChecksCoastal
{
    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        var home = p.Centre(p.start); var picker = new PlantPicker(g, home.x, home.z, Plant.Usual); int n = p.Surface.Period / 64, icy = 0, hot = 0; double shallow = 0, deep = 0; int inShallow = 0, inDeep = 0;
        for (int k = 0; k < 200; k++)
        {
            int x = (int)(GenNoise.Hash(13, k, 0) % (uint)n), z = (int)(GenNoise.Hash(13, k, 1) % (uint)(n / 2)); var land = picker.Land(x, z); shallow += land.Count(s => s.metres < -2 && s.metres > -10 && s.temperature > .16f); deep += land.Count(s => s.metres < -50);
            var found = new List<Picked>(); picker.Chunk(x, z, land, default, new List<OutcropRock>(), found);
            foreach (var f in found)
            {
                var s = land[Math.Min(15, (int)(f.v * 16)) * 16 + Math.Min(15, (int)(f.u * 16))]; if (s.metres > -10 && s.metres < -2 && s.temperature > .16f) inShallow++; else if (s.metres < -50) inDeep++;
                if (f.kind == PlantKind.Coral && s.temperature < .4f) icy++; if (f.kind == PlantKind.Kelp && s.temperature > .65f) hot++;
            }
        }
        say(icy == 0 && hot == 0, $"coral keeps to warm water and kelp to cold ({icy} and {hot} do not)");
        say(shallow < 500 || deep < 500 || inShallow / shallow > 8 * inDeep / deep, $"the shallows are full of life and the deep is bare ({inShallow / Math.Max(1, shallow) / .16:0.0} and {inDeep / Math.Max(1, deep) / .16:0.00} things on 100 m2)");
    }
}

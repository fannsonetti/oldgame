using System; using System.Collections.Generic; using System.Linq;
using Primal.Planet; using Primal.WorldGen;

/// <summary>What the land's shape must keep to: heights in range, honest landform names, ways through, and outcrops that stand in the ground.</summary>
static class ChecksTerrain
{
    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        if (p.rock == null) return; int land = 0, gentle = 0, level = 0, odd = 0, names = 0, plateau = 0, tilted = 0; double top = 0;
        double Up(int i) => Math.Max(0, p.Metres(i));
        double Steep(int i) { double x = Up(p.Step(i, 1, 0)) - Up(p.Step(i, -1, 0)), z = Up(p.Step(i, 0, 1)) - Up(p.Step(i, 0, -1)); return Math.Atan(Math.Sqrt(x * x + z * z) / 32) * 57.3; }
        for (int i = 0; i < p.Cells; i++)
        {
            if (p.IsSea(i) != (p.landform[i] == (byte)Landform.Sea)) names++; if (p.IsSea(i)) { if (p.Metres(i) < -115 || p.Metres(i) > -.5) odd++; continue; }
            land++; top = Math.Max(top, p.Metres(i)); double s = Steep(i); if (s < 12) gentle++; if (s < 6) level++; if (p.landform[i] == (byte)Landform.Plateau) { plateau++; if (s > 20) tilted++; }
        }
        // streams cut into plateaus after they were named, so a few steep cells are right
        say(odd == 0 && top < 500, $"heights stay in range ({odd} cells do not, highest {top:0} m)"); say(names == 0, $"only the sea is named sea ({names} cells)"); say(tilted * 100 <= plateau * 15, $"plateaus are flat ({tilted} of {plateau} are not)");
        say(p.Settings.roughness > 60 || p.Settings.mountains > 85 || gentle * 100 >= land * 38, $"there is room to build ({100 * gentle / Math.Max(1, land)}% under 12 degrees)");

        say(p.Settings.roughness > 60 || p.Settings.mountains > 85 || level * 100 >= land * 32, $"open country is broad and gentle ({100 * level / Math.Max(1, land)}% under 6 degrees)");

        // Walking cell to cell without a step of 35 degrees: most of the largest landmass must hang together.
        int[] mass = Join(p, (a, b, far) => true, out var sizes), walk = Join(p, (a, b, far) => Math.Abs(p.Metres(a) - p.Metres(b)) < .7 * far, out _);
        int big = sizes.IndexOf(sizes.Max()); var parts = Enumerable.Range(0, p.Cells).Where(i => mass[i] == big).GroupBy(i => walk[i]).Select(k => k.Count()).ToArray();
        say(parts.Max() * 100 >= parts.Sum() * 80, $"one can walk across the largest landmass ({100 * parts.Max() / parts.Sum()}% without a 35 degree step)");

        var field = new OutcropField(g); var rocks = new List<OutcropRock>(); var again = new List<OutcropRock>(); int bad = 0, many = 0, all = 0, across = p.N / 4, chunks = across * (p.Rows / 4), step = Math.Max(1, chunks / 700);
        for (int k = 0; k < chunks; k += step)
        {
            rocks.Clear(); again.Clear(); int cx = k % across, cz = k / across; field.Chunk(cx, cz, rocks); field.Chunk(cx, cz, again); all += rocks.Count; if (rocks.Count > OutcropField.Most || !rocks.SequenceEqual(again)) many++;
            foreach (var r in rocks)
            {
                double h = g.Height(r.x, r.z, out double w), reach = r.size * (r.slot >= 5 && r.slot < 8 ? 2.5 : 1.2) * .7, low = h; foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) low = Math.Min(low, g.Height(r.x + dx * reach, r.z + dz * reach, out _));
                if (h < 0 || !double.IsNaN(w) || r.x < cx * 64 || r.x >= cx * 64 + 64 || r.z < cz * 64 || r.z >= cz * 64 + 64 || h - r.sink - .35 * r.size > low + .25 || r.slot > 13) bad++;
            }
        }
        say(many == 0, $"outcrops are the same twice and never more than {OutcropField.Most} to a chunk"); say(bad == 0, $"outcrop rocks stand in the ground, on land, in their own chunk ({bad} of {all} do not)");
    }

    static int[] Join(WorldPlan p, Func<int, int, double, bool> open, out List<int> sizes)
    {
        var id = Enumerable.Repeat(-1, p.Cells).ToArray(); sizes = new List<int>(); var next = new Stack<int>();
        for (int s = 0; s < p.Cells; s++)
        {
            if (id[s] >= 0 || p.IsSea(s)) continue; int n = 0; id[s] = sizes.Count; next.Push(s);
            while (next.Count > 0) { int i = next.Pop(); n++; for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) { int j = p.Step(i, dx, dz); if (id[j] < 0 && !p.IsSea(j) && open(i, j, dx != 0 && dz != 0 ? 22.6 : 16)) { id[j] = sizes.Count; next.Push(j); } } }
            sizes.Add(n);
        }
        return id;
    }
}

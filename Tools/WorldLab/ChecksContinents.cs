using System; using System.Linq;
using Primal.Planet; using Primal.WorldGen;

/// <summary>Coherent land, open fold points, a usable lift and a climate in large regions. all=1 also prints the numbers.</summary>
static class ChecksContinents
{
    static readonly string[] Names = { "ice", "tundra", "boreal", "mild wet", "mild dry", "hot wet", "hot half-dry", "hot dry" };
    static int Climate(WorldPlan p, int i)
    {
        double t = p.temperature[i] / 255.0, m = p.moisture[i] / 255.0;
        return t < .11 ? 0 : t < .2 ? 1 : t < .35 ? 2 : t < .7 ? m > .5 ? 3 : 4 : m > .55 ? 5 : m > .28 ? 6 : 7;
    }

    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        // The arrival warms and wets its own surroundings, so the climate is judged as it was first made. The plan is put back at the end.
        var kept = (p.temperature, p.rain, p.moisture, p.water); ClimateFieldStage.Run(p, default); ClimateFieldStage.Dampen(p, default);
        int land = Enumerable.Range(0, p.Cells).Count(i => !p.IsSea(i)), n = p.Cells; double km = WorldPlan.Cell * WorldPlan.Cell / 1e6;
        GridTools.Groups(p, i => !p.IsSea(i), out var size); size.Sort(); size.Reverse(); int large = size.Count(s => s * 40 > land);
        double heart = 0, wrong = 0, deep = 0, jump = 0; var part = new int[Names.Length]; double tight = 0; int leaps = 0;
        for (int i = 0; i < n; i++)
        {
            heart = Math.Max(heart, p.lift[i]); deep = Math.Min(deep, p.lift[i]); if (p.lift[i] < 0 != p.IsSea(i)) wrong++; if (!p.IsSea(i)) part[Climate(p, i)]++;
            foreach (int j in new[] { p.Step(i, 1, 0), p.Step(i, 0, 1) }) { jump = Math.Max(jump, Math.Abs(p.lift[i] - p.lift[j]));   if (Math.Abs(p.rain[i] - p.rain[j]) > (p.N < 300 ? 48 : 30)) leaps++; }
        }
        // How much of the land lies in a joined climate region of a hundredth of the land or more.
        for (int k = 0; k < Names.Length; k++) { int c = k; GridTools.Groups(p, i => !p.IsSea(i) && Climate(p, i) == c, out var areas); tight += areas.Where(a => a * 100 >= land).Sum(); }
        double half = p.Surface.Half; bool open = true; for (int f = 0; f < 4; f++) for (int x = -4; x <= 4; x++) for (int z = -4; z <= 4; z++) open &= p.IsSea(p.Index((f & 1) * half + x * 16 + .5, (f >> 1) * half + z * 16 + .5));
        say(open, "open sea at the four fold points"); say(wrong == 0, $"lift is below zero at sea and nowhere else ({wrong} cells)");
        say(size[0] >= Math.Min(1000, n / 30), $"room to start: largest landmass {size[0] * km:0.00} km2");
        say(size.Count <= 24 + n / 8000 + (p.Settings.continentScale > 50 ? 26 : 0), $"land {100.0 * land / n:0}% in {size.Count} landmasses, {large} of them large ({string.Join("/", size.Take(5).Select(s => 100 * s / land))}%)");
        say(jump < 16 && heart > 2 && deep < -8, $"lift from {deep:0} to {heart:0}, steepest step {jump:0.0}"); say(leaps == 0, $"rain changes gradually ({leaps} leaps)");
        say(tight > .5 * land, $"climate in regions: {100 * tight / land:0}% of land; " + string.Join(", ", part.Select((c, k) => $"{Names[k]} {100 * c / land}%")));
        (p.temperature, p.rain, p.moisture, p.water) = kept;
    }
}

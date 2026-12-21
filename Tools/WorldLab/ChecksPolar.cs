using System; using Primal.Planet; using Primal.WorldGen;

/// <summary>Frozen surfaces: the plan, the water's ice and the ground at one metre tell the same story.</summary>
static class ChecksPolar
{
    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        int melted = 0, wrong = 0, sea = 0, seaOff = 0, fresh = 0, freshOff = 0, land = 0, landOff = 0, warm = 0; double far = 0;
        for (int i = 0; i < p.Cells; i++)
        {
            var c = (Surface)p.cover[i]; bool water = p.water[i] != WorldPlan.Dry, atSea = c == Surface.SeaIce || c == Surface.IceShelf;
            if (p.IsSea(i) ? !atSea && c != Surface.Ground : atSea || (c == Surface.FrozenWater) != (water && p.temperature[i] <= 52)) wrong++;
            if (p.IsSea(i) != p.lift[i] < 0) wrong++;
            if (!p.IsSea(i) && c != Surface.Ground && p.temperature[i] > 110) { warm++; var a = p.Centre(i); var b = p.Centre(p.start); far = Math.Max(far, p.Distance(a.x, a.z, b.x, b.z)); }
            if (i % 7 != 0) continue; var (x, z) = p.Centre(i); double h = g.Height(x, z, out double level);
            if (p.IsSea(i)) { if (h < 0) { sea++; if (g.Frozen(x, z, double.NaN) > 0 != atSea) { seaOff++; if (atSea) melted++; } } }
            else if (water && h < level) { fresh++; if (g.Frozen(x, z, level) > 0 != (c == Surface.FrozenWater)) freshOff++; }
            else if (!water && h >= 0) { land++; var s = g.FrozenGround(x, z, h, out float amount); if (amount < 0 || amount > 1 || (amount == 0) != (s == Surface.Ground)) wrong++; if (s != c) landOff++; }
        }
        say(wrong == 0, $"cover fits land, sea and water ({wrong} cells do not)"); say(warm == 0, $"nothing is frozen where it is mild ({warm} cells, up to {far:0} m from the start)");
        // borders wander on purpose, so a few cells near them may differ
        say(seaOff <= sea * .06, $"sea ice lies where the plan says ({seaOff} of {sea} differ, {melted} of them open)"); say(freshOff <= Math.Max(3, fresh * .1), $"fresh ice lies where the plan says ({freshOff} of {fresh} differ)");
        say(landOff <= land * .1, $"frozen ground lies where the plan says ({landOff} of {land} differ)");
    }
}

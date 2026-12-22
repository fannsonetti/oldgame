using System; using Primal; using Primal.Planet; using Primal.WorldGen;

/// <summary>Swamps lie where drainage puts them: level, soaked, neither cold nor a large part of the land.</summary>
static class ChecksSwamp
{
    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        int land = 0, swamp = 0, dry = 0, cold = 0, steep = 0; for (int i = 0; i < p.Cells; i++)
        {
            if (p.IsSea(i)) continue; land++; if (p.region[i] != Biomes.Swamp) continue;
            swamp++; if (p.wetness[i] < .5 * 255) dry++; if (p.temperature[i] < .25 * 255) cold++; if (p.Slope(i) > 15) steep++;
        }
        // Smoothing rounds a swamp off by a cell or two, so a few cells may break the rule: most on small planets, whose swamps are small.
        say(dry <= swamp * .15 && cold == 0 && steep <= swamp * .1 && swamp <= land * .1, $"swamps are wet, level lowland ({100.0 * swamp / Math.Max(1, land):0.0}% of land; of {swamp} cells {dry} dry, {cold} cold, {steep} steep)");
    }
}

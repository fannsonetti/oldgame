using System.Threading;

namespace Primal.WorldGen
{
    /// <summary>Continents, islands, bays and inland seas. Writes <see cref="WorldPlan.lift"/> and the distance to the coast.</summary>
    static class ContinentStage
    {
        public static void Run(WorldPlan p, CancellationToken cancel)
        {
            var field = PlanetLand.Continents(p, out var sea, cancel); double level = p.Settings.sea;
            for (int i = 0; i < field.Length; i++) { double v = field[i] - level; field[i] = sea[i] ? System.Math.Min(-.001, v) : System.Math.Max(0, v); }
            p.lift = field;
        }
    }
}

using System.Threading;

namespace Primal.WorldGen
{
    /// <summary>Turns a seed and settings into a <see cref="WorldPlan"/>. Uses no Unity objects, so it may run on any thread.</summary>
    public static class WorldGenerator
    {
        /// <summary>Saved with each world. Raise it whenever the same seed and settings would give different land.</summary>
        public const int Version = 1;

        public static WorldPlan Build(int seed, WorldSettings settings, CancellationToken cancel = default, BiomeRule[] rules = null)
        {
            settings = settings.Clamped(); rules = rules ?? BiomeRules.All;
            if (settings.mode == WorldMode.Planet)
            {
                var planet = Stages(seed, settings, rules, cancel); ClimateStage.Arrive(planet, rules, cancel);
                return planet;
            }
            // A square world must have a good place to arrive. When one seed's land cannot be repaired into one, the next stream is tried.
            WorldPlan best = null; int least = int.MaxValue;
            for (int attempt = 0; attempt < Attempts && least > 0; attempt++)
            {
                var plan = Stages(attempt == 0 ? seed : GenNoise.Stream(seed, 1000 + attempt), settings, rules, cancel);
                StartStage.Run(plan, rules, cancel); int faults = StartStage.Faults(plan).Count;
                if (faults < least) { least = faults; best = plan; }
            }
            latest = new Finished { seed = seed, settings = settings, plan = best };
            return best;
        }

        sealed class Finished { public int seed; public WorldSettings settings; public WorldPlan plan; }
        static volatile Finished latest;

        /// <summary>The last square world made, if it is this one; otherwise a new one.</summary>
        public static WorldPlan Make(int seed, WorldSettings settings, CancellationToken cancel = default) => Latest(seed, settings) ?? Build(seed, settings, cancel);

        static WorldPlan Latest(int seed, WorldSettings settings) { var l = latest; return l != null && l.seed == seed && settings.Clamped().Same(l.settings) ? l.plan : null; }

        const int Attempts = 8;

        static WorldPlan Stages(int seed, WorldSettings settings, BiomeRule[] rules, CancellationToken cancel)
        {
            var plan = new WorldPlan(seed, settings, cancel);
            LandStage.Run(plan, cancel);
            WaterStage.Run(plan, cancel);
            ClimateStage.Run(plan, rules, cancel);
            return plan;
        }
    }
}

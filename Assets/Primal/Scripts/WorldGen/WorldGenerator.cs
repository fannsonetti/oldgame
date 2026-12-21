using System.Threading;

namespace Primal.WorldGen
{
    /// <summary>Turns a seed and settings into a <see cref="WorldPlan"/>. Uses no Unity objects, so it may run on any thread.</summary>
    public static class WorldGenerator
    {
        /// <summary>Saved with each world. Raise it whenever the same seed and settings would give different land.</summary>
        public const int Version = 1;
        /// <summary>The version from which Procedural worlds are whole planets. It stands beside <see cref="Version"/> rather than replacing it, so
        /// that bounded worlds made earlier stay playable and are never opened as planets.</summary>
        public const int Planetary = 2;

        public static WorldPlan Build(int seed, WorldSettings settings, CancellationToken cancel = default, BiomeRule[] rules = null)
        {
            settings = settings.Clamped(); rules = rules ?? (settings.Hybrid ? BiomeRules.Planet : BiomeRules.All);
            if (settings.Round)
            {
                var planet = Stages(seed, settings, rules, cancel); if (!settings.Overworld) ClimateStage.Arrive(planet, rules, cancel);
                if (settings.Hybrid) latest = new Finished { seed = seed, settings = settings, plan = planet };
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

        /// <summary>The last square world or Procedural planet made, if it is this one; otherwise a new one.</summary>
        public static WorldPlan Make(int seed, WorldSettings settings, CancellationToken cancel = default) => Latest(seed, settings) ?? Build(seed, settings, cancel);

        static WorldPlan Latest(int seed, WorldSettings settings) { var l = latest; return l != null && l.seed == seed && settings.Clamped().Same(l.settings) ? l.plan : null; }

        const int Attempts = 8;

        static WorldPlan Stages(int seed, WorldSettings settings, BiomeRule[] rules, CancellationToken cancel)
        {
            var plan = new WorldPlan(seed, settings, cancel);
            if (settings.Overworld) { OverworldStages.Run(plan, rules, cancel); return plan; }
            if (settings.Hybrid) PlanetLand.Run(plan, cancel); else LandStage.Run(plan, cancel);
            WaterStage.Run(plan, cancel);
            ClimateStage.Run(plan, rules, cancel);
            if (settings.Hybrid) MarineStage.Run(plan, cancel);
            return plan;
        }
    }
}

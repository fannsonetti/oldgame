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
            var plan = new WorldPlan(seed, settings.Clamped(), cancel);
            LandStage.Run(plan, cancel);
            WaterStage.Run(plan, cancel);
            ClimateStage.Run(plan, rules ?? BiomeRules.All, cancel);
            return plan;
        }
    }
}

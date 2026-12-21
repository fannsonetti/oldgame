using System.Threading;

namespace Primal.WorldGen
{
    /// <summary>Biomes, coasts, the arrival and how closed the forest is.</summary>
    static class EcologyStage
    {
        public static void Run(WorldPlan p, BiomeRule[] rules, CancellationToken cancel)
        {
            p.region = new byte[p.Cells]; for (int i = 0; i < p.Cells; i++) if (p.IsSea(i)) p.region[i] = WorldPlan.SeaRegion;
            ClimateStage.Name(p, rules, cancel); ClimateStage.Arrive(p, rules, cancel);
        }

        public static void Grow(WorldPlan p, CancellationToken cancel) { }
    }
}

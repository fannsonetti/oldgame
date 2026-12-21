using System.Threading;

namespace Primal.WorldGen
{
    /// <summary>Drainage: streams, rivers, lakes and the wetness of the ground.</summary>
    static class HydrologyStage
    {
        public static void Run(WorldPlan p, CancellationToken cancel)
        {
            WaterStage.Run(p, cancel);
            var fresh = ClimateStage.Fresh(p); if (fresh == null) return;
            for (int i = 0; i < p.Cells; i++) p.wetness[i] = (byte)(255 / (1 + fresh[i] * GridTools.Unit * WorldPlan.Cell / 60));
        }
    }
}

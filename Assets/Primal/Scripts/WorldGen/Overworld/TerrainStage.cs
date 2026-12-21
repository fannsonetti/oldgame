using System.Threading;

namespace Primal.WorldGen
{
    /// <summary>Landforms and bedrock. Writes height, rock and landform from <see cref="WorldPlan.lift"/>.</summary>
    static class TerrainStage
    {
        public static void Run(WorldPlan p, CancellationToken cancel)
        {
            var sea = new bool[p.Cells]; for (int i = 0; i < sea.Length; i++) sea[i] = p.lift[i] < 0;
            PlanetLand.Heights(p, p.lift, sea, 0, cancel);
            for (int i = 0; i < p.Cells; i++) p.landform[i] = (byte)(sea[i] ? Landform.Sea : Landform.Plain);
        }
    }
}

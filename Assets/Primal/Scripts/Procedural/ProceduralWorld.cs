using System.Threading;
using System.Threading.Tasks;
using Primal.WorldGen;

namespace Primal.Procedural
{
    /// <summary>A world grown from a seed and the Create World sliders.</summary>
    public sealed class ProceduralWorld : World
    {
        public readonly GroundMaker Ground;
        ProceduralWorld(GroundMaker ground) { Ground = ground; }

        /// <summary>A plan's checksum, as saves and the host send it.</summary>
        public static string LandOf(WorldPlan plan) => plan.Checksum.ToString("x16");

        public override byte[] Regions => Ground.regions;
        public override GrasslandPlan Features => Ground.features;
        public override WaterGrid Water => Ground.water;
        public override bool IsDeveloped(int region) => region != WorldRegions.Sea;
        public override bool Generated => true;
        public override float Vegetation => Ground.Plan.Settings.vegetation / 100f;

        static Task<ProceduralWorld> making; static int madeSeed; static WorldSettings madeFor; static CancellationTokenSource stop;

        /// <summary>Starts making a world in the background, or returns the one under way. Only the latest is kept.</summary>
        public static Task<ProceduralWorld> Prepare(int seed, WorldSettings settings)
        {
            if (making != null && !making.IsFaulted && !making.IsCanceled && madeSeed == seed && settings.Same(madeFor)) return making;
            Forget(); madeSeed = seed; madeFor = settings.Copy(); stop = new CancellationTokenSource(); var token = stop.Token; var wanted = madeFor.Copy();
            return making = Task.Run(() => new ProceduralWorld(new GroundMaker(WorldGenerator.Make(seed, wanted, token), token)), token);
        }
        public static Task<ProceduralWorld> Prepare(SaveData save) => Prepare(SaveSystem.SeedToInt(save.seed), save.world);

        /// <summary>Lets a prepared world go once it is being played, or is no longer wanted.</summary>
        public static void Forget() { stop?.Cancel(); stop = null; making = null; madeFor = null; }
    }
}

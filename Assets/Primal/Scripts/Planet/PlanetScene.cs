using System.Collections.Generic;
using System.Threading.Tasks;
using Primal.Gameplay;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>
    /// Opens a planet in the gameplay scene before anything else wakes, as <see cref="Procedural.ProceduralScene"/> does for a bounded
    /// world. The ground around the start is built at once, the camp and the spawn points are set on it, and the player the session spawns
    /// becomes the one the planet streams around. When the origin moves under that player, the whole scene moves with it (see <see cref="OriginShift"/>).
    /// </summary>
    [DefaultExecutionOrder(-300)]
    public sealed class PlanetScene : MonoBehaviour
    {
        public GameplaySession session;
        public CampsiteEnvironment environment;
        public Transform[] spawnPoints;
        public Material groundMaterial, waterMaterial, objectMaterial;
        [Tooltip("The game's own look; see PlanetWorld.")] public Material terrainMaterial, seaMaterial, freshMaterial, iceMaterial;
        [Tooltip("Seconds the scene may wait for the ground around the start before it goes on without it.")] public float groundWait = 30;
        [Header("Orbital view (prototype, F9 flies)")] public OrbitalAltitude orbital = OrbitalAltitude.Default;
        [Header("Played straight from the editor, without a saved world")]
        public int seed = 1;
        [Range(WorldSettings.MinSize, WorldSettings.MaxSize)] public int sizeKm2 = 16;

        public PlanetWorld Planet { get; private set; }
        /// <summary>Milliseconds from waking to standing ground.</summary>
        public long Took { get; private set; }
        PlanetaryWorld entered; readonly List<Transform> carried = new List<Transform>();
        /// <summary>Other players' bodies the planet carries, by the session's slot.</summary>
        readonly Dictionary<int, PlanetPlayer> others = new Dictionary<int, PlanetPlayer>();

        // ------------------------------------------------------------------ made while the menu fades
        static Task<WorldPlan> making; static SaveData madeFor;

        internal static void ReusePreview(SaveData save, WorldPlan plan)
        {
            madeFor = save;
            making = Task.FromResult(plan);
        }

        /// <summary>Starts making a saved planet in the background, or returns the one under way for the same save.</summary>
        public static Task<WorldPlan> Prepare(SaveData save)
        {
            if (making != null && madeFor == save && !making.IsFaulted) return making;
            madeFor = save; int seed = SaveSystem.SeedToInt(save.seed); var settings = save.world.Copy();
            return making = Task.Run(() => WorldGenerator.Build(seed, settings));
        }

        /// <summary>A plan's checksum, as saves keep it.</summary>
        public static string LandOf(WorldPlan plan) => plan.Checksum.ToString("x16");

        // ------------------------------------------------------------------ opening
        void Awake()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew(); var save = SaveSystem.Current; bool saved = save != null && save.IsPlanet;
            WorldPlan plan;
            if (saved) plan = Prepare(save).Result; // the menu has usually made it already, and checked its land
            else
            {
                var settings = WorldSettings.ProceduralPlanet(); settings.sizeKm2 = sizeKm2;
#if UNITY_EDITOR
                PlanetViewTrial.Choose(ref seed, ref settings);
#endif
                plan = WorldGenerator.Build(seed, settings);
            }
            making = null; madeFor = null;
            if (saved && string.IsNullOrEmpty(save.land)) save.land = LandOf(plan);

            Planet = new GameObject("Planet").AddComponent<PlanetWorld>();
            Planet.groundMaterial = groundMaterial; Planet.waterMaterial = waterMaterial; Planet.objectMaterial = objectMaterial;
            Planet.terrainMaterial = terrainMaterial; Planet.seaMaterial = seaMaterial; Planet.freshMaterial = freshMaterial; Planet.iceMaterial = iceMaterial; Planet.Open(plan);
            if (saved) Planet.RestoreGround(save.planet); // before any of it is built
            entered = new PlanetaryWorld(Planet); World.Enter(entered);
            // with a party the game shares the world (SharedWorld); the leader decides about it
            var net = NetworkLobbyService.Instance; if (net && net.Party != null) { Planet.Shared = true; Planet.Authority = net.IsLeader; }
            Planet.KeepsRegion = true; // the whole scene lives in the one frame
            Planet.StandIns = false; // the game's scatter grows the real plants (WorldScatter on a planet)

            var start = plan.Centre(plan.start); var region = Planet.Prepare(start.x, start.z, groundWait);
            var home = region.Frame.Local(new Place { x = start.x, z = start.z }, region.Frame.Bay, out _);
            if (saved) PlanetRecords.Restore(save, entered, home); // before the session spawns them
            // the camp grows its clearing on the planet's ground (see CampsiteEnvironment.OnWorld); a planet has its own horizon
            environment.seed = GenNoise.Stream(plan.Seed, 7000) & 0x7FFFFFF; environment.distantRidges = false;
            var by = new Vector3(home.x - environment.transform.position.x, 0, home.z - environment.transform.position.z);
            environment.transform.position = OnGround(environment.transform.position + by, 0);
            foreach (var point in spawnPoints) if (point) point.position = OnGround(point.position + by, .1f);
            Physics.SyncTransforms();

            Planet.gameObject.AddComponent<OrbitalView>().Open(Planet, orbital, session.clock);
            Planet.Shifted += Moved; Took = clock.ElapsedMilliseconds;
            Debug.Log($"[Primal] Planet ready: seed {plan.Seed}, {plan.Settings.sizeKm2} km2, {plan.Surface.Period} m around, checksum {plan.Checksum:x16}, {Took} ms in the scene, ground {(region.Solid(home) ? "built" : "still missing")} at the start.");
        }

        Vector3 OnGround(Vector3 at, float above) { if (entered.GroundAt(at.x, at.z, out float y)) at.y = y + above; return at; }

        /// <summary>The session spawns its player after this scene wakes; that body is the one the planet follows.</summary>
        void Update()
        {
            if (!session) return;
            if (Planet.Local == null)
            {
                foreach (var motor in session.Players.Values)
                {
                    var input = motor ? motor.GetComponent<LocalPlayerInput>() : null; if (!input || !input.isLocalPlayer) continue;
                    Planet.Adopt("local", motor); break;
                }
                if (Planet.Local == null) return;
            }
            if (!Planet.Shared) return;
            // other players come and go with the party
            foreach (var pair in session.Players)
            {
                if (!pair.Value || pair.Value.transform == Planet.Local.Body) continue;
                if (others.TryGetValue(pair.Key, out var known) && known.Body == pair.Value.transform) continue;
                if (known != null) Planet.Forget(known);
                var added = Planet.AddBody("slot " + pair.Key, pair.Value); if (added != null) others[pair.Key] = added;
            }
            List<int> gone = null;
            foreach (var pair in others) if (!pair.Value.Body || !session.Players.TryGetValue(pair.Key, out var m) || !m || m.transform != pair.Value.Body) (gone ??= new List<int>()).Add(pair.Key);
            if (gone != null) foreach (int slot in gone) { Planet.Forget(others[slot]); others.Remove(slot); }
        }

        /// <summary>The origin moved under the player. The planet has moved its ground and carried its players; everything else follows.</summary>
        void Moved(PlanetRegion region, Vector3 by)
        {
            if (Planet.Local == null || region != Planet.Local.Region) return;
            carried.Clear(); foreach (var p in Planet.Players) if (p.Body && p.Region == region) carried.Add(p.Body.root);
            OriginShift.Apply(by, carried, Planet.transform.root);
            if (session) session.RecordsMoved(by);
        }

        void OnDestroy() { if (Planet) Planet.Shifted -= Moved; if (World.Current == entered) World.Enter(null); }
    }
}

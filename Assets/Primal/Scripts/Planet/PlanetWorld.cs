using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Primal.Gameplay;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>A player on the planet. Where they are is <see cref="Place"/>; the body shows it in one region of Unity space.</summary>
    public sealed class PlanetPlayer
    {
        public string Id; public bool Local; public Place Place;
        /// <summary>Metres a second on the canonical ground.</summary>
        public Vector3 Velocity;
        public PlanetRegion Region; public Transform Body; public PlayerMotor Motor;
        /// <summary>Unscaled time of the latest word from a remote player.</summary>
        public float Heard; public bool Fresh = true;
        internal PlanetRegion next;
        public Vector3 At => Body.position;
    }

    public enum ThingKind { Block, Ball, Walker }

    /// <summary>Something that stays in the world: a placed block, a ball that rolls, an animal's stand-in. Known by id and canonical place; its view comes and goes.</summary>
    public sealed class Thing
    {
        public int Id; public ThingKind Kind; public Place Place; public Vector3 Velocity; public GameObject View; public PlanetRegion Region; public Rigidbody Body; public float Heard; internal float turnAt;
    }

    [Serializable] public sealed class PlanetState
    {
        [Serializable] public struct Item { public int id, kind; public double x, z; public float y, yaw; }
        [Serializable] public struct Person { public string id; public double x, z; public float y, yaw; }
        public List<int> gone = new List<int>(); public List<Item> things = new List<Item>(); public List<Person> people = new List<Person>(); public int nextThing = 1;
        /// <summary>The game's own records (buildings, food, timber, loose stacks, animals, farm plots) carry canonical places: see <see cref="PlanetRecords"/>.</summary>
        public bool placed;
        /// <summary>The canonical tiles whose animals have been stocked once; after that they only refill (see AnimalField's planet part).</summary>
        public List<int> animalTiles = new List<int>();
        /// <summary>What players made of the ground: heights moved (PlanetEdits) and rock dug out (PlanetMines), each a record a changed tile.</summary>
        public List<GroundRecord> ground = new List<GroundRecord>(), mines = new List<GroundRecord>();
    }

    /// <summary>
    /// A planet in Unity: its regions of streamed ground, its players and its things. Everything is kept by canonical place, so where
    /// a region's origin lies, or which copy of the ground it shows, never matters to another machine or to a save.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public sealed partial class PlanetWorld : MonoBehaviour
    {
        public const int TreesPerTile = 8;
        /// <summary>Metres from its bay at which a region moves its origin back under its players, and metres within which things have a view.</summary>
        public const float Drift = 1024, Sight = 190;
        const float BaySpacing = 8192;
        public Material groundMaterial, waterMaterial, objectMaterial; public GameObject playerPrefab;
        /// <summary>The game's own look: its terrain shader, sea, fresh water and ice. Without them tiles and water use the plain materials above, and nothing freezes.</summary>
        public Material terrainMaterial, seaMaterial, freshMaterial, iceMaterial;
        /// <summary>Whether ice is shown, and its colour; background work may read these.</summary>
        internal bool Freezes; internal Color IceColour;

        public WorldPlan Plan { get; private set; }
        public PlanetGround Ground { get; private set; }
        public PlanetTiles Tiles { get; private set; }
        public PlanetSurface Surface => Plan.Surface;
        /// <summary>True on the host: it simulates things and decides about changes.</summary>
        public bool Authority = true;
        /// <summary>
        /// The game's shared world, not the prototype's: every machine keeps one region round its own player, the game moves other players'
        /// bodies itself (SharedWorld), and the host streams ground round all of them so that what it simulates near a guest has ground under it.
        /// </summary>
        public bool Shared;
        /// <summary>
        /// Set by the game's scene, where everything lives in the local player's one frame: a move elsewhere (<see cref="Send"/>) keeps the region,
        /// goes to the nearest copy of the place and recentres by an ordinary origin move, which carries the whole scene along (see Shifted).
        /// </summary>
        public bool KeepsRegion;
        /// <summary>The prototype's stand-in trees on each tile. Off in the game's scene, whose scatter grows the real ones.</summary>
        public bool StandIns = true;
        public readonly List<PlanetRegion> Regions = new List<PlanetRegion>(); public readonly List<PlanetPlayer> Players = new List<PlanetPlayer>();
        public readonly Dictionary<int, Thing> Things = new Dictionary<int, Thing>();
        public PlanetPlayer Local { get; private set; }
        public GameObject TreeModel { get; private set; }
        /// <summary>A region moved its origin: everything in it that the world does not know of must move too.</summary>
        public event Action<PlanetRegion, Vector3> Shifted;
        public event Action<int> Felled; public event Action<Thing> Placed;
        /// <summary>How far other players are shown.</summary>
        public const float ShownWithin = 700;
        /// <summary>Players in one region may be this far apart before they part, and must be as close as <see cref="Meet"/> to share one again.</summary>
        public float Part { get; private set; }
        public float Meet { get; private set; }
        public int Shifts { get; private set; } public int Merges { get; private set; } public int Splits { get; private set; }
        /// <summary>Patches still missing around players after the last frame.</summary>
        public int Missing { get; private set; }
        readonly HashSet<int> gone = new HashSet<int>(); readonly Dictionary<string, Place> absent = new Dictionary<string, Place>(); readonly List<Vector3> points = new List<Vector3>(); int nextThing = 1; float regroupAt, viewsAt; Material[] looks;
        public int PatchBudget = 2;

        // ------------------------------------------------------------------ the sea
        public SeaWaves Waves { get; private set; }
        /// <summary>The tide, set each frame from the sky the planet turns under (OrbitalView); without one the sea keeps its mean.</summary>
        public Tides Tides { get; private set; }
        /// <summary>Seconds on the sea's clock, which a guest sets by the host's so that waves agree.</summary>
        public double SeaTime => Time.unscaledTimeAsDouble + seaAhead;
        double seaAhead; PlanetSea sea;
        public void SetSeaTime(double hosts) { double off = hosts - SeaTime; seaAhead += Math.Abs(off) > 1 ? off : off * .2; }

        /// <summary>The region a local point belongs to, or null.</summary>
        public PlanetRegion RegionAt(Vector3 local) => Regions.Find(r => Flat(local - r.Frame.Bay) < BaySpacing / 2);

        /// <summary>World height of the sea at a local point, waves included. Anything that swims or floats asks here.</summary>
        public float SeaAt(Vector3 local)
        {
            var region = RegionAt(local); if (region == null) return (float)WorldPlan.SeaLevel; var p = region.Frame.Plane(local);
            return (float)WorldPlan.SeaLevel + Tides.At(p.x, p.z) + Waves.Height(SeaWaves.Solid(Surface, p.x, p.z), WaveStrength(p.x, p.z, Ground.Height(p.x, p.z, out _), out _), SeaTime);
        }

        /// <summary>How high waves stand at a place: less in shallows, none under ice. <paramref name="ice"/> is <see cref="PlanetGround.Frozen"/> there.</summary>
        internal float WaveStrength(double x, double z, double height, out float ice)
        {
            ice = -1; float s = SeaWaves.Strength(-height); if (s <= 0 || !Freezes) return s;
            ice = Ground.Frozen(x, z, double.NaN); return s * Mathf.Clamp01(-ice * 5);
        }

        /// <summary>A tile of ground has come into a region.</summary>
        internal void Grounded(PlanetRegion region, PlanetRegion.Patch patch) { if (sea) sea.Write(region, patch); }

        void OnDestroy() => PlanetSea.Unbind();

        /// <summary>Host: loose bodies float.</summary>
        void FixedUpdate()
        {
            if (Plan == null || !Authority) return;
            foreach (var t in Things.Values)
            {
                if (!t.Body || t.Body.isKinematic) continue; var at = t.Body.position; if (at.y > WorldPlan.SeaLevel + 2 + Tides.High) continue;
                float under = Mathf.Clamp01(SeaAt(at) - at.y + .5f); if (under > 0) t.Body.AddForce((-Physics.gravity * 1.6f - t.Body.velocity * 1.5f) * under, ForceMode.Acceleration);
            }
        }

        // ------------------------------------------------------------------ opening
        public void Open(WorldPlan plan)
        {
            Freezes = iceMaterial; if (Freezes) IceColour = iceMaterial.color;
            Plan = plan; Ground = new PlanetGround(plan); Tiles = new PlanetTiles(Ground); OpenMines(); Waves = new SeaWaves(plan.Seed); Tides = new Tides(plan);
            // Five players in a row must not be able to close a ring round the planet, or one copy of the ground could not hold them all.
            Part = Mathf.Min(760, plan.Surface.Period / 5f - 8); Meet = Part * .74f;
            Material Look(float r, float g, float b) => new Material(objectMaterial) { color = new Color(r, g, b) };
            looks = new[] { Look(.75f, .6f, .35f), Look(.85f, .25f, .2f), Look(.45f, .3f, .2f), Look(.35f, .25f, .15f), Look(.18f, .36f, .15f), Look(.2f, .35f, .75f) };
            TreeModel = new GameObject("Tree"); TreeModel.transform.SetParent(transform, false); TreeModel.SetActive(false);
            Part3(PrimitiveType.Cylinder, TreeModel.transform, new Vector3(0, 2, 0), new Vector3(.5f, 2, .5f), looks[3], true); Part3(PrimitiveType.Sphere, TreeModel.transform, new Vector3(0, 5, 0), new Vector3(3.4f, 4, 3.4f), looks[4], false);
        }

        static GameObject Part3(PrimitiveType type, Transform parent, Vector3 at, Vector3 size, Material look, bool solid)
        {
            var go = GameObject.CreatePrimitive(type); go.transform.SetParent(parent, false); go.transform.localPosition = at; go.transform.localScale = size; go.GetComponent<Renderer>().sharedMaterial = look; if (!solid) DestroyImmediate(go.GetComponent<Collider>()); return go;
        }

        internal Color32 Colour(byte paint, int salt) { var c = Biomes.All[paint].color * (.92f + .12f * (float)GenNoise.Unit(5, salt, paint)); c.a = 1; return c; }

        static Color32 Solid(Color c) { c.a = 1; return c; }

        PlanetRegion NewRegion(double x, double z)
        {
            for (int k = 0; ; k++)
            {
                int i = k % 3, j = k / 3; var bay = new Vector3(i == 2 ? -BaySpacing : i * BaySpacing, 0, j == 2 ? -BaySpacing : j * BaySpacing); if (Regions.Exists(r => r.Frame.Bay == bay)) continue;
                var region = new GameObject("Region " + k).AddComponent<PlanetRegion>(); region.transform.SetParent(transform, false); var frame = new PlanetFrame(Surface, bay); frame.Centre(x, z); region.Open(this, frame); Regions.Add(region); return region;
            }
        }

        // ------------------------------------------------------------------ players
        /// <summary>Ground height in Unity metres at a canonical place.</summary>
        public float HeightAt(double x, double z) => (float)(Ground.Height(x, z, out double water) + WorldPlan.SeaLevel);

        /// <summary>Adds a player. A local one has the game's own movement; it waits until there is ground to stand on.</summary>
        public PlanetPlayer Add(string id, bool local, Place at)
        {
            var p = new PlanetPlayer { Id = id, Local = local, Place = at, Heard = Time.unscaledTime };
            if (local || Local == null || Authority) p.Region = local || Regions.Count == 0 || Authority ? NewRegion(at.x, at.z) : Local.Region; else p.Region = Local.Region;
            if (!Authority && !local) { if (p.Region != Local.Region) { Regions.Remove(p.Region); p.Region.Close(); p.Region = Local.Region; } }
            var pos = p.Region.Frame.Local(at, Local != null && p.Region == Local.Region ? Local.At : p.Region.Frame.Bay, out float yaw); GameObject go;
            if (local)
            {
                go = Instantiate(playerPrefab); var input = go.GetComponent<LocalPlayerInput>(); if (input) { input.isLocalPlayer = false; input.enabled = false; }
                go.GetComponent<AnatomicalHealth>().hasStateAuthority = true; p.Motor = go.GetComponent<PlayerMotor>(); p.Motor.Teleport(pos, Quaternion.Euler(0, yaw, 0)); p.Motor.controlsReady = false; Local = p;
            }
            else { go = new GameObject(); var c = go.AddComponent<CapsuleCollider>(); c.height = 1.8f; c.radius = .3f; c.center = Vector3.up * .9f; go.layer = 2; go.AddComponent<Rigidbody>().isKinematic = true; go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0)); }
            go.name = "Player " + id; Part3(PrimitiveType.Capsule, go.transform, Vector3.up * .9f, new Vector3(.6f, .9f, .6f), looks[local ? 5 : 2], false); Part3(PrimitiveType.Cube, go.transform, new Vector3(0, 1.5f, .3f), new Vector3(.2f, .15f, .3f), looks[0], false);
            p.Body = go.transform; Players.Add(p); Draw(); return p;
        }

        /// <summary>Makes a body the game has spawned already this machine's player, in the region it stands in. Its own input moves it.</summary>
        public PlanetPlayer Adopt(string id, PlayerMotor motor)
        {
            var at = motor.transform.position; var region = RegionAt(at) ?? (Regions.Count > 0 ? Regions[0] : NewRegion(0, 0));
            var p = new PlanetPlayer { Id = id, Local = true, Region = region, Body = motor.transform, Motor = motor, Heard = Time.unscaledTime, Place = region.Frame.Canonical(at, motor.transform.eulerAngles.y) };
            Local = p; Players.Add(p); Draw(); return p;
        }

        /// <summary>
        /// Opens a region round a canonical place and builds the ground there before returning, for a scene that sets things on it as it
        /// loads. Gives up after <paramref name="seconds"/>; streaming then goes on as usual once a player stands there.
        /// </summary>
        public PlanetRegion Prepare(double x, double z, float seconds)
        {
            var region = NewRegion(x, z); var around = new List<Vector3> { region.Frame.Local(new Place { x = x, z = z }, region.Frame.Bay, out _) };
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (region.Stream(around, 64) > 0 && clock.Elapsed.TotalSeconds < seconds) System.Threading.Thread.Sleep(2);
            Draw(); return region;
        }

        /// <summary>Shared worlds: another player's body, which the game moves. It is carried with the region's origin, and the host streams ground round it.</summary>
        public PlanetPlayer AddBody(string id, PlayerMotor motor)
        {
            var region = Local != null ? Local.Region : Regions.Count > 0 ? Regions[0] : null; if (region == null) return null;
            var p = new PlanetPlayer { Id = id, Local = false, Region = region, Body = motor.transform, Motor = motor, Heard = Time.unscaledTime, Place = region.Frame.Canonical(motor.transform.position, 0) };
            Players.Add(p); return p;
        }
        /// <summary>Shared worlds: forgets another player's body without touching it; the game removes it.</summary>
        public void Forget(PlanetPlayer p) { if (p != null && !p.Local) Players.Remove(p); }

        public void Remove(PlanetPlayer p) { if (p == null || !Players.Remove(p)) return; absent[p.Id] = p.Place; if (p.Body) Destroy(p.Body.gameObject); if (p == Local) Local = null; CloseEmpty(); }
        public PlanetPlayer Find(string id) => Players.Find(p => p.Id == id);

        /// <summary>Where a returning player left the world.</summary>
        public bool Left(string id, out Place place) => absent.TryGetValue(id, out place);

        /// <summary>Word of a remote player. Positions and velocities are canonical.</summary>
        public void Hear(PlanetPlayer p, Place at, Vector3 velocity) { p.Place = at; p.Velocity = velocity; p.Heard = Time.unscaledTime; }

        /// <summary>Moves the local player somewhere else at once, as a console command or a new spawn would.</summary>
        public void Send(PlanetPlayer p, double x, double z)
        {
            var old = p.Region; var f = Surface.Fold(x, z); var place = new Place { x = f.x, z = f.z, y = HeightAt(x, z) + .1f }; p.Motor.controlsReady = false;
            if (KeepsRegion && p.Local && old != null)
            {
                p.next = null; p.Place = place; var to = old.Frame.Local(place, p.At, out float turn); p.Motor.Teleport(to, Quaternion.Euler(0, turn, 0));
                Physics.SyncTransforms(); if (Flat(to - old.Frame.Bay) > Drift) Shift(old, to); Draw(); return;
            }
            p.Region = NewRegion(f.x, f.z); p.next = null; p.Place = place; p.Motor.Teleport(p.Region.Frame.Local(place, p.Region.Frame.Bay, out float yaw), Quaternion.Euler(0, yaw, 0));
            if (!Authority || Shared) foreach (var q in Players) if (q != p) q.Region = p.Region; if (!Players.Exists(q => q.Region == old)) Drop(old); Draw(); // shared: one region, which every body follows
        }

        void Shift(PlanetRegion region, Vector3 about)
        {
            var by = region.Recentre(about); if (by == Vector3.zero) return; Shifts++;
            foreach (var p in Players) if (p.Region == region && p.Body) Carry(p, p.At + by, p.Body.rotation);
            foreach (var t in Things.Values) if (t.View && t.Region == region) { t.View.transform.position += by; }
            if (view && Local != null && Local.Region == region) { view.transform.position += by; viewCentre += by; }
            if (nextRegion == region) nextCentre += by; if (sea) sea.Shift(region, by);
            Physics.SyncTransforms(); Shifted?.Invoke(region, by);
        }

        /// <summary>Moves the local origin now, for tests: by one tile if the player is close to it already.</summary>
        public void ForceShift() { var bay = Local.Region.Frame.Bay; var about = Local.At; if (Flat(about - bay) < PlanetSurface.Tile * .6f) about = bay + Vector3.right * PlanetSurface.Tile; Shift(Local.Region, about); }

        /// <summary>Puts a body somewhere else without stopping it: speed, stance and stride go on.</summary>
        static void Carry(PlanetPlayer p, Vector3 to, Quaternion facing)
        {
            var c = p.Motor ? p.Motor.GetComponent<CharacterController>() : null; bool on = c && c.enabled; if (on) c.enabled = false; p.Body.SetPositionAndRotation(to, facing); if (on) c.enabled = true;
        }

        // ------------------------------------------------------------------ every frame
        void LateUpdate()
        {
            if (Plan == null) return;
            if (Local != null)
            {
                if (!Local.Motor.controlsReady && Local.Region.Solid(Local.At)) { if (Physics.Raycast(Local.At + Vector3.up * 60, Vector3.down, out var hit, 200, 1)) Carry(Local, new Vector3(Local.At.x, Mathf.Max(hit.point.y + .05f, Local.At.y - 60), Local.At.z), Local.Body.rotation); Local.Motor.controlsReady = true; }
                if (Flat(Local.At - Local.Region.Frame.Bay) > Drift) Shift(Local.Region, Local.At);
                Local.Place = Local.Region.Frame.Canonical(Local.At, Local.Body.eulerAngles.y); Local.Velocity = Local.Region.Frame.ToCanonical(Local.Motor.ActualVelocity, Local.At); Local.Heard = Time.unscaledTime;
            }
            if (Shared) Players.RemoveAll(p => !p.Local && !p.Body); // the game removed a body before the scene noticed
            if (Shared) foreach (var p in Players) { if (!p.Local && p.Body) p.Place = p.Region.Frame.Canonical(p.At, p.Body.eulerAngles.y); }
            else if (Authority) foreach (var r in Regions) FollowTogether(r); else foreach (var p in Players) if (!p.Local) Follow(p, Local != null ? Local.At : p.At); // a guest sees the copy of a player nearest to itself
            if (Authority && !Shared)
            {
                foreach (var r in Regions) { if (Local != null && r == Local.Region) continue; var p = Players.Find(q => q.Region == r); if (p != null && Flat(p.At - r.Frame.Bay) > Drift) Shift(r, p.At); }
                if (Time.unscaledTime >= regroupAt) { regroupAt = Time.unscaledTime + .25f; Regroup(); }
            }
            Missing = 0; int budget = PatchBudget;
            foreach (var r in Regions)
            {
                if (!Streaming && Local != null && r == Local.Region) { if (r.Patches > 0) r.Stream(nowhere, 0); continue; } // too high for ground: nothing stays loaded behind
                points.Clear(); foreach (var p in Players) { if (p.Region == r && (Authority || p.Local)) points.Add(p.At); else if (p.next == r) points.Add(Arrival(p)); }
                if (points.Count > 0) { Missing += r.Stream(points, budget); TendMines(r); r.Rise(); }
            }
            RestMines(); MoveThings(); View();
        }

        static float Flat(Vector3 v) => Mathf.Max(Mathf.Abs(v.x), Mathf.Abs(v.z));

        readonly List<PlanetPlayer> unplaced = new List<PlanetPlayer>(), placed = new List<PlanetPlayer>();

        /// <summary>
        /// Host: places the players of a region beside each other, outward from the first, each in the copy of the ground nearest to the closest
        /// player placed before. Their own last positions will not do: after a sudden move, or a walk round a fold point, that copy may be far from everyone.
        /// </summary>
        void FollowTogether(PlanetRegion region)
        {
            unplaced.Clear(); placed.Clear(); foreach (var p in Players) if (p.Region == region) unplaced.Add(p); if (unplaced.Count == 0) return;
            var next = Local != null && Local.Region == region ? Local : unplaced[0]; if (!next.Local) Follow(next, next.At);
            while (true)
            {
                unplaced.Remove(next); placed.Add(next); if (unplaced.Count == 0) return; PlanetPlayer by = null; double least = double.MaxValue;
                foreach (var p in unplaced) foreach (var q in placed) { double d = Apart(p, q); if (d < least) { least = d; next = p; by = q; } }
                Follow(next, by.At);
            }
        }

        /// <summary>Walks a remote body to where its player was last heard to be, looking a little ahead, in the copy of the ground nearest to a point.</summary>
        void Follow(PlanetPlayer p, Vector3 near)
        {
            var to = p.Region.Frame.Local(p.Place, near, out float yaw) + p.Region.Frame.ToLocal(p.Velocity, p.Place, near) * Mathf.Clamp(Time.unscaledTime - p.Heard, 0, .25f); var facing = Quaternion.Euler(0, yaw, 0);
            float k = 1 - Mathf.Exp(-18 * Time.deltaTime); bool far = p.Fresh || (to - p.At).sqrMagnitude > 100; p.Fresh = false;
            p.Body.SetPositionAndRotation(far ? to : Vector3.Lerp(p.At, to, k), far ? facing : Quaternion.Slerp(p.Body.rotation, facing, k));
            if (!Authority && Local != null) { bool seen = (to - Local.At).sqrMagnitude < ShownWithin * ShownWithin; if (p.Body.gameObject.activeSelf != seen) p.Body.gameObject.SetActive(seen); }
        }

        // ------------------------------------------------------------------ regions (host)
        double Apart(PlanetPlayer a, PlanetPlayer b) => Surface.Distance(a.Place.x, a.Place.z, b.Place.x, b.Place.z);

        /// <summary>Where a player will stand in the region they are about to join: beside the nearest player already there.</summary>
        Vector3 Arrival(PlanetPlayer p)
        {
            PlanetPlayer by = null; double least = double.MaxValue; foreach (var q in Players) if (q.Region == p.next) { double d = Apart(p, q); if (d < least) { least = d; by = q; } }
            return p.next.Frame.Local(p.Place, by != null ? by.At : p.next.Frame.Bay, out _);
        }

        /// <summary>Gives every group of players that are near each other one region. The local player's region never changes.</summary>
        void Regroup()
        {
            int n = Players.Count; if (n == 0) return; // a region prepared before its player arrives is kept
            var group = new int[n]; for (int i = 0; i < n; i++) group[i] = i;
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    var a = Players[i]; var b = Players[j]; if (group[i] == group[j] || Apart(a, b) > (a.Region == b.Region ? Part : Meet)) continue;
                    int from = group[j], to = group[i]; for (int k = 0; k < n; k++) if (group[k] == from) group[k] = to;
                }
            // A region belongs to the group with the local player, or with most players, in it.
            int Owner(PlanetRegion r)
            {
                int best = -1, most = 0;
                for (int g = 0; g < n; g++) { int c = 0; for (int k = 0; k < n; k++) if (group[k] == g && (Players[k].Region == r || Players[k].next == r)) c += Players[k].Local && Players[k].Region == r ? 100 : Players[k].Region == r ? 2 : 1; if (c > most) { most = c; best = g; } }
                return best;
            }
            for (int g = 0; g < n; g++)
            {
                PlanetRegion home = null; int most = 0;
                foreach (var r in Regions) { if (Owner(r) != g) continue; int c = 0; for (int k = 0; k < n; k++) if (group[k] == g) c += Players[k].Local && Players[k].Region == r ? 100 : Players[k].Region == r ? 2 : Players[k].next == r ? 1 : 0; if (c > most) { most = c; home = r; } }
                for (int k = 0; k < n; k++)
                {
                    if (group[k] != g) continue; var p = Players[k]; if (home == null) home = NewRegion(p.Place.x, p.Place.z); if (p.Region == home) { p.next = null; continue; }
                    p.next = home; var at = Arrival(p); if (!home.Solid(at)) continue;
                    if (Players.Exists(q => q != p && q.Region == home)) Merges++; else Splits++;
                    // The body goes on from where it was shown, not from where it was last heard of.
                    var to = home.Frame.Local(p.Region.Frame.Canonical(p.At, p.Body.eulerAngles.y), at, out float y); p.Region = home; p.next = null; p.Body.SetPositionAndRotation(to, Quaternion.Euler(0, y, 0)); viewsAt = 0;
                }
            }
            CloseEmpty(); Draw();
        }

        void CloseEmpty() { for (int i = Regions.Count - 1; i >= 0; i--) { var r = Regions[i]; if (!Players.Exists(p => p.Region == r || p.next == r)) Drop(r); } }
        void Drop(PlanetRegion r) { foreach (var t in Things.Values) if (t.Region == r) Hide(t); Regions.Remove(r); r.Close(); }
        void Draw() { foreach (var r in Regions) r.Drawn = !tilesHidden && (Local == null || r == Local.Region); }
        bool tilesHidden, farHidden;
        /// <summary>Hides the streamed ground tiles (not their colliders) while the orbital globe draws the ground in their place. Client-local.</summary>
        public bool TilesHidden { get => tilesHidden; set { if (tilesHidden == value) return; tilesHidden = value; Draw(); } }
        /// <summary>Hides the far ground and the flat sea sheet while the orbital globe draws them. Client-local.</summary>
        public bool FarHidden { get => farHidden; set { if (farHidden == value) return; farHidden = value; if (sea) sea.gameObject.SetActive(!value); if (view) view.SetActive(!value); } }
        /// <summary>
        /// False while the local player is too high for ground: the local region drops its tiles and the far ground and sea stop following.
        /// Turned back on before the descent reaches the ground, so that it streams round wherever the player comes down. Client-local.
        /// </summary>
        public bool Streaming = true;
        internal bool SuppressExploration;
        /// <summary>Whether the far ground and sea have been built round the local player where it stands now.</summary>
        public bool FarReady => Local != null && view && viewRegion == Local.Region && Flat(Local.At - viewCentre) < 150;
        /// <summary>Metres from its middle to the edge of the far ground.</summary>
        public float FarRadius => viewCells * WorldPlan.Cell;
        static readonly List<Vector3> nowhere = new List<Vector3>();

        // ------------------------------------------------------------------ changes
        public bool Gone(int tree) => gone.Contains(tree);

        /// <summary>Removes a tree for good. False if it was gone already.</summary>
        public bool Fell(int tree) { if (!gone.Add(tree)) return false; foreach (var r in Regions) foreach (var p in r.All) p.Fell(tree); Felled?.Invoke(tree); return true; }

        /// <summary>Canonical place of a tree, whether or not its ground is loaded.</summary>
        public Place TreePlace(int id)
        {
            int tile = id / TreesPerTile, seed = GenNoise.Stream(Plan.Seed, 90), n = PlanetSurface.Tile;
            return new Place { x = tile % Ground.TilesAround * n + 3 + (int)(GenNoise.Unit(seed, id, 0) * (n - 6)), z = tile / Ground.TilesAround * n + 3 + (int)(GenNoise.Unit(seed, id, 1) * (n - 6)) };
        }

        public Thing Put(ThingKind kind, Place at, int id = 0)
        {
            if (id == 0) id = nextThing++; else nextThing = Math.Max(nextThing, id + 1); if (Things.TryGetValue(id, out var t)) { t.Place = at; return t; }
            Things.Add(id, t = new Thing { Id = id, Kind = kind, Place = at, Heard = Time.unscaledTime }); viewsAt = 0; Placed?.Invoke(t); return t;
        }
        public void Take(Thing t) { Hide(t); Things.Remove(t.Id); }

        // ------------------------------------------------------------------ things
        void Hide(Thing t) { if (t.View) Destroy(t.View); t.View = null; t.Body = null; t.Region = null; }

        PlanetPlayer Closest(in Place at, out double distance)
        {
            PlanetPlayer best = null; distance = double.MaxValue; foreach (var p in Players) { if (!Authority && !p.Local) continue; double d = Surface.Distance(p.Place.x, p.Place.z, at.x, at.z); if (d < distance) { distance = d; best = p; } }
            return best;
        }

        void MoveThings()
        {
            bool look = Time.unscaledTime >= viewsAt; if (look) viewsAt = Time.unscaledTime + .2f;
            foreach (var t in Things.Values)
            {
                if (look)
                {
                    var by = Closest(t.Place, out double d); bool show = by != null && d < (t.View ? Sight + 20 : Sight);
                    if (t.View && (!show || t.Region != by.Region)) Hide(t);
                    // Near a fold point a place can be seen in two directions; what stands still is shown in the nearer one.
                    if (t.View && t.Kind == ThingKind.Block) { var at = t.Region.Frame.Local(t.Place, by.At, out float yaw); if ((at - t.View.transform.position).sqrMagnitude > .01f) t.View.transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0)); }
                    if (show && !t.View) { var at = by.Region.Frame.Local(t.Place, by.At, out float yaw); if (by.Region.Solid(at, 4)) Show(t, by.Region, at, yaw); }
                }
                if (!t.View) continue; var view = t.View.transform;
                if (Authority)
                {
                    if (t.Kind == ThingKind.Walker) Wander(t);
                    if (t.Kind == ThingKind.Block) continue;
                    if (!t.Region.Solid(view.position, 1)) { Hide(t); continue; }
                    t.Place = t.Region.Frame.Canonical(view.position, view.eulerAngles.y); if (t.Body && !t.Body.isKinematic) t.Velocity = t.Region.Frame.ToCanonical(t.Body.velocity, view.position);
                }
                else if (t.Kind != ThingKind.Block)
                {
                    var to = t.Region.Frame.Local(t.Place, Local != null ? Local.At : view.position, out float yaw) + t.Region.Frame.ToLocal(t.Velocity, t.Place, view.position) * Mathf.Clamp(Time.unscaledTime - t.Heard, 0, .25f); float k = (to - view.position).sqrMagnitude > 100 ? 1 : 1 - Mathf.Exp(-18 * Time.deltaTime);
                    view.SetPositionAndRotation(Vector3.Lerp(view.position, to, k), Quaternion.Slerp(view.rotation, Quaternion.Euler(0, yaw, 0), k));
                }
            }
        }

        void Show(Thing t, PlanetRegion region, Vector3 at, float yaw)
        {
            t.Region = region; t.View = Part3(t.Kind == ThingKind.Ball ? PrimitiveType.Sphere : PrimitiveType.Cube, region.transform, Vector3.zero, t.Kind == ThingKind.Walker ? new Vector3(.5f, .7f, 1.1f) : Vector3.one, looks[(int)t.Kind], true);
            t.View.name = t.Kind + " " + t.Id; t.View.transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0)); t.View.GetComponent<Renderer>().enabled = region.Drawn;
            if (t.Kind == ThingKind.Ball && Authority) { t.Body = t.View.AddComponent<Rigidbody>(); t.Body.mass = 20; t.Body.drag = .05f; t.Body.velocity = region.Frame.ToLocal(t.Velocity, t.Place, at); }
        }

        /// <summary>A plain walking animal: straight on, a new heading now and then, and back from the water.</summary>
        void Wander(Thing t)
        {
            var v = t.View.transform; if (Time.time >= t.turnAt) { t.turnAt = Time.time + 6; v.rotation = Quaternion.Euler(0, v.eulerAngles.y + (float)(GenNoise.Unit(t.Id, (int)(Time.time * 10), 4) - .5) * 120, 0); }
            var to = v.position + v.forward * (1.5f * Time.deltaTime); if (!Physics.Raycast(to + Vector3.up * 20, Vector3.down, out var hit, 60, 1, QueryTriggerInteraction.Ignore) || hit.point.y < WorldPlan.SeaLevel + .4f) { v.Rotate(0, 150, 0); t.turnAt = Time.time + 6; return; }
            if (hit.collider is TerrainCollider) v.position = hit.point + Vector3.up * .35f; else v.Rotate(0, 90, 0); t.Velocity = t.Region.Frame.ToCanonical(v.forward * 1.5f, v.position);
        }

        // ------------------------------------------------------------------ saving
        public PlanetState Capture()
        {
            var s = new PlanetState { nextThing = nextThing }; s.gone.AddRange(gone); foreach (var t in Things.Values) s.things.Add(new PlanetState.Item { id = t.Id, kind = (int)t.Kind, x = t.Place.x, z = t.Place.z, y = t.Place.y, yaw = t.Place.yaw });
            foreach (var a in absent) if (Find(a.Key) == null) s.people.Add(new PlanetState.Person { id = a.Key, x = a.Value.x, z = a.Value.z, y = a.Value.y, yaw = a.Value.yaw });
            foreach (var p in Players) s.people.Add(new PlanetState.Person { id = p.Id, x = p.Place.x, z = p.Place.z, y = p.Place.y, yaw = p.Place.yaw }); return s;
        }

        public void Restore(PlanetState s)
        {
            foreach (int id in s.gone) Fell(id); foreach (var t in s.things) Put((ThingKind)t.kind, new Place { x = t.x, z = t.z, y = t.y, yaw = t.yaw }, t.id); nextThing = Math.Max(nextThing, s.nextThing);
            foreach (var p in s.people) absent[p.id] = new Place { x = p.x, z = p.z, y = p.y, yaw = p.yaw };
        }

        // ------------------------------------------------------------------ the far ground
        GameObject view; Mesh viewMesh; Texture2D viewColours; Material viewLook; Vector3 viewCentre; PlanetRegion viewRegion; Task<(Vector3[] points, Vector3[] normals, Color32[] colours)> viewTask; Vector3 nextCentre; PlanetRegion nextRegion;
        int viewCells;
        public int ViewsBuilt { get; private set; }

        /// <summary>A coarse ground to the horizon around the local player, one point per plan cell, sunk where the real ground is. Its radius stays under half a planet.</summary>
        void View()
        {
            if (Local == null || Application.isBatchMode) return;
            if (!view)
            {
                viewCells = Mathf.Min(88, (int)(Surface.Period * .45f / WorldPlan.Cell)); int n = viewCells * 2; viewMesh = new Mesh { name = "Far ground", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; viewColours = new Texture2D(n, n, TextureFormat.RGB24, true) { wrapMode = TextureWrapMode.Clamp };
                view = new GameObject("Far ground"); view.transform.SetParent(transform, false); view.AddComponent<MeshFilter>().sharedMesh = viewMesh; viewLook = new Material(groundMaterial) { mainTexture = viewColours }; if (terrainMaterial) { viewLook.shader = Shader.Find("Primal/PS1 Lit"); viewLook.SetFloat("_ActorDetail", 1); } view.AddComponent<MeshRenderer>().sharedMaterial = viewLook;
                sea = new GameObject("Sea").AddComponent<PlanetSea>(); sea.transform.SetParent(transform, false); sea.Open(this);
                if (farHidden) { view.SetActive(false); sea.gameObject.SetActive(false); }
            }
            if (!Streaming) return;
            if (!farHidden) { bool under = Local.At.y < HeightAt(Local.Place.x, Local.Place.z) - 40; if (view.activeSelf == under) view.SetActive(!under); } // it is sunk under the real ground, where a deep mine would meet it
            sea.Follow(Local);
            if (viewTask != null && viewTask.IsCompleted)
            {
                var r = viewTask.Result; viewTask = null;
                if (nextRegion == Local.Region && Regions.Contains(nextRegion))
                {
                    bool first = viewMesh.vertexCount == 0; viewMesh.SetVertices(r.points); viewMesh.SetNormals(r.normals);
                    if (first)
                    {
                        int n = viewCells * 2; var uv = new Vector2[n * n]; var faces = new int[(n - 1) * (n - 1) * 6]; for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2((i % n + .5f) / n, (i / n + .5f) / n);
                        for (int j = 0, f = 0; j < n - 1; j++) for (int i = 0; i < n - 1; i++) { int a = j * n + i; faces[f++] = a; faces[f++] = a + n; faces[f++] = a + 1; faces[f++] = a + 1; faces[f++] = a + n; faces[f++] = a + n + 1; }
                        viewMesh.SetUVs(0, uv); viewMesh.SetTriangles(faces, 0);
                    }
                    viewMesh.RecalculateBounds(); viewColours.SetPixels32(r.colours); viewColours.Apply(); viewCentre = nextCentre; viewRegion = nextRegion; view.transform.position = viewCentre; ViewsBuilt++;
                }
            }
            if (viewTask == null && (viewRegion != Local.Region || Flat(Local.At - viewCentre) > 72))
            {
                var bay = Local.Region.Frame.Bay; const int s = 64; nextCentre = bay + new Vector3(Mathf.Round((Local.At.x - bay.x) / s) * s, (float)WorldPlan.SeaLevel, Mathf.Round((Local.At.z - bay.z) / s) * s); nextRegion = Local.Region;
                var origin = Local.Region.Frame.Plane(nextCentre); int sign = Local.Region.Frame.Turned ? -1 : 1, half = viewCells; viewTask = Task.Run(() => Far(origin.x, origin.z, sign, half));
            }
        }

        (Vector3[], Vector3[], Color32[]) Far(double ox, double oz, int sign, int half)
        {
            int n = half * 2; var points = new Vector3[n * n]; var normals = new Vector3[n * n]; var colours = new Color32[n * n]; const int c = WorldPlan.Cell;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    double x = (i - half + .5) * c, z = (j - half + .5) * c; int cell = Plan.Index(ox + sign * x, oz + sign * z), k = j * n + i; double d = Math.Max(Math.Abs(x), Math.Abs(z));
                    points[k] = new Vector3((float)x, (float)(Plan.Metres(cell) - (d < 120 ? 60 : 3)), (float)z); colours[k] = Plan.Settings.Overworld && !Plan.IsSea(cell) ? Solid(Palette.Cell(Plan, cell)) : Colour(Plan.region[cell] == WorldPlan.SeaRegion ? (byte)Biomes.Sand : Plan.region[cell], k);
                }
            for (int j = 1; j < n - 1; j++) for (int i = 1; i < n - 1; i++) { int k = j * n + i; normals[k] = new Vector3(points[k - 1].y - points[k + 1].y, 2 * c, points[k - n].y - points[k + n].y).normalized; }
            for (int k = 0; k < normals.Length; k++) if (normals[k] == Vector3.zero) normals[k] = Vector3.up; return (points, normals, colours);
        }
    }
}

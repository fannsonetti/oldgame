using System.Collections.Generic;
using Primal.Planet;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Animals on a planet (host only). Each canonical 128 m tile has its own quota of each species, drawn from the planet's seed and
    /// the tile's biome, as whole groups. Tiles near a player wake: what sleeps there comes back, and anything short refills on the
    /// species' respawn timer, out of sight. An animal far from every player sleeps: it is kept as an <see cref="AnimalRecord"/> by
    /// canonical place, with its wounds, wool and pack, under the tile it stands in, and comes back as it was. Animals walk in the local
    /// frame, whose ground runs on across seams, so herds cross them like any other ground.
    /// </summary>
    public sealed partial class AnimalField
    {
        /// <summary>Sleeping animals this close to a player wake, and tiles whose centre lies this close are stocked (metres). Quotas
        /// are set so that the tiles this close to one player hold about each species' <c>count</c>, as the preset map keeps round a player.</summary>
        public const float WakeReach = 200;
        /// <summary>An animal further than this from every player sleeps: beyond what any guest is sent (300 m).</summary>
        public const float SleepReach = 320;
        const int Tile = PlanetSurface.Tile;

        PlanetWorld planet; int across, seed; float nextTend;
        /// <summary>Sleeping animals, by the tile they lie in.</summary>
        readonly Dictionary<int, List<AnimalRecord>> sleeping = new Dictionary<int, List<AnimalRecord>>();
        /// <summary>How many sleeping animals each (home tile, species) has.</summary>
        readonly Dictionary<(int tile, AnimalSpecies kind), int> asleep = new Dictionary<(int, AnimalSpecies), int>();
        readonly Dictionary<(int tile, AnimalSpecies kind), int[]> quotas = new Dictionary<(int, AnimalSpecies), int[]>();
        readonly Dictionary<(int tile, AnimalSpecies kind), float> due = new Dictionary<(int, AnimalSpecies), float>();
        readonly HashSet<int> stocked = new HashSet<int>();
        readonly Dictionary<int, Vector3> near = new Dictionary<int, Vector3>();
        readonly Dictionary<(int tile, AnimalSpecies kind), int> owned = new Dictionary<(int, AnimalSpecies), int>();

        bool OnPlanet => planet != null;
        /// <summary>Animals asleep (trials).</summary>
        public int Sleeping { get { int n = 0; foreach (var list in sleeping.Values) n += list.Count; return n; } }
        public bool IsAsleep(int id) => TryAsleep(id, out _);
        public bool TryAsleep(int id, out AnimalRecord record)
        {
            foreach (var list in sleeping.Values) foreach (var r in list) if (r.id == id) { record = r; return true; }
            record = null; return false;
        }

        void BeginPlanet()
        {
            if (!(World.Current is PlanetaryWorld round) || round.Planet == null) return;
            planet = round.Planet; across = planet.Surface.Period / Tile; seed = GenNoise.Stream(planet.Plan.Seed, 92);
            var save = SaveSystem.Current;
            if (save?.planet?.animalTiles != null) foreach (int t in save.planet.animalTiles) stocked.Add(t);
        }

        // ------------------------------------------------------------------ tiles
        int TileOf(Vector3 local)
        {
            if (!World.Current.Canonical(local, 0, out var place)) return -1;
            int tx = (int)System.Math.Floor(place.x / Tile), tz = (int)System.Math.Floor(place.z / Tile);
            tx = (tx % across + across) % across; tz = Mathf.Clamp(tz, 0, across / 2 - 1);
            return tz * across + tx;
        }

        /// <summary>The copy of a tile's point (u, v), 0..1 across it, nearest <paramref name="by"/>.</summary>
        Vector3 InTile(int tile, float u, float v, Vector3 by)
        {
            var place = new Place { x = (tile % across + u) * Tile, z = (tile / across + v) * Tile };
            var p = World.Current.Local(place, by, out _); p.y = session.environment.GroundHeight(p.x, p.z); return p;
        }

        static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }

        float Closest(Vector3 at)
        {
            float d = float.MaxValue;
            foreach (var p in session.Players.Values) if (p) d = Mathf.Min(d, Flat(p.transform.position, at));
            return d;
        }

        /// <summary>The groups a tile holds of a species, by size: the same on every run of this planet.</summary>
        int[] Quota(int tile, AnimalSpecies kind)
        {
            if (quotas.TryGetValue((tile, kind), out var groups)) return groups;
            var rules = kind.population; groups = System.Array.Empty<int>();
            var centre = InTile(tile, .5f, .5f, Players0());
            if (rules.count > 0 && Lives(kind, centre))
            {
                var rule = rules.ForBiome(BiomeName(centre));
                float expected = rules.count * Tile * Tile / (Mathf.PI * WakeReach * WakeReach) * rule.weight;
                float lone = rule.packMax <= 1 ? 1 : rule.loneChance, size = lone + (1 - lone) * (rule.packMin + rule.packMax) * .5f;
                var rng = new System.Random(unchecked((int)GenNoise.Hash(seed, tile, kind.networkId)));
                float mean = expected / size; int count = (int)mean + (rng.NextDouble() < mean - (int)mean ? 1 : 0);
                groups = new int[count];
                for (int i = 0; i < count; i++) groups[i] = rule.packMax <= 1 || rng.NextDouble() < rule.loneChance ? 1 : rng.Next(rule.packMin, rule.packMax + 1);
            }
            return quotas[(tile, kind)] = groups;
        }

        Vector3 Players0() { foreach (var p in session.Players.Values) if (p) return p.transform.position; return session.environment.transform.position; }

        // ------------------------------------------------------------------ each second
        void Tend()
        {
            if (Time.time < nextTend) return; nextTend = Time.time + 1;
            // sleep: far from everyone
            for (int i = animals.Count - 1; i >= 0; i--)
            {
                var a = animals[i];
                if (a && !a.dead && !a.grip && Closest(a.transform.position) > SleepReach) Sleep(a);
            }
            // the tiles round someone: what sleeps there within reach wakes; those whose centre is within reach are stocked
            near.Clear();
            foreach (var p in session.Players.Values)
            {
                if (!p) continue; var at = p.transform.position;
                for (int j = -3; j <= 3; j++) for (int i = -3; i <= 3; i++)
                {
                    int tile = TileOf(at + new Vector3(i * Tile, 0, j * Tile)); if (tile < 0) continue;
                    Wake(tile, at);
                    if (!near.ContainsKey(tile) && Flat(InTile(tile, .5f, .5f, at), at) <= WakeReach) near[tile] = at;
                }
            }
            if (!populate) return;
            owned.Clear();
            foreach (var a in animals) if (a && !a.dead && a.tile >= 0) Count(a.tile, a.species, 1);
            foreach (var pair in near)
            {
                bool first = stocked.Add(pair.Key);
                foreach (var kind in species) Refill(pair.Key, kind, pair.Value, first);
            }
        }

        void Count(int tile, AnimalSpecies kind, int n)
        {
            owned[(tile, kind)] = (owned.TryGetValue((tile, kind), out int had) ? had : 0) + n;
            foreach (var other in species) if (other.population.herdLeader == kind) owned[(tile, other)] = (owned.TryGetValue((tile, other), out had) ? had : 0) + n; // a ram is one of the flock
        }

        int Owned(int tile, AnimalSpecies kind) => (owned.TryGetValue((tile, kind), out int awake) ? awake : 0) + Asleep(tile, kind);
        int Asleep(int tile, AnimalSpecies kind)
        {
            int n = asleep.TryGetValue((tile, kind), out int a) ? a : 0;
            var leader = kind.population.herdLeader; if (leader && asleep.TryGetValue((tile, leader), out int l)) n += l;
            return n;
        }

        /// <summary>Spawns what a tile is short of a species: at once the first time the tile is stocked, else after the respawn time.</summary>
        void Refill(int tile, AnimalSpecies kind, Vector3 by, bool first)
        {
            var groups = Quota(tile, kind); if (groups.Length == 0) return;
            int quota = 0; foreach (int g in groups) quota += g;
            int have = Owned(tile, kind);
            if (have >= quota) { due.Remove((tile, kind)); return; }
            if (!due.TryGetValue((tile, kind), out float when)) due[(tile, kind)] = when = first ? Time.time : Time.time + kind.population.respawnSeconds;
            if (Time.time < when) return;
            // the tile's groups in turn until it is full
            for (int i = 0; i < groups.Length && have < quota; i++)
            {
                int size = Mathf.Min(groups[i], quota - have);
                if (!Place(kind, tile, by, out var p)) { due[(tile, kind)] = Time.time + 2; return; }
                have += Herd(kind, p, size, tile);
                if (!first) break; // replacements one group at a time
            }
            due.Remove((tile, kind));
        }

        /// <summary>A dry spot in the tile where the species lives, out of reach of every person.</summary>
        bool Place(AnimalSpecies kind, int tile, Vector3 by, out Vector3 p)
        {
            for (int tries = 0; tries < 12; tries++)
            {
                p = InTile(tile, Random.value, Random.value, by);
                if (Dry(p) && Lives(kind, p) && Closest(p) > kind.population.spawnMin) return true;
            }
            p = default; return false;
        }

        /// <summary>A group of exactly <paramref name="size"/>, led now and then as <see cref="SpawnGroup"/> leads one.</summary>
        int Herd(AnimalSpecies kind, Vector3 p, int size, int tile)
        {
            int pack = size > 1 ? ++nextPack : 0; float yaw = Random.Range(0f, 360f);
            var leader = kind.population.herdLeader;
            bool led = size > 1 && leader && leader.prefab && Random.value < kind.population.leaderChance;
            for (int i = 0; i < size; i++)
            {
                var at = p;
                if (i > 0) { at += new Vector3(Random.insideUnitCircle.x, 0, Random.insideUnitCircle.y) * 3; at.y = session.environment.GroundHeight(at.x, at.z); if (!Dry(at)) at = p; }
                var a = Spawn(i == 0 && led ? leader : kind, at, yaw); a.pack = pack; a.home = p; a.tile = tile;
                Count(tile, a.species, 1);
            }
            return size;
        }

        // ------------------------------------------------------------------ sleep and wake
        void Sleep(Animal a)
        {
            var r = new AnimalRecord { species = a.species.displayName, id = a.id, pack = a.pack, position = a.transform.position, home = a.home,
                heading = a.heading, wool = a.wool, tint = a.woolTint, regions = a.anatomy.Save(), tile = a.tile };
            Remove(a);
            Store(r);
        }

        /// <summary>Keeps a record asleep in the tile it lies in, with its canonical place.</summary>
        void Store(AnimalRecord r)
        {
            World.Current.Canonical(r.position, r.heading, out r.place);
            if (r.tile < 0) r.tile = TileOf(r.home);
            int lies = TileOf(r.position); if (lies < 0) return;
            if (!sleeping.TryGetValue(lies, out var list)) sleeping[lies] = list = new List<AnimalRecord>();
            list.Add(r);
            var kind = Species(r.species); if (kind) asleep[(r.tile, kind)] = (asleep.TryGetValue((r.tile, kind), out int n) ? n : 0) + 1;
        }

        /// <summary>Brings back what sleeps in a tile within reach of <paramref name="by"/>, at the copy of its place nearest there.</summary>
        void Wake(int tile, Vector3 by)
        {
            if (!sleeping.TryGetValue(tile, out var list)) return;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var r = list[i]; var m = Back(r, by);
                if (Flat(m.to, by) > WakeReach) continue;
                list.RemoveAt(i); if (list.Count == 0) sleeping.Remove(tile);
                var kind = Species(r.species); if (!kind) continue;
                asleep[(r.tile, kind)]--;
                if (Find(r.id)) continue;
                var a = Add(r.id, kind, m.to, m.Yaw(r.heading));
                a.home = m.Point(r.home); a.pack = r.pack; a.tile = r.tile; a.anatomy.Load(r.regions);
                if (kind.wool.Grows) { a.wool = Mathf.Clamp01(r.wool); a.woolTint = r.tint & 0xFFFFFF; a.ShowWool(); }
                Face(a);
            }
        }

        /// <summary>From where a record was when it fell asleep to the copy of its place nearest <paramref name="by"/>.</summary>
        static Recopied Back(AnimalRecord r, Vector3 by)
        {
            var to = World.Current.Local(r.place, by, out float yaw);
            to.y = World.Current.GroundAt(to.x, to.z, out float ground) ? ground : r.position.y;
            return new Recopied { from = r.position, to = to, turned = Mathf.Abs(Mathf.DeltaAngle(yaw, r.heading)) > 90 };
        }

        /// <summary>The save: sleeping animals with local positions near the players, so the planet's records stamp their places as they are.</summary>
        void CaptureSleeping(List<AnimalRecord> list)
        {
            var by = Players0();
            foreach (var tile in sleeping.Values)
                foreach (var r in tile)
                {
                    var m = Back(r, by);
                    list.Add(new AnimalRecord { species = r.species, id = r.id, pack = r.pack, position = m.to, home = m.Point(r.home), heading = m.Yaw(r.heading),
                        wool = r.wool, tint = r.tint, regions = r.regions, tile = r.tile, place = r.place });
                }
            if (SaveSystem.Current is SaveData save) { save.planet ??= new PlanetState(); save.planet.animalTiles = new List<int>(stocked); }
        }
    }
}

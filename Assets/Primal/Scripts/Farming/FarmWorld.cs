using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Cultivated ground, the crops in it, and the wild crops of the grasslands. The authority applies requests and advances
    /// every field in one coarse step wherever the players are; guests mirror what it sends. Nothing here is per plant per frame.
    /// </summary>
    public sealed partial class FarmWorld : MonoBehaviour
    {
        public const float Reach = 5, MaxSlope = 20;
        /// <summary>Metres across one square of worked ground. A planet's 128 m tiles and its folds lie on whole squares only when a square
        /// divides 64 m, so a square there is a little wider; anywhere else it is as it always was, so older worlds keep their fields.</summary>
        public static float Cell => World.Current.Endless ? .8f : .75f;
        /// <summary>Soil moisture: growth is full above Full, stops at Halt, and the plant suffers below Parched.</summary>
        public const float Full = .3f, Halt = .1f, Parched = .05f, Tilled = .3f, Pour = .5f;
        /// <summary>World days for soaked ground to dry out, and for parched ground to kill what grows in it.</summary>
        public const float DryDays = 2.5f, DieDays = 1;
        /// <summary>Seconds of full rain that soak dry ground.</summary>
        public const float RainFill = 300;
        public const float ReapReach = 1.1f; public const int ReapCount = 6;
        const float WildPatch = 40, WildChance = .45f, WildDays = 4;

        public static FarmWorld Instance { get; private set; }
        public readonly Dictionary<Vector2Int, SoilRecord> soil = new Dictionary<Vector2Int, SoilRecord>();
        public readonly Dictionary<uint, CropRecord> crops = new Dictionary<uint, CropRecord>();
        readonly Dictionary<Vector2Int, List<CropRecord>> planted = new Dictionary<Vector2Int, List<CropRecord>>();
        readonly Dictionary<long, WildTaken> taken = new Dictionary<long, WildTaken>();
        FarmSave save; GameplaySession session; Terrain terrain;
        double clockAt; float nextStep, nextShare;

        /// <summary>Set on guests: sends the request to the host.</summary>
        public Action<FarmOp> Request;
        /// <summary>Goes up whenever something visible changed.</summary>
        public int Version { get; private set; }
        public FarmView View { get; private set; }
        public float DaySeconds => session ? (session.clock.dayMinutes + session.clock.nightMinutes) * 60 : 1440;
        bool Authority => Request == null;

        public void Begin(GameplaySession owner, Terrain ground)
        {
            if (!Instance) Instance = this;
            session = owner; terrain = ground;
            clockAt = owner ? owner.clock.Elapsed : 0;
            var world = SaveSystem.Current;
            save = world != null ? (world.farm ??= new FarmSave()) : new FarmSave();
            save.soil ??= new List<SoilRecord>(); save.crops ??= new List<CropRecord>(); save.wild ??= new List<WildTaken>();
            save.soil.RemoveAll(s => s == null || !Finite(s.moisture) || !soil.TryAdd(new Vector2Int(s.x, s.z), s));
            save.crops.RemoveAll(c => c == null || c.Def == null || !Finite(c.x + c.z + c.growth + c.thirst) || !crops.TryAdd(c.id, c));
            foreach (var c in save.crops) { Index(c); if (c.id >= save.next) save.next = c.id + 1; }
            save.wild.RemoveAll(w => w == null || !taken.TryAdd(w.key, w));
            if (ground) { View = gameObject.AddComponent<FarmView>(); View.Begin(this); }
        }
        void OnDestroy() { if (Instance == this) Instance = null; }

        static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
        static Vector2Int CellOf(float x, float z) => new Vector2Int(Mathf.FloorToInt(x / Cell), Mathf.FloorToInt(z / Cell));
        public static Vector2Int CellOf(Vector3 p) => CellOf(p.x, p.z);
        /// <summary>The middle of a square, at height zero.</summary>
        public static Vector3 CentreOf(int x, int z) => new Vector3((x + .5f) * Cell, 0, (z + .5f) * Cell);
        public Vector3 Centre(Vector2Int c) => Ground((c.x + .5f) * Cell, (c.y + .5f) * Cell);
        public Vector3 Ground(float x, float z) => new Vector3(x, terrain ? terrain.SampleHeight(new Vector3(x, 0, z)) + terrain.transform.position.y : 0, z);
        public SoilRecord SoilAt(Vector3 p) => soil.TryGetValue(CellOf(p), out var s) ? s : null;

        void Index(CropRecord c)
        {
            var cell = CellOf(c.x, c.z);
            if (!planted.TryGetValue(cell, out var list)) planted[cell] = list = new List<CropRecord>();
            list.Add(c);
        }
        /// <summary>Planets: the scene moved by whole tiles, which are whole squares. Squares and plants move with it, and those that have
        /// come round the planet go to their nearest copy.</summary>
        public void OriginMoved(Vector3 by)
        {
            var worked = new List<SoilRecord>(soil.Values); soil.Clear();
            foreach (var s in worked)
            {
                var at = CentreOf(s.x, s.z) + by; if (World.Current.Recopy(at, out var m)) at = m.to;
                var cell = CellOf(at); s.x = cell.x; s.z = cell.y; soil[cell] = s;
            }
            planted.Clear();
            foreach (var c in crops.Values)
            {
                var at = new Vector3(c.x + by.x, 0, c.z + by.z); if (World.Current.Recopy(at, out var m)) { at = m.to; c.yaw = m.Yaw(c.yaw); }
                c.x = at.x; c.z = at.z; Index(c);
            }
            rain.Clear(); Version++;
        }
        bool Growing(Vector2Int cell) => planted.TryGetValue(cell, out var list) && list.Count > 0;

        // ------------------------------------------------------------------ what ground will do
        static readonly Collider[] touched = new Collider[32];
        /// <summary>A building, trunk or rock stands on this spot. Creatures only pass over it.</summary>
        public static bool Occupied(Vector3 at)
        {
            int n = Physics.OverlapBoxNonAlloc(at + Vector3.up * .65f, new Vector3(Cell * .45f, .5f, Cell * .45f), touched, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (!(touched[i] is TerrainCollider) && !touched[i].GetComponentInParent<PlayerMotor>() && !touched[i].GetComponentInParent<Animal>()) return true;
            return false;
        }

        bool Fertile(Vector3 p, out int biome, out string refusal)
        {
            refusal = null; biome = -1;
            if (!terrain) { refusal = "There is no ground here"; return false; }
            var local = p - terrain.transform.position; var size = terrain.terrainData.size;
            if (local.x < 0 || local.z < 0 || local.x > size.x || local.z > size.z) { refusal = "There is no ground here"; return false; }
            if (WaterMap.Depth(p) > -.15f || p.y < Mathf.Max(MapPanel.SeaLevel + .6f, World.Current.HighWater + .1f)) { refusal = "The ground is under water"; return false; }
            if (terrain.terrainData.GetSteepness(local.x / size.x, local.z / size.z) > MaxSlope) { refusal = "Too steep to cultivate"; return false; }
            biome = Array.IndexOf(Biomes.All, Biomes.At(terrain, p));
            switch (biome)
            {
                case Biomes.Grassland: case Biomes.Savanna: case Biomes.Woodland: case Biomes.Rainforest: case Biomes.Taiga: case Biomes.AlpineMeadow: case Biomes.DrySoil: return true;
                default: refusal = "Nothing would grow in this ground"; return false;
            }
        }

        public bool CanTill(Vector2Int cell, out string refusal)
        {
            if (soil.ContainsKey(cell)) { refusal = "Already cultivated"; return false; }
            var at = Centre(cell);
            if (!Fertile(at, out _, out refusal)) return false;
            foreach (var w in WildNear(at, Cell)) if (CellOf(w.at) == cell) { refusal = "Harvest the wild " + w.kind.ToString().ToLowerInvariant() + " first"; return false; }
            if (Occupied(at)) { refusal = "Something is in the way"; return false; }
            var field = session ? session.ResourceNodes : null;
            if (field) foreach (var s in field.sources)
            {
                float dx = s.position.x - at.x, dz = s.position.z - at.z, clear = Cell * .5f + (s.IsPickup ? .1f : s.radius * .7f);
                if (dx * dx + dz * dz >= clear * clear || Mathf.Abs(s.position.y - at.y) > 3) continue;
                refusal = s.IsPickup ? "Pick up the " + (s.label ?? "loose things").ToLowerInvariant() + " first" : "Something is in the way"; return false;
            }
            return true;
        }

        public bool CanPlant(Crop crop, Vector3 at, out string refusal)
        {
            refusal = null;
            if (crop == null) refusal = "This cannot be planted";
            else if (SoilAt(at) == null) refusal = "Cultivate the ground first";
            else foreach (var c in Around(at, 1))
            {
                float gap = (crop.spacing + c.Def.spacing) * .5f - .01f, x = c.x - at.x, z = c.z - at.z;
                if (x * x + z * z < gap * gap) { refusal = "Too close to another plant"; break; }
            }
            return refusal == null;
        }

        /// <summary>The nearest ridge of the furrowed soil: crops stand in rows. The centimetre keeps a plant on one side of its square's edge.</summary>
        public static Vector3 Row(Vector3 at) { at.x = Mathf.Round(at.x / (Cell * .5f)) * Cell * .5f + .01f; return at; }

        // ------------------------------------------------------------------ requests
        public void Submit(FarmOp op, Vector3 from)
        {
            if (Request != null) Request(op);
            else foreach (var s in Execute(op, from)) session.Food.Receive(s);
        }

        /// <summary>The authority's side of a request from someone standing at <paramref name="from"/>. Returns what they get:
        /// the harvest, or the seed back when it could not be planted. A plant leaves the world before its harvest is handed out.</summary>
        public List<ItemStack> Execute(FarmOp op, Vector3 from)
        {
            var back = new List<ItemStack>();
            if (op == null || !Authority || !Finite(op.position.x + op.position.y + op.position.z)) return back;
            bool Near(float x, float z) => (x - from.x) * (x - from.x) + (z - from.z) * (z - from.z) <= Reach * Reach;
            bool here = Near(op.position.x, op.position.z); var cell = CellOf(op.position);
            switch (op.kind)
            {
                case FarmOpKind.Till:
                    if (op.tool != ItemId.StoneHoe || !here || !CanTill(cell, out _)) return back;
                    var made = new SoilRecord { x = cell.x, z = cell.y, moisture = Tilled };
                    soil.Add(cell, made); save.soil.Add(made); soilGone.Remove(cell);
                    break;
                case FarmOpKind.Restore:
                    if (op.tool != ItemId.StoneHoe || !here || !soil.TryGetValue(cell, out var old) || Growing(cell)) return back;
                    soil.Remove(cell); save.soil.Remove(old); soilGone.Add(cell);
                    break;
                case FarmOpKind.Plant:
                    var def = Crop.Of(op.crop); if (def == null) return back;
                    if (!here || !CanPlant(def, op.position, out _)) { Give(back, def.stock, 1); return back; }
                    var seed = new CropRecord { id = save.next++, kind = op.crop, x = op.position.x, z = op.position.z, yaw = UnityEngine.Random.value * 360 };
                    crops.Add(seed.id, seed); save.crops.Add(seed); Index(seed);
                    break;
                case FarmOpKind.Water:
                    if (op.tool != ItemId.WateringVessel || !here) return back;
                    for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                        if (soil.TryGetValue(cell + new Vector2Int(dx, dz), out var wet)) wet.moisture = Mathf.Min(1, wet.moisture + Pour);
                    break;
                case FarmOpKind.Harvest:
                    if (!crops.TryGetValue(op.id, out var crop) || !crop.Ripe || !Near(crop.x, crop.z)) return back;
                    if (op.tool == ItemId.StoneSickle && crop.Def.reaped)
                    {
                        int cut = 0;
                        foreach (var c in Around(new Vector3(crop.x, 0, crop.z), ReapReach))
                            if (c.kind == crop.kind && c.Ripe && cut++ < ReapCount) { Remove(c); Pay(c, true, back); }
                    }
                    else { Remove(crop); Pay(crop, false, back); }
                    break;
                case FarmOpKind.Clear:
                    if (!crops.TryGetValue(op.id, out var weed) || !Near(weed.x, weed.z)) return back;
                    Remove(weed);
                    // seed just put down comes back out; one that withered after ripening has dropped a seed of its own
                    if (weed.dead ? weed.growth >= 2 : weed.growth < .1f) Give(back, weed.Def.stock, 1);
                    break;
                case FarmOpKind.HarvestWild:
                    if (!here || !FindWild(op.wild, op.position, out var wild)) return back;
                    var gone = new WildTaken { key = op.wild, until = save.time + WildDays * DaySeconds * UnityEngine.Random.Range(.8f, 1.3f) };
                    taken.Add(op.wild, gone); save.wild.Add(gone); wildChanged.Add(op.wild);
                    var kind = Crop.Of(wild.kind);
                    Give(back, kind.produce, Scaled(Roll(kind.wildYield)));
                    if (kind.stock != kind.produce) Give(back, kind.stock, Roll(kind.wildSeeds));
                    break;
                default: return back;
            }
            Touch(); nextShare = 0;
            return back;
        }

        /// <summary>Overridable by checks: 0..1.</summary>
        public Func<float> Chance = () => UnityEngine.Random.value;
        int Roll(Vector2Int range) => Mathf.Min(range.y, range.x + Mathf.FloorToInt(Chance() * (range.y - range.x + 1)));
        static int Scaled(int n) => Mathf.Max(1, Mathf.RoundToInt(n * Difficulty.Of(SaveSystem.Current?.difficulty ?? 1).yield));
        static void Give(List<ItemStack> to, ItemId item, int count)
        {
            if (count <= 0) return;
            int most = Items.Get(item).maxStack;
            for (int i = 0; i < to.Count; i++)
                if (to[i].item == item && to[i].count + count <= most) { var s = to[i]; s.count += count; to[i] = s; return; }
            to.Add(new ItemStack { item = item, count = count });
        }

        void Pay(CropRecord c, bool reaped, List<ItemStack> to)
        {
            var d = c.Def;
            if (c.Flowering) { Give(to, d.stock, Roll(d.bolted)); return; } // the root has gone to wood: it gives only seed
            int n = Scaled(reaped ? d.yield.y : Roll(d.yield)); // a clean cut loses none of the ears
            if (c.kind == CropKind.Potato && Chance() < Crop.PoisonChance) { n--; Give(to, ItemId.PoisonousPotato, 1); }
            Give(to, d.produce, n);
            if (d.seeds.y > 0) Give(to, d.stock, reaped ? d.seeds.y : Roll(d.seeds));
        }

        void Remove(CropRecord c)
        {
            crops.Remove(c.id); save.crops.Remove(c); cropsGone.Add(c.id);
            if (planted.TryGetValue(CellOf(c.x, c.z), out var list)) list.Remove(c);
        }

        /// <summary>Crops within a distance of a point, looking only at the field squares there.</summary>
        public List<CropRecord> Around(Vector3 at, float radius)
        {
            var found = new List<CropRecord>(); var min = CellOf(at.x - radius, at.z - radius); var max = CellOf(at.x + radius, at.z + radius);
            for (int z = min.y; z <= max.y; z++) for (int x = min.x; x <= max.x; x++)
                if (planted.TryGetValue(new Vector2Int(x, z), out var list)) foreach (var c in list)
                    if ((c.x - at.x) * (c.x - at.x) + (c.z - at.z) * (c.z - at.z) <= radius * radius) found.Add(c);
            return found;
        }

        void Touch() { Version++; if (session) session.MarkDirty(); }

        // ------------------------------------------------------------------ time
        void Update()
        {
            if (!Authority || !session) return;
            if (Time.time >= nextStep)
            {
                nextStep = Time.time + 1;
                double now = session.clock.Elapsed, dt = now - clockAt; clockAt = now;
                if (dt > 0) Advance((float)dt);
            }
            if (Time.unscaledTime >= nextShare) { nextShare = Time.unscaledTime + 1; Flush(); }
        }

        readonly Dictionary<Vector2Int, float> rain = new Dictionary<Vector2Int, float>();
        /// <summary>One weather reading per 48 m of field.</summary>
        float Rain(SoilRecord s)
        {
            const int Tile = 64;
            var tile = new Vector2Int(s.x >> 6, s.z >> 6);
            if (rain.TryGetValue(tile, out float r)) return r;
            return rain[tile] = WeatherSystem.Instance ? WeatherSystem.Instance.Sample(Ground((tile.x + .5f) * Tile * Cell, (tile.y + .5f) * Tile * Cell)).rain : 0;
        }

        /// <summary>Runs every field forward by seconds of world time, however much passed at once.</summary>
        public void Advance(float seconds)
        {
            rain.Clear(); bool stirred = soil.Count > 0 || crops.Count > 0; float day = DaySeconds;
            if (!stirred) save.time += seconds;
            else for (float left = seconds; left > 0; left -= 30)
            {
                float dt = Mathf.Min(30, left); save.time += dt;
                foreach (var s in soil.Values) s.moisture = Mathf.Clamp01(s.moisture + dt * (Rain(s) / RainFill - 1 / (DryDays * day)));
                foreach (var c in crops.Values) Grow(c, soil.TryGetValue(CellOf(c.x, c.z), out var s) ? s.moisture : 0, dt, day);
            }
            for (int i = save.wild.Count - 1; i >= 0; i--)
                if (save.wild[i].until <= save.time) { long key = save.wild[i].key; taken.Remove(key); save.wild.RemoveAt(i); wildChanged.Add(key); stirred = true; }
            if (stirred) Touch();
        }

        static void Grow(CropRecord c, float moisture, float dt, float day)
        {
            if (c.dead) return; var d = c.Def;
            if (c.growth < 1)
            {
                c.growth += dt * Mathf.InverseLerp(Halt, Full, moisture) / (d.ripen * day);
                c.thirst = moisture < Parched ? c.thirst + dt : Mathf.Max(0, c.thirst - dt * 2);
                if (c.thirst >= DieDays * day) c.dead = true;
                return;
            }
            // ripe plants live off what they have stored: they age, but no longer thirst
            c.thirst = 0; c.growth += dt / (day * (c.growth < 2 ? d.keep : d.bloom));
            if (c.growth >= d.LastGrowth) { c.growth = d.LastGrowth; c.dead = true; }
        }

        // ------------------------------------------------------------------ wild crops
        public struct Wild { public long key; public CropKind kind; public Vector3 at; public float yaw, scale; }
        readonly Dictionary<Vector2Int, Wild[]> patches = new Dictionary<Vector2Int, Wild[]>();
        static long Key(int x, int z, int i) => (long)(x + 32768) << 24 | (long)(z + 32768) << 8 | (long)i;

        /// <summary>The wild plants of one 40 m square: a pure function of the land, the same on every machine, so a patch can
        /// grow back but never spread.</summary>
        Wild[] Patch(Vector2Int c)
        {
            if (patches.TryGetValue(c, out var made)) return made;
            if (patches.Count > 600) patches.Clear();
            uint h = unchecked((uint)c.x * 2654435769u ^ (uint)c.y * 2246822519u ^ 0x5EEDC20Bu);
            h ^= h >> 15; h = unchecked(h * 2246822519u); h ^= h >> 13; h = unchecked(h * 3266489917u); h ^= h >> 16;
            var rng = new System.Random((int)(h & 0x7FFFFFFF)); float F() => (float)rng.NextDouble();
            var found = new List<Wild>();
            if (F() < WildChance)
            {
                var kind = (CropKind)(1 + rng.Next(Crop.All.Length - 1)); int count = kind == CropKind.Wheat ? 5 + rng.Next(5) : 3 + rng.Next(3);
                float cx = (c.x + .15f + .7f * F()) * WildPatch, cz = (c.y + .15f + .7f * F()) * WildPatch, spread = 1 + count * .22f;
                for (int i = 0; i < count; i++)
                {
                    float angle = F() * Mathf.PI * 2, away = Mathf.Sqrt(F()) * spread, yaw = F() * 360, scale = .9f + .2f * F();
                    var at = Ground(cx + Mathf.Cos(angle) * away, cz + Mathf.Sin(angle) * away);
                    if (found.Exists(w => (w.at - at).sqrMagnitude < .16f) || !Fertile(at, out int biome, out _) || biome != Biomes.Grassland) continue;
                    found.Add(new Wild { key = Key(c.x, c.y, i), kind = kind, at = at, yaw = yaw, scale = scale });
                }
            }
            return patches[c] = found.ToArray();
        }

        /// <summary>Wild plants standing within a distance of a point.</summary>
        public List<Wild> WildNear(Vector3 at, float radius)
        {
            var near = new List<Wild>(); float reach = radius + 3;
            int x0 = Mathf.FloorToInt((at.x - reach) / WildPatch), x1 = Mathf.FloorToInt((at.x + reach) / WildPatch);
            int z0 = Mathf.FloorToInt((at.z - reach) / WildPatch), z1 = Mathf.FloorToInt((at.z + reach) / WildPatch);
            for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) foreach (var w in Patch(new Vector2Int(x, z)))
                if ((w.at.x - at.x) * (w.at.x - at.x) + (w.at.z - at.z) * (w.at.z - at.z) <= radius * radius && !taken.ContainsKey(w.key) && !soil.ContainsKey(CellOf(w.at))) near.Add(w);
            return near;
        }
        bool FindWild(long key, Vector3 at, out Wild wild)
        {
            foreach (var w in WildNear(at, 1)) if (w.key == key) { wild = w; return true; }
            wild = default; return false;
        }
    }
}

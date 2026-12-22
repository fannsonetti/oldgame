using System.Collections.Generic;
using Primal.Planet;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Gameplay
{
    using Kind = Primal.WorldGen.PlantKind;

    /// <summary>
    /// The scatter on a planet. A local chunk is one 64 m square of the local player's frame; it shows one canonical chunk of the planet,
    /// possibly half-turned. What grows there, its ids and every random draw and noise come from the canonical chunk and canonical
    /// coordinates alone, so every machine, every lap and every origin grows the same plants with the same ids (the plan's
    /// "canonical tile, layer and number"). Biomes come from the planet's own ground, not from a terrain's paint.
    /// </summary>
    public sealed partial class WorldScatter : IOriginShift
    {
        PlanetWorld planet; int around, planetSeed; float campX, campZ;
        /// <summary>Canonical chunks raised here, and by which local chunk: beside a fold point the same ground shows twice.</summary>
        readonly Dictionary<int, Cell> claimed = new Dictionary<int, Cell>();
        const int PlanetAcross = 4096, PlanetHalf = 2048;
        bool OnPlanet => planet != null;
        int Seed => OnPlanet ? planetSeed : env.seed;

        /// <summary>Near chunks still waiting for the host's mushroom strains (guests).</summary>
        public int PendingMushrooms { get { pendingMushrooms.RemoveWhere(cell => !cell.near || cell.mushrooms != null); return pendingMushrooms.Count; } }

        /// <summary>Trials: for each near chunk with mushrooms, what this machine holds and why any mushroom is not standing.</summary>
        public string MushroomReport()
        {
            var text = new System.Text.StringBuilder();
            foreach (var c in cells.Values)
            {
                if (!c.near || c.items == null) continue; int grown = 0; foreach (var item in c.items) if (item.kind == Kind.Mushroom) grown++; if (grown == 0) continue;
                int copies = 0; foreach (var other in cells.Values) if (ChunkId(other) == c.canon) copies++;
                text.Append($"chunk {ChunkId(c)} local {c.x},{c.z} turned {c.turned}: {grown} grown, strains {(c.mushrooms == null ? "none" : c.mushrooms.Length.ToString())}, raised {c.mushroomsRaised}, claimed {(claimed.TryGetValue(c.canon, out var h) ? h == c ? "here" : "by " + h.x + "," + h.z : "no")}, copies {copies}, pending {pendingMushrooms.Contains(c)}, jobs queued {work.Count}");
                if (c.mushrooms != null) { int i = 0; foreach (var item in c.items) if (item.kind == Kind.Mushroom) { var s = i < c.mushrooms.Length ? c.mushrooms[i] : null; i++; text.Append($" | {item.id}: {(s == null ? "no strain" : s.Valid ? (s.patch == item.id ? "ok" : "patch " + s.patch) : "invalid")} depth {WaterMap.Depth(item.at):0.00}"); } }
                text.AppendLine();
            }
            return text.ToString();
        }

        /// <summary>Whether a source is one of the scatter's: they move with their chunks, never with the camp.</summary>
        public static bool Owns(ResourceField.Source s) => s.id >= IdBase && s.id < TimberYard.FirstId;

        public void BeginPlanet(GameplaySession owner, CampsiteEnvironment environment, ResourceField resources, PlanetWorld world, Vector3 start)
        {
            session = owner; env = environment; field = resources; planet = world;
            around = world.Surface.Period / (int)Chunk; planetSeed = GenNoise.Stream(world.Plan.Seed, 91);
            Remember();
            origin = world.Regions.Count > 0 ? world.Regions[0].Frame.Bay : Vector3.zero; origin.y = 0; across = PlanetAcross; // chunks line up with the ground's tiles
            var camp = World.Current.Send(environment.transform.position, out _); campX = camp.x; campZ = camp.z;
            Shader.SetGlobalFloat("_PrimalBeds", Overworld ? 1 : 0); // TerrainSurface.cginc: layered rock on steep ground
            if (Overworld) gameObject.AddComponent<PlanetTurf>().Begin(planet, env);
            BuildPrototypes();
            Plan(start);
            while (work.Count > 0) Do(work.Dequeue());
        }

        /// <summary>The scene moved under everything: the chunk grid and every item's place move with it, so no chunk changes its ground.</summary>
        public void OriginMoved(Vector3 by)
        {
            if (!OnPlanet) return;
            origin += by;
            foreach (var c in cells.Values) if (c.items != null) for (int i = 0; i < c.items.Length; i++) c.items[i].at += by;
        }

        // ------------------------------------------------------------------ chunks
        int Key(int x, int z) => OnPlanet ? (z + PlanetHalf) * PlanetAcross + x + PlanetHalf : z * across + x;
        int Key(Cell c) => Key(c.x, c.z);
        Cell CellAt(int key) => OnPlanet ? new Cell { x = key % PlanetAcross - PlanetHalf, z = key / PlanetAcross - PlanetHalf } : new Cell { x = key % across, z = key / across };
        /// <summary>The chunk's number in ids and random draws: its canonical chunk on a planet, its grid cell on a map.</summary>
        int ChunkId(Cell c) { if (!OnPlanet) return c.z * across + c.x; Place(c); return c.canon; }
        /// <summary>What a cell is called in messages: by canonical chunk on a planet, where each machine's grid is its own.</summary>
        int WireKey(Cell c) => OnPlanet ? ChunkId(c) : c.z * across + c.x;

        /// <summary>Finds the canonical chunk a local chunk shows, from its centre (which never lies on a chunk's edge).</summary>
        void Place(Cell c)
        {
            if (c.canon >= 0) return;
            var centre = origin + new Vector3((c.x + .5f) * Chunk, 0, (c.z + .5f) * Chunk);
            World.Current.Canonical(centre, 0, out var place);
            int cx = (int)System.Math.Floor(place.x / Chunk), cz = (int)System.Math.Floor(place.z / Chunk); cx = (cx % around + around) % around;
            c.canon = cz * around + cx; c.turned = place.yaw > 90 && place.yaw < 270; c.cx = cx * Chunk; c.cz = cz * Chunk;
        }

        /// <summary>The local chunk that shows a canonical chunk: one already here, else the one near <paramref name="near"/> (none if null).</summary>
        Cell Showing(int canon, Vector3? near)
        {
            foreach (var c in cells.Values) if (ChunkId(c) == canon) return c;
            if (near == null) return null;
            int x = Index(near.Value.x, origin.x), z = Index(near.Value.z, origin.z);
            for (int dz = -2; dz <= 2; dz++) for (int dx = -2; dx <= 2; dx++)
            {
                var c = new Cell { x = x + dx, z = z + dz }; if (ChunkId(c) != canon) continue;
                return cells.TryGetValue(Key(c), out var known) ? known : cells[Key(c)] = c;
            }
            return null;
        }

        bool Claim(Cell c)
        {
            if (!OnPlanet) return true;
            int canon = ChunkId(c); if (claimed.TryGetValue(canon, out var holder) && holder != c && holder.near) return false;
            claimed[canon] = c; return true;
        }
        void Release(Cell c) { if (OnPlanet && claimed.TryGetValue(c.canon, out var holder) && holder == c) claimed.Remove(c.canon); }

        // ------------------------------------------------------------------ the seabed
        /// <summary>Metres under the mean sea from which the bed has its own finds: below the lowest usual tide, where the land's plants and stones never were.</summary>
        const float SeabedFrom = 1;
        /// <summary>Stones, flint and a few boulders lie in patches on the sea floor. They take the numbers of points where nothing on land could stand, so no find of an older save moves.</summary>
        bool Seabed(float x, float y, float z, float nx, float nz, float roll, float pick, float size, out Item found)
        {
            found = new Item { at = new Vector3(x, y, z), scale = 1 };
            float patch = Mathf.Clamp01(Mathf.PerlinNoise(nx / 37 + 311, nz / 37 + 173) * 2.6f - .8f); if (roll > .04f + .3f * patch || Slope(x, z) > 46) return false;
            if (pick < .5f) { found.kind = Kind.Rock; found.scale = .3f + .14f * size; } // small enough to pick up
            else if (pick < .82f) found.kind = Kind.Flint;
            else { found.kind = Kind.Rock; found.scale = .6f + 1.5f * size * size; }
            return true;
        }

        // ------------------------------------------------------------------ places in a chunk
        /// <summary>The point (u, v) of a chunk, 0..1 across its canonical ground: where it stands here, and its canonical coordinates for noise.</summary>
        void Spot(Cell c, float u, float v, out float x, out float z, out float nx, out float nz)
        {
            if (!OnPlanet) { x = origin.x + (c.x + u) * Chunk; z = origin.z + (c.z + v) * Chunk; nx = x; nz = z; return; }
            Place(c); float du = (u - .5f) * Chunk, dv = (v - .5f) * Chunk; if (c.turned) { du = -du; dv = -dv; }
            x = origin.x + (c.x + .5f) * Chunk + du; z = origin.z + (c.z + .5f) * Chunk + dv; nx = c.cx + u * Chunk; nz = c.cz + v * Chunk;
        }

        /// <summary>The other way: a local point's (u, v) in its chunk's canonical ground.</summary>
        void UV(Cell c, float x, float z, out float u, out float v)
        {
            if (!OnPlanet) { u = (x - origin.x - c.x * Chunk) / Chunk; v = (z - origin.z - c.z * Chunk) / Chunk; return; }
            Place(c); float du = x - origin.x - (c.x + .5f) * Chunk, dv = z - origin.z - (c.z + .5f) * Chunk; if (c.turned) { du = -du; dv = -dv; }
            u = du / Chunk + .5f; v = dv / Chunk + .5f;
        }

        float Turn(Cell c, float yaw) => OnPlanet && c.turned ? Mathf.Repeat(yaw + 180, 360) : yaw;

        /// <summary>Canonical coordinates of a local point, for noise; the point itself on a map.</summary>
        Vector2 Noise(Vector3 at) { if (!OnPlanet) return new Vector2(at.x, at.z); var n = World.Current.Send(at, out _); return new Vector2(n.x, n.z); }

        /// <summary>Metres from the arrival: from the world's origin on a map, from the camp along the planet's ground.</summary>
        float Home(float nx, float nz) => OnPlanet ? (float)planet.Surface.Distance(nx, nz, campX, campZ) : Mathf.Sqrt(nx * nx + nz * nz);

        bool Inside(float x, float z)
        {
            if (OnPlanet) return true;
            var data = terrain.terrainData; float tx = (x - origin.x) / data.size.x, tz = (z - origin.z) / data.size.z;
            return !(tx < 0 || tx > 1 || tz < 0 || tz > 1);
        }

        /// <summary>Steepness in degrees.</summary>
        float Slope(float x, float z)
        {
            if (!OnPlanet) { var data = terrain.terrainData; return data.GetSteepness((x - origin.x) / data.size.x, (z - origin.z) / data.size.z); }
            float gx = (PlanetHeight(x + 1, z) - PlanetHeight(x - 1, z)) * .5f, gz = (PlanetHeight(x, z + 1) - PlanetHeight(x, z - 1)) * .5f;
            return Mathf.Atan(Mathf.Sqrt(gx * gx + gz * gz)) * Mathf.Rad2Deg;
        }

        float PlanetHeight(float x, float z)
        {
            if (growing && World.Current.Covers(new Vector3(x, 0, z))) { var n = World.Current.Send(new Vector3(x, 0, z), out _); return (float)(planet.Ground.Generated(n.x, n.z, out _, out _) + WorldPlan.SeaLevel); }
            return World.Current.GroundAt(x, z, out float h) ? h : (float)WorldPlan.SeaLevel - 10;
        }

        int PlanetBiome(float x, float z) { var n = World.Current.Send(new Vector3(x, 0, z), out _); return CanonicalBiome(n.x, n.z); }
        int CanonicalBiome(double x, double z) { double h = planet.Ground.Generated(x, z, out double water, out _); return planet.Ground.Paint(x, z, h, water); }

        /// <summary>The biome of every 4 m of a chunk's canonical ground, as a terrain's paint would weigh it, indexed [v, u, layer].</summary>
        float[,,] PlanetSplat(Cell c, out int resolution)
        {
            Place(c); resolution = 16;
            if (c.splat != null) { resolution = c.splatRes; return c.splat; }
            var s = new float[resolution, resolution, Biomes.Count]; float step = Chunk / resolution;
            for (int j = 0; j < resolution; j++) for (int i = 0; i < resolution; i++) s[j, i, CanonicalBiome(c.cx + (i + .5f) * step, c.cz + (j + .5f) * step)] = 1;
            c.splat = s; c.splatRes = resolution; return s;
        }
    }
}

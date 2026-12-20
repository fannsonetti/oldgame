using UnityEngine;

namespace Primal
{
    /// <summary>Fresh water as a grid of texels: surface height in red and green, flow speed in blue, presence in alpha (255 under
    /// the sheet, less on its margin). See <see cref="WaterMap"/>.</summary>
    public sealed class WaterGrid
    {
        public float x0, z0, cell = 1; public int width, height; public Color32[] texels; public Texture texture;
    }

    /// <summary>
    /// The world being played, as every system sees it. <see cref="WorldRegions"/>, <see cref="WaterMap"/> and
    /// <see cref="GrasslandPlan"/> answer from here, so gameplay code does not know whether the land was made by hand
    /// (<see cref="PresetWorld"/>) or from a seed (ProceduralWorld).
    /// </summary>
    public abstract class World
    {
        static World current;
        /// <summary>The handcrafted world unless another has been entered.</summary>
        public static World Current => current ?? (current = new PresetWorld());
        /// <summary>Makes a world the current one; null goes back to the handcrafted one.</summary>
        public static void Enter(World world) { current = world; WaterMap.Bind(); }

        /// <summary>Region ids over the terrain, as described in <see cref="WorldRegions"/>.</summary>
        public abstract byte[] Regions { get; }
        /// <summary>Landmarks, and the zones that steer plants, deposits and wildlife.</summary>
        public abstract GrasslandPlan Features { get; }
        /// <summary>Rivers and lakes; null when there are none.</summary>
        public abstract WaterGrid Water { get; }
        /// <summary>Fresh water at a point, for worlds that have no one grid of it. See <see cref="WaterMap.TryGet"/>.</summary>
        public virtual bool TryWater(float x, float z, out float level, out float speed, out bool open) { level = speed = 0; open = false; return false; }
        /// <summary>World height of the sea's surface at a point, waves included where it has any.</summary>
        public virtual float SeaAt(Vector3 at) => Gameplay.MapPanel.SeaLevel;
        /// <summary>The highest the still sea ever stands: what must stay dry is put above it.</summary>
        public virtual float HighWater => Gameplay.MapPanel.SeaLevel;
        /// <summary>World height of the water's surface over a point as it stands now, with tide and waves: what swims, floats, wades or looks asks here.
        /// <see cref="TryWater"/> is the mean level, which what grows and is built keeps to. False where no water lies over the ground.</summary>
        public virtual bool SurfaceAt(Vector3 at, out float level, out bool fresh, out float speed)
        {
            level = SeaAt(at); fresh = false;
            if (WaterMap.TryGet(at.x, at.z, out float own, out speed, out _) && own > level) { level = own; fresh = true; } else speed = 0;
            return !GroundAt(at.x, at.z, out float ground) || level > ground;
        }
        /// <summary>Whether ice closes the water over a point.</summary>
        public virtual bool IceOver(Vector3 at) => false;
        /// <summary>Metres of water over a point, negative above the surface.</summary>
        public float DepthAt(Vector3 at) => SurfaceAt(at, out float level, out _, out _) ? level - at.y : -100;
        /// <summary>Forgets baked data that the editor has just rebuilt.</summary>
        public virtual void Reload() { }
        public abstract bool IsDeveloped(int region);
        /// <summary>The Early Access wall around the developed regions.</summary>
        public virtual bool Frontier => false;
        /// <summary>How thickly plants grow, against the biomes' own measure. Never touches rocks, flint or sticks.</summary>
        public virtual float Vegetation => 1;
        /// <summary>True when the land was generated: landmark footprints and zones may lie in any biome.</summary>
        public virtual bool Generated => false;

        // ------------------------------------------------------------------ the world at a point
        // Gameplay asks these, never Terrain.activeTerrain. The defaults answer from the one terrain of a handcrafted or bounded world.

        /// <summary>The one terrain under the whole world, for systems that still lay a single grid over it (scatter, farm plots, the
        /// map, the frontier, the water shader's depth). Null on a world made of many terrains.</summary>
        public virtual Terrain Single => Terrain.activeTerrain;
        /// <summary>True once there is ground to stand on.</summary>
        public virtual bool Ready => Single;
        /// <summary>True for a world with no edge, which needs no walls around it.</summary>
        public virtual bool Endless => false;

        /// <summary>The land's extent; false for a world with no edge.</summary>
        public virtual bool Extent(out Bounds bounds)
        {
            var t = Single; bounds = default; if (!t) return false;
            var b = t.terrainData.bounds; bounds = new Bounds(t.transform.position + b.center, b.size); return true;
        }

        /// <summary>Height of the ground at (x, z). Beyond a terrain's edge it is the height at the nearest edge.</summary>
        public virtual bool GroundAt(float x, float z, out float height)
        {
            var t = Single; height = 0; if (!t) return false;
            height = t.SampleHeight(new Vector3(x, 0, z)) + t.transform.position.y; return true;
        }

        /// <summary>Height of the floor under a place, which may lie in a tunnel with more ground over it.</summary>
        public virtual bool FloorAt(Vector3 at, out float height) => GroundAt(at.x, at.z, out height);

        /// <summary>True where the world has ground, sea floor included.</summary>
        public virtual bool Covers(Vector3 at)
        {
            var t = Single; if (!t) return false;
            var local = at - t.transform.position; var size = t.terrainData.size;
            return local.x >= 0 && local.z >= 0 && local.x < size.x && local.z < size.z;
        }

        /// <summary>The region at a point, as <see cref="WorldRegions"/> numbers them.</summary>
        public virtual int RegionAt(Vector3 at) { var t = Single; return t ? WorldRegions.At(t, at) : WorldRegions.Sea; }
        /// <summary>The biome underfoot, or null where none is known.</summary>
        public virtual Biome BiomeAt(Vector3 at) { var t = Single; return t ? Biomes.At(t, at) : null; }

        // ------------------------------------------------------------------ saved places
        // A world with one fixed origin saves local positions as they are. A planet's origin moves, and the same place has many copies
        // in local space, so its save keeps a canonical place beside each position (see Planet.PlanetRecords).

        /// <summary>The canonical place of a local point, for the save file; false where a local position is already what is saved.</summary>
        public virtual bool Canonical(Vector3 local, float yaw, out Planet.Place place) { place = default; return false; }
        /// <summary>Where a saved place appears now: its copy nearest to a local point.</summary>
        public virtual Vector3 Local(in Planet.Place place, Vector3 near, out float yaw) { yaw = place.yaw; return new Vector3((float)place.x, place.y, (float)place.z); }
        /// <summary>True when the copy of a local point's place nearest its region's origin is another copy: the point has come round the
        /// world since it was placed, and moves as <paramref name="move"/> says. Never on a world with an edge.</summary>
        public virtual bool Recopy(Vector3 local, out Recopied move) { move = default; return false; }
        /// <summary>Writes canonical places into a save's records just before it is written. Nothing on a world with one fixed origin.</summary>
        public virtual void Stamp(SaveData save) { }

        // ------------------------------------------------------------------ sent positions
        // What one machine sends another names a point both understand. With one fixed origin that is the local position itself, so
        // messages are as they always were. On a planet it is the canonical place in the same three floats (x and z on the canonical ground,
        // and the height), and each machine's copy of it may lie half-turned: headings, directions and rotations turn with it (HalfTurn).

        /// <summary>A local point as it is sent; <paramref name="turned"/> when this machine's copy of it lies half-turned.</summary>
        public virtual Vector3 Send(Vector3 local, out bool turned) { turned = false; return local; }
        /// <summary>A sent point here: its copy nearest a local point; <paramref name="turned"/> when that copy lies half-turned.</summary>
        public virtual Vector3 Receive(Vector3 sent, Vector3 near, out bool turned) { turned = false; return sent; }
        /// <summary>A sent point here, beside the player nearest it (see <see cref="Beside"/>).</summary>
        public Vector3 Receive(Vector3 sent, out bool turned) => Receive(sent, Beside != null ? Beside(sent) : default, out turned);
        /// <summary>Metres between two sent points, along the ground.</summary>
        public virtual float Apart(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }
        /// <summary>Set by a shared world: the local point beside which a sent point is placed, by default the player nearest it.</summary>
        public System.Func<Vector3, Vector3> Beside;
        /// <summary>The rigid move from a local thing to how it is sent, for things with more than one point or a rotation.</summary>
        public Recopied Outgoing(Vector3 local) { var to = Send(local, out bool turned); return new Recopied { from = local, to = to, turned = turned }; }
        /// <summary>The rigid move from a sent thing to its copy here.</summary>
        public Recopied Incoming(Vector3 sent) { var to = Receive(sent, out bool turned); return new Recopied { from = sent, to = to, turned = turned }; }
    }

    /// <summary>Turns a heading, a direction or a rotation by half a turn about the vertical, when the copy it belongs to lies so.</summary>
    public static class HalfTurn
    {
        public static float Yaw(float yaw, bool turned) => turned ? Mathf.Repeat(yaw + 180, 360) : yaw;
        public static Vector3 Direction(Vector3 v, bool turned) => turned ? new Vector3(-v.x, v.y, -v.z) : v;
        public static Vector2 Direction(Vector2 v, bool turned) => turned ? -v : v;
        public static Quaternion Rotation(Quaternion q, bool turned) => turned ? Quaternion.Euler(0, 180, 0) * q : q;
    }

    /// <summary>How something moves from one copy of its place to another on a planet: from one local point to another, half-turned or not.
    /// Whatever keeps its shape around that point (a carcass's limbs, an animal's home, a crop's row) moves with it the same way.</summary>
    public struct Recopied
    {
        public Vector3 from, to; public bool turned;
        public Vector3 Point(Vector3 p) { var d = p - from; return to + (turned ? new Vector3(-d.x, d.y, -d.z) : d); }
        public Quaternion Rotation(Quaternion q) => turned ? Quaternion.Euler(0, 180, 0) * q : q;
        public float Yaw(float yaw) => turned ? Mathf.Repeat(yaw + 180, 360) : yaw;
    }

    /// <summary>The handcrafted map: its baked resources, exactly as they were.</summary>
    public sealed class PresetWorld : World
    {
        byte[] regions; GrasslandPlan features; bool featuresRead; WaterGrid water;

        public override byte[] Regions
        {
            get
            {
                if (regions == null) { var asset = Resources.Load<TextAsset>("World/Regions"); if (asset && asset.bytes.Length == WorldRegions.Res * WorldRegions.Res) regions = asset.bytes; }
                return regions;
            }
        }

        public override GrasslandPlan Features
        {
            get
            {
                if (!featuresRead) { featuresRead = true; var a = Resources.Load<TextAsset>("World/GrasslandFeatures"); if (a) features = JsonUtility.FromJson<GrasslandPlan>(a.text); }
                return features;
            }
        }

        public override WaterGrid Water
        {
            get
            {
                if (water != null) return water;
                var map = Resources.Load<Texture2D>(WaterMap.ResourcePath);
                return map ? water = new WaterGrid { x0 = WaterMap.X0, z0 = WaterMap.Z0, width = WaterMap.Width, height = WaterMap.Height, texels = map.GetPixels32(), texture = map } : null;
            }
        }

        public override void Reload() { regions = null; featuresRead = false; water = null; }
        public override bool IsDeveloped(int region) => WorldRegions.Developed.Contains(region);
        public override bool Frontier => true;
    }
}

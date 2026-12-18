using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>
    /// A planet as the game's shared systems see it through <see cref="World.Current"/>. Those parts of a world that are one grid over one
    /// terrain do not exist here: there is no such rectangle on a planet. What can be asked about a point is answered from the planet itself.
    /// </summary>
    public sealed class PlanetaryWorld : World
    {
        readonly PlanetWorld planet;
        public PlanetaryWorld(PlanetWorld planet) { this.planet = planet; }

        public override byte[] Regions => null;
        public override GrasslandPlan Features => null;
        public override WaterGrid Water => null;
        public override bool IsDeveloped(int region) => true;
        public override bool Generated => true;
        public override float Vegetation => planet.Plan.Settings.vegetation / 100f;

        public override Terrain Single => null;
        public override bool Ready => planet && planet.Regions.Count > 0;
        public override bool Endless => true;
        public override bool Extent(out Bounds bounds) { bounds = default; return false; }
        public override bool GroundAt(float x, float z, out float height)
        {
            height = 0; if (!Plane(x, z, out var p)) return false;
            height = (float)(planet.Ground.Height(p.x, p.z, out _) + WorldPlan.SeaLevel); return true;
        }
        public override bool Covers(Vector3 at) => Plane(at.x, at.z, out _);
        public override int RegionAt(Vector3 at) => Plane(at.x, at.z, out var p) ? planet.Plan.region[planet.Plan.Index(p.x, p.z)] : WorldRegions.Sea;
        public override Biome BiomeAt(Vector3 at)
        {
            if (!Plane(at.x, at.z, out var p)) return null;
            double height = planet.Ground.Height(p.x, p.z, out double water); return Biomes.All[planet.Ground.Paint(p.x, p.z, height, water)];
        }

        // ------------------------------------------------------------------ saved places
        public override bool Canonical(Vector3 local, float yaw, out Place place)
        {
            var frame = FrameNear(local); place = frame != null ? frame.Canonical(local, yaw) : default; return frame != null;
        }
        public override Vector3 Local(in Place place, Vector3 near, out float yaw)
        {
            var frame = FrameNear(near); return frame != null ? frame.Local(place, near, out yaw) : base.Local(place, near, out yaw);
        }
        public override bool Recopy(Vector3 local, out Recopied move)
        {
            move = default; var frame = FrameNear(local); if (frame == null) return false;
            var to = frame.Local(frame.Canonical(local, 0), frame.Bay, out float yaw); to.y = local.y;
            if (Flat(to - local) < 1) return false;
            move = new Recopied { from = local, to = to, turned = Mathf.Abs(Mathf.DeltaAngle(yaw, 0)) > 90 }; return true;
        }
        public override void Stamp(SaveData save) => PlanetRecords.Stamp(save, this);
        public override float Apart(Vector3 a, Vector3 b)
        {
            if (!Canonical(a, 0, out var p) || !Canonical(b, 0, out var q)) return base.Apart(a, b);
            return (float)planet.Surface.Distance(p.x, p.z, q.x, q.z);
        }

        /// <summary>The frame of the region a point lies in, or of the nearest region's when it lies beyond them all (it came round the planet).</summary>
        PlanetFrame FrameNear(Vector3 at)
        {
            if (!planet || planet.Regions.Count == 0) return null;
            var region = planet.RegionAt(at); if (region != null) return region.Frame;
            PlanetRegion best = null; float nearest = float.MaxValue;
            foreach (var r in planet.Regions) { float d = Flat(r.Frame.Bay - at); if (d < nearest) { nearest = d; best = r; } }
            return best.Frame;
        }
        static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);

        /// <summary>A local position on the canonical plane, through the region it lies in; false outside every loaded region.</summary>
        bool Plane(float x, float z, out (double x, double z) p)
        {
            p = default; var at = new Vector3(x, 0, z); var region = planet ? planet.RegionAt(at) : null; if (region == null) return false;
            p = region.Frame.Plane(at); return true;
        }

        public override bool TryWater(float x, float z, out float level, out float speed, out bool open)
        {
            level = speed = 0; open = false; var at = new Vector3(x, 0, z); var region = planet ? planet.RegionAt(at) : null; if (region == null) return false;
            var p = region.Frame.Plane(at); double height = planet.Ground.Height(p.x, p.z, out double water); if (double.IsNaN(water)) return false;
            level = (float)(water + WorldPlan.SeaLevel); speed = planet.Plan.IsLake(planet.Plan.Index(p.x, p.z)) ? 0 : .1f; open = height < water; return true;
        }
    }
}

using System;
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
        public PlanetWorld Planet => planet;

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
            double ground = planet.Ground.Height(p.x, p.z, out _); if (planet.Mines.Any) ground = Math.Min(ground, planet.Mines.Ground(p.x, p.z)); // down an open shaft
            height = (float)(ground + WorldPlan.SeaLevel); return true;
        }
        public override bool FloorAt(Vector3 at, out float height)
        {
            if (!planet.Mines.Any || !Plane(at.x, at.z, out var p)) return GroundAt(at.x, at.z, out height);
            height = (float)(planet.Mines.Floor(p.x, at.y - WorldPlan.SeaLevel, p.z) + WorldPlan.SeaLevel); return true;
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
        public override void Stamp(SaveData save) { PlanetRecords.Stamp(save, this); if (save?.planet != null) planet.CaptureGround(save.planet); }

        // ------------------------------------------------------------------ sent positions
        public override Vector3 Send(Vector3 local, out bool turned)
        {
            turned = false; var frame = FrameNear(local); if (frame == null) return local;
            var c = frame.Canonical(local, 0); turned = Half(c.yaw); return new Vector3((float)c.x, local.y, (float)c.z);
        }
        public override Vector3 Receive(Vector3 sent, Vector3 near, out bool turned)
        {
            turned = false; var frame = FrameNear(near);
            if (frame == null || !(Mathf.Abs(sent.x) < 1e7f && Mathf.Abs(sent.z) < 1e7f)) return sent; // garbage, NaN included: left as it came, for the caller's checks
            var to = frame.Local(new Place { x = sent.x, z = sent.z, y = sent.y }, near, out float yaw); turned = Half(yaw); return to;
        }
        public override float Apart(Vector3 a, Vector3 b) => planet ? (float)planet.Surface.Distance(a.x, a.z, b.x, b.z) : base.Apart(a, b);
        static bool Half(float yaw) => yaw > 90 && yaw < 270;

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

        public override float SeaAt(Vector3 at) => planet ? planet.SeaAt(at) : base.SeaAt(at);
        public override float HighWater => planet ? (float)WorldPlan.SeaLevel + planet.Tides.High : base.HighWater;
        public override bool IceOver(Vector3 at)
        {
            if (!Plane(at.x, at.z, out var p)) return false; planet.Ground.Height(p.x, p.z, out double water); return planet.Ground.Frozen(p.x, p.z, water) > 0;
        }
        public override bool SurfaceAt(Vector3 at, out float level, out bool fresh, out float speed)
        {
            level = SeaAt(at); fresh = false; speed = 0; if (!Plane(at.x, at.z, out var p)) return true;
            double ground = planet.Ground.Height(p.x, p.z, out double water, out var stream);
            if (!double.IsNaN(water))
            {
                float tide = planet.Tides.At(p.x, p.z), own = Tides.Fresh((float)water, tide, planet.Tides.Drains(p.x, p.z, (float)water));
                if (tide <= water) { level = own + (float)WorldPlan.SeaLevel; fresh = true; speed = stream.speed; }
            }
            return level > ground + WorldPlan.SeaLevel && !(planet.Mines.Any && planet.Mines.Roofed(p.x, at.y - WorldPlan.SeaLevel, p.z)); // rock keeps the water out of a tunnel
        }
        public override bool TryWater(float x, float z, out float level, out float speed, out bool open)
        {
            level = speed = 0; open = false; var at = new Vector3(x, 0, z); var region = planet ? planet.RegionAt(at) : null; if (region == null) return false;
            var p = region.Frame.Plane(at); double height = planet.Ground.Height(p.x, p.z, out double water); if (double.IsNaN(water)) return false;
            level = (float)(water + WorldPlan.SeaLevel); speed = planet.Plan.IsLake(planet.Plan.Index(p.x, p.z)) ? 0 : .1f; open = height < water; return true;
        }
    }
}

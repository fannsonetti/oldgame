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

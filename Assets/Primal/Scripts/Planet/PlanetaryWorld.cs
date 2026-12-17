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

        public override bool TryWater(float x, float z, out float level, out float speed, out bool open)
        {
            level = speed = 0; open = false; var at = new Vector3(x, 0, z); var region = planet ? planet.RegionAt(at) : null; if (region == null) return false;
            var p = region.Frame.Plane(at); double height = planet.Ground.Height(p.x, p.z, out double water); if (double.IsNaN(water)) return false;
            level = (float)(water + WorldPlan.SeaLevel); speed = planet.Plan.IsLake(planet.Plan.Index(p.x, p.z)) ? 0 : .1f; open = height < water; return true;
        }
    }
}

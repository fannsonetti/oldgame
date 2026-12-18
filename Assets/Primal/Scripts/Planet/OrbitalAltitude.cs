using System;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>
    /// Heights of the orbital transition, measured in planet diameters so that a small world and a large one feel alike. The blend
    /// starts at <see cref="BlendStart"/> diameters above the ground and reaches the full sphere at <see cref="SpaceStart"/>.
    /// Both values are provisional: they are to be set by prototyping (the orbital view is not approved beyond that), not taken as final.
    /// </summary>
    [Serializable]
    public struct OrbitalAltitude
    {
        /// <summary>Diameters above the ground where the blend from flat ground to sphere begins. Provisional.</summary>
        [Tooltip("Diameters above the ground where the blend begins. Provisional, set by prototyping.")]
        public float BlendStart;
        /// <summary>Diameters above the ground where the view is fully the sphere. Provisional.</summary>
        [Tooltip("Diameters above the ground where the view is fully the sphere. Provisional, set by prototyping.")]
        public float SpaceStart;

        public static OrbitalAltitude Default => new OrbitalAltitude { BlendStart = .25f, SpaceStart = 1f };

        /// <summary>Radius of the planet's sphere in metres, from its surface area (the same value <see cref="WorldGen.PlanetSurface"/> uses).</summary>
        public static double Radius(WorldGen.PlanetSurface surface) => surface.Radius;

        /// <summary>Diameter of the planet's sphere in metres.</summary>
        public static double Diameter(WorldGen.PlanetSurface surface) => 2 * surface.Radius;

        /// <summary>Height above ground, in metres, where the blend begins.</summary>
        public double BlendStartMetres(WorldGen.PlanetSurface surface) => BlendStart * Diameter(surface);

        /// <summary>Height above ground, in metres, where the view is fully the sphere.</summary>
        public double SpaceStartMetres(WorldGen.PlanetSurface surface) => SpaceStart * Diameter(surface);

        /// <summary>0 on the ground, 1 once the view is fully the sphere, smoothly between.</summary>
        public float BlendAt(double heightMetres, WorldGen.PlanetSurface surface)
        {
            double from = BlendStartMetres(surface), to = SpaceStartMetres(surface);
            if (to <= from) return heightMetres >= to ? 1f : 0f;
            float t = Mathf.Clamp01((float)((heightMetres - from) / (to - from)));
            return t * t * (3 - 2 * t); // smoothstep, so the blend starts and ends gently
        }
    }
}

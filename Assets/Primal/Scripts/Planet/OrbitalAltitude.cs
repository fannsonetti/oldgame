using System;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>
    /// Heights of the orbital transition, measured in planet diameters so that a small world and a large one feel alike. All values are
    /// provisional: they are to be set by looking at the transition, not taken as final.
    /// <list type="bullet">
    /// <item><see cref="GlobeStart"/>: the globe takes over from the far ground and the flat sea sheet (still flat near the player).</item>
    /// <item><see cref="TilesEnd"/>: the streamed ground tiles stop being drawn; their colliders stay while they are streamed.</item>
    /// <item><see cref="BlendStart"/>: the flat middle starts shrinking and the distant ground starts curving.</item>
    /// <item><see cref="SpaceStart"/>: nothing is flat any more, the globe has its true radius and the sky is space.</item>
    /// </list>
    /// </summary>
    [Serializable]
    public struct OrbitalAltitude
    {
        /// <summary>Diameters above the ground where the blend from flat ground to sphere begins. Provisional.</summary>
        [Tooltip("Diameters above the ground where the distant ground starts curving. Provisional, set by prototyping.")]
        public float BlendStart;
        /// <summary>Diameters above the ground where the view is fully the sphere. Provisional.</summary>
        [Tooltip("Diameters above the ground where the view is fully the sphere. Provisional, set by prototyping.")]
        public float SpaceStart;
        /// <summary>Diameters above the ground where the globe replaces the far ground. .15 is EXPERIMENTAL, kept for visual testing (owner, 2026-12-18); not an approved threshold. The committed value before this was .02.</summary>
        [Tooltip("Diameters above the ground where the globe replaces the far ground and the flat sea. Provisional; .15 is experimental.")]
        public float GlobeStart;
        [Tooltip("Diameters above the ground where the streamed ground tiles stop being drawn. Provisional.")]
        public float TilesEnd;
        [Tooltip("Radius of the flat middle, in diameters, until the blend starts; it shrinks to nothing by space. Provisional.")]
        public float FlatRadius;

        public static OrbitalAltitude Default => new OrbitalAltitude { BlendStart = .25f, SpaceStart = 1f, GlobeStart = .15f, TilesEnd = .15f, FlatRadius = .3f };

        /// <summary>Radius of the planet's sphere in metres, from its surface area (the same value <see cref="WorldGen.PlanetSurface"/> uses).</summary>
        public static double Radius(WorldGen.PlanetSurface surface) => surface.Radius;

        /// <summary>Diameter of the planet's sphere in metres.</summary>
        public static double Diameter(WorldGen.PlanetSurface surface) => 2 * surface.Radius;

        /// <summary>Height above ground, in metres, where the blend begins.</summary>
        public double BlendStartMetres(WorldGen.PlanetSurface surface) => BlendStart * Diameter(surface);

        /// <summary>Height above ground, in metres, where the view is fully the sphere.</summary>
        public double SpaceStartMetres(WorldGen.PlanetSurface surface) => SpaceStart * Diameter(surface);

        /// <summary>0 on the ground, 1 once the view is fully the sphere, smoothly between.</summary>
        public float BlendAt(double heightMetres, WorldGen.PlanetSurface surface) => Smooth(heightMetres, BlendStartMetres(surface), SpaceStartMetres(surface));

        /// <summary>0 below the globe, 1 in space: how far the sky has turned to space.</summary>
        public float SpaceAt(double heightMetres, WorldGen.PlanetSurface surface) => Smooth(heightMetres, GlobeStart * Diameter(surface), SpaceStartMetres(surface));

        static float Smooth(double h, double from, double to)
        {
            if (to <= from) return h >= to ? 1f : 0f;
            float t = Mathf.Clamp01((float)((h - from) / (to - from)));
            return t * t * (3 - 2 * t); // smoothstep, so the blend starts and ends gently
        }
    }
}

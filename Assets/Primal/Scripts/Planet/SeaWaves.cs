using System;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>
    /// The waves of a planet's sea: one function of place and time for everything that needs the surface, be it drawn, swum in or
    /// floated on. Waves run through solid space round the globe rather than over the flat ground, so they cross every fold and seam
    /// unbroken and every machine sees the same wave at the same canonical place.
    /// </summary>
    public sealed class SeaWaves
    {
        /// <summary>Metres of water in which waves stand at full height; they die away towards the shore.</summary>
        public const float Deep = 14;
        // ponytail: one sea state. Weather can scale the heights here once it reaches planets.
        static readonly Vector3[] Way = { new Vector3(.61f, .72f, .33f), new Vector3(-.38f, .55f, .74f), new Vector3(.79f, -.24f, .56f), new Vector3(.12f, .83f, -.55f) };
        static readonly float[] Length = { 62, 37, 21, 13 }, Tall = { .34f, .2f, .11f, .06f };
        readonly Vector3[] run = new Vector3[Way.Length]; readonly double[] pace = new double[Way.Length], first = new double[Way.Length];

        public SeaWaves(int seed)
        {
            int own = GenNoise.Stream(seed, 160);
            for (int k = 0; k < Way.Length; k++) { double wave = 2 * Math.PI / Length[k]; run[k] = Way[k].normalized * (float)wave; pace[k] = Math.Sqrt(9.81 * wave); first[k] = 2 * Math.PI * GenNoise.Unit(own, k, 0); }
        }

        /// <summary>How much of their full height waves have over water of some depth. 0 on land.</summary>
        public static float Strength(double depth) { float t = Mathf.Clamp01((float)depth / Deep); return t * (2 - t); }

        /// <summary>Metres above the still sea. <paramref name="solid"/> is the place in metres from the globe's centre, see <see cref="Solid"/>.</summary>
        public float Height(Vector3 solid, float strength, double time)
        {
            if (strength <= 0) return 0; float sum = 0;
            for (int k = 0; k < run.Length; k++) sum += Tall[k] * Mathf.Sin(Vector3.Dot(run[k], solid) - Turned(k, time)); return sum * strength;
        }

        /// <summary>The same waves for the water shader: each one's direction and number with its angle now, and their heights.</summary>
        public void Upload(Vector4[] waves, double time) { for (int k = 0; k < run.Length; k++) waves[k] = new Vector4(run[k].x, run[k].y, run[k].z, Turned(k, time)); }
        public static Vector4 Heights => new Vector4(Tall[0], Tall[1], Tall[2], Tall[3]);

        // The angle is brought under one turn before it becomes a float, or waves would stutter after some hours.
        float Turned(int k, double time) { double a = pace[k] * time - first[k]; return (float)(a - Math.Floor(a / (2 * Math.PI)) * 2 * Math.PI); }

        /// <summary>A place on the plane, on any copy of the ground, as a point of the globe.</summary>
        public static Vector3 Solid(PlanetSurface surface, double x, double z) { var d = surface.Direction(x, z); return new Vector3((float)(d.x * surface.Radius), (float)(d.y * surface.Radius), (float)(d.z * surface.Radius)); }
    }
}

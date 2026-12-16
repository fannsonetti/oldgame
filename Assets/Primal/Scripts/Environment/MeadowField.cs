using UnityEngine;

namespace Primal
{
    /// <summary>The meadow's shared world field, mirroring TerrainSurface.cginc (PrimalHash, PrimalValueNoise, PrimalBloom,
    /// PrimalPetalHue, PrimalClump) exactly, so scattered flowers and tufts sit in the same patches the shaders draw.</summary>
    public static class MeadowField
    {
        static uint Pcg(uint x, uint y)
        {
            unchecked
            {
                x = x * 1664525u + 1013904223u; y = y * 1664525u + 1013904223u;
                x += y * 1664525u; y += x * 1664525u; x ^= x >> 16; y ^= y >> 16;
                x += y * 1664525u; y += x * 1664525u; x ^= x >> 16; y ^= y >> 16;
                return x ^ y;
            }
        }

        public static float Hash(float x, float z, uint salt) =>
            (float)(unchecked(Pcg((uint)Mathf.FloorToInt(x) + salt * 2654435769u, (uint)Mathf.FloorToInt(z) + salt * 2246822507u)) / 4294967296.0);

        public static float Value(float x, float z)
        {
            float ix = Mathf.Floor(x), iz = Mathf.Floor(z), fx = x - ix, fz = z - iz;
            fx = fx * fx * (3 - 2 * fx); fz = fz * fz * (3 - 2 * fz);
            return Mathf.Lerp(Mathf.Lerp(Hash(ix, iz, 0), Hash(ix + 1, iz, 0), fx), Mathf.Lerp(Hash(ix, iz + 1, 0), Hash(ix + 1, iz + 1, 0), fx), fz);
        }

        /// <summary>The broad part of PrimalBloom: 0 outside a wildflower drift, rising to 1 at its heart.</summary>
        public static float Drift(float x, float z) => Mathf.InverseLerp(.6f, .82f, Value(x / 41 + 5.3f, z / 41 + 8.8f));

        /// <summary>The drift's dominant species, in WorldScatter's flower order: Daisy, Buttercup, Foxglove, Harebell.</summary>
        public static int Species(float x, float z)
        {
            float hue = Value(x / 70 + 2.2f, z / 70 + 9.4f);
            return hue < .3f ? 1 : hue < .55f ? 0 : hue < .8f ? 2 : 3;
        }

        public static float Clump(float x, float z) => Value(x / 13 + 31, z / 13 + 17);

#if UNITY_EDITOR
        [UnityEditor.MenuItem("PRIMAL/Checks/Meadow Field Self-Check")]
        static void SelfCheck()
        {
            // values in range, continuous across cell edges, and decorrelated between neighbouring cells
            float prev = Value(-3000.5f, 1200.25f), worst = 0, sum = 0, cross = 0;
            for (int i = 1; i < 4000; i++)
            {
                float v = Value(-3000.5f + i * .01f, 1200.25f);
                Debug.Assert(v >= 0 && v <= 1, "MeadowField out of range");
                worst = Mathf.Max(worst, Mathf.Abs(v - prev)); prev = v;
                float a = Hash(i, 7, 3) - .5f, b = Hash(i + 1, 7, 3) - .5f; sum += a * a; cross += a * b;
            }
            Debug.Assert(worst < .05f, "MeadowField jumps at a cell edge: " + worst);
            Debug.Assert(Mathf.Abs(cross / sum) < .1f, "MeadowField neighbours correlate: " + cross / sum);
            Debug.Log("MeadowField self-check: max step " + worst + ", neighbour correlation " + cross / sum);
        }
#endif
    }
}

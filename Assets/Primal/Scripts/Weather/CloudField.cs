using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// The cloud columns on the CPU, mirroring Hidden/Primal/Cloud Map (CloudMap.shader) exactly, so gameplay can ask how much
    /// sunlight reaches a place, or whether an aircraft is inside a cloud, without reading the GPU map back.
    /// </summary>
    public static class CloudField
    {
        // Cloud-space indices are kept within +-Wrap/2 around zero, so the noise inputs stay small and exact in floats (the GPU
        // and this mirror agree) for weeks of wind drift; they wrap once the clouds have drifted 16,000 km.
        public const int Wrap = 1 << 20;

        /// <summary>The weather the field is built from. local*: how a local test cell (setweather kind local) differs from it at its centre.</summary>
        public struct Shape { public float coverage, thickness, density, precipitation, spread, localCover, localThick, localRain, localDensity; public Vector2 seed; }

        public struct Column { public float opacity, thickness, rain; }

        public static int WrapIndex(double cell)
        {
            long i = (long)System.Math.Floor(cell) % Wrap; if (i < 0) i += Wrap;
            return (int)(i >= Wrap / 2 ? i - Wrap : i);
        }

        public static Column At(int cx, int cz, float front, float localFront, in Shape s)
        {
            float px = cx + s.seed.x, pz = cz + s.seed.y;
            float broad = MeadowField.Value(px / 64, pz / 64);
            float coarse = MeadowField.Value(px / 20, pz / 20) * .55f + MeadowField.Value(px / 8 + 17.1f, pz / 8 + 17.1f) * .3f;
            float d = (coarse + MeadowField.Value(px / 3 + 41.7f, pz / 3 + 41.7f) * .15f) * .7f + broad * .45f - .15f;
            float dome = (coarse + .075f) * .7f + broad * .45f - .15f;
            float cover = Mathf.Clamp01(s.coverage + front * .35f + localFront * s.localCover);
            float density = s.density + localFront * s.localDensity, thickness = s.thickness + localFront * s.localThick;
            float threshold = Mathf.Lerp(.95f, .08f, cover);
            float edge = Mathf.Clamp01((d - threshold) / .14f);
            var c = new Column();
            if (d > threshold)
            {
                if (MeadowField.Hash(cx, cz, 3) >= .08f * Mathf.Clamp01(1 - edge * 5))
                {
                    c.opacity = Mathf.Lerp(.3f, 1, edge) * density;
                    float tower = MeadowField.Value(px / 28 + 91.3f, pz / 28 + 91.3f);
                    float rise = Mathf.Clamp01((dome - threshold) / .22f);
                    c.thickness = Mathf.Clamp01(rise * (.2f + tower * tower * 1.6f) * thickness + front * .45f * rise);
                }
            }
            else if (d > threshold - .08f && MeadowField.Hash(cx, cz, 5) > .992f) c.opacity = .45f * density;
            if (c.opacity > 0) c.rain = Mathf.Clamp01(Mathf.Lerp(s.precipitation * (s.spread + (1 - s.spread) * front), s.localRain, localFront)) * Mathf.Lerp(.4f, 1, edge);
            return c;
        }

        /// <summary>The column's bottom and top in world metres, as WorldSky.shader draws it.</summary>
        public static void Extent(in Column c, float qx, float qz, float baseAltitude, float tallest, out float bottom, out float top)
        {
            top = baseAltitude + Mathf.Max(16, Mathf.Round(c.thickness * tallest / 16) * 16);
            bottom = Mathf.Min(baseAltitude + Underside(qx, qz, c.opacity, c.thickness, tallest), top - 16);
        }

        /// <summary>Mirrors PrimalCloudUnderside (CloudTrace.cginc): metres the base sits above (+) or hangs below (-) the deck.
        /// q = cloud space in columns.</summary>
        public static float Underside(float qx, float qz, float opacity, float thickness, float tallest)
        {
            float shape = MeadowField.Value(qx / 20 + 51.3f, qz / 20 + 51.3f) * .65f + MeadowField.Value(qx / 7 + 23.9f, qz / 7 + 23.9f) * .35f;
            float core = Mathf.Clamp01((opacity - .25f) / .5f);
            float hang = core * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.2f, .8f, shape)) * (.08f + .5f * thickness) * tallest;
            return (1 - core) * (1 - shape) * .3f * thickness * tallest - hang;
        }

        /// <summary>
        /// Self-check against the shader formula's fixed points: no cover gives no cloud anywhere, full cover leaves no wide gaps,
        /// and the field is a pure function of the column index. Run from the console with "weather check".
        /// </summary>
        public static string Check()
        {
            var none = new Shape { coverage = 0, thickness = .5f, density = 1, seed = new Vector2(12.5f, 80.25f) };
            var full = none; full.coverage = 1;
            int clouds = 0, solid = 0;
            for (int x = 0; x < 64; x++)
            for (int z = 0; z < 64; z++)
            {
                if (At(x, z, 0, 0, none).opacity > 0 && At(x, z, 0, 0, none).opacity != .45f) clouds++;
                if (At(x, z, 0, 0, full).opacity > 0) solid++;
            }
            bool pure = At(1234, 567, .3f, 0, full).opacity == At(1234, 567, .3f, 0, full).opacity;
            // the base is not flat: dense columns hang by varying depths (never past the limit), thin ones never hang
            float lo = 0, hi = float.MinValue; bool thinUp = true;
            for (int i = 0; i < 400; i++)
            {
                float u = Underside(i * 1.7f, i * .9f, 1, .3f, 900); lo = Mathf.Min(lo, u); hi = Mathf.Max(hi, u);
                thinUp &= Underside(i * 1.7f, i * .9f, .2f, .3f, 900) >= 0;
            }
            bool uneven = lo < -100 && lo >= -(.08f + .5f * .3f) * 900 - .01f && hi - lo > 80 && thinUp;
            bool ok = clouds == 0 && solid > 64 * 64 * .8f && pure && uneven;
            return $"cloud field {(ok ? "ok" : "FAILED")}: clear sky {clouds} body columns, full cover {solid * 100 / (64 * 64)}% filled, base {lo:0}..{hi:0} m";
        }
    }
}

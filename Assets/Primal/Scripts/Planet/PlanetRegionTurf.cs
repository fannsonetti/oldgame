using System;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    public sealed partial class PlanetRegion
    {
        public sealed partial class Patch
        {
            /// <summary>Squares of turf along a tile's side, 8 m each.</summary>
            public const int TurfAcross = Tile / 8;
            float[] turfLow, turfHigh; // metres over the tile's root; low above high where nothing grows
            /// <summary>Whether any turf grows on the tile, and what its grass is drawn with.</summary>
            public bool Grassy { get; private set; }
            public MaterialPropertyBlock TurfDress { get; private set; }

            /// <summary>The ground's lowest and highest metre in one square of turf, or false where it is bare.</summary>
            public bool Turf(int square, out float low, out float high) { low = turfLow[square]; high = turfHigh[square]; return low <= high; }

            /// <summary>Finds the squares with grass. Called whenever the tile's ground or paint is new.</summary>
            void Sow(PlanetGround.Tile tile)
            {
                if (dress == null || !world.Plan.Settings.Overworld) return; turfLow ??= new float[TurfAcross * TurfAcross]; turfHigh ??= new float[TurfAcross * TurfAcross]; Grassy = false;
                const int side = PlanetGround.WaterSamples, samples = PlanetGround.Samples, span = Tile / TurfAcross;
                for (int square = 0; square < turfLow.Length; square++)
                {
                    int x = square % TurfAcross, z = square / TurfAcross; if (Turned) { x = TurfAcross - 1 - x; z = TurfAcross - 1 - z; } float low = float.MaxValue, high = float.MinValue, most = 0;
                    for (int j = 0; j <= 2; j++) for (int i = 0; i <= 2; i++)
                    {
                        int at = (z * 2 + j) * side + x * 2 + i; float cover = 0;
                        for (int k = 0; k < tile.Control.Length; k++) { var c = tile.Control[k][at]; cover += c.r * TurfCover.Of(k * 4) + c.g * TurfCover.Of(k * 4 + 1) + c.b * TurfCover.Of(k * 4 + 2) + c.a * TurfCover.Of(k * 4 + 3); }
                        most = Mathf.Max(most, cover);
                    }
                    if (most < .05f * 255) { turfLow[square] = 1; turfHigh[square] = 0; continue; }
                    for (int j = 0; j <= span; j += 2) for (int i = 0; i <= span; i += 2) { float h = tile.Heights[(z * span + j) * samples + x * span + i]; low = Mathf.Min(low, h); high = Mathf.Max(high, h); }
                    if (high < .9f) { turfLow[square] = 1; turfHigh[square] = 0; continue; } // the shader starts grass 1.2 m over the sea
                    turfLow[square] = low - (float)PlanetGround.Lowest; turfHigh[square] = high - (float)PlanetGround.Lowest; Grassy = true;
                }
            }

            /// <summary>Hands the grass the tile's maps and place; again after a move.</summary>
            void DressTurf()
            {
                if (dress == null || !world.Plan.Settings.Overworld) return; var d = TurfDress ??= new MaterialPropertyBlock();
                for (int k = 0; k < control.Length; k++) d.SetTexture("_Splat" + k, control[k]);
                d.SetTexture("_Heightmap", data.heightmapTexture); d.SetTexture("_TerrainHolesTexture", data.holesTexture); d.SetVector("_TerrainOrigin", Root.transform.position); d.SetVector("_TerrainSize", data.size);
                d.SetVector("_PrimalWaterRect", dress.GetVector("_PrimalWaterRect")); if (level) d.SetTexture("_PrimalWaterMap", level); d.SetFloat("_SnowCalm", 1);
            }
        }
    }
}

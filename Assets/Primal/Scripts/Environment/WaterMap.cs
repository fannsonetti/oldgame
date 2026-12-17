using UnityEngine;

namespace Primal
{
    /// <summary>
    /// Where the fresh water lies, at 1 m: one baked texel per metre of the Early Access region holding the water surface's height
    /// (R high byte, G low byte), flow speed (B) and whether water is there (A: 255 under the sheet, 128 its 4 m margin). Whether a
    /// point is under water is that height against the ground, so shorelines follow the terrain exactly. The terrain shader paints
    /// the riverbed from it, the grass shaders and scatter keep land plants out of it, and the camera knows when it dives.
    /// Baked by PRIMAL/World/Bake Water Map; bake again whenever water meshes change.
    /// </summary>
    public static class WaterMap
    {
        // ponytail: the Early Access rectangle only; the handcrafted map's waters outside it need a wider (or tiled) map when the
        // frontier opens. A generated world brings a grid of its own (World.Current.Water).
        public const int X0 = -800, Z0 = -1150, Width = 1800, Height = 2750;
        public const float LevelBase = -128, LevelRange = 512;
        public const string ResourcePath = "World/WaterMap";
        static WaterGrid grid;

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod] static void BindInEditor() { UnityEditor.EditorApplication.delayCall += Bind; UnityEditor.EditorApplication.update += BindGround; }
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] static void BindAfterLoad() => BindGround();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Bind()
        {
            grid = World.Current.Water; var map = grid?.texture;
            Shader.SetGlobalTexture("_PrimalWaterMap", map ? map : Texture2D.blackTexture);
            Shader.SetGlobalVector("_PrimalWaterRect", map ? new Vector4(grid.x0, grid.z0, 1f / (grid.width * grid.cell), 1f / (grid.height * grid.cell)) : Vector4.zero);
            BindBedTextures();
        }

        static Terrain boundGround; static Texture boundHeights;

        /// <summary>Gives the water shader the terrain's heightmap, so its colour and clarity follow the real depth under each pixel.</summary>
        public static void BindGround()
        {
            var t = Terrain.activeTerrain; var heights = t ? t.terrainData.heightmapTexture : null;
            if (t == boundGround && heights == boundHeights) return;
            boundGround = t; boundHeights = heights;
            if (!t) { Shader.SetGlobalVector("_PrimalGroundRect", Vector4.zero); return; }
            var d = t.terrainData; var p = t.transform.position;
            Shader.SetGlobalTexture("_PrimalGround", heights);
            Shader.SetGlobalVector("_PrimalGroundRect", new Vector4(p.x, p.z, 1 / d.size.x, 1 / d.size.z));
            Shader.SetGlobalVector("_PrimalGroundScale", new Vector4(d.size.y * 65535f / 32766f, p.y, d.heightmapResolution, 0)); // heights are stored up to half range
        }

        /// <summary>Surface height and flow speed of the water at or beside (x, z).</summary>
        public static bool TryGet(float x, float z, out float level, out float speed, out bool open)
        {
            level = speed = 0; open = false;
            var g = grid; if (g == null) return World.Current.TryWater(x, z, out level, out speed, out open);
            int i = Mathf.FloorToInt((x - g.x0) / g.cell), j = Mathf.FloorToInt((z - g.z0) / g.cell);
            if (i < 0 || j < 0 || i >= g.width || j >= g.height) return false;
            var t = g.texels[j * g.width + i]; if (t.a == 0) return false;
            level = (t.r * 256 + t.g) / 65535f * LevelRange + LevelBase; speed = t.b / 255f; open = t.a > 200;
            return true;
        }

        /// <summary>How far the point lies under the water surface, metres; negative when dry.</summary>
        public static float Depth(Vector3 p) => TryGet(p.x, p.z, out float level, out _, out _) ? level - p.y : -100;

        // ------------------------------------------------------------------ riverbed textures
        // 64 px over the terrain detail's 1.5 m tile: the same texel density as the ground and its rocks.
        const int Size = 64;
        static Texture2D[] bed;

        static void BindBedTextures()
        {
            if (bed == null || !bed[0])
                bed = new[]
                {
                    Stones("Bed mud", 11, 7, new Color(.17f, .14f, .10f), new Color(.21f, .18f, .12f), new Color(.15f, .13f, .09f), .12f),
                    Stones("Bed sand", 23, 3, new Color(.47f, .40f, .27f), new Color(.55f, .47f, .32f), new Color(.40f, .34f, .23f), .2f),
                    Loose("Bed gravel", 37, 190, 1.4f, 3.2f, new Color(.33f, .29f, .22f), new Color(.38f, .35f, .29f), new Color(.52f, .48f, .40f)),
                    Loose("Bed pebbles", 41, 75, 2.5f, 6.5f, new Color(.30f, .28f, .23f), new Color(.34f, .33f, .30f), new Color(.52f, .49f, .43f)),
                    Bedrock("Bed rock", 53, new Color(.27f, .26f, .24f), new Color(.41f, .39f, .35f), new Color(.17f, .16f, .15f)),
                };
            string[] names = { "_BedMud", "_BedSand", "_BedGravel", "_BedPebbles", "_BedRock" };
            for (int k = 0; k < names.Length; k++) Shader.SetGlobalTexture(names[k], bed[k]);
        }

        /// <summary>A tiling cell pattern: stones about <c>cell</c> texels across, each its own shade, dark in the gaps between.</summary>
        static Texture2D Stones(string name, int seed, int cell, Color a, Color b, Color gap, float contrast)
        {
            var rng = new System.Random(seed);
            int n = Mathf.Max(1, Size / cell);
            var at = new Vector2[n * n]; var shade = new float[n * n];
            for (int k = 0; k < at.Length; k++)
            {
                at[k] = new Vector2(k % n + .15f + .7f * (float)rng.NextDouble(), k / n + .15f + .7f * (float)rng.NextDouble());
                shade[k] = (float)rng.NextDouble();
            }
            var pixels = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                var p = new Vector2(x + .5f, y + .5f) * n / Size;
                float first = 9, second = 9; int own = 0;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int cx = Mathf.FloorToInt(p.x) + dx, cy = Mathf.FloorToInt(p.y) + dy;
                    int wx = (cx + n) % n, wy = (cy + n) % n, k = wy * n + wx;
                    float d = Vector2.Distance(p, at[k] + new Vector2(cx - wx, cy - wy));
                    if (d < first) { second = first; first = d; own = k; } else if (d < second) second = d;
                }
                var c = Color.Lerp(a, b, shade[own]);
                if (second - first < .16f) c = Color.Lerp(c, gap, contrast);
                float grain = 1 + ((float)rng.NextDouble() - .5f) * .16f;
                pixels[y * Size + x] = new Color(c.r * grain, c.g * grain, c.b * grain, 1);
            }
            return Tile(name, pixels);
        }

        /// <summary>Rounded stones of mixed size lying over grit, each lit from above with a thin shadow below: loose, never a paving.</summary>
        static Texture2D Loose(string name, int seed, int count, float small, float large, Color grit, Color a, Color b)
        {
            var rng = new System.Random(seed);
            float Next() => (float)rng.NextDouble();
            var pixels = new Color[Size * Size];
            for (int k = 0; k < pixels.Length; k++) pixels[k] = grit * (1 + (Next() - .5f) * .3f);
            for (int n = 0; n < count; n++)
            {
                float cx = Next() * Size, cy = Next() * Size, r = Mathf.Lerp(small, large, Next() * Next()), squash = .65f + .35f * Next();
                var stone = Color.Lerp(a, b, Next());
                for (int y = Mathf.FloorToInt(cy - r) - 1; y <= cy + r; y++)
                for (int x = Mathf.FloorToInt(cx - r); x <= cx + r; x++)
                {
                    float dx = (x + .5f - cx) / r, dy = (y + .5f - cy) / (r * squash);
                    int at = ((y % Size + Size) % Size) * Size + (x % Size + Size) % Size;
                    if (dx * dx + dy * dy <= 1) pixels[at] = stone * (1 + .14f * dy + (Next() - .5f) * .1f);
                    else if (dx * dx + (dy + 1 / (r * squash)) * (dy + 1 / (r * squash)) <= 1) pixels[at] = grit * .7f;
                }
            }
            for (int k = 0; k < pixels.Length; k++) pixels[k].a = 1;
            return Tile(name, pixels);
        }

        /// <summary>Bare water-worn rock: stepped shades in flat layers, split by a few broken cracks.</summary>
        static Texture2D Bedrock(string name, int seed, Color a, Color b, Color crack)
        {
            var rng = new System.Random(seed);
            var lattice = new float[256]; for (int k = 0; k < lattice.Length; k++) lattice[k] = (float)rng.NextDouble();
            float Noise(float u, float v, int nx, int ny) // tiles over the texture
            {
                float x = u * nx, y = v * ny; int i = (int)x, j = (int)y; float s = x - i, t = y - j;
                float At(int p, int q) => lattice[(q % ny * 16 + p % nx) & 255];
                return Mathf.Lerp(Mathf.Lerp(At(i, j), At(i + 1, j), s), Mathf.Lerp(At(i, j + 1), At(i + 1, j + 1), s), t);
            }
            var pixels = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float u = x / (float)Size, v = y / (float)Size;
                float layer = Noise(u, v, 3, 7) * .7f + Noise(u, v, 9, 13) * .3f;
                var c = Color.Lerp(a, b, Mathf.Floor(layer * 5) / 4);
                if (Mathf.Abs(Noise(u, v, 5, 4) - .5f) < .035f && Noise(u, v, 8, 8) > .42f) c = crack;
                float grain = 1 + ((float)rng.NextDouble() - .5f) * .14f;
                pixels[y * Size + x] = new Color(c.r * grain, c.g * grain, c.b * grain, 1);
            }
            return Tile(name, pixels);
        }

        static Texture2D Tile(string name, Color[] pixels)
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, true) { name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.HideAndDontSave };
            texture.SetPixels(pixels); texture.Apply(true, true);
            return texture;
        }
    }
}

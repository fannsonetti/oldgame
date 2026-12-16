using System.Collections.Generic;
using System.IO;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Draws every structure's pictures for the hammer menu (three chalk views and the grid icon) into
    /// Resources/Blueprints, so the game only loads them. Run again after changing a building model, texture or definition.
    /// </summary>
    public static class PrimalBlueprintBaker
    {
        const string Folder = "Assets/Primal/Resources/" + BuildingMenu.BlueprintFolder;

        /// <summary>Three-quarter elevation, plan from above, and front elevation.</summary>
        static readonly Quaternion[] Views = { Quaternion.Euler(-24, 0, 0) * Quaternion.Euler(0, 150, 0), Quaternion.Euler(-90, 0, 0), Quaternion.identity };
        static readonly int[] DrawingSize = { 256, 128, 128 };
        /// <summary>How far apart two neighbouring normals' colours must be to draw a line: about 30°, so log seams show and gently faceted faces stay clean.</summary>
        const float CreaseTurn = .26f;

        [MenuItem("PRIMAL/Building/Bake Blueprint Textures")]
        public static void Bake()
        {
            // the icons wear the campsite's bark and rock and its unlit shader
            if (!Object.FindObjectOfType<CampsiteEnvironment>()) { Debug.LogError("[Primal] Open Assets/Scenes/Game.unity before baking blueprint textures."); return; }
            Directory.CreateDirectory(Folder);
            var written = new HashSet<string>();
            bool async = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false; // or a first render draws the placeholder shader
            try
            {
                foreach (var def in BuildingDefinition.All)
                {
                    for (int view = 0; view < BuildingMenu.IconView; view++) written.Add(Write(def, view, Drawing(def, view)));
                    written.Add(Write(def, BuildingMenu.IconView, Icon(def)));
                }
            }
            finally { ShaderUtil.allowAsyncCompilation = async; }
            foreach (var file in Directory.GetFiles(Folder, "*.png")) { var path = file.Replace('\\', '/'); if (!written.Contains(path)) AssetDatabase.DeleteAsset(path); } // structures that are gone
            AssetDatabase.Refresh();
            foreach (var path in written)
            {
                AssetDatabase.ImportAsset(path);
                bool icon = path.EndsWith("_" + BuildingMenu.IconView + ".png");
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Default; importer.sRGBTexture = true; importer.npotScale = TextureImporterNPOTScale.None;
                importer.textureCompression = TextureImporterCompression.Uncompressed; importer.alphaIsTransparency = false; importer.isReadable = false;
                importer.wrapMode = TextureWrapMode.Clamp; importer.mipmapEnabled = icon; importer.filterMode = icon ? FilterMode.Trilinear : FilterMode.Bilinear;
                importer.SaveAndReimport();
            }
            Debug.Log($"[Primal] Baked {written.Count} blueprint textures into {Folder}.");
        }

        static string Write(BuildingDefinition def, int view, Texture2D tex)
        {
            var path = "Assets/Primal/Resources/" + BuildingMenu.BlueprintPath(def, view) + ".png";
            File.WriteAllBytes(path, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
            return path;
        }

        static Texture2D Icon(BuildingDefinition def)
        {
            var tex = def.ModelTexture ? def.ModelTexture : BuildingLook.TextureFor(def.Components.Length > 0 ? def.Components[0].item : ItemId.Wood);
            var lift = def.ModelTexture ? Color.white : new Color(1.45f, 1.38f, 1.3f); // as BuildingLook: bark alone reads near black
            return ItemIcons.Snapshot(def.WholeMesh(), tex, lift, Views[0], 256, true);
        }

        /// <summary>
        /// The structure drawn up in chalk: rendered with its normals as colours, then traced where the outline falls or the
        /// surface turns sharply (box edges, the seams between logs), over a faint wash of its body. Curved faces stay clean.
        /// </summary>
        static Texture2D Drawing(BuildingDefinition def, int view)
        {
            int n = DrawingSize[view];
            var shot = ItemIcons.Snapshot(def.WholeMesh(), Texture2D.whiteTexture, Color.white, Views[view], n, true, true);
            var src = shot.GetPixels32(); Object.DestroyImmediate(shot);
            bool Solid(int x, int y) => x >= 0 && y >= 0 && x < n && y < n && src[y * n + x].a > 127;
            float Turn(int a, int b) { float r = src[a].r - src[b].r, g = src[a].g - src[b].g, bl = src[a].b - src[b].b; return Mathf.Sqrt(r * r + g * g + bl * bl) / 255f; }
            var px = new Color[n * n];
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                int i = y * n + x; float a = 0;
                if (Solid(x, y))
                {
                    bool rim = false;
                    for (int dy = -1; dy <= 1 && !rim; dy++) for (int dx = -1; dx <= 1; dx++) if (!Solid(x + dx, y + dy)) { rim = true; break; }
                    a = rim ? 1 : Turn(i, i + 1) > CreaseTurn || Turn(i, i + n) > CreaseTurn ? .85f : .08f;
                }
                var c = Paper.Chalk; c.a = a; px[i] = c;
            }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            tex.SetPixels(px); tex.Apply(false);
            return tex;
        }
    }
}

using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>Rasterises the scene's fresh-water meshes into the WaterMap texture. Reads the water only; changes no terrain.</summary>
    public static class PrimalWaterMap
    {
        const string AssetPath = "Assets/Resources/" + WaterMap.ResourcePath + ".asset";

        [MenuItem("PRIMAL/World/Bake Water Map")]
        static void Menu() => Debug.Log(Bake());

        public static string Bake()
        {
            var water = GameObject.Find("Primal World/Water");
            if (!water) return "No Primal World/Water in the open scene.";
            const int w = WaterMap.Width, h = WaterMap.Height;
            var level = new float[w * h]; var speed = new float[w * h]; var kind = new byte[w * h];
            int open = 0;
            foreach (var filter in water.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.name == "Ocean" || filter.name == "Ice" || filter.name.StartsWith("Grassland Falls") || !filter.sharedMesh) continue;
                var mesh = filter.sharedMesh; var v = mesh.vertices; var t = mesh.triangles; var col = mesh.colors;
                bool flowing = filter.name != "Wetland Pools" && col.Length == v.Length; // only the water shader's meshes carry speed
                for (int n = 0; n < v.Length; n++) v[n] = filter.transform.TransformPoint(v[n]);
                for (int n = 0; n < t.Length; n += 3)
                {
                    Vector3 a = v[t[n]], b = v[t[n + 1]], c = v[t[n + 2]];
                    float area = (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x); if (Mathf.Abs(area) < 1e-6f) continue;
                    int i0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(a.x, b.x, c.x) - WaterMap.X0 - .5f)), i1 = Mathf.Min(w - 1, Mathf.FloorToInt(Mathf.Max(a.x, b.x, c.x) - WaterMap.X0 - .5f));
                    int j0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(a.z, b.z, c.z) - WaterMap.Z0 - .5f)), j1 = Mathf.Min(h - 1, Mathf.FloorToInt(Mathf.Max(a.z, b.z, c.z) - WaterMap.Z0 - .5f));
                    for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        float x = WaterMap.X0 + i + .5f, z = WaterMap.Z0 + j + .5f;
                        float u = ((b.x - x) * (c.z - z) - (b.z - z) * (c.x - x)) / area, s = ((c.x - x) * (a.z - z) - (c.z - z) * (a.x - x)) / area, r = 1 - u - s;
                        if (u < -.001f || s < -.001f || r < -.001f) continue;
                        int k = j * w + i; float y = a.y * u + b.y * s + c.y * r;
                        if (kind[k] == 0) open++; else if (y <= level[k]) continue;
                        kind[k] = 255; level[k] = y; speed[k] = flowing ? col[t[n]].b * u + col[t[n + 1]].b * s + col[t[n + 2]].b * r : 0;
                    }
                }
            }
            // a 4 m margin carries the level up the banks (the lowest neighbour's, so it never floods ground beside a step)
            for (int pass = 0; pass < 4; pass++)
            {
                var from = (byte[])kind.Clone();
                for (int j = 1; j < h - 1; j++)
                for (int i = 1; i < w - 1; i++)
                {
                    int k = j * w + i; if (from[k] != 0) continue;
                    float low = float.MaxValue; float flow = 0;
                    foreach (int q in new[] { k - 1, k + 1, k - w, k + w }) if (from[q] != 0 && level[q] < low) { low = level[q]; flow = speed[q]; }
                    if (low < float.MaxValue) { kind[k] = 128; level[k] = low; speed[k] = flow; }
                }
            }
            var pixels = new Color32[w * h];
            for (int k = 0; k < pixels.Length; k++)
            {
                if (kind[k] == 0) continue;
                int q = Mathf.Clamp(Mathf.RoundToInt((level[k] - WaterMap.LevelBase) / WaterMap.LevelRange * 65535), 0, 65535);
                pixels[k] = new Color32((byte)(q >> 8), (byte)(q & 255), (byte)Mathf.RoundToInt(Mathf.Clamp01(speed[k]) * 255), kind[k]);
            }
            var map = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetPath);
            if (!map)
            {
                map = new Texture2D(w, h, TextureFormat.RGBA32, false, true) { name = "WaterMap", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                AssetDatabase.CreateAsset(map, AssetPath);
            }
            map.SetPixels32(pixels); map.Apply();
            EditorUtility.SetDirty(map); AssetDatabase.SaveAssets();
            World.Current.Reload(); WaterMap.Bind();
            // the water is seen from below too, and shallow water shows its bed
            var mat = AssetDatabase.LoadAssetAtPath<Material>(PrimalWorldGenerator.Folder + "/Water/Freshwater.mat");
            if (mat) PrimalWorldGenerator.SeeThrough(mat);
            return "[Primal] Water map: " + open + " m2 of water baked to " + AssetPath;
        }
    }
}

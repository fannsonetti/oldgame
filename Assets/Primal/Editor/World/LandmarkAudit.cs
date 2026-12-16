using System.Text;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>Read-only checks for the grassland landmarks: texel density per submesh. Called from tools.</summary>
    public static class LandmarkAudit
    {
        /// <summary>Texture pixels per world metre, per submesh, of everything under <paramref name="go"/>.</summary>
        public static string Density(GameObject go) => Density(go, 0);

        /// <summary>With <paramref name="assumePx"/> set, untextured submeshes are measured as if their texture had that many pixels.</summary>
        public static string Density(GameObject go, int assumePx)
        {
            var sb = new StringBuilder();
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                var m = mf.sharedMesh; if (!m) continue;
                var r = mf.GetComponent<MeshRenderer>(); var mats = r ? r.sharedMaterials : new Material[0];
                var v = m.vertices; var uv = m.uv; if (uv.Length != v.Length) { sb.Append(mf.name + ": no uv; "); continue; }
                var M = mf.transform.localToWorldMatrix;
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    var t = m.GetTriangles(s); double wa = 0, ua = 0;
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        Vector3 a = M.MultiplyPoint3x4(v[t[i]]), b = M.MultiplyPoint3x4(v[t[i + 1]]), c = M.MultiplyPoint3x4(v[t[i + 2]]);
                        wa += Vector3.Cross(b - a, c - a).magnitude * .5;
                        Vector2 p = uv[t[i]], q = uv[t[i + 1]], w = uv[t[i + 2]];
                        ua += Mathf.Abs((q.x - p.x) * (w.y - p.y) - (w.x - p.x) * (q.y - p.y)) * .5;
                    }
                    var mat = s < mats.Length ? mats[s] : null; var tex = mat ? mat.mainTexture : null;
                    float scale = mat ? Mathf.Abs(mat.mainTextureScale.x * mat.mainTextureScale.y) : 1;
                    double px = tex ? tex.width * tex.height : assumePx, dens = wa > 0 ? System.Math.Sqrt(ua * scale * px / wa) : 0;
                    sb.AppendFormat("{0}/{1}[{2} {3}] {4:0.0} px/m; ", mf.name, s, mat ? mat.name : "-", tex ? tex.width + "x" + tex.height : "-", dens);
                }
            }
            return sb.ToString();
        }

        /// <summary>Four views (from the four quarters, <paramref name="height"/> above the target) tiled into one review image.</summary>
        public static string Views(string file, Vector3 target, float distance, float height, float fov = 55, float startYaw = 0)
        {
            const int w = 480, h = 300; var sheet = new Texture2D(w * 2, h * 2, TextureFormat.RGB24, false);
            for (int k = 0; k < 4; k++)
            {
                float a = (startYaw + k * 90) * Mathf.Deg2Rad;
                var eye = target + new Vector3(Mathf.Sin(a) * distance, height, Mathf.Cos(a) * distance);
                string tmp = "Temp/landmark_view.png";
                PrimalWorldGenerator.Capture(tmp, w, h, eye, target, fov, 0, false, 0);
                var t = new Texture2D(2, 2); t.LoadImage(System.IO.File.ReadAllBytes(tmp));
                sheet.SetPixels((k % 2) * w, (1 - k / 2) * h, w, h, t.GetPixels());
                Object.DestroyImmediate(t);
            }
            string path = "Captures/landmarks/" + file + ".png";
            System.IO.Directory.CreateDirectory("Captures/landmarks");
            System.IO.File.WriteAllBytes(path, sheet.EncodeToPNG()); Object.DestroyImmediate(sheet);
            return System.IO.Path.GetFullPath(path);
        }

        /// <summary>One view from <paramref name="eye"/> toward <paramref name="target"/>.</summary>
        public static string View(string file, Vector3 eye, Vector3 target, float fov = 60)
        {
            string path = "Captures/landmarks/" + file + ".png";
            PrimalWorldGenerator.Capture(path, 960, 600, eye, target, fov, 0, false, 0);
            return System.IO.Path.GetFullPath(path);
        }

        public static float Ground(float x, float z) { var t = Terrain.activeTerrain; return t.SampleHeight(new Vector3(x, 0, z)) + t.transform.position.y; }

        public static string Density(string path)
        {
            var go = GameObject.Find(path);
            return go ? path + ": " + Density(go) : path + ": missing";
        }
    }
}

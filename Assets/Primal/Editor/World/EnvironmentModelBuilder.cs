using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Turns the Blender environment models into prefabs that meet the harvesting and scatter contracts (TrunkShape, trunk capsule,
    /// stump capsule, rock mesh on the root). Nothing in the game refers to them yet: see Modeling/World/Environment/ENVIRONMENT_MODELS.md.
    /// </summary>
    public static class EnvironmentModelBuilder
    {
        const string Dir = "Assets/Primal/Resources/Vegetation/Environment/";

        [MenuItem("PRIMAL/World/Build Environment Model Prefabs")]
        public static void Build()
        {
            var manifest = JObject.Parse(File.ReadAllText("Modeling/World/Environment/environment_manifest.json"));
            foreach (var sub in new[] { "Materials", "Prefabs" }) if (!AssetDatabase.IsValidFolder(Dir + sub)) AssetDatabase.CreateFolder(Dir.TrimEnd('/'), sub);
            foreach (var e in manifest)
            {
                var info = (JObject)e.Value; string group = (string)info["group"], path = Dir + group + "/" + e.Key + "_PS1.fbx";
                Import(path);
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var root = new GameObject(e.Key);
                try
                {
                    if (group == "Trees" || group == "Notable") Tree(root, model, info, group == "Notable");
                    else Single(root, model, info, group);
                    PrefabUtility.SaveAsPrefabAsset(root, Dir + "Prefabs/" + e.Key + ".prefab");
                }
                finally { Object.DestroyImmediate(root); }
            }
            AssetDatabase.SaveAssets();
            Debug.Log(TreeLodBuilder.Run());
            Debug.Log("[Primal] Built " + manifest.Count + " environment prefabs.");
        }

        // Vertex order matters: a trunk's vertices come first, so nothing may be welded or reordered.
        static void Import(string path)
        {
            var m = (ModelImporter)AssetImporter.GetAtPath(path);
            if (!m.weldVertices && m.meshOptimizationFlags == 0 && m.importTangents == ModelImporterTangents.None) return;
            m.weldVertices = false; m.meshOptimizationFlags = 0; m.importNormals = ModelImporterNormals.Import; m.importTangents = ModelImporterTangents.None; m.preserveHierarchy = true;
            m.SaveAndReimport();
        }

        static Material Mat(string name)
        {
            string path = Dir + "Materials/" + name + ".mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m) return m;                                   // tuned materials are kept
            bool leaves = name == "env_foliage", bark = name.StartsWith("bark_");
            m = new Material(Shader.Find("Primal/PS1 Lit")) { mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "Textures/" + name + ".png"), enableInstancing = true };
            m.SetFloat("_Wind", leaves ? .10f : bark ? .04f : 0);
            m.SetFloat("_Cutoff", leaves ? .5f : 0);
            m.SetFloat("_Cull", leaves ? 0 : 2);
            AssetDatabase.CreateAsset(m, path); return m;
        }

        static Mesh Draw(GameObject go, GameObject model, string part, JObject info)
        {
            var mesh = model.GetComponentsInChildren<MeshFilter>().First(f => f.name == part || model.GetComponentsInChildren<MeshFilter>().Length == 1).sharedMesh;
            var mats = info["parts"][part].Select(n => Mat((string)n)).ToArray();
            if (mats.Length != mesh.subMeshCount) throw new System.InvalidOperationException(model.name + " " + part + ": " + mats.Length + " materials for " + mesh.subMeshCount + " submeshes");
            go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterials = mats;
            return mesh;
        }

        static void Tree(GameObject root, GameObject model, JObject info, bool notable)
        {
            float F(string k) => (float)info[k];
            var shape = root.AddComponent<TrunkShape>();
            foreach (var part in ((JObject)info["parts"]).Properties().Select(p => p.Name).OrderBy(n => n == "Tree Bark" ? 0 : 1))
            {
                var go = new GameObject(part); go.transform.SetParent(root.transform, false);
                var mesh = Draw(go, model, part, info);
                if (part == "Tree Bark") shape.trunkVerts = TrunkVerts(mesh, info["trunkTris"] != null ? (int)info["trunkTris"] : (int)info["trunkFaces"] * 2, root.name);
            }
            var d = info["dir"].Select(v => (float)v).ToArray();    // Blender (x, y, z) is Unity (-x, z, -y)
            shape.basePos = Vector3.down * F("base"); shape.rot = Quaternion.FromToRotation(Vector3.up, new Vector3(-d[0], d[2], -d[1]));
            shape.r0 = F("r0"); shape.r1 = F("r1"); shape.height = F("height"); shape.crownStart = F("crownStart"); shape.sway = F("sway");
            var body = root.AddComponent<CapsuleCollider>(); body.height = shape.height; body.radius = shape.r0 * (notable ? .9f : 1);
            body.center = Vector3.up * (shape.height * .5f - F("base"));
            if (notable) root.transform.rotation = Quaternion.AngleAxis(F("lean"), Vector3.forward); // toward -x; turn it about the world's up axis to aim it
        }

        /// <summary>The trunk's faces were written first; proves no later triangle shares their vertices.</summary>
        static int TrunkVerts(Mesh mesh, int tris, string name)
        {
            var t = mesh.triangles; int split = tris * 3, verts = t.Take(split).Max() + 1;
            if (t.Length > split && t.Skip(split).Min() < verts) throw new System.InvalidOperationException(name + ": trunk vertices are not first in the bark mesh");
            return verts;
        }

        static void Single(GameObject root, GameObject model, JObject info, string group)
        {
            string part = ((JObject)info["parts"]).Properties().First().Name; var mesh = Draw(root, model, part, info);
            if (group == "Rocks") { root.AddComponent<MeshCollider>().sharedMesh = mesh; return; }
            if ((string)info["kind"] == "Seat") { var flat = root.AddComponent<MeshCollider>(); flat.convex = true; flat.sharedMesh = mesh; return; } // a capsule would round off the seat
            var body = root.AddComponent<CapsuleCollider>(); float low = mesh.bounds.min.y, top = (float)info["top"];
            body.radius = (float)info["radius"]; body.height = top - low; body.center = Vector3.up * (top + low) * .5f;
        }
    }
}

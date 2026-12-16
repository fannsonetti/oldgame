using System;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    public static class ClothingImportChecks
    {
        // the shipped meshes: every body keeps its morphs and fingers, and its hair, linen and clothes share its rest pose exactly
        static void CheckImported(Action<bool, string> check)
        {
            for (int gender = 0; gender < 2; gender++)
            for (int shape = 0; shape < 3; shape++)
            {
                string name = new CharacterAppearance(0, 0, 0, shape).BodyName((CharacterKind)gender);
                var body = Resources.Load<GameObject>("Characters/Bodies/" + name);
                check(body, name + " imports");
                var skin = body.GetComponentInChildren<SkinnedMeshRenderer>(); var mesh = skin.sharedMesh;
                check(mesh.blendShapeCount == 50 && mesh.isReadable, name + " keeps its customization morphs");
                check(Array.Exists(skin.bones, b => b.name == "Fingers.L") && Array.Exists(skin.bones, b => b.name == "Fingers.R"), name + " has fingers to close");
                foreach (string set in new[] { "Survivor", "HeavyAssault", "Hide", "Fiber", "Wood", "Fur" })
                {
                    var pieces = Resources.Load<GameObject>("Characters/Armor/" + set + "_" + name);
                    check(pieces, name + " " + set + " imports");
                    foreach (var worn in pieces.GetComponentsInChildren<SkinnedMeshRenderer>())
                        for (int here = 0; here < worn.bones.Length; here++)
                        {
                            int there = Array.FindIndex(skin.bones, b => b.name == worn.bones[here].name);
                            check(there >= 0, worn.name + " bone " + worn.bones[here].name);
                            for (int k = 0; k < 16; k++)
                                check(Mathf.Abs(worn.sharedMesh.bindposes[here][k] - mesh.bindposes[there][k]) < .0005f, worn.name + " rest pose " + worn.bones[here].name);
                        }
                }
                check(Primal.Gameplay.ClothingArt.Grown(name, "Hair") && (gender == 1 || Primal.Gameplay.ClothingArt.Grown(name, "Beard")), name + " hair");
            }
        }

        [MenuItem("Primal/Verify clothing import")]
        public static void Run()
        {
            var mesh = new Mesh();
            try
            {
                var vertices = new Vector3[9];
                var normals = new Vector3[9];
                var uv = new Vector2[9];
                for (int i = 0; i < 9; i++)
                {
                    vertices[i] = new Vector3(i % 3 == 1 ? 1 : 0, i % 3 == 2 ? 1 : 0, i / 3);
                    normals[i] = Vector3.forward; uv[i] = vertices[i];
                }
                var belt = new BoneWeight { boneIndex0 = 0, weight0 = 1 };
                var left = new BoneWeight { boneIndex0 = 0, weight0 = .5f, boneIndex1 = 1, weight1 = .5f };
                var right = new BoneWeight { boneIndex0 = 0, weight0 = .5f, boneIndex1 = 2, weight1 = .5f };
                var center = new BoneWeight { boneIndex0 = 0, weight0 = .5f, boneIndex1 = 1, weight1 = .25f, boneIndex2 = 2, weight2 = .25f };
                var skin = new BoneWeight { boneIndex0 = 0, weight0 = .6f, boneIndex1 = 1, weight1 = .4f };
                mesh.vertices = vertices; mesh.normals = normals; mesh.uv = uv;
                mesh.boneWeights = new[] { belt, left, right, center, belt, belt, skin, belt, belt };
                mesh.triangles = new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 };

                PrimalAssetPostprocessor.SupportLoincloth(mesh, 0, new[] { 1, 2 });
                void Check(bool ok, string message) { if (!ok) throw new Exception("Clothing import: " + message); }
                Check(mesh.vertexCount == 13 && mesh.triangles.Length == 21, "split both cloth triangle orientations, preserve skin");
                var v = mesh.vertices; var t = mesh.triangles; var w = mesh.boneWeights; var u = mesh.uv;
                for (int i = 9; i < v.Length; i++)
                {
                    Check(w[i].boneIndex0 == 0 && w[i].weight0 == 1, "support row stays on hips");
                    Check(Vector2.Distance(u[i], new Vector2(v[i].x, v[i].y)) < .00001f, "interpolate texture coordinates");
                }
                float area = 0;
                for (int i = 0; i < t.Length; i += 3)
                {
                    var cross = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    Check(cross.z > 0, "preserve triangle winding"); area += cross.magnitude * .5f;
                }
                Check(Mathf.Abs(area - 1.5f) < .00001f, "preserve rest silhouette and surface area");
                Check(w[1].weight1 == .5f && w[3].weight2 == .25f && w[6].weight0 == .6f, "preserve hem and skin weights");

                // the whole loincloth fit: a hem vertex follows its own thigh, the centre one stays shared
                mesh.Clear(); mesh.vertices = vertices; mesh.normals = normals; mesh.uv = uv;
                mesh.boneWeights = new[] { belt, left, right, center, belt, belt, skin, belt, belt };
                mesh.triangles = new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 };
                PrimalAssetPostprocessor.FitLoincloth(mesh, 0, new[] { 1, 2 });
                w = mesh.boneWeights;
                Check(w[1].boneIndex0 == 1 && w[1].weight0 == .85f && w[2].boneIndex0 == 2 && w[2].weight0 == .85f, "hem follows its thigh");
                Check(w[3].weight0 == .5f && w[6].weight0 == .6f, "centre hem and other weights untouched");
                CheckImported(Check);
                Debug.Log("[Primal] Clothing import checks passed.");
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); }
        }
    }
}

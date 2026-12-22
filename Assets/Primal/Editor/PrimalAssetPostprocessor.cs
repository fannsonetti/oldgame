using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>PS1 import rules for Assets/Art: point-filtered, unmipped textures; legacy looping character clips.</summary>
    public class PrimalAssetPostprocessor : AssetPostprocessor
    {
        public override uint GetVersion() => 15; // bump when import output changes
        static bool InProps(string path) => path.StartsWith("Assets/Primal/Resources/Items/") || path.StartsWith("Assets/Primal/Resources/Camp/") || path.StartsWith("Assets/Primal/Resources/Vegetation/") || InFindings(path);
        static bool InFindings(string path) => path.StartsWith("Assets/Primal/Resources/Findings/");
        static bool InArt(string path) => path.StartsWith("Assets/Art/") || path.StartsWith("Assets/Resources/Characters/Bodies/");
        static bool InWeapons(string path) => path.StartsWith("Assets/Resources/Weapons/"); // static props, same pixel look

        void OnPreprocessTexture()
        {
            if (assetPath.StartsWith("Assets/Resources/Menu/"))
            {
                var ui = (TextureImporter)assetImporter;
                ui.filterMode = FilterMode.Bilinear; ui.mipmapEnabled = false;
                ui.textureCompression = TextureImporterCompression.Uncompressed;
                ui.alphaIsTransparency = true; ui.wrapMode = TextureWrapMode.Clamp;
                ui.maxTextureSize = 2048; ui.npotScale = TextureImporterNPOTScale.None;
                return;
            }
            if (!InArt(assetPath) && !InWeapons(assetPath) && !assetPath.StartsWith("Assets/Resources/Characters/") && !(InProps(assetPath) && !assetPath.Contains("smoke"))) return;
            var t = (TextureImporter)assetImporter;
            t.filterMode = FilterMode.Point;
            if (assetPath.Contains("/Characters/Layers/")) { t.sRGBTexture = !assetPath.Contains("_index"); t.alphaIsTransparency = false; }
            t.mipmapEnabled = false;
            t.textureCompression = TextureImporterCompression.Uncompressed;
            t.alphaIsTransparency = true;
            t.npotScale = TextureImporterNPOTScale.None;
            if (assetPath.Contains("/Characters/Layers/")) t.isReadable = true; // clothing art is composed from them at runtime
            t.wrapMode = InFindings(assetPath) || assetPath.Contains("flame") || assetPath.Contains("smoke") || assetPath.Contains("grass_tuft") || assetPath.StartsWith("Assets/Primal/Resources/Vegetation/Wood/") && assetPath.Contains("_end") ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
        }

        void OnPreprocessModel()
        {
            if (InWeapons(assetPath))
            {
                var w = (ModelImporter)assetImporter;
                w.animationType = ModelImporterAnimationType.None; w.importAnimation = false;
                w.materialImportMode = ModelImporterMaterialImportMode.None; w.bakeAxisConversion = true;
                w.importCameras = false; w.importLights = false; w.isReadable = true; // meshes are copied at runtime
                return;
            }
            if (InProps(assetPath))
            {
                // item, carcass and structure meshes are copied, combined, repainted and used as convex colliders at runtime
                var p = (ModelImporter)assetImporter;
                p.animationType = ModelImporterAnimationType.None; p.importAnimation = false;
                p.materialImportMode = ModelImporterMaterialImportMode.None;
                p.importCameras = false; p.importLights = false; p.isReadable = true;
                return;
            }
            if (assetPath.StartsWith("Assets/Resources/Characters/Armor/"))
            {
                // modelled armour, one file per body: imported like the bodies (no fists or tuck); copied onto them at runtime
                var a = (ModelImporter)assetImporter;
                a.animationType = ModelImporterAnimationType.Legacy; a.importAnimation = false;
                a.materialImportMode = ModelImporterMaterialImportMode.None; a.bakeAxisConversion = true;
                a.importCameras = false; a.importLights = false; a.importBlendShapes = false; a.isReadable = true;
                return;
            }
            if (!InArt(assetPath)) return;
            var m = (ModelImporter)assetImporter;
            if (WildlifeImport.Handles(assetPath)) { WildlifeImport.Model(m); return; }
            m.animationType = ModelImporterAnimationType.Legacy;
            m.materialImportMode = ModelImporterMaterialImportMode.None;
            m.bakeAxisConversion = true;
            m.importCameras = false; m.importLights = false;
            m.importBlendShapes = assetPath.StartsWith("Assets/Resources/Characters/Bodies/"); // the survivors' body-part morphs (none active yet)
            m.isReadable = true; // hands are measured from their skin weights at runtime
        }

        // The bare bodies import untouched apart from the fists and the tuck; the cloth fixes belong to the worn loincloth meshes.
        void OnPostprocessModel(GameObject root)
        {
            if (!InArt(assetPath) || WildlifeImport.Handles(assetPath)) return;
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var mesh = smr.sharedMesh; if (!mesh) continue;
                int Find(string n) => System.Array.FindIndex(smr.bones, b => b && b.name == n);
                if (Find("Hips") < 0 || Find("FingerTip1.L") >= 0) continue; // the survivors have finger bones and nothing to tuck away
                if (System.IO.Path.GetFileName(assetPath).StartsWith("Loincloth_"))
                    FitLoincloth(mesh, Find("Hips"), new[] { Find("UpperLeg.L"), Find("UpperLeg.R") });
                else
                {
                    AddFist(mesh, Find("Hand.L"), "Fist.L", Find("Hips"), Find("Fingers.L"), Find("Thumb.L"));
                    AddFist(mesh, Find("Hand.R"), "Fist.R", Find("Hips"), Find("Fingers.R"), Find("Thumb.R"));
                    AddTuck(mesh, Find("Hips"));
                }
            }
        }

// Clothing worn over the hips hides the small separate pieces of the body mesh (everything but the one big skin):
        // this shape draws each of them into a single point inside the pelvis. The geometry and its UVs stay untouched.
        internal static void AddTuck(Mesh mesh, int hips)
        {
            var vertices = mesh.vertices; var triangles = mesh.triangles;
            float weld = 1e4f / Mathf.Max(1e-6f, mesh.bounds.size.magnitude); // hard edges split vertices, so join them by position
            var parent = new System.Collections.Generic.Dictionary<Vector3Int, Vector3Int>();
            Vector3Int Find(Vector3Int k)
            {
                if (!parent.ContainsKey(k)) parent[k] = k;
                while (parent[k] != k) { parent[k] = parent[parent[k]]; k = parent[k]; }
                return k;
            }
            Vector3Int Key(int i) => Vector3Int.RoundToInt(vertices[i] * weld);
            for (int t = 0; t < triangles.Length; t += 3)
                for (int j = 1; j < 3; j++) { var a = Find(Key(triangles[t])); parent[Find(Key(triangles[t + j]))] = a; }
            var size = new System.Collections.Generic.Dictionary<Vector3Int, int>();
            for (int t = 0; t < triangles.Length; t += 3) { var root = Find(Key(triangles[t])); size.TryGetValue(root, out int n); size[root] = n + 1; }
            var inside = mesh.bindposes[hips].inverse.MultiplyPoint3x4(Vector3.zero);
            var move = new Vector3[vertices.Length];
            foreach (int i in triangles) if (size[Find(Key(i))] < 200) move[i] = inside - vertices[i];
            mesh.AddBlendShapeFrame(Primal.Gameplay.ClothingArt.Tuck, 100, move, null, null);
        }


        // The hem is half-weighted to the thighs, which lets the thigh punch through the cloth on every stride.
        // The hem follows the thigh it hangs over instead.
        internal static void FitLoincloth(Mesh mesh, int hips, int[] thighs)
        {
            SupportLoincloth(mesh, hips, thighs);
            var weights = mesh.boneWeights;
            for (int i = 0; i < weights.Length; i++)
            {
                var w = weights[i];
                float WeightOf(int b) => b < 0 ? 0 : (w.boneIndex0 == b ? w.weight0 : 0) + (w.boneIndex1 == b ? w.weight1 : 0) + (w.boneIndex2 == b ? w.weight2 : 0) + (w.boneIndex3 == b ? w.weight3 : 0);
                for (int s = 0; s < 2; s++)
                {
                    if (thighs[s] < 0 || Mathf.Abs(WeightOf(hips) - .5f) >= .03f || Mathf.Abs(WeightOf(thighs[s]) - .5f) >= .03f) continue;
                    weights[i] = new BoneWeight { boneIndex0 = thighs[s], weight0 = .85f, boneIndex1 = hips, weight1 = .15f }; break;
                }
            }
            mesh.boneWeights = weights;
        }

        // Closing the mitten hand as a blend shape: the finger rows fold twice toward the palm and the thumb wraps
        // over them. (The rigs also have Fingers/Thumb bones for keyframed grips.) Distances are fractions of the hand length.
        internal static void AddFist(Mesh mesh, int hand, string name, int hips, int fingerBone = -1, int thumbBone = -1)
        {
            if (hand < 0) return;
            var verts = mesh.vertices; var weights = mesh.boneWeights;
            Matrix4x4 toHand = mesh.bindposes[hand], fromHand = toHand.inverse;
            var ids = new System.Collections.Generic.List<int>(); var points = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                var w = weights[i];
                float W(int b) => b < 0 ? 0 : (w.boneIndex0 == b ? w.weight0 : 0) + (w.boneIndex1 == b ? w.weight1 : 0) + (w.boneIndex2 == b ? w.weight2 : 0) + (w.boneIndex3 == b ? w.weight3 : 0);
                float t = W(hand) + W(fingerBone) + W(thumbBone); // the Fingers/Thumb grip bones are still part of the hand
                if (t < .6f) continue;
                ids.Add(i); points[i] = toHand.MultiplyPoint(verts[i]);
            }
            if (ids.Count == 0) return;
            // long axis: wrist to the fingertips (the whole-hand centroid is dragged sideways by the thumb)
            Vector3 mean = Vector3.zero; foreach (int i in ids) mean += points[i]; mean.Normalize();
            float length = 0; foreach (int i in ids) length = Mathf.Max(length, Vector3.Dot(points[i], mean));
            Vector3 tip = Vector3.zero; int tips = 0;
            foreach (int i in ids) if (Vector3.Dot(points[i], mean) > length * .85f) { tip += points[i]; tips++; }
            tip /= tips;
            Vector3 along = tip.normalized;
            // thumb side: the widest point of the lower half
            Vector3 side = Vector3.zero;
            foreach (int i in ids)
            {
                float a = Vector3.Dot(points[i], along); var radial = Vector3.ProjectOnPlane(points[i], along);
                if (a > length * .15f && a < length * .75f && radial.sqrMagnitude > side.sqrMagnitude) side = radial;
            }
            side.Normalize();
            // The palm faces the body's midline. (The fingertips of these mittens barely lean, so they cannot tell.)
            Vector3 palm = Vector3.Cross(along, side).normalized;
            if (Vector3.Dot(palm, toHand.MultiplyPoint(mesh.bindposes[hips].inverse.MultiplyPoint3x4(Vector3.zero))) < 0) palm = -palm;
            float half = 0;
            foreach (int i in ids) if (Vector3.Dot(points[i], along) > length * .75f) half = Mathf.Max(half, Vector3.Dot(points[i], side));
            var thumb = new System.Collections.Generic.HashSet<int>();
            foreach (int i in ids)
            {
                float a = Vector3.Dot(points[i], along);
                if (a > length * .15f && a < length * .8f && Vector3.Dot(points[i], side) > half * 1.1f) thumb.Add(i);
            }

            Vector3[] closed = (Vector3[])verts.Clone(), halfway = (Vector3[])verts.Clone();
            Vector3 bendAxis = Vector3.Cross(along, palm);
            // sign that turns the thumb (on +side) toward the palm when rolled about the long axis
            float roll = Mathf.Sign(Vector3.Dot(Vector3.Cross(along, side), palm));
            for (int step = 1; step <= 2; step++) // two frames so the fingers travel on an arc, not through the palm
            {
                float k = step * .5f; var target = step == 1 ? halfway : closed;
                Quaternion first = Quaternion.AngleAxis(32 * k, bendAxis), second = Quaternion.AngleAxis(125 * k, bendAxis);
                Vector3 root = along * (length * .32f), knuckle = along * (length * .6f), folded = root + first * (knuckle - root);
                foreach (int i in ids)
                {
                    Vector3 p = points[i]; float a = Vector3.Dot(p, along);
                    if (thumb.Contains(i))
                    {
                        Vector3 pivot = along * (length * .25f) + side * (half * .8f);
                        p = pivot + Quaternion.AngleAxis(35 * k, Vector3.Cross(side, palm)) * (Quaternion.AngleAxis(75 * k * roll, along) * (p - pivot));
                    }
                    else if (a > length * .75f) p = folded + first * (second * (p - knuckle));
                    // the knuckle row turns half of the second bend, so the joint keeps its thickness
                    else if (a > length * .45f) p = folded + first * (Quaternion.AngleAxis(62.5f * k, bendAxis) * (p - knuckle));
                    else continue;
                    target[i] = fromHand.MultiplyPoint(p);
                }
            }
            var scratch = new Mesh { indexFormat = mesh.indexFormat, vertices = verts, triangles = mesh.triangles };
            scratch.RecalculateNormals(); var open = scratch.normals;
            for (int frame = 1; frame <= 2; frame++)
            {
                var shape = frame == 1 ? halfway : closed;
                scratch.vertices = shape; scratch.RecalculateNormals(); var turned = scratch.normals;
                var move = new Vector3[verts.Length]; var turn = new Vector3[verts.Length];
                foreach (int i in ids) { move[i] = shape[i] - verts[i]; turn[i] = turned[i] - open[i]; }
                mesh.AddBlendShapeFrame(name, frame * 50, move, turn, null);
            }
            Object.DestroyImmediate(scratch);
        }

        // Keep the cloth over the pelvis attached to the hips; only the hem should follow a stride.
        // Without this extra row, the long belt-to-hem triangles cut through the buttocks on leg lift.
        internal static void SupportLoincloth(Mesh mesh, int hips, int[] thighs)
        {
            var vertices = new System.Collections.Generic.List<Vector3>(mesh.vertices);
            var normals = new System.Collections.Generic.List<Vector3>(mesh.normals);
            var uv = new System.Collections.Generic.List<Vector2>(mesh.uv);
            var weights = new System.Collections.Generic.List<BoneWeight>(mesh.boneWeights);
            float Weight(int i, int bone)
            {
                var w = weights[i];
                return bone < 0 ? 0 : (w.boneIndex0 == bone ? w.weight0 : 0) + (w.boneIndex1 == bone ? w.weight1 : 0)
                    + (w.boneIndex2 == bone ? w.weight2 : 0) + (w.boneIndex3 == bone ? w.weight3 : 0);
            }
            bool Hem(int i) => Mathf.Abs(Weight(i, hips) - .5f) < .03f
                && Mathf.Abs(Weight(i, thighs[0]) + Weight(i, thighs[1]) - .5f) < .03f;
            bool Belt(int i) => Weight(i, hips) > .99f;
            int Support(int a, int b)
            {
                int i = vertices.Count;
                vertices.Add((vertices[a] + vertices[b]) * .5f);
                normals.Add((normals[a] + normals[b]).normalized);
                uv.Add((uv[a] + uv[b]) * .5f);
                weights.Add(new BoneWeight { boneIndex0 = hips, weight0 = 1 });
                return i;
            }
            var submeshes = new int[mesh.subMeshCount][];
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                var source = mesh.GetTriangles(sub);
                var triangles = new System.Collections.Generic.List<int>();
                for (int i = 0; i < source.Length; i += 3)
                {
                    int a = source[i], b = source[i + 1], c = source[i + 2];
                    int hems = (Hem(a) ? 1 : 0) + (Hem(b) ? 1 : 0) + (Hem(c) ? 1 : 0);
                    if ((hems == 1 || hems == 2) && (Hem(a) || Belt(a)) && (Hem(b) || Belt(b)) && (Hem(c) || Belt(c)))
                    {
                        // Rotate the triangle so the sole belt/hem vertex comes first, retaining winding.
                        bool oddIsHem = hems == 1;
                        if (Hem(b) == oddIsHem && Hem(a) != oddIsHem) { int t = a; a = b; b = c; c = t; }
                        else if (Hem(c) == oddIsHem && Hem(a) != oddIsHem) { int t = a; a = c; c = b; b = t; }
                        int ab = Support(a, b), ac = Support(a, c);
                        triangles.AddRange(new[] { a, ab, ac, ab, b, c, ab, c, ac });
                    }
                    else triangles.AddRange(new[] { a, b, c });
                }
                submeshes[sub] = triangles.ToArray();
            }
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, uv); mesh.boneWeights = weights.ToArray();
            for (int sub = 0; sub < submeshes.Length; sub++) mesh.SetTriangles(submeshes[sub], sub);
        }

        void OnPreprocessAnimation()
        {
            if (!InArt(assetPath)) return;
            var m = (ModelImporter)assetImporter;
            if (WildlifeImport.Handles(assetPath)) { WildlifeImport.Clips(m); return; }
            var clips = m.defaultClipAnimations;
            foreach (var c in clips) { c.loopTime = true; c.wrapMode = WrapMode.Loop; }
            m.clipAnimations = clips;
        }

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/Audio/")) return;
            var a = (AudioImporter)assetImporter;
            var s = a.defaultSampleSettings;
            bool longLoop = assetPath.Contains("_loop");
            s.loadType = longLoop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.6f;
            a.defaultSampleSettings = s;
            a.forceToMono = !assetPath.Contains("music") && !assetPath.Contains("wind");
        }
    }
}

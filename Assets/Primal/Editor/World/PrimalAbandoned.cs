using System.Collections.Generic;
using System.Linq;
using Primal.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Primal.EditorTools
{
    /// <summary>
    /// For building abandoned settlements by hand: one prefab per artifact (Prefabs/Artifacts) and per old building piece
    /// (Prefabs/Abandoned), and a lasting identity for every copy placed. A copy whose id is empty or already used, however it
    /// was placed, duplicated or pasted, gets a new one; the one that was there first keeps its own, which saves refer to.
    /// </summary>
    [InitializeOnLoad]
    public static class PrimalAbandoned
    {
        const string Artifacts = "Assets/Primal/Prefabs/Artifacts", Structures = "Assets/Primal/Prefabs/Abandoned";
        const int FirstId = 1410000000, LastId = 1490000000; // apart from every generated landmark's range

        static PrimalAbandoned()
        {
            ObjectChangeEvents.changesPublished += Changed;
            EditorSceneManager.sceneSaving += (scene, path) => Identify(scene.GetRootGameObjects());
        }

        static void Changed(ref ObjectChangeEventStream stream)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var added = new List<GameObject>();
            for (int i = 0; i < stream.length; i++)
            {
                if (stream.GetEventType(i) != ObjectChangeKind.CreateGameObjectHierarchy) continue;
                stream.GetCreateGameObjectHierarchyEvent(i, out var e);
                if (EditorUtility.InstanceIDToObject(e.instanceId) is GameObject go) added.Add(go);
            }
            if (added.Count > 0) Identify(added);
        }

        /// <summary>Gives every artifact and structure under these objects an identity of its own. Returns how many changed.</summary>
        public static int Identify(IEnumerable<GameObject> under)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return 0;
            bool Placed(Component c) => c.gameObject.scene.IsValid() && !EditorUtility.IsPersistent(c) && !PrefabStageUtility.GetPrefabStage(c.gameObject);
            var finds = under.SelectMany(g => g.GetComponentsInChildren<LandmarkArtifact>(true)).Where(Placed).Select(a => a.GetComponent<Landmark>()).Distinct().ToArray();
            var structures = under.SelectMany(g => g.GetComponentsInChildren<AbandonedStructure>(true)).Where(Placed).Distinct().ToArray();
            int changed = 0;
            if (finds.Length > 0)
            {
                var used = new HashSet<int>(Object.FindObjectsOfType<Landmark>(true).Except(finds).Select(m => m.id));
                foreach (var m in finds)
                {
                    if (m.id != 0 && used.Add(m.id)) continue;
                    int id; do id = Random.Range(FirstId, LastId); while (!used.Add(id));
                    Set(m, () => m.id = id); changed++;
                }
            }
            if (structures.Length > 0)
            {
                var used = new HashSet<string>(Object.FindObjectsOfType<AbandonedStructure>(true).Except(structures).Select(s => s.key));
                foreach (var s in structures)
                {
                    if (!string.IsNullOrEmpty(s.key) && used.Add(s.key)) continue;
                    string key = System.Guid.NewGuid().ToString("N"); used.Add(key);
                    Set(s, () => s.key = key); changed++;
                }
            }
            return changed;
        }

        static void Set(Component c, System.Action change)
        {
            Undo.RecordObject(c, "Give identity"); change();
            PrefabUtility.RecordPrefabInstancePropertyModifications(c);
            EditorSceneManager.MarkSceneDirty(c.gameObject.scene);
        }

        // ------------------------------------------------------------------ prefabs
        /// <summary>Makes the prefabs that are missing. Existing ones, and any changes made to them, are left alone.</summary>
        [MenuItem("PRIMAL/World/Create Missing Artifact and Structure Prefabs")]
        public static void CreatePrefabs()
        {
            Folder(Artifacts); Folder(Structures);
            int made = 0;
            foreach (var item in ArtifactModels.All)
            {
                string path = Artifacts + "/" + Items.Get(item).name + ".prefab";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path)) continue;
                var root = new GameObject(Items.Get(item).name);
                var mark = root.AddComponent<Landmark>(); mark.type = "Artifact";
                root.AddComponent<LandmarkArtifact>().item = item;
                var find = Part(root.transform, "Find", Resources.Load<GameObject>(ArtifactModels.Path(item)).GetComponentInChildren<MeshFilter>(), Aged(ArtifactModels.Texture(item), Color.white));
                var box = find.AddComponent<MeshCollider>(); box.sharedMesh = find.GetComponent<MeshFilter>().sharedMesh; box.convex = true;
                Save(root, path); made++;
            }
            foreach (var def in BuildingDefinition.All.Where(d => d.Model && !d.IsSpit)) // a spit only stands over its own fire
            {
                string path = Structures + "/Old " + def.displayName.ToLowerInvariant().Replace('/', '-') + ".prefab";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path)) continue;
                var root = new GameObject("Old " + def.displayName.ToLowerInvariant());
                root.AddComponent<AbandonedStructure>().definition = def;
                var preview = new GameObject("Preview") { tag = "EditorOnly" }.transform; preview.SetParent(root.transform, false); // the game builds the real one
                foreach (var f in def.Model.GetComponentsInChildren<MeshFilter>())
                    if (def.IsModelled(f.name)) Part(preview, f.name, f, Aged(def.ModelTexture, new Color(.6f, .58f, .54f)));
                Save(root, path); made++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[Primal] {made} artifact and structure prefabs made.");
        }

        static void Save(GameObject root, string path) { PrefabUtility.SaveAsPrefabAsset(root, path); Object.DestroyImmediate(root); }

        static GameObject Part(Transform parent, string name, MeshFilter source, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            var m = source.transform.localToWorldMatrix;
            go.transform.localPosition = m.GetColumn(3); go.transform.localRotation = source.transform.rotation; go.transform.localScale = source.transform.lossyScale;
            go.GetComponent<MeshFilter>().sharedMesh = source.sharedMesh; go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        /// <summary>One material per atlas and tint, double-sided for hide and split wood.</summary>
        static Material Aged(Texture texture, Color tint)
        {
            string folder = tint == Color.white ? Artifacts : Structures, path = folder + "/Materials/" + texture.name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat) return mat;
            Folder(folder + "/Materials");
            mat = new Material(Shader.Find("Primal/PS1 Lit")) { mainTexture = texture, color = tint };
            if (tint == Color.white) mat.SetFloat("_Cull", 0);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/'); Folder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}

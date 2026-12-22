using System.Collections.Generic;
using System.IO;
using System.Linq;
using Primal.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Primal.EditorTools
{
    /// <summary>
    /// Puts the Blender-modelled trees, stumps, rocks and the five notable oaks (Modeling/World/Environment) in the authored world without moving anything.
    /// 1. <see cref="WritePrefabs"/>: every authored scatter prefab slot (World/ScatterPrefabs/Kind_N) is rewritten in place to the model
    ///    <see cref="EnvironmentModels"/> names for that slot. The root, its Transform and its ScatterAuthoringItem are kept, so every placed
    ///    instance keeps its position, scale, id and original position.
    /// 2. <see cref="Remap"/>: each placed instance is pointed at the slot whose species grows in its biome (EnvironmentModels.Pick); transforms
    ///    and ids are untouched and verified. A few early objects that were never prefab instances are replaced in place by one.
    /// 3. <see cref="Notables"/>: the five notable oaks take their modelled meshes, trunk shape and collider, turned about the vertical so
    ///    each keeps its lean.
    /// Re-runnable. Scatter kinds without a model (bushes, ferns, logs, roots) are left alone.
    /// </summary>
    public static class EnvironmentModelIntegration
    {
        const string Dir = "Assets/Primal/World/ScatterPrefabs";
        static readonly string[] Kinds = { "Pine", "Broadleaf", "Tall", "Acacia", "Dead", "Stump", "Rock" };

        [MenuItem("PRIMAL/World/Integrate Environment Models")]
        static void Menu()
        {
            if (EditorUtility.DisplayDialog("Environment models", "Rewrite the scatter prefabs to the modelled species, point every placed tree, stump and rock at its biome's species and swap the notable oaks? Positions and ids are kept.", "Run", "Cancel"))
                Debug.Log(Run());
        }

        public static string Run() => FoliageSetup() + "\n" + WritePrefabs() + "\n" + Notables() + "\n" + Remap();

        /// <summary>Foliage fades near the camera so it never blocks the view; WorldScatter sets this on its own prototypes, authored objects need it in the asset.</summary>
        public static string FoliageSetup()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>("Assets/Primal/Resources/Vegetation/Environment/Materials/env_foliage.mat");
            if (!m) return "env_foliage.mat missing.";
            if (m.GetFloat("_CameraOccluder") != 1) { m.SetFloat("_CameraOccluder", 1); EditorUtility.SetDirty(m); AssetDatabase.SaveAssets(); }
            return "Foliage material fades near the camera.";
        }

        static int Roll(int id) => (int)(unchecked((uint)id * 2654435761u) >> 8) % 1000;

        // ---------------------------------------------------------------- 1. the prefab slots
        public static string WritePrefabs()
        {
            int written = 0;
            foreach (var kind in Kinds)
            {
                var models = EnvironmentModels.Slots(kind);
                for (int n = 0; n < models.Length; n++)
                {
                    if (!EnvironmentModels.Load(models[n])) return "Missing model prefab " + models[n];
                    WriteSlot(kind, n, models[n]); written++;
                }
            }
            AssetDatabase.SaveAssets();
            return "Rewrote " + written + " scatter prefab slots to the modelled species.";
        }

        internal static void WriteSlot(string kind, int n, string model)
        {
            string path = Dir + "/" + kind + "_" + n + ".prefab";
            bool exists = File.Exists(path);
            var root = exists ? PrefabUtility.LoadPrefabContents(path) : new GameObject(kind + "_" + n);
            try
            {
                var identity = root.GetComponent<ScatterAuthoringItem>() ?? root.AddComponent<ScatterAuthoringItem>();
                for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
                foreach (var c in root.GetComponents<Component>().Where(c => !(c is Transform) && c != identity).Reverse()) Object.DestroyImmediate(c);
                CopyModel(model, root);
                identity.kind = (ScatterAuthoringItem.ResourceKind)System.Enum.Parse(typeof(ScatterAuthoringItem.ResourceKind), kind);
                identity.variant = n;
                if (exists) { PrefabUtility.SaveAsPrefabAsset(root, path); }
                else PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { if (exists) PrefabUtility.UnloadPrefabContents(root); else Object.DestroyImmediate(root); }
        }

        /// <summary>The model's components (trunk shape, colliders, mesh) and its parts, copied onto <paramref name="root"/>.</summary>
        static void CopyModel(string model, GameObject root)
        {
            var clone = Object.Instantiate(EnvironmentModels.Load(model));
            try
            {
                foreach (var c in clone.GetComponents<Component>())
                {
                    if (c is Transform) continue;
                    EditorUtility.CopySerialized(c, root.AddComponent(c.GetType()));
                }
                while (clone.transform.childCount > 0)
                {
                    var child = clone.transform.GetChild(0);
                    child.SetParent(root.transform, false);
                }
            }
            finally { Object.DestroyImmediate(clone); }
        }

        // ---------------------------------------------------------------- 2. the placed instances
        public static string Remap() => Remap(int.MaxValue);

        public static string Remap(int limit)
        {
            var scene = EditorSceneManager.GetActiveScene();
            var terrain = Terrain.activeTerrain; var data = terrain.terrainData; var origin = terrain.transform.position;
            int res = data.alphamapResolution; var dominant = new byte[res * res];
            for (int y0 = 0; y0 < res; y0 += 64)
            {
                int rows = Mathf.Min(64, res - y0); var a = data.GetAlphamaps(0, y0, res, rows);
                for (int j = 0; j < rows; j++) for (int i = 0; i < res; i++)
                {
                    int best = 0; for (int l = 1; l < a.GetLength(2); l++) if (a[j, i, l] > a[j, i, best]) best = l;
                    dominant[(y0 + j) * res + i] = (byte)best;
                }
            }
            int Biome(Vector3 p) => dominant[Mathf.Clamp((int)((p.z - origin.z) / data.size.z * res), 0, res - 1) * res + Mathf.Clamp((int)((p.x - origin.x) / data.size.x * res), 0, res - 1)];

            var all = Object.FindObjectsOfType<ScatterAuthoringItem>().Where(i => Kinds.Contains(i.kind.ToString())).ToList();
            var before = all.ToDictionary(i => i.id, i => (i.transform.position, i.transform.rotation, i.transform.lossyScale, i.hasOriginalPosition, i.originalPosition));
            var groups = new Dictionary<(string kind, int slot), List<GameObject>>(); int rebuilt = 0, same = 0;
            foreach (var item in all)
            {
                string kind = item.kind.ToString(); int slot = EnvironmentModels.Pick(kind, Biome(item.transform.position), item.transform.lossyScale.x, Roll(item.id));
                var source = PrefabUtility.GetCorrespondingObjectFromSource(item.gameObject);
                if (!source) { Rebuild(item, kind, slot); rebuilt++; continue; }
                if (item.variant == slot) { same++; continue; }
                if (!groups.TryGetValue((kind, slot), out var list)) groups[(kind, slot)] = list = new List<GameObject>();
                if (limit-- > 0) list.Add(item.gameObject);
            }
            int moved = 0;
            foreach (var g in groups)
            {
                if (g.Value.Count == 0) continue;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Dir + "/" + g.Key.kind + "_" + g.Key.slot + ".prefab");
                PrefabUtility.ReplacePrefabAssetOfPrefabInstances(g.Value.ToArray(), prefab, InteractionMode.AutomatedAction);
                moved += g.Value.Count;
            }

            // nothing may have moved, turned, rescaled or lost its id
            int broken = 0, unrepaired = 0; string first = "";
            foreach (var item in Object.FindObjectsOfType<ScatterAuthoringItem>())
            {
                if (!before.TryGetValue(item.id, out var b)) continue;
                var t = item.transform;
                bool ok = (t.position - b.Item1).sqrMagnitude < 1e-8f && Quaternion.Angle(t.rotation, b.Item2) < .01f && (t.lossyScale - b.Item3).sqrMagnitude < 1e-8f
                    && item.hasOriginalPosition == b.Item4 && (item.originalPosition - b.Item5).sqrMagnitude < 1e-8f;
                if (!ok)
                {
                    broken++; if (broken <= 4) first += "\n   " + item.name + " id " + item.id + " scale " + b.Item3 + "->" + t.lossyScale + " pos " + (t.position - b.Item1).magnitude;
                    // the swap occasionally drops a transform override: put back exactly what was there
                    t.position = b.Item1; t.rotation = b.Item2; t.localScale = b.Item3; item.hasOriginalPosition = b.Item4; item.originalPosition = b.Item5;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(t); PrefabUtility.RecordPrefabInstancePropertyModifications(item);
                    if ((t.position - b.Item1).sqrMagnitude > 1e-8f || (t.lossyScale - b.Item3).sqrMagnitude > 1e-8f) unrepaired++;
                }
                string k = item.kind.ToString(); if (item.name.StartsWith(k + "_")) item.name = k == "Broadleaf" ? "Broadleaf Tree" : k; // the swap names an instance after its prefab
            }
            int count = Object.FindObjectsOfType<ScatterAuthoringItem>().Count(i => Kinds.Contains(i.kind.ToString()));
            EditorSceneManager.MarkSceneDirty(scene);
            return string.Format("Remap: {0} instances re-pointed to their biome's species, {1} already right, {2} legacy objects rebuilt as prefab instances; {3} of {4} lost a transform override in the swap and were restored ({6} could not be){5}.",
                moved, same, rebuilt, broken, before.Count, broken > 0 ? " (first: " + first + ")" : "", unrepaired) + (count == before.Count ? "" : " COUNT CHANGED " + before.Count + " -> " + count);
        }

        /// <summary>An early object that was never a prefab instance: the same id, place, turn and size, now a prefab instance.</summary>
        static void Rebuild(ScatterAuthoringItem old, string kind, int slot)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Dir + "/" + kind + "_" + slot + ".prefab");
            var t = old.transform; var parent = t.parent;
            var copy = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            copy.name = old.name; copy.transform.SetPositionAndRotation(t.position, t.rotation); copy.transform.localScale = t.localScale;
            var identity = copy.GetComponent<ScatterAuthoringItem>(); identity.id = old.id; identity.hasOriginalPosition = old.hasOriginalPosition; identity.originalPosition = old.originalPosition;
            PrefabUtility.RecordPrefabInstancePropertyModifications(identity);
            copy.transform.SetSiblingIndex(t.GetSiblingIndex());
            Object.DestroyImmediate(old.gameObject);
        }

        // ---------------------------------------------------------------- 3. the notable oaks
        public static string Notables()
        {
            var log = new List<string>();
            foreach (var tree in Object.FindObjectsOfType<LandmarkTree>())
            {
                var mark = tree.GetComponent<Landmark>(); if (!mark || mark.type != "NotableTree") continue;
                var shape = tree.GetComponent<TrunkShape>(); string model;
                switch (tree.name)
                {
                    case "Old Oak": model = "OldOak"; break;
                    case "Moot Oak": model = "MootOak"; break;
                    case "Brook Oak": model = "BrookOak"; break;
                    case "Twin Oaks 01": case "Twin Oaks 02": case "Twin Oaks": model = shape.r0 > 1.12f ? "TwinOak_Tall" : "TwinOak_Scarred"; break;
                    default: log.Add("[unknown notable " + tree.name + "]"); continue;
                }
                var source = EnvironmentModels.Load(model);
                Vector3 Flat(Quaternion q) { var v = q * Vector3.up; v.y = 0; return v; }
                var oldLean = Flat(tree.transform.rotation * shape.rot); var newLean = Vector3.left; // world lean now; the models lean toward -x, their crown favouring that side
                var root = tree.gameObject; var position = root.transform.position; float yawBefore = root.transform.eulerAngles.y;
                for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
                var clone = Object.Instantiate(source);
                try
                {
                    EditorUtility.CopySerialized(clone.GetComponent<TrunkShape>(), shape);
                    EditorUtility.CopySerialized(clone.GetComponent<CapsuleCollider>(), root.GetComponent<CapsuleCollider>());
                    while (clone.transform.childCount > 0) clone.transform.GetChild(0).SetParent(root.transform, false);
                    var lods = clone.GetComponent<LODGroup>(); // its renderers are the children just moved
                    if (lods) { var group = root.GetComponent<LODGroup>(); if (!group) group = root.AddComponent<LODGroup>(); EditorUtility.CopySerialized(lods, group); }
                }
                finally { Object.DestroyImmediate(clone); }
                float turn = oldLean.sqrMagnitude > 1e-6f && newLean.sqrMagnitude > 1e-6f ? Vector3.SignedAngle(newLean, oldLean, Vector3.up) : 0;
                root.transform.rotation = Quaternion.Euler(0, turn, 0) * Quaternion.Euler(0, 0, 0);
                root.transform.position = position;
                EditorUtility.SetDirty(root);
                log.Add(tree.name + " -> " + model + " (lean " + oldLean.normalized.ToString("F2") + " now, model " + newLean.normalized.ToString("F2") + ", turned " + turn.ToString("0") + " deg, root yaw was " + yawBefore.ToString("0") + ")");
            }
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            return "Notable oaks: " + string.Join(", ", log);
        }
    }
}

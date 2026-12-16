using Primal.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEditor.SceneManagement;
using System.Collections.Generic;

namespace Primal.EditorTools
{
    public sealed class ScatterRegionWindow : EditorWindow
    {
        int x = 48, z = 48;
        static CampsiteEnvironment environment;
        static Terrain terrain;
        static HashSet<int> existing;
        static int next, width, made, empty;
        static bool running;

        [MenuItem("PRIMAL/World/Author Scatter Region")]
        static void Open() => GetWindow<ScatterRegionWindow>("Scatter Region");

        void OnGUI()
        {
            EditorGUILayout.HelpBox("Create one editable 64 m scatter region in the open Game scene. Existing regions are never overwritten. Save the scene after editing.", MessageType.Info);
            x = EditorGUILayout.IntField("Chunk X", x);
            z = EditorGUILayout.IntField("Chunk Z", z);
            if (GUILayout.Button("Create Editable Region"))
            {
                var env = FindObjectOfType<CampsiteEnvironment>();
                string result = WorldScatter.AuthorCell(env, Terrain.activeTerrain, x, z);
                EditorUtility.DisplayDialog("Scatter Region", result, "OK");
            }
            using (new EditorGUI.DisabledScope(running))
                if (GUILayout.Button("Convert Entire World")) StartConversion();
        }

        public static void StartConversion()
        {
            if (running) return;
            environment = FindObjectOfType<CampsiteEnvironment>(); terrain = Terrain.activeTerrain;
            if (Application.isPlaying || !environment || !terrain || !GameObject.Find("Primal World"))
                throw new System.InvalidOperationException("Open the Game scene in edit mode before converting.");
            width = Mathf.CeilToInt(terrain.terrainData.size.x / WorldScatter.Chunk);
            existing = new HashSet<int>();
            foreach (var region in FindObjectsOfType<ScatterAuthoringRegion>())
            {
                int key = region.chunkZ * width + region.chunkX;
                if (!existing.Add(key)) throw new System.InvalidOperationException("Duplicate scatter region: " + region.name);
                Organize(region);
            }
            next = made = empty = 0;
            WorldScatter.BeginAuthoringBatch(environment, terrain);
            running = true;
            EditorApplication.update += Step;
        }

        static void Organize(ScatterAuthoringRegion region)
        {
            foreach (var item in region.GetComponentsInChildren<ScatterAuthoringItem>(true))
            {
                string kind = item.kind.ToString();
                string category = kind == "Rock" ? "Rocks" : kind == "Bush" || kind == "Berry" ? "Bushes" :
                    kind == "Fern" ? "Ferns" : kind == "Log" ? "Logs" : kind == "Stump" ? "Stumps" :
                    kind == "Pine" || kind == "Broadleaf" || kind == "Dead" || kind == "Acacia" || kind == "Tall" ? "Trees" : null;
                if (category == null) continue;
                var parent = region.transform.Find(category);
                if (!parent) { parent = new GameObject(category).transform; parent.SetParent(region.transform, false); }
                if (item.transform.parent != parent) item.transform.SetParent(parent, true);
                item.name = kind == "Broadleaf" ? "Broadleaf Tree" : kind == "Berry" ? "Berry Bush" : kind;
            }
            EditorSceneManager.MarkSceneDirty(region.gameObject.scene);
        }

        static void Step()
        {
            try
            {
                int total = width * width;
                if (next >= total || EditorUtility.DisplayCancelableProgressBar("Convert Entire World",
                    $"Chunk {next} of {total}; {made} regions created, {empty} empty", (float)next / total))
                { Finish(next >= total ? "complete" : "cancelled"); return; }
                int key = next++;
                if (!existing.Contains(key))
                {
                    string result = WorldScatter.AuthorCell(environment, terrain, key % width, key / width, true);
                    if (result.StartsWith("Authored")) { made++; existing.Add(key); }
                    else if (result == "Empty region.") empty++;
                    else throw new System.InvalidOperationException(result + " Chunk " + key % width + ", " + key / width);
                }
                if (next % 100 == 0) Checkpoint();
            }
            catch (System.Exception e) { Debug.LogException(e); Finish("stopped after an error"); }
        }

        static void Checkpoint()
        {
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(terrain.gameObject.scene)) throw new System.InvalidOperationException("Could not save the scene.");
        }

        static void Finish(string reason)
        {
            EditorApplication.update -= Step;
            EditorUtility.ClearProgressBar();
            WorldScatter.EndAuthoringBatch(); running = false;
            try { Checkpoint(); }
            catch (System.Exception e) { Debug.LogException(e); }
            Debug.Log($"World scatter conversion {reason}: {next} of {width * width} chunks checked, {made} regions created, {empty} empty. Run Convert Entire World to resume.");
        }
    }
}

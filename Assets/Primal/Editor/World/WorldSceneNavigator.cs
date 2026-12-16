using Primal.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Primal.EditorTools
{
    public sealed class WorldSceneNavigator : EditorWindow
    {
        int x = 48, z = 48;

        [MenuItem("PRIMAL/World/Scene Navigator")]
        static void Open() => GetWindow<WorldSceneNavigator>("World Navigator");

        void OnGUI()
        {
            EditorGUILayout.HelpBox("Find an editable 64 m scatter region by chunk coordinates. Region names show the dominant terrain at their centre; blocks cover 8 × 8 chunks.", MessageType.Info);
            x = EditorGUILayout.IntField("Chunk X", x);
            z = EditorGUILayout.IntField("Chunk Z", z);
            if (GUILayout.Button("Select and Frame Region")) SelectRegion();
            if (GUILayout.Button("Use Scene View Position"))
            {
                var terrain = Terrain.activeTerrain;
                var view = SceneView.lastActiveSceneView;
                if (terrain && view)
                {
                    Vector3 relative = view.pivot - terrain.transform.position;
                    x = Mathf.FloorToInt(relative.x / WorldScatter.Chunk);
                    z = Mathf.FloorToInt(relative.z / WorldScatter.Chunk);
                }
            }
            EditorGUILayout.Space();
            if (GUILayout.Button("Organize Loose Scatter Regions")) Organize();
            if (GUILayout.Button("Refresh Region Names")) RenameRegions();
        }

        void SelectRegion()
        {
            var world = GameObject.Find("Primal World");
            var terrain = Terrain.activeTerrain;
            if (!world || !terrain) { ShowNotification(new GUIContent("Open the Game scene first.")); return; }
            int bx = x / 8 * 8, bz = z / 8 * 8;
            var block = world.transform.Find($"Scatter Regions/Regions X {bx:D2}-{bx + 7:D2}, Z {bz:D2}-{bz + 7:D2}");
            ScatterAuthoringRegion region = null;
            if (block) foreach (Transform child in block)
            {
                var candidate = child.GetComponent<ScatterAuthoringRegion>();
                if (candidate && candidate.chunkX == x && candidate.chunkZ == z) { region = candidate; break; }
            }
            if (!region) { ShowNotification(new GUIContent("No authored region at those coordinates.")); return; }
            Selection.activeGameObject = region.gameObject;
            Vector3 point = terrain.transform.position + new Vector3((x + .5f) * WorldScatter.Chunk, 0, (z + .5f) * WorldScatter.Chunk);
            point.y = terrain.SampleHeight(point) + terrain.transform.position.y;
            if (SceneView.lastActiveSceneView) SceneView.lastActiveSceneView.LookAt(point, Quaternion.Euler(55, 0, 0), WorldScatter.Chunk);
        }

        public static void Organize()
        {
            var world = GameObject.Find("Primal World");
            if (Application.isPlaying || !world || world.scene.path != "Assets/Scenes/Game.unity")
                throw new System.InvalidOperationException("Open the Game scene in edit mode first.");
            int count = 0;
            // Iterate backwards because reparenting removes each child from this list.
            for (int i = world.transform.childCount - 1; i >= 0; i--)
            {
                var region = world.transform.GetChild(i).GetComponent<ScatterAuthoringRegion>();
                if (!region) continue;
                region.transform.SetParent(WorldScatter.ScatterRegionParent(world.transform, region.chunkX, region.chunkZ), true);
                count++;
            }
            if (count > 0) EditorSceneManager.MarkSceneDirty(world.scene);
            Debug.Log($"Organized {count} scatter regions. Save the Game scene to keep the changes.");
        }

        public static void RenameRegions()
        {
            var world = GameObject.Find("Primal World");
            var terrain = Terrain.activeTerrain;
            if (Application.isPlaying || !world || !terrain || world.scene.path != "Assets/Scenes/Game.unity")
                throw new System.InvalidOperationException("Open the Game scene in edit mode first.");
            int count = 0;
            foreach (var region in world.GetComponentsInChildren<ScatterAuthoringRegion>(true))
            {
                string name = WorldScatter.ScatterRegionName(terrain, region.chunkX, region.chunkZ);
                if (region.name == name) continue;
                region.name = name;
                count++;
            }
            if (count > 0) EditorSceneManager.MarkSceneDirty(world.scene);
            Debug.Log($"Renamed {count} scatter regions. Save the Game scene to keep the changes.");
        }
    }
}

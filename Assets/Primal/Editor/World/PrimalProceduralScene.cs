using System.Collections.Generic;
using System.Linq;
using Primal.Gameplay;
using Primal.Procedural;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Makes GameProcedural.unity: the handcrafted scene's camp, session and light without its land. Run it again after changing
    /// those in Game.unity. The handcrafted scene is opened to read from and is never saved.
    /// </summary>
    public static class PrimalProceduralScene
    {
        public const string Source = "Assets/Scenes/Game.unity", Target = "Assets/Scenes/GameProcedural.unity";

        [MenuItem("PRIMAL/World/Build Procedural Scene")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(Source, OpenSceneMode.Single); var roots = scene.GetRootGameObjects();
            var session = roots.Select(r => r.GetComponentInChildren<GameplaySession>(true)).First(s => s); var environment = session.environment;
            var terrain = roots.Select(r => r.GetComponentInChildren<Terrain>(true)).First(t => t);
            Material Surface(string name) => roots.SelectMany(r => r.GetComponentsInChildren<MeshRenderer>(true)).First(r => r.name == name && r.transform.parent && r.transform.parent.name == "Water").sharedMaterial;

            var go = new GameObject("Generated World"); var made = go.AddComponent<ProceduralScene>();
            made.environment = environment; made.spawnPoints = session.spawnPoints; made.ground = terrain.materialTemplate; made.ocean = Surface("Ocean"); made.freshwater = Surface("Rivers");
            made.pixelError = terrain.heightmapPixelError; made.baseMapDistance = terrain.basemapDistance;
            environment.worldTerrain = null;
            foreach (var root in roots) if (root.name == "Primal World" || root.name == "Grassland Landmarks" || root.name == "Map camera") Object.DestroyImmediate(root);

            if (!EditorSceneManager.SaveScene(scene, Target)) { Debug.LogError("[Primal] Could not save " + Target); return; }
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (scenes.All(s => s.path != Target)) { scenes.Add(new EditorBuildSettingsScene(Target, true)); EditorBuildSettings.scenes = scenes.ToArray(); }
            Debug.Log("[Primal] Procedural scene built: " + string.Join(", ", scene.GetRootGameObjects().Select(r => r.name)));
        }
    }
}

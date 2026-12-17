using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>Runs the planet prototype in the editor and builds it as a program of its own, for trials with several players.</summary>
    public static class PlanetTrialMenu
    {
        const string Scene = "Assets/Scenes/PlanetPrototype.unity";
        public const string Program = "Builds/PlanetPrototype/PlanetPrototype.exe";

        static void Play(string trial, int size, int seed = 1)
        {
            if (EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            SessionState.SetString("Planet.planet", trial); SessionState.SetString("Planet.size", size.ToString()); SessionState.SetString("Planet.seed", seed.ToString()); EditorSceneManager.OpenScene(Scene); EditorApplication.EnterPlaymode();
        }

        [MenuItem("PRIMAL/World/Play Planet Prototype")] static void Try() => Play("", 16);
        [MenuItem("PRIMAL/World/Try Walking Round a Planet (4 km2)")] static void Walk() => Play("walk", 4, 3);

        [MenuItem("PRIMAL/World/Build Planet Prototype")]
        public static void Build()
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { Scene }, locationPathName = Program, target = BuildTarget.StandaloneWindows64, options = BuildOptions.Development });
            if (report.summary.result == BuildResult.Succeeded) Debug.Log("[Planet] Built " + Program); else Debug.LogError("[Planet] The build failed: " + report.summary.totalErrors + " errors");
        }
    }
}

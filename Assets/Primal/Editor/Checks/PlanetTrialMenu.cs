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
        public const string Playable = "Builds/PrimalPlanet/Primal.exe";
        public const string Program = "Builds/PlanetPrototype/PlanetPrototype.exe";

        static void Play(string trial, int size, int seed = 1, string world = "")
        {
            if (EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            SessionState.SetString("Planet.planet", trial); SessionState.SetString("Planet.size", size.ToString()); SessionState.SetString("Planet.seed", seed.ToString()); SessionState.SetString("Planet.world", world); EditorSceneManager.OpenScene(Scene); EditorApplication.EnterPlaymode();
        }

        [MenuItem("PRIMAL/World/Play Planet Prototype")] static void Try() => Play("", 16);
        [MenuItem("PRIMAL/World/Try Walking Round a Planet (4 km2)")] static void Walk() => Play("walk", 4, 3);
        [MenuItem("PRIMAL/World/Play Procedural Planet")] static void TryProcedural() => Play("", 128, 2, "procedural");
        [MenuItem("PRIMAL/World/Try Walking Round a Procedural Planet (4 km2)")] static void WalkProcedural() => Play("walk", 4, 3, "procedural");

        /// <summary>The main menu and the looping planet without the handcrafted map, small enough to hand to a friend.</summary>
        [MenuItem("PRIMAL/World/Build Menu and Planet")]
        public static void BuildPlayable()
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { "Assets/Scenes/MainMenu.unity", Scene }, locationPathName = Playable, target = BuildTarget.StandaloneWindows64 });
            if (report.summary.result == BuildResult.Succeeded) Debug.Log("[Planet] Built " + Playable); else Debug.LogError("[Planet] The build failed: " + report.summary.totalErrors + " errors");
        }

        public const string SharedProgram = "Builds/PlanetShared/Primal.exe";

        /// <summary>The main menu and the planet game scene, for the five-player shared-planet trial (PlanetSharedTrial).</summary>
        [MenuItem("PRIMAL/World/Build Shared Planet Trial")]
        public static void BuildShared()
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { "Assets/Scenes/MainMenu.unity", "Assets/Scenes/GamePlanet.unity" }, locationPathName = SharedProgram, target = BuildTarget.StandaloneWindows64, options = BuildOptions.Development });
            if (report.summary.result == BuildResult.Succeeded) Debug.Log("[Planet] Built " + SharedProgram); else Debug.LogError("[Planet] The build failed: " + report.summary.totalErrors + " errors");
        }

        [MenuItem("PRIMAL/World/Build Planet Prototype")]
        public static void Build()
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { Scene }, locationPathName = Program, target = BuildTarget.StandaloneWindows64, options = BuildOptions.Development });
            if (report.summary.result == BuildResult.Succeeded) Debug.Log("[Planet] Built " + Program); else Debug.LogError("[Planet] The build failed: " + report.summary.totalErrors + " errors");
        }
    }
}

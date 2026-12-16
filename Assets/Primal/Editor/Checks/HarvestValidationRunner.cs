using System.IO;
using Primal.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>Disposable batch-mode regression run: -executeMethod Primal.EditorTools.HarvestValidationRunner.Run</summary>
    [InitializeOnLoad]
    public static class HarvestValidationRunner
    {
        const string Key = "Primal.HarvestValidation";
        static HarvestPlayModeChecks checks;
        static bool started;
        static double deadline;
        static HarvestValidationRunner()
        {
            if (SessionState.GetBool(Key, false)) { deadline = EditorApplication.timeSinceStartup + 180; EditorApplication.update += Tick; }
        }
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Game.unity");
            SessionState.SetBool(Key, true);
            deadline = EditorApplication.timeSinceStartup + 180;
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
            EditorApplication.isPlaying = true;
        }
        static void Tick()
        {
            if (EditorApplication.timeSinceStartup > deadline) { Finish(1, "Harvest validation timed out"); return; }
            if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
            if (!started)
            {
                var session = UnityEngine.Object.FindObjectOfType<GameplaySession>();
                if (!session || !session.Ready) return;
                checks = new GameObject("Harvest validation").AddComponent<HarvestPlayModeChecks>(); started = true;
            }
            else if (!checks)
            {
                var result = File.ReadAllText("Temp/PrimalValidation/Harvest/results.txt");
                Finish(result.Contains("FAIL ") ? 1 : 0, result);
            }
        }
        static void Finish(int code, string message)
        {
            SessionState.SetBool(Key, false); EditorApplication.update -= Tick;
            const string output = "Captures/HarvestValidation";
            Directory.CreateDirectory(output);
            foreach (var file in Directory.GetFiles("Temp/PrimalValidation/Harvest"))
                File.Copy(file, Path.Combine(output, Path.GetFileName(file)), true);
            Debug.Log(message); EditorApplication.Exit(code);
        }
    }
}

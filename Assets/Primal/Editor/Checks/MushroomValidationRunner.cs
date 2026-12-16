using System.IO;
using Primal.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Primal.EditorTools
{
    [InitializeOnLoad]
    public static class MushroomValidationRunner
    {
        const string Key = "Primal.MushroomValidation";
        const string Results = "Temp/PrimalValidation/Mushrooms/results.txt";
        static MushroomPlayModeChecks checks;
        static bool started;
        static double deadline;

        static MushroomValidationRunner()
        {
            if (SessionState.GetBool(Key, false)) Watch();
        }

        public static void Run()
        {
            if (File.Exists(Results)) File.Delete(Results);
            EditorSceneManager.OpenScene("Assets/Scenes/Game.unity");
            SessionState.SetBool(Key, true);
            Watch();
            EditorApplication.isPlaying = true;
        }

        static void Watch()
        {
            deadline = EditorApplication.timeSinceStartup + 240;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (EditorApplication.timeSinceStartup > deadline) { Finish(1, "Mushroom checks timed out"); return; }
            if (!EditorApplication.isPlaying) return;
            if (!started)
            {
                var session = Object.FindObjectOfType<GameplaySession>();
                if (!session || !session.Ready) return;
                checks = new GameObject("Mushroom validation").AddComponent<MushroomPlayModeChecks>();
                started = true;
            }
            else if (!checks)
            {
                string result = File.Exists(Results) ? File.ReadAllText(Results) : "";
                Finish(result.Contains("FAIL ") || !result.Contains("NOTE Done") ? 1 : 0, result);
            }
        }

        static void Finish(int code, string result)
        {
            SessionState.SetBool(Key, false);
            EditorApplication.update -= Tick;
            Debug.Log(result);
            EditorApplication.Exit(code);
        }
    }
}

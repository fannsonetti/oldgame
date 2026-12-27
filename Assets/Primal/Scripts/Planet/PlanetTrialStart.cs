#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>Starts one of the single-player planet trials in GamePlanet from a menu; each writes its report to Temp/Trials.</summary>
    static class PlanetTrialStart
    {
        const string Asked = "Primal.PlanetTrial", Folder = "Temp/Trials";
        [MenuItem("PRIMAL/World/Trials/Look and Map")] static void Look() => Go("look");
        [MenuItem("PRIMAL/World/Trials/Animals")] static void Animals() => Go("animals");
        [MenuItem("PRIMAL/World/Trials/Tides and Swimming")] static void Swim() => Go("swim");
        [MenuItem("PRIMAL/World/Trials/Digging")] static void Mine() => Go("mine");
        [MenuItem("PRIMAL/World/Trials/Frame Times on the Run")] static void Run() => Go("run");
        [MenuItem("PRIMAL/World/Trials/Round the Planet")] static void Round() => Go("round");
        [MenuItem("PRIMAL/World/Trials/Under the Edge of the Ice")] static void Ice() => Go("ice");
        [MenuItem("PRIMAL/World/Trials/Round the Planet, East Only")] static void East() => Go("east");
        [MenuItem("PRIMAL/World/Trials/New Animals (Fox, Ibex, Monitor, Ostrich, Rattlesnake)")] static void Newcomers() => Go("newcomers");
        [MenuItem("PRIMAL/World/Trials/New Animals, Deaths Only")] static void Deaths() => Go("deaths");
        [MenuItem("PRIMAL/World/Trials/Land Animals (Brown Bear, Boar, Bison, Moose, Lynx)")] static void Land() => Go("land");
        [MenuItem("PRIMAL/World/Trials/Land Animals, Deaths Only")] static void LandDeaths() => Go("landdeaths");
        [MenuItem("PRIMAL/World/Trials/Shore Animals (Beaver, Camel, Alligator, Frog, Scorpion)")] static void Shore() => Go("shore");
        [MenuItem("PRIMAL/World/Trials/Shore Animals, Deaths Only")] static void ShoreDeaths() => Go("shoredeaths");

        static void Go(string trial)
        {
            if (EditorApplication.isPlaying || !UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(Folder); File.Delete(Path.Combine(Folder, trial + ".txt"));
            SessionState.SetString(Asked, trial); UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/GamePlanet.unity"); EditorApplication.EnterPlaymode();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
            string trial = SessionState.GetString(Asked, ""); if (trial == "") return; SessionState.EraseString(Asked); Application.runInBackground = true; PlanetRoundTrial.Part = trial;
            PlanetLookTrial.Out = PlanetSwimTrial.Out = PlanetMineTrial.Out = PlanetRunTrial.Out = PlanetRoundTrial.Out = PlanetNewcomerTrial.Out = Folder; PlanetAnimalTrial.Out = Folder + "/animals.txt"; PlanetNewcomerTrial.DeathsOnly = trial.EndsWith("deaths"); PlanetNewcomerTrial.Land = trial.StartsWith("land"); PlanetNewcomerTrial.Shore = trial.StartsWith("shore");
            new GameObject("Trial").AddComponent(trial == "look" ? typeof(PlanetLookTrial) : trial == "animals" ? typeof(PlanetAnimalTrial) : trial == "swim" ? typeof(PlanetSwimTrial) : trial == "round" || trial == "ice" || trial == "east" ? typeof(PlanetRoundTrial) : trial == "run" ? typeof(PlanetRunTrial) : trial == "newcomers" || trial.EndsWith("deaths") || trial == "land" || trial == "shore" ? typeof(PlanetNewcomerTrial) : typeof(PlanetMineTrial));
        }
    }
}
#endif

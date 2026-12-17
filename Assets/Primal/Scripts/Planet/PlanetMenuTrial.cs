using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using Primal.Gameplay;
using Primal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Primal.Planet
{
    /// <summary>
    /// Plays a looping planet through the game's real menu with several programs on one computer ("-locallobby NAME -menutrial 1"):
    /// "host" makes the world, "early" waits in its lobby and "late" joins while it runs. The host leaves, opens the world again and
    /// deletes it. Writes menu-NAME.txt into the folder given with -out.
    /// </summary>
    public sealed class PlanetMenuTrial : MonoBehaviour
    {
        LocalLobby lobby; string me, folder; readonly StringBuilder report = new StringBuilder(); int checks, failures;
        MenuController Menu => FindObjectOfType<MenuController>();
        PlanetPrototype Proto => FindObjectOfType<PlanetPrototype>();
        bool InWorld => Proto && Proto.Session && Proto.Session.Ready && Proto.World.Local.Motor.controlsReady;

        public void Begin(LocalLobby service, string id)
        {
            lobby = service; me = id; folder = PlanetPrototype.Option("out", PlanetPrototype.Folder); Directory.CreateDirectory(folder); File.Delete(Spot("menu-" + me + ".txt")); Application.targetFrameRate = 60;
            Application.logMessageReceived += (text, stack, type) => { if (type == LogType.Exception || type == LogType.Error) Check(false, "No errors: " + text.Split('\n')[0] + " " + stack.Split('\n')[0]); };
            StartCoroutine(Run());
        }

        string Spot(string name) => Path.Combine(folder, name);
        void Write() => File.WriteAllText(Spot("menu-" + me + ".txt"), report.ToString());
        void Check(bool good, string what) { checks++; if (!good) failures++; report.AppendLine((good ? "PASS " : "FAIL ") + what); Write(); }
        IEnumerator Until(Func<bool> done, float seconds, string what) { float end = Time.realtimeSinceStartup + seconds; while (!done() && Time.realtimeSinceStartup < end) yield return null; Check(done(), what); }
        static IEnumerator Rest(float seconds) { yield return new WaitForSecondsRealtime(seconds); }
        void Shot(string name) => ScreenCapture.CaptureScreenshot(Spot("menu-" + me + "-" + name + ".png"));
        static void Press(string name) => FindObjectsOfType<MenuButton>().First(b => b.name == name && b.isActiveAndEnabled).OnSubmit(null);
        string Count => $"{Proto.World.Things.Count} things, {Proto.World.Capture().gone.Count} felled";

        IEnumerator Run()
        {
            yield return Until(() => Menu && Menu.Current is MainMenuPage && !Menu.Busy, 40, "The main menu opens");
            if (me == "host") yield return Lead(); else yield return Follow();
            report.AppendLine($"{checks} checks; failures: {failures}"); Write(); yield return Rest(.5f); Application.Quit(failures);
        }

        IEnumerator Lead()
        {
            Menu.Open<NewGamePage>(); yield return Until(() => Menu.Current is NewGamePage && !Menu.Busy, 10, "Create World opens"); Menu.Page<NewGamePage>().ChooseLand(WorldGen.WorldMode.Planet);
            Menu.Current.GetComponentsInChildren<InputField>().First(f => f.name == "World name").text = "Menu trial"; Menu.Current.GetComponentsInChildren<InputField>().First(f => f.name == "Seed").text = "3"; yield return Rest(1.5f); Shot("create"); yield return Rest(.5f);
            Press("Create World"); yield return Until(() => Menu.Current is LobbyPage && !Menu.Busy, 10, "The world's lobby opens"); var save = lobby.World; Check(save != null && save.IsPlanet && save.world.generator > 0, "The world is a looping planet");
            yield return Until(() => lobby.Members.Count == 2, 60, "A guest joins the lobby"); yield return Rest(3); Shot("lobby"); yield return Rest(.5f);
            Press("Enter World"); yield return Until(() => InWorld, 120, "The host enters the planet"); if (!InWorld) yield break;
            yield return Until(() => Proto.World.Players.Count == 2, 60, "The guest from the lobby is in the world"); Check(Time.timeScale == 1, "Time runs");
            var mine = Proto.World.Local; Proto.Session.AskPut(ThingKind.Block, mine.Region.Frame.Canonical(mine.At + new Vector3(1.5f, .5f, 1.5f), 0)); int tree = mine.Region.NearestTree(mine.At, out _); if (tree >= 0) Proto.Session.AskFell(tree); Check(tree >= 0, "A tree to fell");
            yield return Until(() => Proto.Session.Said.ContainsKey("early"), 60, "The guest has answered"); Check(Proto.World.Things.Count == 2, "The host holds both blocks: " + Count); Check(Proto.Session.Said.TryGetValue("early", out var said) && said == Count, $"The guest sees the same ({said} / {Count})");
            File.WriteAllText(Spot("bring-late.flag"), ""); yield return Until(() => Proto.World.Players.Count == 3, 90, "A third player joins the running world"); yield return Until(() => Proto.Session.Said.ContainsKey("late"), 60, "The late player has answered");
            Check(Proto.Session.Said.TryGetValue("late", out said) && said == Count, $"The late player sees the same ({said} / {Count})"); yield return Rest(2); Shot("together"); yield return Rest(1);
            var pause = FindObjectOfType<PauseMenu>(); pause.SetOpen(true); yield return Rest(.5f); Check(Time.timeScale == 1, "The menu does not stop a shared planet"); Shot("pause"); yield return Rest(.5f); string left = Count; var place = mine.Place;
            Press("Main Menu"); yield return Until(() => Menu && Menu.Current is MainMenuPage && !Menu.Busy, 40, "The host returns to the main menu");
            var found = SaveSystem.ListSaves().Find(s => s.id == save.id); Check(found != null && found.IsPlanet && found.planet.things.Count == 2 && found.planet.gone.Count == 1 && found.planet.people.Count == 3, $"The world file holds the blocks, the tree and where all three were ({found?.planet.people.Count})");
            if (found == null) yield break; Menu.OpenLobby(found); yield return Until(() => Menu.Current is LobbyPage && !Menu.Busy, 10, "The saved world opens its lobby"); yield return Rest(1); Press("Enter World"); yield return Until(() => InWorld, 120, "The host enters it again");
            if (InWorld) { Check(Count == left, $"Everything is still there ({Count})"); Check(Proto.World.Surface.Distance(place.x, place.z, Proto.World.Local.Place.x, Proto.World.Local.Place.z) < 2, "The host is where they left"); }
            lobby.Leave(); UnityEngine.SceneManagement.SceneManager.LoadScene(0); yield return Until(() => Menu && Menu.Current is MainMenuPage && !Menu.Busy, 40, "Back at the menu"); SaveSystem.Delete(found); Check(!File.Exists(Path.Combine(SaveSystem.Folder, save.id + ".json")), "The trial's world is deleted");
        }

        IEnumerator Follow()
        {
            yield return Until(() => InWorld, 180, "Reached the host's planet"); if (!InWorld) yield break; var world = Proto.World; int crowd = me == "late" ? 3 : 2;
            yield return Until(() => world.Players.Count == crowd, 20, $"Sees {crowd} players"); Check(Proto.Session.NameOf("host") == "host", "Knows the host's name");
            if (me == "early") { yield return Until(() => world.Things.Count == 1 && world.Capture().gone.Count == 1, 20, "Sees the host's block and the felled tree"); Proto.Visit(); yield return Until(() => InWorld, 30, "Travelled to the host"); Proto.Session.AskPut(ThingKind.Block, world.Local.Region.Frame.Canonical(world.Local.At + new Vector3(-1.5f, .5f, 1.5f), 0)); }
            yield return Until(() => world.Things.Count == 2, 20, "Sees both blocks"); yield return Rest(1); var host = world.Find("host"); Check((host.At - world.Local.At).magnitude < 12, $"The host stands {(host.At - world.Local.At).magnitude:0.0} m away"); Shot("world"); Proto.Session.Report(Count);
            yield return Until(() => Menu && Menu.Current is MainMenuPage && !Menu.Busy, 120, "Returned to the menu when the host left"); Check(Cursor.lockState == CursorLockMode.None, "The mouse is free again");
        }
    }
}

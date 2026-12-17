using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Primal.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Primal.EditorTools
{
    public static class PrimalMenuVerification
    {
        static object sizeGroup;
        static int customIndex = -1, originalIndex;
        static EditorWindow gameView;
        public static void SetSize(int width, int height)
        {
            var assembly = typeof(UnityEditor.Editor).Assembly;
            var gameViewType = assembly.GetType("UnityEditor.GameView");
            gameView = EditorWindow.GetWindow(gameViewType);
            var selected = gameViewType.GetProperty("selectedSizeIndex");
            if (customIndex < 0) originalIndex = (int)selected.GetValue(gameView);
            else RestoreSize();
            var sizesType = assembly.GetType("UnityEditor.GameViewSizes");
            var singletonType = typeof(ScriptableSingleton<>).MakeGenericType(sizesType);
            var sizes = singletonType.GetProperty("instance").GetValue(null);
            var groupType = assembly.GetType("UnityEditor.GameViewSizeGroupType");
            sizeGroup = sizesType.GetMethod("GetGroup").Invoke(sizes, new[] { Enum.Parse(groupType, "Standalone") });
            var sizeType = assembly.GetType("UnityEditor.GameViewSize");
            var kindType = assembly.GetType("UnityEditor.GameViewSizeType");
            var size = Activator.CreateInstance(sizeType, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic, null, new object[] { Enum.Parse(kindType, "FixedResolution"), width, height, "PRIMAL Verification" }, null);
            customIndex = (int)sizeGroup.GetType().GetMethod("GetTotalCount").Invoke(sizeGroup, null);
            sizeGroup.GetType().GetMethod("AddCustomSize").Invoke(sizeGroup, new[] { size });
            selected.SetValue(gameView, customIndex);
            gameView.Repaint();
        }
        public static void RestoreSize()
        {
            if (customIndex < 0 || !gameView) return;
            gameView.GetType().GetProperty("selectedSizeIndex").SetValue(gameView, originalIndex);
            sizeGroup.GetType().GetMethod("RemoveCustomSize").Invoke(sizeGroup, new object[] { customIndex });
            customIndex = -1;
        }
        [MenuItem("PRIMAL/Verify Menu and World Lobby")]
        public static void Run()
        {
            if (!Application.isPlaying || !UnityEngine.Object.FindObjectOfType<MenuController>())
                throw new InvalidOperationException("Run in the MainMenu scene in Play mode.");
            var go = new GameObject("Menu Verification");
            go.AddComponent<MenuVerificationRunner>();
        }

        [MenuItem("PRIMAL/Capture Menu")]
        public static void Capture()
        {
            Directory.CreateDirectory(".impeccable/review");
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(".impeccable/review/menu.png"));
        }
    }

    /// <summary>Drives the menu and world lobby with a throwaway world, captures each screen and deletes the world again.</summary>
    public sealed class MenuVerificationRunner : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        void Check(bool condition, string message)
        {
            results.Add((condition ? "PASS " : "FAIL ") + message);
            if (!condition) Debug.LogError("[Menu verification] " + message);
        }
        MenuController menu;
        MenuButton Find(string name) => menu.Current.GetComponentsInChildren<MenuButton>().First(b => b.name == name);
        IEnumerator Wait(float seconds = 1.6f) { yield return new WaitForSecondsRealtime(seconds); }
        IEnumerator Until(Func<bool> done) { for (float end = Time.realtimeSinceStartup + 8; !done() && Time.realtimeSinceStartup < end;) yield return null; }
        IEnumerator Shot(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.GetFullPath($".impeccable/review/{name}.png"));
            yield return new WaitForSecondsRealtime(.4f);
        }
        IEnumerator Start()
        {
            Application.runInBackground = true;
            menu = FindObjectOfType<MenuController>();
            var lobby = menu.lobby as LocalLobbyService;
            if (!lobby) { Debug.LogWarning("Verification requires the local test lobby."); Destroy(gameObject); yield break; }
            Directory.CreateDirectory(".impeccable/review");
            var previousAppearance = lobby.Local.character;
            int previousDifficulty = GameSettings.Data.difficulty;
            PrimalMenuVerification.SetSize(1920, 1080);
            lobby.Leave();
            yield return Wait(3.5f);
            Check(menu.Current is MainMenuPage, "Main menu open");
            var names = menu.Current.GetComponentsInChildren<MenuButton>().Select(b => b.name).ToArray();
            Check(names.SequenceEqual(new[] { "Load World", "Create World", "Settings", "Credits", "Quit" }), "Exactly five main menu options");
            Check(!FindObjectOfType<LobbyPanel>() && menu.showcase.SeatedCount == 1, "Main menu shows only the local character and no party controls");
            Nav.Select(Find("Load World").gameObject); yield return Wait(.6f);
            yield return Shot("menu");

            menu.Open<NewGamePage>(); yield return Wait();
            Check(!menu.Current.GetComponentsInChildren<OptionSelector>().Any(), "World creation has no character selection");
            string testName = "Check " + Guid.NewGuid().ToString("N").Substring(0, 8);
            menu.Current.GetComponentsInChildren<InputField>().First(f => f.name == "World name").text = testName;
            menu.Page<NewGamePage>().Choose(2);
            yield return Wait(.5f);
            yield return Shot("create-world");
            // procedural: the newest request wins, a closed page draws nothing, and what is saved is what the sliders say
            var page = menu.Page<NewGamePage>(); page.ChooseLand(WorldGen.WorldMode.Procedural); yield return Until(() => !page.Preview.Busy);
            Check(page.Preview.Plan != null && !string.IsNullOrEmpty(menu.Current.GetComponentsInChildren<InputField>().First(f => f.name == "Seed").text), "Choosing procedural fills in a seed and draws its world");
            yield return Shot("create-procedural");
            int drawn = 0; Action<WorldGen.WorldPlan> count = _ => drawn++; page.Preview.Ready += count; var asked = page.Settings;
            foreach (int size in new[] { 4, 16, 36 }) { asked.sizeKm2 = size; page.Preview.Request(5, asked); }
            yield return Until(() => !page.Preview.Busy); Check(drawn == 1 && page.Preview.Plan.Settings.sizeKm2 == 36, $"Only the newest preview is drawn ({drawn})"); page.Preview.Ready -= count;
            var before = page.Preview.Plan; asked.sizeKm2 = 64; page.Preview.Request(6, asked, true); yield return Wait(.1f); menu.Back(); yield return Wait(2); Check(page.Preview.Plan == before && !page.Preview.Busy, "Leaving the page drops an unfinished preview");
            menu.Open<NewGamePage>(); yield return Wait(); page.ChooseLand(WorldGen.WorldMode.Procedural); string made = testName + "p";
            menu.Current.GetComponentsInChildren<InputField>().First(f => f.name == "World name").text = made; menu.Current.GetComponentsInChildren<InputField>().First(f => f.name == "Seed").text = " -77 ";
            var sliders = menu.Current.GetComponentsInChildren<MenuSlider>(); Check(sliders.Length == 10, "Ten sliders"); sliders.First(s => s.name == "Sea Level").SetValue(70, true); sliders.First(s => s.name == "World Size").SetValue(4, true);
            Find("Create World").OnSubmit(null); yield return Wait(2.5f); // before the preview could follow
            var grown = SaveSystem.ListSaves().FirstOrDefault(s => s.worldName == made);
            Check(grown != null && grown.IsProcedural && grown.world.sea == 70 && grown.world.sizeKm2 == 4 && grown.world.generator == WorldGen.WorldGenerator.Version && grown.seed == "-77" && menu.Current is LobbyPage, "Create saves the sliders on screen");
            if (grown != null) { grown.world.generator = 999; menu.StartGame(grown); yield return Wait(1); Check(menu.Current is LobbyPage && !menu.Busy, "A world from another generator version stays shut"); SaveSystem.Delete(grown); }
            menu.Back(); yield return Wait(); menu.Open<NewGamePage>(); yield return Wait();
            menu.Current.GetComponentsInChildren<InputField>().First(f => f.name == "World name").text = testName; page.Choose(2); Check(page.Land == WorldGen.WorldMode.Preset, "The page opens on the handcrafted map");
            Find("Create World").OnSubmit(null); yield return Wait(2.5f);
            var world = SaveSystem.ListSaves().FirstOrDefault(s => s.worldName == testName);
            Check(world != null && world.difficulty == 2 && !world.IsProcedural && !world.IsPlanet && menu.Current is LobbyPage, "Creating a world saves the preset and enters its lobby");
            if (world == null) { Finish(previousAppearance, previousDifficulty); yield break; }
            Check(Find("Enter World").interactable, "A solo player can enter immediately");
            yield return Shot("lobby-new-player");
            Nav.Select(Find("Enter World").gameObject); yield return Wait(2f);
            yield return Shot("lobby-solo");

            // a previous session with two more survivors
            menu.Back(); yield return Wait();
            world.Remember(lobby.LocalId, "You", CharacterKind.Cavewoman);
            world.Remember("test-1", "Test player 1", CharacterKind.Cavewoman);
            world.Remember("test-2", "Test player 2", CharacterKind.Caveman);
            SaveSystem.Write(world);
            menu.Open<LoadGamePage>(); yield return Wait();
            Find(testName).OnSubmit(null); yield return Wait(.5f);
            yield return Shot("load-world");
            Find("Load World").OnSubmit(null); yield return Wait(2.5f);
            Check(menu.Current is LobbyPage && menu.showcase.SeatedCount == 1 && menu.showcase.PresentCount == 1, "Absent survivors do not appear in the camp");
            Check(lobby.Members.Count == 1, "Absent survivors do not count toward capacity");
            Check(lobby.Local.character == CharacterKind.Cavewoman && !menu.Current.GetComponentInChildren<AppearanceSelector>(true).gameObject.activeInHierarchy, "Returning player keeps the saved character");
            yield return Shot("lobby-absent");
            lobby.AddTestPlayer(); yield return Wait(.8f);
            Check(menu.showcase.SeatedCount == 2 && menu.showcase.PresentCount == 2 && lobby.Find("test-1").character == CharacterKind.Cavewoman, "A returning guest reclaims their seat and character");
            Check(!menu.Current.GetComponentsInChildren<MenuButton>().First(b => b.name == "Enter World").interactable, "Host waits for guests to ready up");
            lobby.ToggleTestReady(); yield return Wait(.4f);
            Check(Find("Enter World").interactable, "Host can start once everyone is ready");
            for (int i = 0; i < 3; i++) lobby.AddTestPlayer();
            yield return Wait(.8f);
            Check(lobby.Members.Count == 5 && !lobby.AddTestPlayer(), "Five connected players fill the lobby");
            Check(menu.showcase.PresentCount == 5 && menu.showcase.SeatedCount == 5, "Connected players take priority for the five seats");
            string error;
            Check(!lobby.PrepareWorld(world, out error) && !string.IsNullOrEmpty(error), "Local test party cannot claim shared-world launch");
            yield return Shot("lobby-full");
            menu.Back(); yield return Wait();
            Check(menu.Current is MainMenuPage && lobby.Members.Count == 1 && menu.showcase.SeatedCount == 1, "Leaving the lobby returns to the solo main menu");

            menu.Open<LoadGamePage>(); yield return Wait();
            Find(testName).OnSubmit(null);
            Find("Rename").OnSubmit(null); yield return null;
            menu.Current.GetComponentInChildren<InputField>().text = testName + " R";
            Find("Rename").OnSubmit(null); yield return Wait(.4f);
            Check(SaveSystem.ListSaves().Any(s => s.id == world.id && s.worldName == testName + " R"), "Rename persists the world name");
            Find("Delete").OnSubmit(null);
            Check(SaveSystem.ListSaves().Any(s => s.id == world.id), "Delete requires confirmation");
            Find("Delete").OnSubmit(null); yield return Wait(.4f);
            Check(!SaveSystem.ListSaves().Any(s => s.id == world.id), "Confirmed delete removes only the test world");
            Finish(previousAppearance, previousDifficulty);
        }
        void Finish(CharacterKind appearance, int difficulty)
        {
            menu.lobby.SetAppearance(appearance);
            GameSettings.Data.difficulty = difficulty; GameSettings.NotifyChanged();
            PrimalMenuVerification.RestoreSize();
            File.WriteAllLines(".impeccable/review/verification.txt", results);
            Debug.Log("[Menu verification] " + results.Count + " checks; failures: " + results.Count(r => r.StartsWith("FAIL")));
            Destroy(gameObject);
        }
    }
}

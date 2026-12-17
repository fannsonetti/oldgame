using Primal.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Primal.Gameplay
{
    /// <summary>Esc menu. Freezes a solo world; a shared world keeps running and only this player's controls stop.</summary>
    // runs before InventoryPanel, so the Esc that closes the inventory does not also open this
    [DefaultExecutionOrder(-200)]
    public sealed class PauseMenu : MonoBehaviour
    {
        LocalPlayerInput input; GameObject root, first, buttons;
        SettingsPage settings; Selectable settingsButton;
        public bool Open => root.activeSelf;

        public void Bind(LocalPlayerInput localInput)
        {
            input = localInput;
            if (!EventSystem.current) new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            gameObject.AddComponent<GraphicRaycaster>();
            root = UIFactory.Stretch(transform, "Pause").gameObject;
            // same composition as the main menu: dark falloff on the left, serif title, ember-highlight navigation
            var veil = UIFactory.Image(root.transform, "Veil", new Color(.025f, .02f, .015f, .45f)); UIFactory.StretchLabel(veil.rectTransform);
            var side = UIFactory.Image(root.transform, "Left shade", new Color(.035f, .025f, .02f), UIFactory.Gradient(true, new AnimationCurve(new Keyframe(0, .85f), new Keyframe(.6f, .6f), new Keyframe(1, 0))));
            var sr = side.rectTransform; sr.anchorMin = Vector2.zero; sr.anchorMax = new Vector2(0, 1); sr.pivot = new Vector2(0, .5f); sr.sizeDelta = new Vector2(820, 0);
            var column = UIFactory.Column(root.transform, "Buttons", Vector2.zero, 520, 8);
            var r = (RectTransform)column.transform; r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, .5f); r.anchoredPosition = new Vector2(104 - UIFactory.Inset, 0);
            // the title stands apart from the buttons: larger, underlined in amber like the page headers, with a gap below
            var heading = UIFactory.Rect(r, "Heading", Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(520, 168));
            heading.gameObject.AddComponent<LayoutElement>().preferredHeight = 168;
            var title = UIFactory.Label(heading, "PAUSED", Theme.Navigation, 80, Theme.Text, TextAnchor.MiddleLeft, 2);
            UIFactory.StretchLabel(title.rectTransform); title.rectTransform.offsetMin = new Vector2(UIFactory.Inset, 56);
            var rule = UIFactory.Image(heading, "Rule", Theme.Amber).rectTransform;
            rule.anchorMin = rule.anchorMax = rule.pivot = Vector2.zero; rule.anchoredPosition = new Vector2(UIFactory.Inset + 2, 44); rule.sizeDelta = new Vector2(96, 3);
            var resume = UIFactory.NavButton(r, "Resume", () => SetOpen(false), 520);
            settingsButton = UIFactory.NavButton(r, "Settings", OpenSettings, 520);
            var menu = UIFactory.NavButton(r, "Main Menu", MainMenu, 520);
            var quit = UIFactory.NavButton(r, "Quit Game", Quit, 520);
            quit.backSound = true;
            Nav.Vertical(new[] { resume, settingsButton, menu, quit });
            buttons = column.gameObject;
            // the main menu's own page, hosted here
            settings = UIFactory.Stretch(root.transform, "Settings page").gameObject.AddComponent<SettingsPage>();
            settings.BackAction = CloseSettings; settings.Init(null);
            first = resume.gameObject; root.SetActive(false);
        }

        void OpenSettings() { buttons.SetActive(false); settings.Show(); }

        void CloseSettings()
        {
            settings.HideNow(); // saves
            buttons.SetActive(true); Nav.Select(settingsButton.gameObject);
        }

        public void SetOpen(bool open)
        {
            if (!open && settings.IsOpen) CloseSettings();
            root.SetActive(open); input.UiOpen = open;
            var shared = FindObjectOfType<SharedWorld>();
            bool running = shared ? shared.IsMultiplayer : FindObjectOfType<Planet.PlanetSession>();
            Time.timeScale = open && !running ? 0 : TimeScale;
            Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked; Cursor.visible = open;
            if (open) Nav.Select(first);
        }

        void Update()
        {
            if (!input || !Input.GetKeyDown(KeyCode.Escape)) return;
            if (!Open && !settings.IsOpen && PlayerBuilder.CancelPlacement()) return; // Escape first puts away a structure being placed
            if (settings.IsOpen) { if (settings.CanGoBack) { UIAudio.Back(); CloseSettings(); } }
            else if (Open) SetOpen(false);
            else if (!input.UiOpen && !input.DebugOpen) SetOpen(true);
        }

        void MainMenu()
        {
            // a host must close the lobby itself; the session saves the world as the scene unloads
            if (NetworkLobbyService.Instance) NetworkLobbyService.Instance.Leave();
            SceneManager.LoadScene(0);
        }

        void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>Speed of an unpaused game, set from the console.</summary>
        public static float TimeScale = 1;
        void OnDestroy() => Time.timeScale = TimeScale = 1;
    }
}

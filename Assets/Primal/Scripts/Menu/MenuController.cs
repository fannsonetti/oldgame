using System.Collections;
using System.Collections.Generic;
using Primal.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Primal
{
    /// <summary>
    /// Owns the menu canvas, page stack, transitions and the actions that leave the menu (start game, quit).
    /// The interface is built in code from <see cref="UIFactory"/> so every page shares spacing, type and motion.
    /// </summary>
    public class MenuController : MonoBehaviour
    {
        public const float Margin = 104f;
        public LobbyService lobby;
        public bool CanManageWorlds => lobby && lobby.IsLeader;

        [Header("Scene")]
        public MenuCameraRig cameraRig;
        public CharacterShowcase showcase;
        public AmbienceDirector ambience;
        [Tooltip("Scene loaded from the world lobby. Must be in Build Settings.")]
        public string gameSceneName = "Game";
        [Tooltip("Scene for worlds made as a looping planet. Must be in Build Settings.")]
        public string planetSceneName = "PlanetPrototype";
        /// <summary>Scene for worlds generated from a seed. Must be in Build Settings.</summary>
        public const string ProceduralScene = "GameProcedural";
        /// <summary>Scene for a planet played alone, with the whole game on it. Shared planets open in the prototype until its world is shared.</summary>
        public const string PlanetScene = "GamePlanet";
        static bool Together { get { var net = NetworkLobbyService.Instance; return net && net.Party != null; } }
        bool PlanetAlone(SaveData save) => save != null && save.IsPlanet && !Together && Application.CanStreamedLevelBeLoaded(PlanetScene);
        string SceneOf(SaveData save) => save == null ? gameSceneName : save.IsPlanet ? (PlanetAlone(save) ? PlanetScene : planetSceneName) : save.IsProcedural ? ProceduralScene : gameSceneName;

        [Header("Look & sound")]
        public Font serifFont;
        public Font sansFont;
        public AudioClip hoverSound, selectSound, backSound;
        public string versionLabel = "v0.1  ·  early development build";

        public readonly Dictionary<System.Type, MenuPage> pages = new Dictionary<System.Type, MenuPage>();
        readonly Stack<(MenuPage page, Selectable returnTo)> stack = new Stack<(MenuPage, Selectable)>();
        CanvasScaler scaler;
        CanvasGroup blackout;
        Text status;
        bool busy;
        Coroutine statusRoutine;

        public RectTransform Canvas { get; private set; }
        public MenuPage Current => stack.Count > 0 ? stack.Peek().page : null;

        void Awake()
        {
            Theme.InitFonts(serifFont, sansFont);
            UIAudio.hover = hoverSound; UIAudio.select = selectSound; UIAudio.back = backSound;
            EnsureEventSystem();
            BuildCanvas();
            if (!lobby) lobby = FindObjectOfType<LobbyService>();
            if (!lobby) lobby = Planet.LocalLobby.ForMenu();
            if (!lobby) lobby = SteamLobbyService.TryCreate();
            if (!lobby)
            {
                var service = new GameObject("Local Lobby Service");
                lobby = service.AddComponent<LocalLobbyService>();
                DontDestroyOnLoad(service);
            }
            lobby.Error += ShowStatus;
            lobby.World = null;
            lobby.Changed += OnLobbyChanged;
            Add<MainMenuPage>(); Add<SoulLobbyPage>(); Add<NewGamePage>(); Add<LoadGamePage>(); Add<LobbyPage>(); Add<SettingsPage>(); Add<CreditsPage>();
            GameSettings.Changed += ApplyUiScale;
            ApplyUiScale();
        }

        void OnDestroy()
        {
            if (lobby) { lobby.Error -= ShowStatus; lobby.Changed -= OnLobbyChanged; }
            GameSettings.Changed -= ApplyUiScale;
            GameSettings.Save();
        }

        IEnumerator Start()
        {
            ShowLocalCharacter();
            Open<MainMenuPage>();
            // open on black, let the fire come up first
            for (float t = 0; t < 1; t += Time.unscaledDeltaTime / 2.8f) { blackout.alpha = 1 - Mathf.SmoothStep(0, 1, t); yield return null; }
            blackout.alpha = 0; blackout.blocksRaycasts = false;
        }

        void Update()
        {
            if (busy || Current == null) return;
            if (Input.GetButtonDown("Cancel") && Current.CanGoBack && stack.Count > 1)
            {
                var field = EventSystem.current.currentSelectedGameObject ? EventSystem.current.currentSelectedGameObject.GetComponent<InputField>() : null;
                if (field && field.isFocused) { field.DeactivateInputField(); return; }
                UIAudio.Back();
                Back();
            }
            // regain a selection for keyboard/gamepad users after a mouse click on empty space
            if (EventSystem.current.currentSelectedGameObject == null && (Mathf.Abs(Input.GetAxisRaw("Vertical")) > 0.5f || Mathf.Abs(Input.GetAxisRaw("Horizontal")) > 0.5f))
                Current.SelectDefault();
        }

        // ------------------------------------------------------------------ campsite
        void OnLobbyChanged() { if (lobby.World == null) ShowLocalCharacter(); } // the lobby page owns the campsite while a world is open

        /// <summary>Outside a world lobby only the local player sits by the fire.</summary>
        public void ShowLocalCharacter()
        {
            var me = lobby ? lobby.Local : null;
            if (showcase && me != null) showcase.Show(new[] { new CharacterShowcase.Sitter { id = me.id, name = me.username, character = me.character, appearance = me.appearance, present = true } });
        }

        MenuPage.CameraShot shot;
        public void SetShot(MenuPage.CameraShot next)
        {
            if (next == shot) return;
            shot = next;
            if (showcase) showcase.SetFocus(next == MenuPage.CameraShot.Character || next == MenuPage.CameraShot.Face);
            if (cameraRig) cameraRig.GoTo(next == MenuPage.CameraShot.Face ? cameraRig.FaceShot(showcase) : next == MenuPage.CameraShot.Character ? cameraRig.character : next == MenuPage.CameraShot.Lobby ? cameraRig.lobby : cameraRig.campfire, next == MenuPage.CameraShot.Face);
        }

        /// <summary>Gathers at a world's campfire. Back from there returns to the main menu.</summary>
        public void OpenLobby(SaveData world)
        {
            if (busy || world == null) return;
            lobby.World = world;
            var from = Current;
            while (stack.Count > 1) stack.Pop();
            var page = Page<LobbyPage>();
            stack.Push((page, null));
            StartCoroutine(Transition(from, page, null));
        }

        /// <summary>Enters the soul lobby from wherever the menu is. Back from there returns to the title screen.</summary>
        public void OpenSoulLobby()
        {
            if (busy || Current is SoulLobbyPage) return;
            var from = Current;
            while (stack.Count > 1) stack.Pop();
            var page = Page<SoulLobbyPage>();
            stack.Push((page, null));
            StartCoroutine(Transition(from, page, null));
        }

        // ------------------------------------------------------------------ navigation
        public T Page<T>() where T : MenuPage => (T)pages[typeof(T)];

        public void Open<T>() where T : MenuPage => Open(Page<T>());

        public void Open(MenuPage page)
        {
            if (busy) return;
            var from = Current;
            var returnTo = EventSystem.current.currentSelectedGameObject ? EventSystem.current.currentSelectedGameObject.GetComponent<Selectable>() : null;
            if (from != null) { stack.Pop(); stack.Push((from, returnTo)); } // remember where to land on Back
            stack.Push((page, null));
            StartCoroutine(Transition(from, page, null));
        }

        public void Back()
        {
            if (busy || stack.Count <= 1) return;
            var (leaving, _) = stack.Pop();
            var (target, returnTo) = stack.Peek();
            StartCoroutine(Transition(leaving, target, returnTo));
        }

        IEnumerator Transition(MenuPage from, MenuPage to, Selectable select)
        {
            busy = true;
            SetShot(to.Shot);
            if (from) yield return from.Hide();
            to.Show(select);
            busy = false;
        }

        // ------------------------------------------------------------------ leaving the menu
        public void StartGame(SaveData save)
        {
            if (busy) return;
            if (!CanManageWorlds) { ShowStatus("Only the party leader can start a world."); return; }
            if (!lobby.PartyReady) { ShowStatus("Waiting for everyone to ready up."); return; }
            if (save.Unplayable != null) { ShowStatus(save.Unplayable); return; }
            if (!Application.CanStreamedLevelBeLoaded(SceneOf(save))) { ShowStatus($"World saved. Gameplay scene '{SceneOf(save)}' is not configured."); return; }
            if (save.IsProcedural && !save.IsPlanet && string.IsNullOrEmpty(save.land)) save.land = Procedural.ProceduralWorld.LandOf(WorldGen.WorldGenerator.Make(SaveSystem.SeedToInt(save.seed), save.world)); // guests compare theirs with it
            if (!lobby.PrepareWorld(save, out var error)) { ShowStatus(error); return; }
            save.lastPlayedTicks = System.DateTime.UtcNow.Ticks;
            foreach (var member in lobby.Members) save.Remember(member.id, member.username, member.character, member.appearance);
            save.character = lobby.Local.character; save.appearance = lobby.Local.appearance;
            save.Dress(); // newcomers and a changed character get the starting clothes they have not had
            try { SaveSystem.Write(save); }
            catch (System.Exception e) { ShowStatus("Could not write world: " + e.Message); return; }
            SaveSystem.Current = save;
            StartCoroutine(LeaveAndLoad());
        }

        public bool Busy => busy;

        /// <summary>A guest follows the host into <see cref="SaveSystem.Current"/>.</summary>
        public void EnterWorld() { StopAllCoroutines(); StartCoroutine(LeaveAndLoad()); }

        IEnumerator LeaveAndLoad()
        {
            busy = true;
            GameSettings.Save();
            blackout.blocksRaycasts = true;
            var entering = SaveSystem.Current; var land = entering != null && entering.IsProcedural && !entering.IsPlanet && entering.Unplayable == null ? Procedural.ProceduralWorld.Prepare(entering) : null; // while the screen fades
            var planet = entering != null && entering.Unplayable == null && PlanetAlone(entering) ? Planet.PlanetScene.Prepare(entering) : null;
            if (ambience) StartCoroutine(ambience.FadeOut(1.6f));
            for (float t = 0; t < 1; t += Time.unscaledDeltaTime / 1.6f) { blackout.alpha = t; yield return null; }
            blackout.alpha = 1;
            string problem = entering?.Unplayable;
            if (land != null)
            {
                while (!land.IsCompleted) yield return null;
                if (land.IsFaulted) { Debug.LogException(land.Exception); problem = "This world could not be made."; }
                else if (entering.land != Procedural.ProceduralWorld.LandOf(land.Result.Ground.Plan)) problem = "This world's land comes out differently on this computer, so it cannot be entered.";
            }
            if (planet != null)
            {
                while (!planet.IsCompleted) yield return null;
                if (planet.IsFaulted) { Debug.LogException(planet.Exception); problem = "This world could not be made."; }
                else if (!string.IsNullOrEmpty(entering.land) && entering.land != Planet.PlanetScene.LandOf(planet.Result)) problem = "This world's land comes out differently on this computer, so it cannot be entered.";
            }
            if (problem != null)
            {
                Procedural.ProceduralWorld.Forget(); lobby.Leave();
                SaveSystem.Current = null; ShowStatus(problem); SceneManager.LoadScene(0); yield break;
            }
            string scene = SceneOf(SaveSystem.Current);
            if (Application.CanStreamedLevelBeLoaded(scene))
            {
                var loading = SceneManager.LoadSceneAsync(scene);
                while (!loading.isDone) yield return null;
                yield break;
            }
            Debug.LogWarning($"[Primal] World '{SaveSystem.Current.worldName}' saved, but scene '{scene}' is not in Build Settings yet.");
            ShowStatus($"World saved. Add a scene named “{scene}” to Build Settings to enter it.");
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex >= 0 ? SceneManager.GetActiveScene().buildIndex : 0);
        }

        public void Quit()
        {
            if (busy) return;
            StartCoroutine(QuitRoutine());
        }

        IEnumerator QuitRoutine()
        {
            busy = true;
            GameSettings.Save();
            blackout.blocksRaycasts = true;
            if (ambience) StartCoroutine(ambience.FadeOut(1.1f));
            for (float t = 0; t < 1; t += Time.unscaledDeltaTime / 1.1f) { blackout.alpha = t; yield return null; }
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        static string pendingStatus;

        /// <summary>Small transient line in the lower-left. Survives a scene reload.</summary>
        public void ShowStatus(string message)
        {
            pendingStatus = message;
            if (status) { if (statusRoutine != null) StopCoroutine(statusRoutine); statusRoutine = StartCoroutine(StatusRoutine()); }
        }

        IEnumerator StatusRoutine()
        {
            status.text = pendingStatus;
            pendingStatus = null;
            for (float t = 0; t < 1; t += Time.unscaledDeltaTime / 0.4f) { status.color = new Color(Theme.Amber.r, Theme.Amber.g, Theme.Amber.b, t); yield return null; }
            yield return new WaitForSecondsRealtime(5f);
            for (float t = 1; t > 0; t -= Time.unscaledDeltaTime / 1f) { status.color = new Color(Theme.Amber.r, Theme.Amber.g, Theme.Amber.b, t); yield return null; }
            status.text = "";
        }

        // ------------------------------------------------------------------ construction
        void Add<T>() where T : MenuPage
        {
            var saved = Canvas.Find(typeof(T).Name); // a page saved in the scene is adopted, not rebuilt
            var r = saved ? (RectTransform)saved : UIFactory.Stretch(Canvas, typeof(T).Name);
            var p = r.GetComponent<T>(); if (!p) p = r.gameObject.AddComponent<T>();
            pages[typeof(T)] = p;
            p.Init(this);
        }

        static void EnsureEventSystem()
        {
            if (EventSystem.current) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        /// <summary>Uses the canvas saved in the scene (see PrimalMenuSceneBuilder): the chrome and the main menu page are scene objects.</summary>
        void AdoptCanvas(RectTransform saved)
        {
            Canvas = saved; scaler = saved.GetComponent<CanvasScaler>();
            var label = saved.Find("Status"); if (label) { status = label.GetComponent<Text>(); status.color = Color.clear; }
            blackout = saved.Find("Blackout").GetComponent<CanvasGroup>();
            blackout.alpha = 1; blackout.blocksRaycasts = true; // saved clear so the scene is readable in the editor; the menu opens on black
            blackout.transform.SetAsLastSibling();
            if (pendingStatus != null) StartCoroutine(StatusRoutine());
        }

        /// <summary>Editor only: builds the canvas and the main menu page so they can be saved in the scene (they are adopted at runtime).</summary>
        public void BakeUi()
        {
            Theme.InitFonts(serifFont, sansFont);
            BuildCanvas(); Add<MainMenuPage>();
            ApplyUiScale(); // so the editor shows the layout at the real reference resolution
            blackout.alpha = 0; blackout.blocksRaycasts = false;
            var page = pages[typeof(MainMenuPage)];
            page.gameObject.SetActive(true);
            var group = page.GetComponent<CanvasGroup>(); group.alpha = 1; group.interactable = group.blocksRaycasts = true;
            foreach (var g in page.GetComponentsInChildren<CanvasGroup>()) g.alpha = 1;
        }

        void BuildCanvas()
        {
            var saved = transform.Find("Menu Canvas");
            if (saved) { AdoptCanvas((RectTransform)saved); return; }
            var go = new GameObject("Menu Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = false;
            scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = .5f;
            Canvas = (RectTransform)go.transform;

            // readability: dark falloff behind the column, plus soft top/bottom vignettes
            var side = UIFactory.Image(Canvas, "Left Gradient", Color.black, UIFactory.Gradient(true, new AnimationCurve(
                new Keyframe(0, 0.72f), new Keyframe(0.4f, 0.5f), new Keyframe(0.75f, 0.14f, -1.1f, -1.1f), new Keyframe(1, 0))));
            side.color = new Color(.035f, .025f, .02f);
            var sr = side.rectTransform; sr.anchorMin = new Vector2(0, 0); sr.anchorMax = new Vector2(0, 1); sr.pivot = new Vector2(0, 0.5f);
            sr.sizeDelta = new Vector2(820, 0); sr.anchoredPosition = Vector2.zero;
            var bottom = UIFactory.Image(Canvas, "Bottom Vignette", Color.black, UIFactory.Gradient(false, AnimationCurve.EaseInOut(0, 0.65f, 1, 0)));
            var br = bottom.rectTransform; br.anchorMin = new Vector2(0, 0); br.anchorMax = new Vector2(1, 0); br.pivot = new Vector2(0.5f, 0);
            br.sizeDelta = new Vector2(0, 260);
            var top = UIFactory.Image(Canvas, "Top Vignette", Color.black, UIFactory.Gradient(false, AnimationCurve.EaseInOut(0, 0, 1, 0.45f)));
            var tr = top.rectTransform; tr.anchorMin = new Vector2(0, 1); tr.anchorMax = new Vector2(1, 1); tr.pivot = new Vector2(0.5f, 1);
            tr.sizeDelta = new Vector2(0, 200);

            var version = UIFactory.Label(Canvas, versionLabel.ToUpperInvariant(), Theme.Sans, 12, new Color(Theme.Text.r, Theme.Text.g, Theme.Text.b, .5f), TextAnchor.MiddleLeft, 1.6f);
            version.name = "Version"; var vr = version.rectTransform; vr.anchorMin = vr.anchorMax = vr.pivot = Vector2.zero; vr.anchoredPosition = new Vector2(Margin, 48); vr.sizeDelta = new Vector2(600, 22);

            status = UIFactory.Label(Canvas, "", Theme.Sans, 15, Theme.Amber, TextAnchor.LowerLeft);
            status.name = "Status"; var str = status.rectTransform; str.anchorMin = str.anchorMax = str.pivot = Vector2.zero; str.anchoredPosition = new Vector2(Margin, 84); str.sizeDelta = new Vector2(900, 22);
            status.color = Color.clear;

            var hr = UIFactory.KeyHints(Canvas, ("ENTER", "Select"), ("ESC", "Back"));
            hr.anchorMin = hr.anchorMax = hr.pivot = new Vector2(1, 0); hr.anchoredPosition = new Vector2(-72, 48);

            var black = UIFactory.Image(Canvas, "Blackout", Color.black);
            var bl = black.rectTransform; bl.anchorMin = Vector2.zero; bl.anchorMax = Vector2.one; bl.offsetMin = bl.offsetMax = Vector2.zero;
            black.raycastTarget = true;
            blackout = black.gameObject.AddComponent<CanvasGroup>();
            blackout.alpha = 1;
            black.transform.SetAsLastSibling();

            if (pendingStatus != null) StartCoroutine(StatusRoutine());
        }

        void LateUpdate()
        {
            // pages are created after the overlays; keep the blackout on top
            if (blackout && blackout.transform.GetSiblingIndex() != Canvas.childCount - 1) blackout.transform.SetAsLastSibling();
        }

        void ApplyUiScale()
        {
            if (scaler) scaler.referenceResolution = new Vector2(1920, 1080) / Mathf.Clamp(GameSettings.Data.uiScale, 0.75f, 1.5f);
        }
    }
}

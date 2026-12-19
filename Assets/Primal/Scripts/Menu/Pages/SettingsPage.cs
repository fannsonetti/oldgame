using System;
using System.Collections.Generic;
using System.Linq;
using Primal.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal
{
    /// <summary>
    /// Tabbed settings in the title screen's cinematic style: centred heading and tabs, a scrolling list in a
    /// fixed-width column, and Reset / Back in a stationary footer. Every change applies immediately and is written to disk when the page closes.
    /// </summary>
    public class SettingsPage : MenuPage
    {
        static readonly string[] TabNames = { "Graphics", "Audio", "Controls", "Gameplay", "Display" };
        const float TabWidth = 190, ViewTop = 250, ViewBottom = 150, FooterY = 70;

        readonly List<MenuTextAction> tabs = new List<MenuTextAction>();
        readonly List<Selectable> rows = new List<Selectable>();
        Transform body;           // the scrolling column inside the viewport
        ScrollRect scroll;
        MenuTextAction reset, back;
        int current;

        // key rebinding
        KeyBinding listening;
        Text listeningText;
        float listenStart;
        readonly Dictionary<KeyBinding, Text> bindingTexts = new Dictionary<KeyBinding, Text>();

        int cancelFrame = -1;
        // Esc that cancels a rebind must not also close the page in the same frame
        public override bool CanGoBack => listening == null && Time.frameCount != cancelFrame;

        static GameSettingsData D => GameSettings.Data;
        static void Changed(bool display = false) => GameSettings.NotifyChanged(display);

        protected override void Build()
        {
            // no menu means the page is hosted by the pause menu: a darkened gameplay background instead of black
            Backdrop(inGame: menu == null);
            Heading("Settings");

            var tabRow = UIFactory.Rect(root, "Tabs", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -200), new Vector2(TabWidth * TabNames.Length, 40));
            var h = tabRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.childAlignment = TextAnchor.MiddleCenter; h.childControlWidth = false; h.childControlHeight = false;
            for (int i = 0; i < TabNames.Length; i++)
            {
                int k = i;
                var tab = MenuTextAction.Create(tabRow, TabNames[i], Theme.Navigation, 22, 3f, new Vector2(TabWidth, 40), () => SwitchTab(k));
                tab.gameObject.AddComponent<SelectCallback>().Selected = () => SwitchTab(k);
                tabs.Add(tab);
            }

            // scrolling list: the viewport masks it between the tabs and the footer
            var view = UIFactory.Stretch(root, "Viewport");
            view.offsetMin = new Vector2(0, ViewBottom); view.offsetMax = new Vector2(0, -ViewTop);
            view.gameObject.AddComponent<Image>().color = Color.clear; // a raycast target so the wheel reaches the list
            view.gameObject.AddComponent<RectMask2D>();
            scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = view; scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped;
            var column = UIFactory.Rect(view, "Body", new Vector2(.5f, 1), new Vector2(.5f, 1), Vector2.zero, new Vector2(UIFactory.ColumnWidth, 10));
            var v = column.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = 2; v.childControlHeight = true; v.childControlWidth = false; v.childForceExpandHeight = false; v.childForceExpandWidth = false;
            column.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            body = column.transform;
            scroll.content = column;

            // stationary footer: Reset bottom-left, Back bottom-right, both aligned to the content column's edges
            reset = MenuTextAction.Create(root, "Reset to defaults", Theme.Sans, 18, 3f, new Vector2(220, 40), ResetDefaults);
            Footer(reset.GetComponent<RectTransform>(), -UIFactory.ColumnWidth / 2 + 110);
            back = MenuTextAction.Create(root, "Back", Theme.Sans, 18, 3f, new Vector2(220, 40), Back);
            back.backSound = true;
            Footer(back.GetComponent<RectTransform>(), UIFactory.ColumnWidth / 2 - 110);
            Stagger(reset); Stagger(back);

            BuildTab(0);
        }

        protected override void OnShown() => BuildTab(current);
        protected override void OnHidden() { CancelListen(); GameSettings.Save(); }
        protected override Selectable FirstSelection() => tabs[current];

        void SwitchTab(int i)
        {
            if (i == current && rows.Count > 0) return;
            UIAudio.Hover();
            BuildTab(i);
        }

        void BuildTab(int i)
        {
            CancelListen();
            current = i;
            foreach (Transform c in body) Destroy(c.gameObject);
            rows.Clear(); bindingTexts.Clear();
            for (int t = 0; t < tabs.Count; t++) tabs[t].chosen = t == i;

            switch (i)
            {
                case 0: Graphics(); break;
                case 1: Audio(); break;
                case 2: Controls(); break;
                case 3: Gameplay(); break;
                case 4: Display(); break;
            }
            UIFactory.Spacer(body, 24);
            Wire();
            scroll.StopMovement();
            ((RectTransform)body).anchoredPosition = Vector2.zero; // a new tab starts at its top
        }

        T Add<T>(T s) where T : Selectable
        {
            rows.Add(s);
            var visual = s.GetComponent<RowVisual>();
            if (visual)
            {
                visual.cinematic = true; visual.shift = 0; visual.restColor = Theme.Muted;
                if (visual.bar) // underline sits just below the label
                {
                    var br = visual.bar.rectTransform;
                    br.anchorMin = br.anchorMax = br.pivot = Vector2.zero;
                    br.anchoredPosition = new Vector2(UIFactory.Inset, ((RectTransform)s.transform).sizeDelta.y / 2 - 13);
                }
            }
            if (s is MenuSlider slider && slider.track) slider.track.GetComponent<Image>().color = new Color(Theme.Muted.r, Theme.Muted.g, Theme.Muted.b, .3f);
            return s;
        }

        /// <summary>Tabs chain left and right; the list chains up and down; the footer sits under the list.</summary>
        void Wire()
        {
            navOrder.Clear();
            navOrder.Add(tabs[current]);
            navOrder.AddRange(rows);
            navOrder.Add(reset);
            navOrder.Add(back);
            RefreshNav();

            Selectable firstRow = rows.FirstOrDefault(r => r && r.IsInteractable());
            for (int t = 0; t < tabs.Count; t++)
            {
                var n = tabs[t].navigation;
                n.mode = Navigation.Mode.Explicit;
                n.selectOnLeft = tabs[(t + tabs.Count - 1) % tabs.Count];
                n.selectOnRight = tabs[(t + 1) % tabs.Count];
                n.selectOnDown = firstRow ? firstRow : reset;
                n.selectOnUp = null;
                tabs[t].navigation = n;
            }
            var rn = reset.navigation; rn.selectOnRight = back; reset.navigation = rn;
            var bn = back.navigation; bn.selectOnLeft = reset; back.navigation = bn;
        }

        void ResetDefaults()
        {
            GameSettings.ResetToDefaults();
            BuildTab(current);
            Nav.Select(reset.gameObject);
        }

        /// <summary>Keeps the selected row inside the viewport while the keyboard or a controller moves through the list.</summary>
        void KeepSelectedVisible()
        {
            var sel = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            if (!sel || !scroll || !sel.transform.IsChildOf(body)) return;
            var view = scroll.viewport;
            var b = RectTransformUtility.CalculateRelativeRectTransformBounds(view, (RectTransform)sel.transform);
            float dy = 0;
            if (b.max.y > view.rect.yMax) dy = view.rect.yMax - b.max.y;
            else if (b.min.y < view.rect.yMin) dy = view.rect.yMin - b.min.y;
            if (Mathf.Approximately(dy, 0)) return;
            var c = (RectTransform)body;
            float max = Mathf.Max(0, c.rect.height - view.rect.height);
            c.anchoredPosition = new Vector2(c.anchoredPosition.x, Mathf.Clamp(c.anchoredPosition.y + dy, 0, max));
        }

        // ------------------------------------------------------------------ chrome
        void Backdrop(bool inGame)
        {
            var bg = UIFactory.Image(root, "Backdrop", inGame ? new Color(0, 0, 0, .72f) : Color.black);
            UIFactory.StretchLabel(bg.rectTransform);
            bg.transform.SetAsFirstSibling();
        }

        void Heading(string text)
        {
            var t = UIFactory.Label(root, text.ToUpperInvariant(), Theme.Navigation, 64, Theme.Text, TextAnchor.MiddleCenter, 14);
            var r = t.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(.5f, 1); r.pivot = new Vector2(.5f, 1);
            r.anchoredPosition = new Vector2(0, -92); r.sizeDelta = new Vector2(1200, 90);
        }

        static void Footer(RectTransform r, float x)
        {
            r.anchorMin = r.anchorMax = new Vector2(.5f, 0); r.pivot = new Vector2(.5f, .5f);
            r.anchoredPosition = new Vector2(x, FooterY);
        }

        // ------------------------------------------------------------------ tabs
        void Graphics()
        {
            var q = QualitySettings.names;
            Add(UIFactory.Option(body, "Quality", q, D.quality >= 0 ? D.quality : QualitySettings.GetQualityLevel(), v => { D.quality = v; Changed(); }));
            Add(UIFactory.Option(body, "Internal Resolution", new[] { "240p", "360p", "480p", "Native" }, D.internalResolution, v => { D.internalResolution = v; Changed(); }));
            Add(UIFactory.Option(body, "Vertex Jitter", new[] { "Off", "Subtle", "Authentic" }, D.vertexJitter, v => { D.vertexJitter = v; Changed(); }));
            Add(UIFactory.Option(body, "Texture Warping", new[] { "Off", "Subtle", "Full" }, D.affineWarp, v => { D.affineWarp = v; Changed(); }));
            Add(UIFactory.Toggle(body, "Dithering", D.dithering, v => { D.dithering = v; Changed(); }));
            Add(UIFactory.Option(body, "Draw Distance", new[] { "Near", "Medium", "Far" }, D.drawDistance, v => { D.drawDistance = v; Changed(); }));
            Add(UIFactory.Option(body, "Atmosphere", new[] { "Low", "Medium", "High" }, D.atmosphere, v => { D.atmosphere = v; Changed(); }));
        }

        void Audio()
        {
            Add(UIFactory.Slider(body, "Master Volume", D.masterVolume, 0, 1, 0.05f, v => { D.masterVolume = v; Changed(); }));
            Add(UIFactory.Slider(body, "Music", D.musicVolume, 0, 1, 0.05f, v => { D.musicVolume = v; Changed(); }));
            Add(UIFactory.Slider(body, "Ambience", D.ambienceVolume, 0, 1, 0.05f, v => { D.ambienceVolume = v; Changed(); }));
            Add(UIFactory.Slider(body, "Effects", D.effectsVolume, 0, 1, 0.05f, v => { D.effectsVolume = v; Changed(); UIAudio.Select(); }));
            Add(UIFactory.Toggle(body, "Mute When Unfocused", D.muteInBackground, v => { D.muteInBackground = v; Changed(); }));
            // voice chat: no voice service exists in this build yet, so there is nothing to expose here
        }

        void Controls()
        {
            Add(UIFactory.Slider(body, "Mouse Sensitivity", D.mouseSensitivity, 0.2f, 3f, 0.1f, v => { D.mouseSensitivity = v; Changed(); }, v => v.ToString("0.0") + "×"));
            Add(UIFactory.Toggle(body, "Invert Look", D.invertY, v => { D.invertY = v; Changed(); }));
            // Menu Camera Motion is hidden: the title screen is static. The saved value is kept.
            UIFactory.Spacer(body, 10);
            foreach (var b in D.bindings) Binding(b);
        }

        void Gameplay()
        {
            Add(UIFactory.Toggle(body, "Console", D.console, v => { D.console = v; Changed(); }));
            Add(UIFactory.Slider(body, "Shown Lines", D.consoleLines, 0, GameSettingsData.MaxConsoleLines, 1, v => { D.consoleLines = Mathf.RoundToInt(v); Changed(); }, v => v.ToString("0")));
            Add(UIFactory.Toggle(body, "Damage Indicators", D.damageIndicators, v => { D.damageIndicators = v; Changed(); }));
            Add(UIFactory.Toggle(body, "Interaction Tooltips", D.interactionTooltips, v => { D.interactionTooltips = v; Changed(); }));
            Add(UIFactory.Option(body, "Autosave", new[] { "Off", "Every 5 min", "Every 10 min", "Every 15 min" }, D.autosave, v => { D.autosave = v; Changed(); }));
            Add(UIFactory.Slider(body, "Field of View", D.fieldOfView, 50, 100, 1, v => { D.fieldOfView = v; Changed(); }, v => v.ToString("0") + "°"));
            Add(UIFactory.Option(body, "View", new[] { "Third Person", "First Person" }, D.firstPerson ? 1 : 0, v => { D.firstPerson = v == 1; Changed(); }));
            Add(UIFactory.Slider(body, "Camera Distance", D.cameraDistance, 1.2f, 5f, 0.1f, v => { D.cameraDistance = v; Changed(); }, v => v.ToString("0.0") + " m"));
            Add(UIFactory.Slider(body, "Camera Shoulder Offset", D.cameraShoulderOffset, 0, 1f, 0.05f, v => { D.cameraShoulderOffset = v; Changed(); }, v => v.ToString("0.00") + " m"));
            Add(UIFactory.Slider(body, "Camera Smoothing", D.cameraSmoothing, 0, 1f, 0.1f, v => { D.cameraSmoothing = v; Changed(); }, v => v <= 0 ? "Off" : v.ToString("0%")));
            Add(UIFactory.Toggle(body, "Camera Shake", D.cameraShake, v => { D.cameraShake = v; Changed(); }));
            Add(UIFactory.Toggle(body, "Subtitles", D.subtitles, v => { D.subtitles = v; Changed(); }));
            Add(UIFactory.Toggle(body, "Tutorial Hints", D.hints, v => { D.hints = v; Changed(); }));
        }

        void Display()
        {
            Add(UIFactory.Option(body, "Window Mode", new[] { "Fullscreen", "Borderless", "Windowed" }, D.windowMode, v => { D.windowMode = v; Changed(true); }));

            var res = Screen.resolutions.Select(r => (r.width, r.height)).Distinct().OrderBy(r => r.width * 10000 + r.height).ToList();
            if (res.Count == 0) res.Add((Screen.width, Screen.height));
            int w = D.resolutionWidth > 0 ? D.resolutionWidth : Screen.currentResolution.width;
            int h = D.resolutionHeight > 0 ? D.resolutionHeight : Screen.currentResolution.height;
            int idx = Mathf.Max(0, res.FindIndex(r => r.width == w && r.height == h));
            if (res.FindIndex(r => r.width == w && r.height == h) < 0) idx = res.Count - 1;
            Add(UIFactory.Option(body, "Resolution", res.Select(r => $"{r.width} × {r.height}").ToArray(), idx, v =>
            {
                D.resolutionWidth = res[v].width; D.resolutionHeight = res[v].height; Changed(true);
            }));
            Add(UIFactory.Toggle(body, "V-Sync", D.vSync, v => { D.vSync = v; Changed(); }));
            Add(UIFactory.Option(body, "Frame Limit", GameSettings.FrameLimits.Select(f => f < 0 ? "Unlimited" : f.ToString()).ToArray(), D.frameLimit, v => { D.frameLimit = v; Changed(); }));
            Add(UIFactory.Slider(body, "Interface Scale", D.uiScale, 0.8f, 1.25f, 0.05f, v => { D.uiScale = v; Changed(); }));
            Add(UIFactory.Slider(body, "Brightness", D.brightness, 0.7f, 1.3f, 0.05f, v => { D.brightness = v; Changed(); }));
        }

        // ------------------------------------------------------------------ key bindings
        void Binding(KeyBinding b)
        {
            var btn = Add(UIFactory.Button(body, b.action, null, UIFactory.ColumnWidth, 15f, 34f));
            var vis = btn.GetComponent<RowVisual>();
            var key = UIFactory.Label(btn.transform, KeyName(b.key), Theme.Sans, 16, Theme.Text, TextAnchor.MiddleCenter, 1.5f);
            var kr = key.rectTransform; kr.anchorMin = kr.anchorMax = kr.pivot = new Vector2(0, 0.5f);
            kr.anchoredPosition = new Vector2(UIFactory.ValueX + 24, 0); kr.sizeDelta = new Vector2(UIFactory.ValueW - 48, 30);
            vis.accents.Add(key);
            bindingTexts[b] = key;
            btn.Clicked += () => { listening = b; listeningText = key; key.text = "PRESS A KEY"; listenStart = Time.unscaledTime; };
        }

        void Update()
        {
            KeepSelectedVisible();
            if (listening == null || Time.unscaledTime - listenStart < 0.15f || !Input.anyKeyDown) return;
            if (Input.GetKeyDown(KeyCode.Escape)) { CancelListen(); cancelFrame = Time.frameCount; return; }
            foreach (KeyCode k in Enum.GetValues(typeof(KeyCode)))
            {
                if (k == KeyCode.Mouse0 || k == KeyCode.None || !Input.GetKeyDown(k)) continue;
                var clash = D.bindings.FirstOrDefault(x => x != listening && x.key == k);
                if (clash != null) { clash.key = listening.key; if (bindingTexts.TryGetValue(clash, out var ct)) ct.text = KeyName(clash.key); }
                listening.key = k;
                listeningText.text = KeyName(k);
                listening = null;
                UIAudio.Select();
                Changed();
                return;
            }
        }

        void CancelListen()
        {
            if (listening != null && listeningText) listeningText.text = KeyName(listening.key);
            listening = null;
        }

        public static string KeyName(KeyCode k)
        {
            var s = k.ToString();
            if (s.StartsWith("Alpha")) s = s.Substring(5);
            if (s.StartsWith("Left") && s.Length > 4) s = "L " + s.Substring(4);
            if (s.StartsWith("Right") && s.Length > 5) s = "R " + s.Substring(5);
            return s.ToUpperInvariant();
        }
    }

    /// <summary>Fires when its selectable gains selection (keyboard or hover).</summary>
    public class SelectCallback : MonoBehaviour, UnityEngine.EventSystems.ISelectHandler
    {
        public Action Selected;
        public void OnSelect(UnityEngine.EventSystems.BaseEventData e) => Selected?.Invoke();
    }
}

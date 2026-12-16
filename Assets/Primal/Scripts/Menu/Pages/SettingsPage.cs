using System;
using System.Collections.Generic;
using System.Linq;
using Primal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Primal
{
    /// <summary>Tabbed settings. Every change applies immediately and is written to disk when the page closes.</summary>
    public class SettingsPage : MenuPage
    {
        static readonly string[] TabNames = { "Graphics", "Audio", "Controls", "Gameplay", "Display" };

        readonly List<MenuButton> tabs = new List<MenuButton>();
        readonly List<RowVisual> tabVisuals = new List<RowVisual>();
        readonly List<Selectable> rows = new List<Selectable>();
        Transform body;
        MenuButton reset, back;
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
            Header("Settings");
            var tabRow = UIFactory.Rect(root, "Tabs", new Vector2(0, 1), new Vector2(0, 1), new Vector2(MenuController.Margin, -196), new Vector2(UIFactory.ColumnWidth, 40));
            var h = tabRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 28; h.childControlWidth = true; h.childForceExpandWidth = false; h.childControlHeight = true;
            for (int i = 0; i < TabNames.Length; i++)
            {
                int k = i;
                var tab = UIFactory.Tab(tabRow, TabNames[i], () => SwitchTab(k), out var vis);
                tab.gameObject.AddComponent<SelectCallback>().Selected = () => SwitchTab(k);
                tabs.Add(tab); tabVisuals.Add(vis);
            }
            body = UIFactory.Column(root, "Body", new Vector2(MenuController.Margin - UIFactory.Inset, -256), UIFactory.ColumnWidth, 2).transform;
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
            for (int t = 0; t < tabVisuals.Count; t++) tabVisuals[t].active = t == i;

            switch (i)
            {
                case 0: Graphics(); break;
                case 1: Audio(); break;
                case 2: Controls(); break;
                case 3: Gameplay(); break;
                case 4: Display(); break;
            }
            UIFactory.Spacer(body, 22);
            reset = Add(UIFactory.Button(body, "Reset to defaults", ResetDefaults, 260, 17f, 40f));
            reset.GetComponent<RowVisual>().restColor = Theme.Muted;
            back = Add(UIFactory.BackButton(body, Back));
            back.backSound = true;
            Wire();
        }

        T Add<T>(T s) where T : Selectable { rows.Add(s); return s; }

        void Wire()
        {
            navOrder.Clear();
            navOrder.Add(tabs[current]);
            navOrder.AddRange(rows);
            RefreshNav();
            for (int t = 0; t < tabs.Count; t++)
            {
                var n = tabs[t].navigation;
                n.selectOnLeft = tabs[(t + tabs.Count - 1) % tabs.Count];
                n.selectOnRight = tabs[(t + 1) % tabs.Count];
                n.selectOnDown = rows.FirstOrDefault(r => r.IsInteractable());
                n.selectOnUp = back;
                tabs[t].navigation = n;
            }
            var first = rows.FirstOrDefault(r => r.IsInteractable());
            if (first) { var n = first.navigation; n.selectOnUp = tabs[current]; first.navigation = n; }
            if (back) { var n = back.navigation; n.selectOnDown = tabs[current]; back.navigation = n; }
        }

        void ResetDefaults()
        {
            GameSettings.ResetToDefaults();
            BuildTab(current);
            Nav.Select(reset.gameObject);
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
        }

        void Controls()
        {
            Add(UIFactory.Slider(body, "Mouse Sensitivity", D.mouseSensitivity, 0.2f, 3f, 0.1f, v => { D.mouseSensitivity = v; Changed(); }, v => v.ToString("0.0") + "×"));
            Add(UIFactory.Toggle(body, "Invert Look", D.invertY, v => { D.invertY = v; Changed(); }));
            Add(UIFactory.Toggle(body, "Menu Camera Motion", D.menuParallax, v => { D.menuParallax = v; Changed(); }));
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
            var vis = btn.GetComponent<RowVisual>(); vis.restColor = Theme.Muted;
            var key = UIFactory.Label(btn.transform, KeyName(b.key), Theme.Sans, 16, Theme.Text, TextAnchor.MiddleCenter, 1.5f);
            var kr = key.rectTransform; kr.anchorMin = kr.anchorMax = kr.pivot = new Vector2(0, 0.5f);
            kr.anchoredPosition = new Vector2(UIFactory.ValueX + 24, 0); kr.sizeDelta = new Vector2(UIFactory.ValueW - 48, 30);
            vis.accents.Add(key);
            bindingTexts[b] = key;
            btn.Clicked += () => { listening = b; listeningText = key; key.text = "PRESS A KEY"; listenStart = Time.unscaledTime; };
        }

        void Update()
        {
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

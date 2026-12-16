using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Primal
{
    [Serializable]
    public class KeyBinding
    {
        public string action;
        public KeyCode key;
        public KeyBinding(string action, KeyCode key) { this.action = action; this.key = key; }
    }

    /// <summary>Everything the Settings page edits. Serialized to settings.json.</summary>
    [Serializable]
    public class GameSettingsData
    {
        // Graphics
        public int quality = -1;            // -1 = keep project default
        public int internalResolution = 1;  // index into PS1Renderer.Heights (240/360/480/native)
        public int vertexJitter = 1;        // off / subtle / authentic
        public int affineWarp = 1;          // off / subtle / full
        public bool dithering = true;
        public int drawDistance = 1;        // near / medium / far (fog density)
        public int atmosphere = 1;          // low / medium / high: cloud tracing, sun rays, rain and snow density (never the weather itself)

        // Audio (0..1)
        public float masterVolume = 0.9f, musicVolume = 0.55f, ambienceVolume = 0.8f, effectsVolume = 0.8f;
        public bool muteInBackground = true;

        // Controls
        public float mouseSensitivity = 1f;
        public bool invertY;
        public bool menuParallax = true;
        public List<KeyBinding> bindings = DefaultBindings();

        // Gameplay
        public int difficulty = 1;          // story / survivor / primal
        public bool console;                // developer console, opened with ` or /
        public int consoleLines = 6;        // log lines the console shows
        public const int MaxConsoleLines = 28;
        public bool damageIndicators = true, interactionTooltips = true;
        public int autosave = 2;            // off / 5 / 10 / 15 min
        public float fieldOfView = 70f;
        public float cameraDistance = 1.9f; // metres from the player's shoulder to the camera
        public float cameraSmoothing = 0.2f; // third person: how softly the view follows the mouse, 0 = at once
        public bool firstPerson;            // the view last chosen with Change View
        public float cameraShoulderOffset = 0.6f; // metres the camera pivot sits right of the player (character shifts left on screen)
        public bool cameraShake = true, subtitles = true, hints = true;

        // Display
        public int windowMode = 0;          // fullscreen / borderless / windowed
        public int resolutionWidth, resolutionHeight; // 0 = current
        public bool vSync = true;
        public int frameLimit = 1;          // 30 / 60 / 120 / 144 / unlimited
        public float uiScale = 1f;
        public float brightness = 1f;

        public static List<KeyBinding> DefaultBindings() => new List<KeyBinding>
        {
            new KeyBinding("Move Forward", KeyCode.W), new KeyBinding("Move Back", KeyCode.S),
            new KeyBinding("Move Left", KeyCode.A), new KeyBinding("Move Right", KeyCode.D),
            new KeyBinding("Sprint", KeyCode.LeftShift), new KeyBinding("Crouch", KeyCode.LeftControl),
            new KeyBinding("Jump", KeyCode.Space), new KeyBinding("Interact", KeyCode.E),
            new KeyBinding("Inventory", KeyCode.Tab), new KeyBinding("Crafting", KeyCode.C),
            new KeyBinding("Empty Hands", KeyCode.Z), new KeyBinding("Drop Item", KeyCode.Q),
            new KeyBinding("Knowledge", KeyCode.K), new KeyBinding("Change View", KeyCode.V),
        };
    }

    /// <summary>Loads, applies and persists <see cref="GameSettingsData"/>. Listeners re-read on <see cref="Changed"/>.</summary>
    public static class GameSettings
    {
        public static readonly int[] FrameLimits = { 30, 60, 120, 144, -1 };
        static GameSettingsData data;
        static bool dirty;

        public static event Action Changed;
        public static string FilePath => Path.Combine(Application.persistentDataPath, "settings.json");

        public static GameSettingsData Data
        {
            get { if (data == null) Load(); return data; }
        }

        public static void Load()
        {
            data = null;
            try
            {
                if (File.Exists(FilePath)) data = JsonUtility.FromJson<GameSettingsData>(File.ReadAllText(FilePath));
            }
            catch (Exception e) { Debug.LogWarning($"[Primal] Settings unreadable, using defaults: {e.Message}"); }
            data ??= new GameSettingsData();
            if (data.bindings == null || data.bindings.Count == 0) data.bindings = GameSettingsData.DefaultBindings();
            if (!data.bindings.Exists(b => b.action == "Empty Hands")) data.bindings.Add(new KeyBinding("Empty Hands", KeyCode.Z));
            if (!data.bindings.Exists(b => b.action == "Drop Item")) data.bindings.Add(new KeyBinding("Drop Item", KeyCode.Q));
            if (!data.bindings.Exists(b => b.action == "Knowledge")) data.bindings.Add(new KeyBinding("Knowledge", KeyCode.K));
            if (!data.bindings.Exists(b => b.action == "Change View")) data.bindings.Add(new KeyBinding("Change View", KeyCode.V));
        }

        /// <summary>Call after editing Data. Applies immediately; disk write happens on Save().</summary>
        public static void NotifyChanged(bool applyDisplay = false)
        {
            dirty = true;
            ApplyEngine(applyDisplay);
            Changed?.Invoke();
        }

        public static void Save()
        {
            if (!dirty && File.Exists(FilePath)) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, JsonUtility.ToJson(Data, true));
                dirty = false;
            }
            catch (Exception e) { Debug.LogError($"[Primal] Could not save settings: {e.Message}"); }
        }

        public static void ResetToDefaults()
        {
            data = new GameSettingsData();
            NotifyChanged(true);
        }

        /// <summary>Engine-level settings (audio listener, quality, frame rate, window).</summary>
        public static void ApplyEngine(bool applyDisplay)
        {
            var d = Data;
            AudioListener.volume = d.masterVolume;
            if (d.quality >= 0 && d.quality < QualitySettings.names.Length && QualitySettings.GetQualityLevel() != d.quality)
                QualitySettings.SetQualityLevel(d.quality, true);
            // only trees have LODs: keep their switches far enough not to show on Very Low (.3) and bounded on Ultra (2)
            QualitySettings.lodBias = Mathf.Clamp(QualitySettings.lodBias, .8f, 1.5f);
            QualitySettings.vSyncCount = d.vSync ? 1 : 0;
            Application.targetFrameRate = FrameLimits[Mathf.Clamp(d.frameLimit, 0, FrameLimits.Length - 1)];

            if (!applyDisplay) return;
            var mode = d.windowMode == 0 ? FullScreenMode.ExclusiveFullScreen
                     : d.windowMode == 1 ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            int w = d.resolutionWidth > 0 ? d.resolutionWidth : Screen.currentResolution.width;
            int h = d.resolutionHeight > 0 ? d.resolutionHeight : Screen.currentResolution.height;
            if (!Application.isEditor) Screen.SetResolution(w, h, mode);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            Load();
            ApplyEngine(false);
            Application.focusChanged += focused =>
            {
                if (Data.muteInBackground) AudioListener.pause = !focused;
            };
            Application.quitting += Save;
        }
    }
}

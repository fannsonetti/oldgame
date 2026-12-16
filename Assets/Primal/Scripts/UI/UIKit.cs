using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal.UI
{
    public static class Theme
    {
        public static readonly Color Text = new Color32(240, 234, 220, 255);     // warm off-white
        public static readonly Color Muted = new Color32(185, 194, 191, 255);
        public static readonly Color Dim = new Color32(160, 173, 170, 255);
        public static readonly Color Disabled = new Color32(232, 224, 208, 70);
        public static readonly Color Amber = new Color32(226, 170, 83, 255);
        public static readonly Color Line = new Color32(226, 170, 83, 65);
        public static readonly Color Shade = new Color32(17, 25, 28, 255);

        public static readonly Color Panel = new Color32(24, 18, 14, 235);
        public static readonly Color Control = new Color32(34, 25, 18, 235);
        public static readonly Color Ember = new Color32(178, 74, 22, 255);         // muted burnt orange
        public static readonly Color Charcoal = new Color(.07f, .07f, .065f, .55f); // translucent HUD fill
        public static Font Serif, Sans, Display, Navigation;

        public static void InitFonts(Font serifOverride, Font sansOverride)
        {
            var fallback = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            // Bundled OFL fonts keep the menu consistent across machines.
            Display = Resources.Load<Font>("Fonts/BarlowCondensed-SemiBold");
            if (!Display) Display = fallback;
            Serif = serifOverride ? serifOverride : Display;
            Navigation = Resources.Load<Font>("Fonts/Spectral-Medium");
            Sans = sansOverride ? sansOverride : Resources.Load<Font>("Fonts/Barlow-Regular");
            if (!Sans) Sans = OsFont(fallback, "Segoe UI", "Arial");
        }

        static Font OsFont(Font fallback, params string[] names)
        {
            var installed = new HashSet<string>(Font.GetOSInstalledFontNames());
            foreach (var n in names)
                if (installed.Contains(n)) return Font.CreateDynamicFontFromOSFont(n, 32);
            return fallback;
        }
    }

    /// <summary>Selection helpers shared by all widgets.</summary>
    public static class Nav
    {
        public static bool SuppressSound;

        public static void Select(GameObject go)
        {
            if (!EventSystem.current) return;
            SuppressSound = true;
            EventSystem.current.SetSelectedGameObject(null);
            EventSystem.current.SetSelectedGameObject(go);
            SuppressSound = false;
        }

        /// <summary>Explicit up/down chain over interactable items; left/right stay free for value widgets.</summary>
        public static void Vertical(IList<Selectable> items, bool wrap = true)
        {
            var live = new List<Selectable>();
            foreach (var s in items) if (s && s.gameObject.activeInHierarchy && s.IsInteractable()) live.Add(s);
            for (int i = 0; i < live.Count; i++)
            {
                var n = new Navigation { mode = Navigation.Mode.Explicit };
                n.selectOnUp = i > 0 ? live[i - 1] : wrap ? live[live.Count - 1] : null;
                n.selectOnDown = i < live.Count - 1 ? live[i + 1] : wrap ? live[0] : null;
                live[i].navigation = n;
            }
        }
    }

    /// <summary>Builds the menu's widgets in code so every page shares one look.</summary>
    public static class UIFactory
    {
        public const float RowHeight = 46f, LabelSize = 18f, ColumnWidth = 600f;
        /// <summary>Text inset inside every row. Place columns at Margin - Inset so row text aligns with page titles.</summary>
        public const float Inset = 30f;
        static Sprite white;

        public static Sprite White
        {
            get
            {
                if (white) return white;
                var t = Texture2D.whiteTexture;
                return white = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f));
            }
        }

        public static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var r = (RectTransform)go.transform;
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = anchor; r.pivot = pivot;
            r.anchoredPosition = pos; r.sizeDelta = size;
            return r;
        }

        public static RectTransform Stretch(Transform parent, string name)
        {
            var r = Rect(parent, name, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
            return r;
        }

        public static void StretchLabel(RectTransform r)
        { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }

        public static Text Label(Transform parent, string text, Font font, float size, Color color, TextAnchor align = TextAnchor.MiddleLeft, float spacing = 0)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.text = text; t.font = font; t.fontSize = Mathf.RoundToInt(size); t.color = color; t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            if (spacing != 0) go.AddComponent<LetterSpacing>().spacing = spacing;
            return t;
        }

        public static Image Image(Transform parent, string name, Color color, Sprite sprite = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var i = go.GetComponent<Image>();
            i.sprite = sprite ? sprite : White; i.color = color; i.raycastTarget = false;
            return i;
        }

        static Sprite fade;
        /// <summary>Alpha ramp for the ember wash: solid at the left edge, gone by the right.</summary>
        public static Sprite Fade => fade ? fade : fade = Gradient(true, new AnimationCurve(new Keyframe(0, 1), new Keyframe(.25f, .75f), new Keyframe(1, 0)));

        static T Row<T>(Transform parent, string name, float width, float height, out RowVisual vis, out Text label, string text, bool upper = true, float size = LabelSize) where T : Selectable
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var le = go.AddComponent<LayoutElement>(); le.preferredHeight = height; le.preferredWidth = width;
            ((RectTransform)go.transform).sizeDelta = new Vector2(width, height);
            var hit = go.GetComponent<Image>(); hit.sprite = Fade; hit.color = Color.clear; // full-row pointer target and ember wash
            var sel = go.AddComponent<T>();
            sel.targetGraphic = hit;
            go.AddComponent<HoverSelect>();

            label = Label(go.transform, upper ? text.ToUpperInvariant() : text, Theme.Sans, size, Theme.Text, TextAnchor.MiddleLeft, upper ? .6f : 0);
            var lr = label.rectTransform; lr.anchorMin = new Vector2(0, 0); lr.anchorMax = new Vector2(1, 1); lr.pivot = new Vector2(0, 0.5f); lr.offsetMin = new Vector2(Inset, 0); lr.offsetMax = new Vector2(-12, 0);

            var frame = Stretch(go.transform, "Frame").gameObject.AddComponent<ButtonFrame>();
            frame.fadeRight = true; frame.color = Color.clear; frame.raycastTarget = false;

            var bar = Image(go.transform, "Marker", Theme.Amber);
            var br = bar.rectTransform; br.anchorMin = br.anchorMax = br.pivot = new Vector2(0, 0.5f); br.anchoredPosition = Vector2.zero; br.sizeDelta = Vector2.zero;

            vis = go.AddComponent<RowVisual>();
            vis.target = sel; vis.label = label; vis.labelRect = lr; vis.bar = bar; vis.border = frame;
            return sel;
        }

        /// <summary>Secondary action in clean sans type with the shared ember highlight.</summary>
        public static MenuButton Button(Transform parent, string text, Action onClick, float width = 340, float size = 20f, float height = 46f)
        {
            var b = Row<MenuButton>(parent, text, width, height, out _, out _, text, false, size);
            if (onClick != null) b.Clicked += onClick;
            return b;
        }

        /// <summary>Major navigation: uppercase serif, exactly as on the main menu.</summary>
        public static MenuButton NavButton(Transform parent, string text, Action onClick, float width = 580, float size = 40f, float height = 72f)
        {
            var b = Button(parent, text, onClick, width, size, height);
            var visual = b.GetComponent<RowVisual>(); visual.shift = 10; visual.grow = .06f; visual.speed = 9;
            ((ButtonFrame)visual.border).thickness = 2;
            visual.label.font = Theme.Navigation; visual.label.text = text.ToUpperInvariant();
            visual.label.gameObject.AddComponent<LetterSpacing>().spacing = size * .1f;
            visual.labelRect.offsetMin = new Vector2(Inset, 0);
            return b;
        }

        /// <summary>The page's one main action: navigation type with a faint wash at rest.</summary>
        public static MenuButton PrimaryButton(Transform parent, string text, Action onClick, float width = 580)
        {
            var b = NavButton(parent, text, onClick, width, 34f, 68f);
            b.GetComponent<RowVisual>().primary = true;
            return b;
        }

        /// <summary>Small secondary Back, placed under the primary action.</summary>
        public static MenuButton BackButton(Transform parent, Action onClick, string text = "Back")
        {
            var b = Button(parent, text, onClick, 220, 19f, 40f);
            b.backSound = true;
            b.GetComponent<RowVisual>().restColor = Theme.Muted;
            return b;
        }

        /// <summary>Free-standing input for headline values such as a world's name: text on a soft shade over an underline.</summary>
        public static InputField LargeField(Transform parent, string name, string placeholder, int maxChars, Vector2 topLeft, Vector2 size, Font font, float fontSize)
        {
            var r = Rect(parent, name, new Vector2(0, 1), new Vector2(0, 1), topLeft, size);
            var backing = r.gameObject.AddComponent<Image>(); backing.sprite = Fade; backing.color = new Color(0, 0, 0, .3f);
            var field = r.gameObject.AddComponent<InputField>(); field.targetGraphic = backing; field.transition = Selectable.Transition.None;
            r.gameObject.AddComponent<HoverSelect>();
            var underline = Image(r, "Underline", Theme.Line);
            var line = underline.rectTransform;
            line.anchorMin = Vector2.zero; line.anchorMax = new Vector2(1, 0); line.pivot = new Vector2(.5f, 0); line.sizeDelta = new Vector2(0, 2);
            Text Inner(Color color)
            {
                var t = Label(r, "", font, fontSize, color, TextAnchor.MiddleLeft);
                StretchLabel(t.rectTransform); t.rectTransform.offsetMin = new Vector2(18, 4); t.rectTransform.offsetMax = new Vector2(-14, -2);
                t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate; t.supportRichText = false;
                return t;
            }
            var text = Inner(Theme.Text); var hint = Inner(Theme.Dim); hint.text = placeholder;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            field.textComponent = text; field.placeholder = hint;
            field.caretColor = Theme.Amber; field.customCaretColor = true; field.caretWidth = 2;
            field.selectionColor = new Color(Theme.Amber.r, Theme.Amber.g, Theme.Amber.b, .35f);
            field.characterLimit = maxChars; field.lineType = InputField.LineType.SingleLine;
            var visual = r.gameObject.AddComponent<FieldVisual>(); visual.target = field; visual.line = underline;
            return field;
        }

        public static MenuButton Tab(Transform parent, string text, Action onClick, out RowVisual vis)
        {
            var b = Row<MenuButton>(parent, text, 10, 40, out vis, out var label, text, false, 22f);
            vis.underline = true; vis.restColor = Theme.Muted; vis.shift = 0; vis.border.enabled = false;
            label.font = Theme.Navigation; label.rectTransform.offsetMin = Vector2.zero;
            var le = b.GetComponent<LayoutElement>(); le.preferredWidth = label.preferredWidth + 4;
            var br = vis.bar.rectTransform; br.anchorMin = br.anchorMax = new Vector2(0, 0); br.pivot = new Vector2(0, 0); br.anchoredPosition = new Vector2(0, 2);
            if (onClick != null) b.Clicked += onClick;
            return b;
        }

        public const float ValueX = 330f, ValueW = 230f;

        public static OptionSelector Option(Transform parent, string text, string[] options, int index, Action<int> onChanged)
        {
            var s = Row<OptionSelector>(parent, text, ColumnWidth, RowHeight, out var vis, out var label, text);
            vis.restColor = Theme.Muted;
            label.fontSize = 16;
            var left = Icon(s.transform, "Previous value", MenuGlyph.Kind.Left, Theme.Text);
            Place(left.rectTransform, ValueX, 24, 18);
            var value = Label(s.transform, "", Theme.Sans, 19, Theme.Text, TextAnchor.MiddleCenter);
            Place(value.rectTransform, ValueX + 24, ValueW - 48);
            var right = Icon(s.transform, "Next value", MenuGlyph.Kind.Right, Theme.Text);
            Place(right.rectTransform, ValueX + ValueW - 24, 24, 18);
            vis.accents.Add(value); vis.reveals.Add(left); vis.reveals.Add(right);
            s.valueText = value; s.options = options;
            s.SetIndex(index, false);
            if (onChanged != null) s.Changed += onChanged;
            return s;
        }

        public static OptionSelector Toggle(Transform parent, string text, bool on, Action<bool> onChanged)
            => Option(parent, text, new[] { "Off", "On" }, on ? 1 : 0, i => onChanged?.Invoke(i == 1));

        public static MenuSlider Slider(Transform parent, string text, float value, float min, float max, float step, Action<float> onChanged, Func<float, string> format = null)
        {
            var s = Row<MenuSlider>(parent, text, ColumnWidth, RowHeight, out var vis, out var label, text);
            vis.restColor = Theme.Muted;
            label.fontSize = 16;
            var track = Image(s.transform, "Track", Theme.Line).rectTransform;
            Place(track, ValueX + 6, ValueW - 70, 2);
            var fill = Image(track, "Fill", Theme.Text).rectTransform;
            fill.anchorMin = Vector2.zero; fill.anchorMax = new Vector2(0.5f, 1); fill.offsetMin = fill.offsetMax = Vector2.zero;
            var knob = Image(fill, "Knob", Theme.Text).rectTransform;
            knob.anchorMin = knob.anchorMax = new Vector2(1, 0.5f); knob.sizeDelta = new Vector2(3, 14);
            var val = Label(s.transform, "", Theme.Sans, 17, Theme.Text, TextAnchor.MiddleRight);
            Place(val.rectTransform, ValueX + ValueW - 50, 50);
            vis.accents.Add(fill.GetComponent<Image>()); vis.accents.Add(knob.GetComponent<Image>()); vis.accents.Add(val);
            s.track = track; s.fill = fill; s.valueText = val; s.min = min; s.max = max; s.step = step;
            if (format != null) s.format = format;
            s.SetValue(value, false);
            if (onChanged != null) s.Changed += onChanged;
            return s;
        }

        public static InputField Field(Transform parent, string text, string value, int maxChars, Action<string> onChanged, float width = ColumnWidth)
        {
            var f = Row<InputField>(parent, text, width, RowHeight + 4, out var vis, out var label, text);
            vis.restColor = Theme.Muted;
            label.fontSize = 16;
            var line = Image(f.transform, "Underline", Theme.Line).rectTransform;
            Place(line, ValueX, ValueW, 1); line.anchoredPosition = new Vector2(ValueX, -15);
            var txt = Label(f.transform, "", Theme.Sans, 19, Theme.Text, TextAnchor.MiddleLeft);
            txt.horizontalOverflow = HorizontalWrapMode.Wrap; txt.supportRichText = false;
            Place(txt.rectTransform, ValueX + 4, ValueW - 8, 30);
            var ph = Label(f.transform, "", Theme.Sans, 19, Theme.Dim, TextAnchor.MiddleLeft);
            ph.fontStyle = FontStyle.Normal;
            Place(ph.rectTransform, ValueX + 4, ValueW - 8, 30);
            f.textComponent = txt; f.placeholder = ph;
            f.caretColor = Theme.Amber; f.customCaretColor = true; f.caretWidth = 2;
            f.selectionColor = new Color(Theme.Amber.r, Theme.Amber.g, Theme.Amber.b, 0.35f);
            f.characterLimit = maxChars; f.lineType = InputField.LineType.SingleLine;
            f.transition = Selectable.Transition.None;
            f.text = value;
            vis.accents.Add(txt);
            if (onChanged != null) f.onValueChanged.AddListener(v => onChanged(v));
            return f;
        }

        static void Place(RectTransform r, float x, float w, float h = 0)
        {
            r.anchorMin = new Vector2(0, 0.5f); r.anchorMax = new Vector2(0, 0.5f); r.pivot = new Vector2(0, 0.5f);
            r.anchoredPosition = new Vector2(x, 0); r.sizeDelta = new Vector2(w, h > 0 ? h : 36);
        }

        public static MenuGlyph Icon(Transform parent, string name, MenuGlyph.Kind kind, Color color)
        {
            var rect = Rect(parent, name, Vector2.zero, Vector2.one * .5f, Vector2.zero, new Vector2(24, 24));
            var glyph = rect.gameObject.AddComponent<MenuGlyph>(); glyph.kind = kind; glyph.color = color; glyph.raycastTarget = false;
            return glyph;
        }

        public static void Panel(Transform parent, Vector2 position, Vector2 size)
        {
            var r = Rect(parent, "Workspace", new Vector2(0, 1), new Vector2(0, 1), position, size);
            var backing = r.gameObject.AddComponent<Image>(); backing.color = Theme.Panel; backing.raycastTarget = false;
            var edge = Image(r, "Panel edge", Theme.Line).rectTransform;
            edge.anchorMin = new Vector2(1, 0); edge.anchorMax = Vector2.one;
            edge.anchoredPosition = Vector2.zero; edge.sizeDelta = new Vector2(1, 0);
            r.SetAsFirstSibling();
        }

        public static void Section(Transform parent, string text, float height = 42)
        {
            var label = Label(parent, text, Theme.Navigation, 24, Theme.Text);
            label.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            label.rectTransform.sizeDelta = new Vector2(ColumnWidth, height);
        }

        public static VerticalLayoutGroup Column(Transform parent, string name, Vector2 pos, float width, float spacing = 2)
        {
            var r = Rect(parent, name, new Vector2(0, 1), new Vector2(0, 1), pos, new Vector2(width, 10));
            var v = r.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing; v.childControlHeight = true; v.childControlWidth = false; v.childForceExpandHeight = false; v.childForceExpandWidth = false;
            r.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return v;
        }

        /// <summary>Row of small outlined keycaps with their action: ("ENTER", "Select"), ("ESC", "Back").</summary>
        public static RectTransform KeyHints(Transform parent, params (string key, string action)[] hints)
        {
            var row = Rect(parent, "Key hints", Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(10, 22));
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 8; h.childAlignment = TextAnchor.MiddleRight; h.childControlWidth = h.childControlHeight = true; h.childForceExpandWidth = h.childForceExpandHeight = false;
            row.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            var muted = new Color(Theme.Text.r, Theme.Text.g, Theme.Text.b, .62f);
            for (int i = 0; i < hints.Length; i++)
            {
                if (i > 0) { var gap = Rect(row, "Gap", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero); gap.gameObject.AddComponent<LayoutElement>().preferredWidth = 14; }
                var cap = Label(row, hints[i].key, Theme.Sans, 12, Theme.Text, TextAnchor.MiddleCenter, .6f);
                var le = cap.gameObject.AddComponent<LayoutElement>();
                le.preferredWidth = Mathf.Max(22, cap.preferredWidth + hints[i].key.Length * .6f + 12); le.preferredHeight = 22;
                var frame = Stretch(cap.transform, "Keycap").gameObject.AddComponent<ButtonFrame>();
                frame.color = new Color(Theme.Text.r, Theme.Text.g, Theme.Text.b, .38f); frame.raycastTarget = false;
                var act = Label(row, hints[i].action.ToUpperInvariant(), Theme.Sans, 12, muted, TextAnchor.MiddleLeft, 1.2f);
                act.gameObject.AddComponent<LayoutElement>().preferredWidth = act.preferredWidth + hints[i].action.Length * 1.2f;
            }
            return row;
        }

        public static void Spacer(Transform parent, float h)
        {
            var r = Rect(parent, "Spacer", Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(10, h));
            r.gameObject.AddComponent<LayoutElement>().preferredHeight = h;
        }

        /// <summary>1D ramp texture used for the readability gradients.</summary>
        public static Sprite Gradient(bool horizontal, AnimationCurve alpha)
        {
            const int n = 256;
            var tex = new Texture2D(horizontal ? n : 1, horizontal ? 1 : n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int i = 0; i < n; i++)
            {
                var c = new Color(1, 1, 1, Mathf.Clamp01(alpha.Evaluate(i / (n - 1f))));
                if (horizontal) tex.SetPixel(i, 0, c); else tex.SetPixel(0, i, c);
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
        }
    }
}

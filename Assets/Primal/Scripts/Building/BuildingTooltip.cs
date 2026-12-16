using System.Collections.Generic;
using Primal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Primal.Gameplay
{
    /// <summary>
    /// The building prompt above the hotbar: a dark well with a hairline frame, like the inventory. The structure's name and
    /// stage; one row per material, always shown, with a pip per component (dim: still needed, bright: next, glowing: set but
    /// loose, amber: secured); what to bring next; the keys for what the hands can do now, in the same white keycaps as the
    /// interaction tooltip; and a note. Feedback appears in its own line above, never in place of any of that.
    /// </summary>
    public sealed class BuildingTooltip
    {
        public const byte Needed = 0, NextUp = 1, Set = 2, Secured = 3;
        const float W = 380, Pad = 12, Head = 26, RowH = 22, Cap = 22, Pip = 9;
        static readonly Color Well = new Color(.075f, .058f, .045f, .9f), Bad = new Color(.86f, .42f, .3f);

        sealed class Row { public RectTransform rect; public RawImage icon; public Text name, right; public readonly List<Image> pips = new List<Image>(); }
        sealed class KeyView { public RectTransform cap; public Text key, action; }

        readonly RectTransform panel, messageRect; readonly Text title, stage, nextText, note, message; readonly RawImage nextIcon; readonly Image rule;
        readonly List<Row> rows = new List<Row>(); readonly List<KeyView> keys = new List<KeyView>();
        int rowsUsed, keysUsed; bool nextShown; string noteText; bool noteBad; float messageUntil;

        public BuildingTooltip(Transform hud)
        {
            panel = UIFactory.Rect(hud, "Building prompt", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 248), new Vector2(W, 100));
            var well = UIFactory.Image(panel, "Well", Well); UIFactory.StretchLabel(well.rectTransform); well.raycastTarget = false;
            var frame = UIFactory.Stretch(panel, "Frame").gameObject.AddComponent<ButtonFrame>(); frame.color = HudStyle.Rule; frame.raycastTarget = false;
            title = Text(panel, Theme.Navigation, 19, Theme.Text, TextAnchor.MiddleLeft);
            stage = Text(panel, Theme.Sans, 13, HudStyle.Faint, TextAnchor.MiddleRight);
            nextIcon = new GameObject("Next icon", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>(); nextIcon.transform.SetParent(panel, false); nextIcon.raycastTarget = false;
            nextText = Text(panel, Theme.Sans, 15, HudStyle.Accent, TextAnchor.MiddleLeft); nextText.supportRichText = true;
            rule = UIFactory.Image(panel, "Rule", HudStyle.Rule); rule.raycastTarget = false;
            note = Text(panel, Theme.Sans, 13, HudStyle.Faint, TextAnchor.MiddleLeft); note.horizontalOverflow = HorizontalWrapMode.Wrap;
            messageRect = UIFactory.Rect(hud, "Building feedback", new Vector2(.5f, 0), new Vector2(.5f, 0), Vector2.zero, new Vector2(W + 120, 24));
            message = Text(messageRect, Theme.Sans, 16, Theme.Amber, TextAnchor.MiddleCenter); UIFactory.StretchLabel(message.rectTransform);
            message.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, .9f);
            panel.gameObject.SetActive(false); messageRect.gameObject.SetActive(false);
        }

        static Text Text(Transform parent, Font font, float size, Color color, TextAnchor align)
        {
            var t = UIFactory.Label(parent, "", font, size, color, align); t.raycastTarget = false; return t;
        }

        static void Place(RectTransform r, float x, float y, float w, float h) { r.anchorMin = r.anchorMax = r.pivot = Vector2.up; r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h); }

        // ------------------------------------------------------------------ filling it in, every frame it shows
        public void Begin(string name, string stageText)
        {
            title.text = name; stage.text = stageText;
            rowsUsed = 0; keysUsed = 0; nextShown = false; noteText = null;
        }

        /// <summary>A material: its icon and amount, a pip per component that takes it, and a count on the right.</summary>
        public void Material(ItemId item, int amount, List<byte> pips, string right, bool short_)
        {
            if (rowsUsed == rows.Count)
            {
                var r = new Row { rect = UIFactory.Rect(panel, "Material", Vector2.up, Vector2.up, Vector2.zero, new Vector2(W, RowH)) };
                r.icon = new GameObject("Icon", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>(); r.icon.transform.SetParent(r.rect, false); r.icon.raycastTarget = false;
                r.name = Text(r.rect, Theme.Sans, 15, Theme.Text, TextAnchor.MiddleLeft);
                r.right = Text(r.rect, Theme.Sans, 13, HudStyle.Faint, TextAnchor.MiddleRight); r.right.supportRichText = true;
                rows.Add(r);
            }
            var row = rows[rowsUsed++]; row.rect.gameObject.SetActive(true);
            row.icon.texture = ItemIcons.Get(item); Place(row.icon.rectTransform, 0, 1, 20, 20);
            row.name.text = Items.Get(item).name + "  ×" + amount; Place(row.name.rectTransform, 26, 0, 150, RowH);
            row.right.text = right; row.right.color = short_ ? Bad : HudStyle.Faint; Place(row.right.rectTransform, W - 2 * Pad - 110, 0, 110, RowH);
            while (row.pips.Count < pips.Count) { var p = UIFactory.Image(row.rect, "Pip", Color.white); p.raycastTarget = false; row.pips.Add(p); }
            float pulse = .55f + .45f * Mathf.Sin(Time.unscaledTime * 6);
            for (int i = 0; i < row.pips.Count; i++)
            {
                var p = row.pips[i]; bool used = i < pips.Count; p.gameObject.SetActive(used); if (!used) continue;
                Place(p.rectTransform, 176 + i * (Pip + 4), (RowH - Pip) / 2, Pip, Pip);
                var a = HudStyle.Accent;
                p.color = pips[i] == Secured ? a : pips[i] == Set ? new Color(a.r, a.g, a.b, pulse) : pips[i] == NextUp ? new Color(1, 1, 1, .7f) : new Color(1, 1, 1, .16f);
            }
        }

        /// <summary>What to bring next, with its icon.</summary>
        public void Next(ItemId item, string text)
        {
            nextShown = true; nextIcon.texture = item == ItemId.None ? null : ItemIcons.Get(item); nextIcon.enabled = item != ItemId.None; nextText.text = text;
        }

        public void Key(string key, string action)
        {
            if (keysUsed == keys.Count)
            {
                var k = new KeyView { cap = UIFactory.Image(panel, "Keycap", Color.white).rectTransform };
                k.cap.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, .6f);
                k.key = Text(k.cap, Theme.Sans, 14, Color.black, TextAnchor.MiddleCenter); k.key.fontStyle = FontStyle.Bold; UIFactory.StretchLabel(k.key.rectTransform);
                k.action = Text(panel, Theme.Sans, 15, Theme.Text, TextAnchor.MiddleLeft);
                keys.Add(k);
            }
            var v = keys[keysUsed++]; v.cap.gameObject.SetActive(true); v.action.gameObject.SetActive(true);
            v.key.text = key; v.action.text = action;
        }

        public void Note(string text, bool bad = false) { noteText = text; noteBad = bad; }

        /// <summary>Lays out what was filled in since <see cref="Begin"/> and shows it.</summary>
        public void End()
        {
            panel.gameObject.SetActive(true);
            float y = Pad;
            Place(title.rectTransform, Pad, y, W - 2 * Pad - 140, Head); Place(stage.rectTransform, W - Pad - 140, y, 140, Head);
            y += Head + 2;
            for (int i = 0; i < rows.Count; i++)
            {
                bool used = i < rowsUsed; rows[i].rect.gameObject.SetActive(used); if (!used) continue;
                Place(rows[i].rect, Pad, y, W - 2 * Pad, RowH); y += RowH;
            }
            nextIcon.gameObject.SetActive(nextShown); nextText.gameObject.SetActive(nextShown);
            if (nextShown) { y += 4; Place(nextIcon.rectTransform, Pad, y + 1, 20, 20); Place(nextText.rectTransform, Pad + (nextIcon.enabled ? 26 : 0), y, W - 2 * Pad - 26, RowH); y += RowH; }
            rule.gameObject.SetActive(keysUsed > 0);
            if (keysUsed > 0)
            {
                y += 6; Place(rule.rectTransform, Pad, y, W - 2 * Pad, 1); y += 7;
                float x = Pad;
                for (int i = 0; i < keysUsed; i++)
                {
                    var k = keys[i]; float capW = Mathf.Max(Cap, k.key.preferredWidth + 10), words = k.action.preferredWidth;
                    if (x + capW + 6 + words > W - Pad && x > Pad) { x = Pad; y += Cap + 5; } // wrap rather than spill
                    Place(k.cap, x, y, capW, Cap); Place(k.action.rectTransform, x + capW + 6, y, words + 2, Cap);
                    x += capW + 6 + words + 16;
                }
                y += Cap;
            }
            for (int i = keysUsed; i < keys.Count; i++) { keys[i].cap.gameObject.SetActive(false); keys[i].action.gameObject.SetActive(false); }
            note.gameObject.SetActive(noteText != null);
            if (noteText != null) { note.text = noteText; note.color = noteBad ? Bad : HudStyle.Faint; y += 5; Place(note.rectTransform, Pad, y, W - 2 * Pad, 18); y += 18; }
            y += Pad;
            panel.sizeDelta = new Vector2(W, y);
            messageRect.anchoredPosition = new Vector2(0, panel.anchoredPosition.y + y + 8);
            Tick();
        }

        public void Hide() { if (!panel) return; /* the HUD went first, on the way out */ panel.gameObject.SetActive(false); messageRect.anchoredPosition = new Vector2(0, panel.anchoredPosition.y + 8); Tick(); }

        /// <summary>A passing remark: shown above the prompt for a moment, never instead of it.</summary>
        public void Say(string text) { message.text = text; messageUntil = Time.unscaledTime + 2.4f; Tick(); }

        void Tick()
        {
            float left = messageUntil - Time.unscaledTime;
            messageRect.gameObject.SetActive(left > 0);
            if (left > 0) { var c = message.color; c.a = Mathf.Clamp01(left / .5f); message.color = c; }
        }

        public bool Visible => panel.gameObject.activeSelf;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Primal.UI;
using UnityEngine;
using UnityEngine.UI;
using static Primal.Gameplay.CraftingPanel;

namespace Primal.Gameplay
{
    /// <summary>
    /// A searchable grid of slots over the details of the chosen one: what the Engrams and Findings pages share. There is one of
    /// each, moved to whichever sheet (survivor or research table) is showing it.
    /// </summary>
    internal abstract class KnowledgePage
    {
        protected struct Entry
        {
            /// <summary>A heading this and the following entries stand under, with its category (or null for none).</summary>
            public string section, category;
            public string id, name, mark; public Texture icon; public Color tint; public bool fresh;
        }

        protected const float Pad = 24, Tile = 80, Step = 92, GridTop = 84, GridHeight = 2 * Step + 40;
        protected static readonly Color Ink = HudStyle.Ink, Muted = HudStyle.InkFaint, Gold = HudStyle.Gold, Fault = HudStyle.InkHurt;
        protected static readonly Color Well = new Color(.16f, .085f, .035f, .08f), Chosen = new Color(.52f, .3f, .05f, .19f);
        static readonly Dictionary<string, Texture> buildingIcons = new Dictionary<string, Texture>();
        protected readonly RectTransform root, details;
        protected readonly PlayerKnowledge knowledge;
        protected readonly float width, detailsTop;
        protected int filter;
        protected string selected;
        readonly RectTransform grid;
        readonly ScrollRect gridScroll, detailScroll;
        readonly Text summary, empty, title, body;
        readonly InputField search;
        readonly List<(MenuButton button, Text label)> filters = new List<(MenuButton, Text)>();
        readonly List<(Entry entry, RectTransform rect, SlotPlate plate, Text mark)> tiles = new List<(Entry, RectTransform, SlotPlate, Text)>();
        readonly List<GameObject> headings = new List<GameObject>();
        readonly RawImage titleIcon;
        int seen = -1;
        float nextRefresh;

        protected KnowledgePage(RectTransform root, PlayerKnowledge knowledge, string prompt, string[] filterNames, float footer, string[] filterCategories = null)
        {
            this.root = root; this.knowledge = knowledge;
            width = root.sizeDelta.x - 2 * Pad;
            search = UIFactory.LargeField(root, prompt, prompt, 64, new Vector2(Pad, -12), new Vector2(width * .56f, 30), Theme.Sans, 17);
            var backing = search.GetComponent<Image>(); backing.sprite = UIFactory.White; backing.color = Well;
            search.textComponent.color = Ink; ((Text)search.placeholder).color = Muted;
            search.customCaretColor = true; search.caretColor = Gold; search.selectionColor = Chosen;
            var visual = search.GetComponent<FieldVisual>(); visual.enabled = false; visual.line.color = HudStyle.InkRule;
            search.GetComponent<HoverSelect>().enabled = false;
            search.onValueChanged.AddListener(_ => Populate());
            summary = Label(root, "", 15, Muted, Pad + width * .58f, 12, width * .42f, 30, TextAnchor.MiddleRight);
            float x = Pad;
            for (int i = 0; i < filterNames.Length; i++)
            {
                int index = i;
                var button = Button(root, filterNames[i], x, 49, 10, 26, () => { filter = index; gridScroll.verticalNormalizedPosition = 1; Populate(); }, out var label);
                label.fontSize = 15;
                string category = filterCategories?[i]; float sign = category == null ? 0 : Sign;
                float w = Mathf.Ceil(label.preferredWidth) + (filterCategories == null ? 18 : 16) + sign;
                ((RectTransform)button.transform).sizeDelta = new Vector2(w, 26);
                if (category != null) Picture(button.transform, FindingIcons.Category(category), 4, 3);
                label.rectTransform.sizeDelta = new Vector2(w - sign, 26); label.rectTransform.anchoredPosition = new Vector2(sign, 0); label.alignment = TextAnchor.MiddleCenter;
                filters.Add((button, label));
                x += w + 4;
            }
            grid = Scroller(root, "Entries", Pad, GridTop, width + 14, GridHeight, out gridScroll); // its bar sits in the margin, so five slots line up with the pack's
            empty = Label(grid, "", 16, Muted, 2, 2, width - 14, 60, TextAnchor.UpperLeft);
            empty.horizontalOverflow = HorizontalWrapMode.Wrap;
            float rule = GridTop + GridHeight + 8;
            Line(root, "Details rule", Pad, rule, width, 1);
            title = Label(root, "", 20, Ink, Pad, rule + 5, width, 26, TextAnchor.MiddleLeft, Theme.Navigation);
            title.supportRichText = true;
            titleIcon = Picture(root, null, Pad, rule + 8);
            detailsTop = rule + 34;
            details = Scroller(root, "Details", Pad, detailsTop, width + 14, root.sizeDelta.y - detailsTop - footer, out detailScroll);
            body = Label(details, "", 15, Ink, 0, 0, width - 4, 50, TextAnchor.UpperLeft);
            body.horizontalOverflow = HorizontalWrapMode.Wrap; body.supportRichText = true;
        }

        protected KnowledgeState State => knowledge.State;
        public bool Visible => root.gameObject.activeInHierarchy;
        public bool SearchFocused => Visible && search.isFocused;

        public void Show(Transform sheet)
        {
            root.SetParent(sheet, false);
            root.gameObject.SetActive(true);
            seen = -1; Tick();
        }

        public void Hide()
        {
            if (search.isFocused) search.DeactivateInputField();
            root.gameObject.SetActive(false);
        }

        /// <summary>Opens on one entry, whatever was being searched for.</summary>
        public void Select(string id) { selected = id; filter = 0; search.SetTextWithoutNotify(""); seen = -1; }

        public void Tick()
        {
            if (seen != knowledge.Version) { seen = knowledge.Version; Populate(); }
            else if (Time.unscaledTime >= nextRefresh) Refresh();
        }

        /// <summary>The entries of the chosen filter, in the order to show them.</summary>
        protected abstract IEnumerable<Entry> Entries(bool searching);
        protected abstract string Summary();
        protected abstract string Empty();
        /// <summary>The chosen entry's heading and text.</summary>
        protected abstract (string title, string body) Describe(string id);
        /// <summary>Lays out anything below the text, from <paramref name="y"/> down; returns where the details end.</summary>
        protected virtual float Below(string id, float y) => y;
        protected virtual void Footer(string id) { }
        /// <summary>The category whose sign stands beside the chosen entry's heading, or null.</summary>
        protected virtual string Category(string id) => null;

        void Populate()
        {
            foreach (var t in tiles) Remove(t.rect.gameObject);
            tiles.Clear();
            foreach (var h in headings) Remove(h);
            headings.Clear();
            int column = 0; float top = 0; string section = null;
            string query = search.text.Trim();
            foreach (var e in Entries(query.Length > 0))
            {
                if (query.Length > 0 && e.name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (e.section != null && e.section != section)
                {
                    if (column > 0) { top += Step; column = 0; }
                    section = e.section;
                    headings.Add(Picture(grid, FindingIcons.Category(e.category), 0, top + 2).gameObject);
                    headings.Add(Label(grid, section, 17, Ink, Sign + 7, top, 300, 24, TextAnchor.MiddleLeft, Theme.Navigation).gameObject);
                    top += 29;
                }
                string id = e.id;
                var button = Button(grid, e.name, column * Step, top, Tile, Tile, () => { selected = id; detailScroll.verticalNormalizedPosition = 1; Refresh(); }, out var caption);
                caption.text = "";
                ((Image)button.targetGraphic).color = new Color(0, 0, 0, .001f);
                var rect = (RectTransform)button.transform;
                var plateBox = Box(rect, "Plate", 0, 0, Tile, Tile).gameObject; plateBox.AddComponent<CanvasRenderer>();
                var plate = plateBox.AddComponent<SlotPlate>(); plate.raycastTarget = false; plate.transform.SetAsFirstSibling();
                if (e.icon)
                {
                    var icon = Box(rect, "Icon", 8, 8, Tile - 16, Tile - 16).gameObject.AddComponent<RawImage>();
                    icon.raycastTarget = false; icon.texture = e.icon; icon.color = e.tint;
                    PixelIcon.Fit(icon, Tile - 16);
                }
                var mark = Label(rect, e.mark ?? "", e.icon ? 14 : 26, e.icon ? HudStyle.Bone : new Color(.85f, .75f, .58f, .45f), 0, e.icon ? Tile - 21 : 0, e.icon ? Tile - 6 : Tile, e.icon ? 18 : Tile,
                    e.icon ? TextAnchor.MiddleRight : TextAnchor.MiddleCenter, e.icon ? null : Theme.Navigation);
                tiles.Add((e, rect, plate, mark));
                if (++column == 5) { column = 0; top += Step; }
            }
            summary.text = Summary();
            empty.text = query.Length > 0 ? "Nothing matches \"" + query + "\"." : Empty();
            empty.gameObject.SetActive(tiles.Count == 0);
            grid.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(gridScroll.viewport.rect.height, top + (column > 0 ? Step : 0)));
            if (selected == null || tiles.All(t => t.entry.id != selected)) selected = tiles.Count > 0 ? tiles[0].entry.id : null;
            Refresh();
        }

        protected void Refresh()
        {
            nextRefresh = Time.unscaledTime + .5f;
            for (int i = 0; i < filters.Count; i++) { filters[i].button.targetGraphic.color = i == filter ? Chosen : Well; filters[i].label.color = i == filter ? Ink : Muted; }
            foreach (var t in tiles)
            {
                t.plate.State = t.entry.id == selected ? SlotPlate.Mark.Target : t.entry.fresh ? SlotPlate.Mark.Candidate : SlotPlate.Mark.None;
            }
            var text = selected == null ? ("", "") : Describe(selected);
            title.text = text.Item1; body.text = text.Item2;
            string kind = selected == null ? null : Category(selected);
            titleIcon.gameObject.SetActive(kind != null);
            if (kind != null) titleIcon.texture = FindingIcons.Category(kind);
            title.rectTransform.anchoredPosition = new Vector2(Pad + (kind == null ? 0 : Sign + 7), title.rectTransform.anchoredPosition.y);
            float h = body.preferredHeight + 6;
            body.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, h);
            h = Below(selected, h);
            details.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(h, detailScroll.viewport.rect.height));
            Footer(selected);
        }

        protected static string Tone(Color c, string text) => "<color=#" + ColorUtility.ToHtmlStringRGBA(c) + ">" + text + "</color>";

        /// <summary>A category's sign at its drawn size.</summary>
        internal const float Sign = FindingIcons.Size;
        internal static RawImage Picture(Transform parent, Texture texture, float x, float y)
        {
            var image = Box(parent, "Sign", x, y, Sign, Sign).gameObject.AddComponent<RawImage>();
            image.raycastTarget = false; image.texture = texture;
            PixelIcon.Fit(image, Sign);
            return image;
        }

        /// <summary>A wrapped line of text beside a category's sign. Returns where it ends.</summary>
        internal static float Row(RectTransform parent, string category, string text, float y, float width, List<GameObject> made)
        {
            made.Add(Picture(parent, FindingIcons.Category(category), 0, y).gameObject);
            var label = Label(parent, text, 15, Ink, Sign + 7, y + 1, width - Sign - 7, Sign, TextAnchor.UpperLeft);
            label.horizontalOverflow = HorizontalWrapMode.Wrap; label.supportRichText = true;
            float h = Mathf.Max(Sign, label.preferredHeight + 1);
            label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, h);
            made.Add(label.gameObject);
            return y + h + 4;
        }

        // ------------------------------------------------------------------ pictures
        /// <summary>An item's icon, or a building ("building:id") rendered like one.</summary>
        internal static Texture Icon(string icon)
        {
            var building = KnowledgeCatalog.IconBuilding(icon);
            if (building == null) return ItemIcons.Get(KnowledgeCatalog.IconItem(icon));
            if (buildingIcons.TryGetValue(building.id, out var cached) && cached) return cached;
            return buildingIcons[building.id] = ItemIcons.Snapshot(building.WholeMesh(), building.ModelTexture, Color.white, Quaternion.Euler(-20, 35, 0), 128);
        }
        internal static Texture Icon(Engram g) => string.IsNullOrEmpty(g.icon) ? ItemIcons.Get(KnowledgeCatalog.Icon(g)) : Icon(g.icon);
    }
}

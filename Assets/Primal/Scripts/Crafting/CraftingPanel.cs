using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Primal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Primal.Gameplay
{
    internal sealed class CraftingPanel
    {
        const float Pad = 24, RowHeight = 46, Tile = 79, Step = 89;
        static readonly Color Ink = HudStyle.Ink, Muted = HudStyle.InkFaint, Gold = HudStyle.Gold, Fault = HudStyle.InkHurt;
        static readonly Color Well = new Color(.16f, .085f, .035f, .08f), Chosen = new Color(.52f, .3f, .05f, .19f);
        readonly RectTransform root, categories, list, details;
        readonly ScrollRect recipeScroll, detailScroll;
        readonly Text requirements, status, actionLabel, empty;
        readonly MenuButton action;
        readonly InputField search;
        readonly Image progress, progressTrack;
        readonly Inventory pack;
        readonly PlayerCrafting crafter;
        readonly PlayerKnowledge knowledge;
        readonly bool hand;
        readonly float width;
        readonly Dictionary<string, string> remembered = new Dictionary<string, string>();
        readonly List<Row> rows = new List<Row>();
        readonly List<(string key, MenuButton button, Text label)> tabs = new List<(string, MenuButton, Text)>();
        Recipe[] scope = Array.Empty<Recipe>();
        Recipe selected;
        CraftStation station;
        uint site;
        ItemStack[] store;
        ulong benchLock;
        string category;
        bool dirty;

        sealed class Row
        {
            public Recipe recipe;
            public RectTransform rect;
            public RawImage icon;
            public Text state;
            public SlotPlate plate;
            public Image backing;
            public CraftCheck check;
            public bool canDrag;
        }

        public CraftingPanel(RectTransform root, Inventory pack, bool hand)
        {
            this.root = root;
            this.pack = pack;
            this.hand = hand;
            crafter = pack.GetComponent<PlayerCrafting>();
            knowledge = pack.GetComponent<PlayerKnowledge>();
            width = root.sizeDelta.x - 2 * Pad;
            float height = root.sizeDelta.y;
            search = UIFactory.LargeField(root, "Search recipes", "Search recipes", 64, new Vector2(Pad, -16), new Vector2(width, 34), Theme.Sans, 18);
            var backing = search.GetComponent<Image>();
            backing.sprite = UIFactory.White;
            backing.color = Well;
            search.textComponent.color = Ink;
            ((Text)search.placeholder).color = Muted;
            search.customCaretColor = true;
            search.caretColor = Gold;
            search.selectionColor = Chosen;
            var visual = search.GetComponent<FieldVisual>();
            visual.enabled = false;
            visual.line.color = HudStyle.InkRule;
            search.GetComponent<HoverSelect>().enabled = false;
            search.onValueChanged.AddListener(_ => PopulateRows());
            categories = Box(root, "Categories", Pad, 60, width, 60);
            list = Scroller(root, "Recipes", Pad, 127, width, hand ? height - 200 : 153, out recipeScroll);
            empty = Label(list, "", 17, Muted, 2, 2, width - 14, 42, TextAnchor.UpperLeft);
            if (!hand)
            {
                Line(root, "Requirements rule", Pad, 291, width, 1);
                details = Scroller(root, "Requirements", Pad, 302, width, height - 374, out detailScroll);
                requirements = Label(details, "", 16, Ink, 0, 0, width - 15, 50, TextAnchor.UpperLeft);
                requirements.horizontalOverflow = HorizontalWrapMode.Wrap;
                requirements.lineSpacing = 1.02f;
            }

            Line(root, "Action rule", Pad, height - 63, width, 1);
            status = Label(root, "", 15, Muted, Pad, height - 58, width - 118, 40);
            status.horizontalOverflow = HorizontalWrapMode.Wrap;
            action = Button(root, "Craft", Pad + width - 105, height - 54, 105, 32, () =>
            {
                if (OwnsCraft) crafter.Cancel();
                else if (!hand && selected != null) crafter.StartCraft(selected, site);
            }, out actionLabel);
            actionLabel.alignment = TextAnchor.MiddleCenter;
            actionLabel.fontStyle = FontStyle.Bold;
            progressTrack = Line(root, "Progress track", Pad, height - 15, width, 4);
            progress = UIFactory.Image(progressTrack.transform, "Progress", Gold);
            UIFactory.StretchLabel(progress.rectTransform);
            progressTrack.enabled = progress.enabled = false;

            pack.Changed += MarkDirty;
            crafter.Changed += MarkDirty;
        }

        bool OwnsCraft => crafter.Active != null && crafter.Site == site;
        public bool Visible => root.gameObject.activeInHierarchy;
        public bool SearchFocused => Visible && search.isFocused;
        void MarkDirty() => dirty = true;

        public void Dispose()
        {
            if (pack) pack.Changed -= MarkDirty;
            if (crafter) crafter.Changed -= MarkDirty;
        }

        public void Show(CraftStation context, uint building)
        {
            root.gameObject.SetActive(true);
            bool same = context == station && building == site && seen != null;
            if (same && seen == Learned)
            {
                Refresh();
                return;
            }
            seen = Learned;
            // only what this survivor has learned is listed; the knowledge page hints at the rest
            var known = KnownTo();
            var next = Recipe.All.Where(recipe => Workbench.Serves(context, CraftingCatalog.Required(recipe))
                && CraftingRules.Locked(recipe, CraftingCatalog.Required(recipe), known) == null).ToArray();
            if (same && next.SequenceEqual(scope))
            {
                Refresh();
                return;
            }
            station = context;
            site = building;
            scope = next;
            if (!same)
            {
                category = remembered.TryGetValue(station?.id ?? "", out var last) && scope.Any(recipe => recipe.category == last) ? last : "";
                selected = null;
                search.SetTextWithoutNotify("");
            }
            PopulateCategories();
            PopulateRows();
        }

        int? seen;
        int Learned => knowledge ? knowledge.Version : 0;
        CraftProgress KnownTo() => knowledge ? knowledge.Unlocked : CraftProgress.All;

        public void Hide()
        {
            if (search.isFocused) search.DeactivateInputField();
            root.gameObject.SetActive(false);
        }

        void PopulateCategories()
        {
            foreach (var tab in tabs) Remove(tab.button.gameObject);
            tabs.Clear();
            float x = 0, y = 0;
            void Add(string key, string caption)
            {
                var button = Button(categories, caption, 0, 0, width, 26, () =>
                {
                    category = key;
                    remembered[station?.id ?? ""] = key;
                    PopulateRows();
                }, out var label);
                float w = Mathf.Ceil(label.preferredWidth) + 20;
                if (x + w > width) { x = 0; y += 31; }
                Place((RectTransform)button.transform, x, y, w, 26);
                label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, w - 20);
                x += w + 5;
                tabs.Add((key, button, label));
            }
            Add("", "All recipes");
            foreach (var group in scope.Select(recipe => recipe.category).Distinct().OrderBy(name => name, StringComparer.Ordinal))
                Add(group, group);
        }

        void PopulateRows()
        {
            foreach (var row in rows) Remove(row.rect.gameObject);
            rows.Clear();
            string query = search.text.Trim();
            bool Matches(Recipe recipe) => (category == "" || recipe.category == category)
                && (query.Length == 0 || recipe.category.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                    || recipe.outputs.Any(output => Items.Get(output.Item).name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0));
            foreach (var recipe in scope.Where(Matches))
            {
                var row = new Row { recipe = recipe };
                if (hand)
                {
                    row.rect = Box(list, recipe.Name, rows.Count % 5 * Step, rows.Count / 5 * Step, Tile, Tile);
                    row.rect.gameObject.AddComponent<CanvasRenderer>();
                    row.plate = row.rect.gameObject.AddComponent<SlotPlate>();
                    row.plate.raycastTarget = false;
                    row.icon = Box(row.rect, "Item", 5, 1, Tile - 10, Tile - 12).gameObject.AddComponent<RawImage>();
                    row.state = Label(row.rect, "", 14, Ink, 0, Tile - 19, Tile - 5, 17, TextAnchor.MiddleRight);
                }
                else
                {
                    var button = Button(list, recipe.Name, 0, rows.Count * RowHeight, width - 12, RowHeight - 3, () =>
                    {
                        selected = recipe;
                        detailScroll.verticalNormalizedPosition = 1;
                        Refresh();
                    }, out var name);
                    row.rect = (RectTransform)button.transform;
                    row.backing = (Image)button.targetGraphic;
                    Place(name.rectTransform, 47, 1, width - 65, 23);
                    row.icon = Box(row.rect, "Item", 5, 2, 38, 38).gameObject.AddComponent<RawImage>();
                    row.state = Label(row.rect, "", 14, Muted, 47, 22, width - 65, 18);
                }
                row.icon.raycastTarget = false;
                row.icon.texture = ItemIcons.Get(recipe.outputs[0].Item);
                rows.Add(row);
            }

            empty.text = scope.Length == 0 ? "No recipes known here yet. Study new techniques on the Knowledge page." : "No matching recipes.";
            empty.gameObject.SetActive(rows.Count == 0);
            float content = hand ? ((rows.Count + 4) / 5) * Step : rows.Count * RowHeight;
            list.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(recipeScroll.viewport.rect.height, content));
            recipeScroll.StopMovement();
            recipeScroll.verticalNormalizedPosition = 1;
            if (!hand && !rows.Any(row => row.recipe == selected)) selected = rows.FirstOrDefault()?.recipe;
            Refresh();
        }

        public Recipe HoveredRecipe(bool readyOnly = false)
        {
            if (!Visible || !hand || !RectTransformUtility.RectangleContainsScreenPoint(recipeScroll.viewport, Input.mousePosition)) return null;
            foreach (var row in rows)
                if ((!readyOnly || row.canDrag && !crafter.Busy)
                    && RectTransformUtility.RectangleContainsScreenPoint(row.rect, Input.mousePosition)) return row.recipe;
            return null;
        }

        public string HoverTip()
        {
            var recipe = HoveredRecipe();
            if (recipe == null) return null;
            var row = rows.Find(entry => entry.recipe == recipe);
            var text = new StringBuilder();
            text.Append("<b>").Append(recipe.Name).AppendLine("</b>")
                .Append('×').Append(recipe.outputs[0].count).Append("  ·  ").Append(Duration(recipe)).Append("  ·  Age ")
                .AppendLine(recipe.age == 1 ? "I" : recipe.age.ToString());
            string about = Items.Get(recipe.outputs[0].Item).about;
            if (!string.IsNullOrEmpty(about)) text.AppendLine(about);
            text.Append(Requirements(recipe));
            string hint = !row.check.Ready ? row.check.Reason : crafter.Busy ? "Crafting in progress" : "Click to craft · Drag to an empty slot";
            if (!row.check.Ready && row.canDrag) hint += "\nDrag to a compatible empty slot";
            return text.AppendLine().Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(row.check.Ready ? Ink : Fault))
                .Append('>').Append(hint).Append("</color>").ToString();
        }

        public void Tick()
        {
            if (seen != Learned) Show(station, site);
            if (Workbench.TryGet(site, pack.transform.position, out var bench))
            {
                var slots = Workbench.Slots(bench);
                if (store != slots || benchLock != bench.CraftReservation) dirty = true;
                store = slots;
                benchLock = bench.CraftReservation;
            }
            if (dirty) Refresh();

            bool working = OwnsCraft;
            progressTrack.enabled = progress.enabled = working;
            if (working)
            {
                progress.rectTransform.anchorMax = new Vector2(crafter.Progress, 1);
                status.text = crafter.Cancelling ? "Cancelling…"
                    : crafter.Progress >= 1 ? "Finishing " + crafter.Active.Name.ToLowerInvariant() + "…"
                    : $"Making {crafter.Active.Name.ToLowerInvariant()} · {crafter.Active.seconds * (1 - crafter.Progress):0.0} s";
            }
            if (hand)
            {
                var hovered = HoveredRecipe();
                foreach (var row in rows)
                    row.plate.State = row.canDrag && !crafter.Busy && row.recipe == hovered ? SlotPlate.Mark.Target : SlotPlate.Mark.None;
            }
        }

        void Refresh()
        {
            dirty = false;
            foreach (var tab in tabs)
            {
                tab.button.targetGraphic.color = tab.key == category ? Chosen : Well;
                tab.label.color = Ink;
            }
            CraftCheck check = default;
            foreach (var row in rows)
            {
                row.check = crafter.Check(row.recipe, site, out _);
                row.state.text = hand ? Duration(row.recipe) : $"{Duration(row.recipe)}  ·  {StateLabel(row.check.State)}";
                row.state.color = row.check.Ready || hand ? Ink : Fault;
                row.canDrag = row.check.Ready
                    || hand && row.check.State == CraftState.Space
                    && Enumerable.Range(0, Inventory.Size).Any(slot => CraftPlan.CanTarget(pack.slots, row.recipe, slot)
                        && crafter.Check(row.recipe, site, out _, slot).Ready);
                bool ready = row.canDrag && !crafter.Busy;
                row.icon.color = ready ? Color.white : new Color(.64f, .64f, .64f, .46f);
                if (hand) row.plate.Emphasis = ready ? 1 : 0;
                else row.backing.color = row.recipe == selected ? Chosen : Well;
                if (row.recipe == selected) check = row.check;
            }

            bool working = OwnsCraft;
            action.gameObject.SetActive(working || !hand && selected != null);
            action.interactable = working ? !crafter.Cancelling : !crafter.Busy && selected != null && check.Ready;
            action.targetGraphic.color = action.interactable ? Chosen : Well;
            actionLabel.color = action.interactable ? Ink : Muted;
            actionLabel.text = working ? "Cancel" : "Craft";
            status.color = working || hand || check.Ready ? Ink : Fault;
            status.text = crafter.Notice ?? (hand ? "Click to craft · Drag to choose a slot" : check.Reason ?? "");
            if (hand) return;

            requirements.text = selected == null ? "" : Requirements(selected);
            float textHeight = requirements.preferredHeight + 4;
            requirements.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, textHeight);
            details.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(textHeight, detailScroll.viewport.rect.height));
        }

        static string Duration(Recipe recipe) => $"{recipe.seconds:0.#} s";

        string Requirements(Recipe recipe)
        {
            bool bench = Workbench.Is(station);
            var slots = bench && Workbench.TryGet(site, pack.transform.position, out var piece) ? Workbench.Slots(piece) : pack.slots;
            bool free = pack.GetComponent<AnatomicalHealth>().creative;
            var lines = new StringBuilder();
            if (bench || recipe.tools.Length > 0)
                lines.AppendLine(bench ? "<b>Workbench tools</b>" : "<b>Tools</b>");
            foreach (var tool in recipe.tools)
            {
                int slot = CraftPlan.ToolSlot(slots, tool, bench);
                string detail = free && !bench ? "Creative" : slot >= 0 ? (bench ? "Installed" : "On hand") : "Missing";
                if (bench && slot < 0)
                {
                    int mount = Workbench.ToolsStart + Array.IndexOf(Workbench.Tools, tool.Item);
                    if (mount >= Workbench.ToolsStart && !slots[mount].Empty) detail = "Installed · too worn";
                }
                if (slot >= 0 && tool.wear > 0) detail += " · wears it";
                Entry(lines, Items.Get(tool.Item).name, detail, free && !bench || slot >= 0);
            }
            if (bench && recipe.tools.Length == 0) lines.AppendLine("None");
            lines.AppendLine(bench ? "<b>Materials · stored / required</b>" : "<b>Materials · carried / required</b>");
            foreach (var need in recipe.materials)
            {
                int have = CraftPlan.Available(slots, recipe, need.Item, bench);
                string name = need.Item == ItemId.RawMeat && recipe.preparation == "fresh_cut" ? "Fresh meat cut" : Items.Get(need.Item).name;
                Entry(lines, name, free ? "Creative" : $"{have} / {need.count}", free || have >= need.count);
            }
            if (recipe.materials.Length == 0) lines.AppendLine("None");
            if (recipe.outputs.Length > 1 || !hand)
            {
                lines.AppendLine("<b>Output</b>");
                foreach (var output in recipe.outputs) Entry(lines, Items.Get(output.Item).name, $"×{output.count}", true);
            }
            return lines.ToString().TrimEnd();
        }

        string StateLabel(CraftState state)
        {
            switch (state)
            {
                case CraftState.Ready: return "Ready";
                case CraftState.Locked: return "Locked";
                case CraftState.Materials: return "Missing materials";
                case CraftState.Tools: return "Tool needed";
                case CraftState.Space: return Workbench.Is(station) ? "Storage full" : "Pack full";
                default: return "Unavailable";
            }
        }

        static void Entry(StringBuilder lines, string name, string quantity, bool enough)
        {
            lines.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(enough ? Ink : Fault)).Append('>')
                .Append(name).Append("  ·  ").Append(quantity).AppendLine("</color>");
        }

        internal static RectTransform Scroller(Transform parent, string name, float x, float y, float w, float h, out ScrollRect scroll)
        {
            var root = Box(parent, name, x, y, w, h);
            scroll = root.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 36;

            var view = Box(root, "Viewport", 0, 0, w - 8, h);
            view.gameObject.AddComponent<RectMask2D>();
            view.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, .001f);
            scroll.viewport = view;
            scroll.content = Box(view, "Content", 0, 0, w - 8, h);
            var track = Box(root, "Scrollbar", w - 5, 0, 5, h);
            track.gameObject.AddComponent<Image>().color = Well;
            var handle = UIFactory.Stretch(track, "Thumb");
            var ink = handle.gameObject.AddComponent<Image>();
            ink.color = HudStyle.InkRule;
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.targetGraphic = ink;
            bar.handleRect = handle;
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.navigation = new Navigation { mode = Navigation.Mode.None };
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            return scroll.content;
        }

        internal static MenuButton Button(Transform parent, string text, float x, float y, float w, float h, Action action, out Text caption)
        {
            var r = Box(parent, text, x, y, w, h);
            var backing = r.gameObject.AddComponent<Image>();
            backing.color = Well;
            var button = r.gameObject.AddComponent<MenuButton>();
            button.targetGraphic = backing;
            button.Clicked += action;
            button.transition = Selectable.Transition.ColorTint;
            var colors = button.colors;
            colors.highlightedColor = colors.selectedColor = new Color(1, .78f, .43f);
            colors.pressedColor = new Color(.82f, .63f, .37f);
            colors.disabledColor = new Color(1, 1, 1, .44f);
            button.colors = colors;
            caption = Label(r, text, 18, Ink, 10, 0, w - 20, h);
            return button;
        }

        internal static Text Label(Transform parent, string text, int size, Color color, float x, float y, float w, float h,
            TextAnchor anchor = TextAnchor.MiddleLeft, Font font = null)
        {
            var label = UIFactory.Label(parent, text, font ?? Theme.Sans, size, color, anchor);
            Place(label.rectTransform, x, y, w, h);
            return label;
        }

        internal static Image Line(Transform parent, string name, float x, float y, float w, float h, Color? color = null)
        {
            var line = UIFactory.Image(parent, name, color ?? HudStyle.InkRule);
            Place(line.rectTransform, x, y, w, h);
            return line;
        }

        internal static RectTransform Box(Transform parent, string name, float x, float y, float w, float h) =>
            UIFactory.Rect(parent, name, Vector2.up, Vector2.up, new Vector2(x, -y), new Vector2(w, h));

        static void Place(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
        }

        internal static void Remove(GameObject go)
        {
            go.SetActive(false);
            UnityEngine.Object.Destroy(go);
        }
    }
}

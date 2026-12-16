using System.Collections.Generic;
using Primal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Primal.Gameplay
{
    /// <summary>
    /// The hammer's structure menu, shown while right mouse is held. Resting the cursor on a category opens it; resting
    /// it on a structure draws it up on the blueprint with what it takes; letting go of right mouse picks the structure under
    /// the cursor. Laid out as the inventory is: the same two sheets of hide in the same place, structures where the pack
    /// is and the chosen structure where the survivor is. Hides the HUD while open; reopens on the category last shown.
    /// </summary>
    public sealed class BuildingMenu : MonoBehaviour
    {
        // the inventory window's measures (InventoryPanel): a 496 × 560 pack sheet and a 500-wide survivor sheet
        const float Head = 64, Pad = 24, H = 560, LeftW = 496, RightW = 500, Gap = 2 * 16 * Paper.Texel + 10;
        const float CatW = 140, GridX = Pad + CatW + 10, Slot = 92, ColStride = 100, RowStride = 128;
        const int Cols = 3, Cells = 9, MaxCosts = 4;
        const float PrintH = 200, CostTop = 368, CostH = 38, CostStride = 42;
        static readonly string[] CategoryNames = { "Foundations", "Walls", "Framing", "Roofs", "Stairs & Steps", "Fencing", "Camp" };
        static readonly Color Ink = HudStyle.Ink, Faint = HudStyle.InkFaint, Rule = HudStyle.InkRule, Gold = HudStyle.Gold,
            Cream = new Color(1f, .95f, .78f), RowFill = new Color(.12f, .075f, .045f, .07f), Short = HudStyle.InkHurt;

        RectTransform root; Inventory inventory; Transform canvas;
        readonly List<(CanvasGroup group, float alpha)> hud = new List<(CanvasGroup, float)>();
        readonly List<(RectTransform rect, Text label, RawImage tab, BuildCategory category)> categories = new List<(RectTransform, Text, RawImage, BuildCategory)>();
        readonly (RectTransform rect, SlotPlate plate, RawImage icon, Text label, GameObject frame)[] cells = new (RectTransform, SlotPlate, RawImage, Text, GameObject)[Cells];
        readonly BuildingDefinition[] cellDefs = new BuildingDefinition[Cells];
        readonly List<(GameObject row, RawImage icon, Text name, Text need, Text have)> costRows = new List<(GameObject, RawImage, Text, Text, Text)>();
        RawImage drawing, plan, side; Text heading, title, about;
        BuildCategory category; BuildingDefinition shown, current; bool opened;
        static readonly Dictionary<BuildingDefinition, Texture2D[]> prints = new Dictionary<BuildingDefinition, Texture2D[]>(); // three views, then the grid icon
        static Texture2D tabTexture;

        public bool Open => root && root.gameObject.activeSelf;
        /// <summary>The structure under the cursor right now, if any.</summary>
        public BuildingDefinition Hovered { get; private set; }

        public void Bind(Transform canvas, Inventory pack)
        {
            inventory = pack; this.canvas = canvas;
            root = UIFactory.Stretch(canvas, "Building menu");
            UIFactory.StretchLabel(UIFactory.Image(root, "Veil", new Color(.03f, .022f, .015f, .5f)).rectTransform); // the inventory's veil
            var room = UIFactory.Stretch(root, "Above the hotbar"); room.offsetMin = new Vector2(0, 160); // where the inventory window sits
            var window = UIFactory.Rect(room, "Building window", new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(LeftW + Gap + RightW, H));
            var left = Sheet(window, "Structures", 0, LeftW);
            var right = Sheet(window, "Blueprint sheet", LeftW + Gap, RightW);

            // structures: title, categories, grid
            var build = Label(left, "Build", Theme.Navigation, 26, Ink, Pad, 0, 120, Head); build.fontStyle = FontStyle.Bold;
            Line(left, "Underline", Pad, Head - 3, build.preferredWidth, 3, Gold);
            heading = Label(left, "", Theme.Sans, 16, Faint, LeftW - Pad - 200, 0, 200, Head, TextAnchor.MiddleRight);
            Line(left, "Rule", Pad - 6, Head, LeftW - 2 * Pad + 12, 1, Rule);
            for (int i = 0; i < CategoryNames.Length; i++)
            {
                var row = Box(left, CategoryNames[i], Pad - 8, Head + Pad + i * 46, CatW, 40);
                var tab = new GameObject("Tab", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>(); tab.transform.SetParent(row, false);
                tab.texture = TabTexture(); tab.raycastTarget = false; UIFactory.StretchLabel(tab.rectTransform);
                var label = Label(row, CategoryNames[i], Theme.Navigation, 19, Ink, 10, 0, CatW - 10, 40);
                categories.Add((row, label, tab, (BuildCategory)i));
            }
            Line(left, "Divider", GridX - 6, Head + Pad, 1, 3 * RowStride - 12, Rule);
            for (int i = 0; i < Cells; i++)
            {
                var cell = Box(left, "Slot " + i, GridX + 4 + i % Cols * ColStride, Head + Pad + i / Cols * RowStride, Slot, Slot);
                var plate = Add<SlotPlate>(cell);
                var frame = UIFactory.Stretch(cell, "Selected").gameObject;
                UIFactory.StretchLabel(UIFactory.Image(frame.transform, "Wash", new Color(Cream.r, Cream.g, Cream.b, .14f)).rectTransform);
                Outline(frame.transform, Cream, 3);
                var icon = Add<RawImage>(UIFactory.Stretch(cell, "Icon")); icon.rectTransform.offsetMin = Vector2.one * 3; icon.rectTransform.offsetMax = Vector2.one * -3;
                var label = Label(cell, "", Theme.Navigation, 14, Ink, -6, Slot + 2, Slot + 12, 32, TextAnchor.UpperCenter);
                label.horizontalOverflow = HorizontalWrapMode.Wrap; label.lineSpacing = .85f;
                cells[i] = (cell, plate, icon, label, frame);
            }
            float x = Pad; // compact key hints, in the inventory tabs' manner
            x = Hint(left, x, "RMB", "Release to select"); x = Hint(left, x, "G", "Snap"); x = Hint(left, x, "R", "Rotate"); Hint(left, x, "LMB", "Place blueprint");

            // the chosen structure: blueprint, name, description, materials
            float w = RightW - 2 * Pad;
            var print = Box(right, "Blueprint", Pad, Pad, w, PrintH);
            var sheet = Add<PanelGraphic>(print); sheet.blueprint = true; sheet.tear = 6; sheet.burn = 5; sheet.outset = 4;
            float small = (PrintH - 24) / 2, sx = w - 12 - small, big = PrintH - 16; // square, as the drawings are
            drawing = Add<RawImage>(Box(print, "Elevation", (sx - 10 - big) / 2, 8, big, big));
            plan = Add<RawImage>(Box(print, "Plan", sx, 8, small, small));
            side = Add<RawImage>(Box(print, "Side", sx, 16 + small, small, small));
            Line(print, "Views rule", sx - 10, 12, 1, PrintH - 24, Paper.ChalkRule);
            title = Label(right, "", Theme.Navigation, 28, Ink, Pad, Pad + PrintH + 10, w, 40); title.fontStyle = FontStyle.Bold;
            about = Label(right, "", Theme.Navigation, 17, Faint, Pad, Pad + PrintH + 52, w, 54, TextAnchor.UpperLeft); about.horizontalOverflow = HorizontalWrapMode.Wrap;
            Line(right, "Materials rule", Pad - 6, CostTop - 32, w + 12, 1, Rule);
            Label(right, "REQUIRED", Theme.Display, 12, Faint, Pad + 4, CostTop - 28, 140, 24, TextAnchor.MiddleLeft, 1.4f);
            Label(right, "NEED", Theme.Display, 12, Faint, Pad + w - 150, CostTop - 28, 60, 24, TextAnchor.MiddleCenter, 1.4f);
            Label(right, "YOU CARRY", Theme.Display, 12, Faint, Pad + w - 84, CostTop - 28, 84, 24, TextAnchor.MiddleCenter, 1.4f);
            for (int i = 0; i < MaxCosts; i++)
            {
                var row = Box(right, "Material " + i, Pad, CostTop + i * CostStride, w, CostH);
                UIFactory.StretchLabel(UIFactory.Image(row, "Fill", RowFill).rectTransform);
                var icon = Add<RawImage>(Box(row, "Icon", 6, 3, CostH - 6, CostH - 6));
                var name = Label(row, "", Theme.Navigation, 19, Ink, CostH + 8, 0, w - CostH - 160, CostH);
                var need = Label(row, "", Theme.Navigation, 19, Ink, w - 150, 0, 60, CostH, TextAnchor.MiddleCenter);
                Line(row, "Divider", w - 86, 8, 1, CostH - 16, Rule);
                var have = Label(row, "", Theme.Navigation, 19, Ink, w - 84, 0, 84, CostH, TextAnchor.MiddleCenter);
                costRows.Add((row.gameObject, icon, name, need, have));
            }
            Preload();
            Canvas.ForceUpdateCanvases(); // paint the sheets of hide and blueprint now, not on the first opening
            root.gameObject.SetActive(false);
        }

        // ---------- layout (InventoryPanel's helpers) ----------

        static RectTransform Sheet(Transform window, string name, float x, float w)
        {
            var r = Box(window, name, x, 0, w, H); Add<PanelGraphic>(r); return r;
        }
        static RectTransform Box(Transform parent, string name, float x, float y, float w, float h) =>
            UIFactory.Rect(parent, name, new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, -y), new Vector2(w, h));
        static T Add<T>(RectTransform r) where T : Graphic
        {
            if (!r.GetComponent<CanvasRenderer>()) r.gameObject.AddComponent<CanvasRenderer>(); // custom graphics do not bring one
            var g = r.gameObject.AddComponent<T>(); g.raycastTarget = false; return g;
        }
        static Text Label(Transform parent, string text, Font font, float size, Color color, float x, float y, float w, float h, TextAnchor align = TextAnchor.MiddleLeft, float spacing = 0)
        {
            var t = UIFactory.Label(parent, text, font, size, color, align, spacing); var r = t.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1); r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
            t.supportRichText = true; return t;
        }
        static void Line(Transform parent, string name, float x, float y, float w, float h, Color c) => UIFactory.StretchLabel(UIFactory.Image(Box(parent, name, x, y, w, h), "Line", c).rectTransform);
        static void Outline(Transform parent, Color c, float w)
        {
            void Edge(string n, Vector2 min, Vector2 max, Vector2 offMin, Vector2 offMax)
            {
                var r = UIFactory.Image(parent, n, c).rectTransform; r.anchorMin = min; r.anchorMax = max; r.offsetMin = offMin; r.offsetMax = offMax;
            }
            Edge("Top", new Vector2(0, 1), Vector2.one, new Vector2(0, -w), Vector2.zero); Edge("Bottom", Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, w));
            Edge("Left", Vector2.zero, new Vector2(0, 1), Vector2.zero, new Vector2(w, 0)); Edge("Right", new Vector2(1, 0), Vector2.one, new Vector2(-w, 0), Vector2.zero);
        }
        /// <summary>A key in the tabs' small capitals and what it does; returns where the next one starts.</summary>
        static float Hint(Transform parent, float x, string key, string action)
        {
            const float y = H - Pad - 22;
            var k = Label(parent, key, Theme.Display, 13, Ink, x, y, 60, 22, TextAnchor.MiddleLeft, 1.2f); float kw = k.preferredWidth; k.rectTransform.sizeDelta = new Vector2(kw, 22);
            var a = Label(parent, action, Theme.Sans, 15, Faint, x + kw + 6, y, 200, 22); float aw = a.preferredWidth; a.rectTransform.sizeDelta = new Vector2(aw, 22);
            return x + kw + 6 + aw + 18;
        }

        /// <summary>The chosen category's tab: a darker strip of hide, pointed toward the structures.</summary>
        static Texture2D TabTexture()
        {
            if (tabTexture) return tabTexture;
            const int w = 80, h = 22; var px = new Color[w * h]; var tone = new Color(.47f, .35f, .19f);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                float tip = w - 1 - Mathf.Abs(y + .5f - h / 2f);
                float blot = Mathf.PerlinNoise(x / 18f, y / 18f + 5), grain = Mathf.PerlinNoise(x / 3f + 31, y / 3f + 17);
                var c = tone * (.9f + blot * .14f + grain * .08f) * (y < 2 || y > h - 3 ? .86f : 1);
                px[y * w + x] = Paper.Quantize(c, x, y, x > tip ? 0 : .55f);
            }
            tabTexture = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Category tab", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            tabTexture.SetPixels(px); tabTexture.Apply(false, true); return tabTexture;
        }

        // ---------- state ----------

        public void Show(BuildingDefinition selected)
        {
            current = selected; Hovered = null;
            if (!Open) { hud.Clear(); foreach (Transform t in canvas) if (t != root) { var g = t.GetComponent<CanvasGroup>(); if (!g) g = t.gameObject.AddComponent<CanvasGroup>(); hud.Add((g, g.alpha)); } } // the HUD and hotbar step aside
            root.gameObject.SetActive(true); root.SetAsLastSibling();
            ShowCategory(opened ? category : selected ? selected.category : FirstCategory(), true); // the category last looked at, once there is one
            opened = true;
            Detail(selected && selected.category == category && selected.Known ? selected : cellDefs[0]);
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            UIAudio.Select();
        }

        /// <summary>Hides the menu and returns what was under the cursor.</summary>
        public BuildingDefinition Close()
        {
            if (!Open) return null;
            root.gameObject.SetActive(false); foreach (var h in hud) if (h.group) h.group.alpha = h.alpha; hud.Clear();
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            var pick = Hovered; Hovered = null; return pick;
        }

        static BuildCategory FirstCategory() { foreach (var d in BuildingDefinition.All) if (d.Known) return d.category; return 0; }

        void ShowCategory(BuildCategory which, bool force = false)
        {
            if (which == category && !force) return;
            category = which; row = 0; listed.Clear();
            foreach (var def in BuildingDefinition.All) if (def.category == which && def.Known) listed.Add(def);
            Fill();
            foreach (var c in categories)
            {
                bool on = c.category == which;
                c.tab.enabled = on; c.label.fontStyle = on ? FontStyle.Bold : FontStyle.Normal; c.label.color = on ? Ink : Faint;
            }
        }

        readonly List<BuildingDefinition> listed = new List<BuildingDefinition>();
        int row;

        /// <summary>Shows three rows of the category; the mouse wheel moves the window down the rest.</summary>
        void Fill()
        {
            int rows = (listed.Count + Cols - 1) / Cols; row = Mathf.Clamp(row, 0, Mathf.Max(0, rows - Cells / Cols));
            heading.text = CategoryNames[Mathf.Clamp((int)category, 0, CategoryNames.Length - 1)];
            for (int i = 0; i < Cells; i++)
            {
                int at = row * Cols + i;
                var def = at < listed.Count ? listed[at] : null; cellDefs[i] = def;
                cells[i].rect.gameObject.SetActive(def);
                cells[i].icon.texture = def ? Print(def, IconView) : null;
                cells[i].label.text = def ? def.displayName : "";
            }
        }

        void Detail(BuildingDefinition def)
        {
            shown = def;
            drawing.enabled = plan.enabled = side.enabled = def;
            for (int i = 0; i < Cells; i++) cells[i].frame.SetActive(def && cellDefs[i] == def);
            if (!def) { title.text = about.text = ""; foreach (var r in costRows) r.row.SetActive(false); return; }
            drawing.texture = Print(def, 0); plan.texture = Print(def, 1); side.texture = Print(def, 2);
            title.text = def.displayName; about.text = def.description;
            var costs = def.Costs;
            for (int i = 0; i < costRows.Count; i++)
            {
                var r = costRows[i]; r.row.SetActive(i < costs.Length);
                if (i >= costs.Length) continue;
                var c = costs[i]; int have = inventory ? inventory.Count(c.item) : 0;
                r.icon.texture = ItemIcons.Get(c.item);
                r.name.text = Items.Get(c.item).name; r.need.text = "×" + c.count;
                r.have.text = have.ToString(); r.have.color = have >= c.count ? Ink : Short;
            }
        }

        // ---------- pictures: baked by PRIMAL/Building/Bake Blueprint Textures ----------

        public const string BlueprintFolder = "Blueprints";
        /// <summary>Pictures 0..2 are the chalk views; this one is the grid icon.</summary>
        public const int IconView = 3;
        public static string BlueprintPath(BuildingDefinition def, int view) => BlueprintFolder + "/" + def.id + "_" + view;

        /// <summary>Loads everything the menu and placement preview show, so neither stalls the first time. Runs as the player spawns.</summary>
        static void Preload()
        {
            foreach (var def in BuildingDefinition.All)
            {
                var t = new Texture2D[IconView + 1];
                for (int view = 0; view <= IconView; view++)
                    if (!(t[view] = Resources.Load<Texture2D>(BlueprintPath(def, view))))
                        Debug.LogWarning("[Primal] Missing " + BlueprintPath(def, view) + ": run PRIMAL/Building/Bake Blueprint Textures.");
                prints[def] = t;
                foreach (var c in def.Costs) ItemIcons.Get(c.item);
                _ = def.Model; _ = def.ModelTexture;
            }
        }

        static Texture2D Print(BuildingDefinition def, int view) => prints.TryGetValue(def, out var t) ? t[view] : null;

        void LateUpdate() { if (Open) foreach (var h in hud) if (h.group) h.group.alpha = 0; } // after the HUD sets its own fades

        void Update()
        {
            if (!Open) return;
            Vector2 mouse = Input.mousePosition;
            foreach (var c in categories) if (RectTransformUtility.RectangleContainsScreenPoint(c.rect, mouse)) { if (c.category != category) UIAudio.Hover(); ShowCategory(c.category); break; }
            float wheel = Input.mouseScrollDelta.y;
            if (wheel != 0) { int before = row; row -= (int)Mathf.Sign(wheel); Fill(); if (row != before) UIAudio.Hover(); }
            BuildingDefinition over = null;
            for (int i = 0; i < Cells; i++)
            {
                var def = cellDefs[i]; if (!def) continue;
                bool hit = RectTransformUtility.RectangleContainsScreenPoint(cells[i].rect, mouse);
                if (hit) over = def;
                float target = hit ? .7f : def == current ? .4f : 0;
                cells[i].plate.Emphasis = Mathf.MoveTowards(cells[i].plate.Emphasis, target, Time.unscaledDeltaTime * 8);
            }
            if (over != Hovered) { Hovered = over; if (over) { UIAudio.Hover(); Detail(over); } }
            if (!Hovered && (shown ? shown.category != category : cellDefs[0] != null)) Detail(cellDefs[0]);
        }
    }
}

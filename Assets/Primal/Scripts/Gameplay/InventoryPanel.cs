using System.Collections.Generic;
using Primal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Primal.Gameplay
{
    /// <summary>Rendered item icon + quantity (lower right), scaled to whatever slot it sits in. Shared by the hotbar and the inventory grid.</summary>
    public sealed class SlotView
    {
        readonly RawImage icon; readonly Text count;
        readonly ConditionBar wear;
        Image progressTrack, progressFill;
        public SlotView(Transform slot)
        {
            float size = ((RectTransform)slot).rect.width;
            icon = new GameObject("Item", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            icon.transform.SetParent(slot, false); icon.raycastTarget = false;
            UIFactory.StretchLabel(icon.rectTransform); icon.rectTransform.offsetMin = Vector2.one * size * .04f; icon.rectTransform.offsetMax = Vector2.one * -size * .04f;
            var lift = icon.gameObject.AddComponent<Shadow>(); lift.effectColor = new Color(0, 0, 0, .4f); lift.effectDistance = new Vector2(1.5f, -1.5f); // a cast shadow lifts the icon off the paper
            count = UIFactory.Label(slot, "", Theme.Sans, Mathf.Max(13, Mathf.Round(size * .21f)), Theme.Text, TextAnchor.LowerRight);
            var r = count.rectTransform; UIFactory.StretchLabel(r); r.offsetMin = new Vector2(0, size * .05f); r.offsetMax = new Vector2(-size * .09f, 0);
            count.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, .8f);
            wear = new ConditionBar(slot, "Durability");
            var w = wear.Rect; w.anchorMin = Vector2.zero; w.anchorMax = Vector2.right; w.pivot = Vector2.zero;
            w.offsetMin = new Vector2(size * .1f, size * .07f); w.offsetMax = new Vector2(-size * .1f, size * .07f + Mathf.Max(4, size * .06f));
            wear.Visible = false;
        }
        public float Scale { set => icon.rectTransform.localScale = Vector3.one * value; }
        public float Alpha { set { icon.color = new Color(1, 1, 1, value); var c = count.color; c.a = value; count.color = c; wear.Alpha = value; } }
        public void ShowCraft(ItemStack stack, float progress)
        {
            if (stack.Empty)
            {
                if (progressTrack) progressTrack.gameObject.SetActive(false);
                return;
            }
            if (!progressTrack)
            {
                progressTrack = UIFactory.Image(icon.transform.parent, "Crafting progress", new Color(.14f, .09f, .045f, .65f));
                var track = progressTrack.rectTransform;
                track.anchorMin = Vector2.zero; track.anchorMax = Vector2.right;
                track.pivot = Vector2.zero;
                track.offsetMin = new Vector2(5, 5); track.offsetMax = new Vector2(-5, 9);
                progressFill = UIFactory.Image(track, "Fill", HudStyle.Gold);
                UIFactory.StretchLabel(progressFill.rectTransform);
            }
            Show(stack);
            wear.Visible = false; // the crafting progress sits where it would
            Alpha = .42f;
            progressTrack.gameObject.SetActive(true);
            progressFill.rectTransform.anchorMax = new Vector2(progress, 1);
        }
        public void Show(ItemStack s) => Show(s, s.Empty ? 0 : s.count);
        public void Show(ItemStack s, int amount)
        {
            bool has = s.item != ItemId.None && amount > 0;
            icon.texture = has ? ItemIcons.Get(s) : null; icon.enabled = has;
            count.text = has && amount > 1 ? amount.ToString() : "";
            int durability = has ? Items.CraftDurability(s.item) : 0;
            wear.Visible = durability > 0;
            if (durability > 0) wear.Value = 1 - s.craftWear / (float)durability;
        }
    }

    /// <summary>A thin gauge of how much is left, running green through yellow to red.</summary>
    public sealed class ConditionBar
    {
        static readonly Color Good = new Color(.42f, .62f, .20f), Fair = new Color(.88f, .68f, .14f), Poor = new Color(.74f, .20f, .12f);
        public static Color Colour(float left) => left > .5f ? Color.Lerp(Fair, Good, (left - .5f) * 2) : Color.Lerp(Poor, Fair, left * 2);
        public readonly RectTransform Rect;
        readonly Image fill; readonly CanvasGroup fade;
        public ConditionBar(Transform parent, string name)
        {
            var track = UIFactory.Image(parent, name, new Color(.10f, .07f, .045f, .8f));
            Rect = track.rectTransform; fade = Rect.gameObject.AddComponent<CanvasGroup>(); fade.blocksRaycasts = false;
            fill = UIFactory.Image(Rect, "Fill", Good);
            UIFactory.StretchLabel(fill.rectTransform);
            fill.rectTransform.offsetMin = Vector2.one; fill.rectTransform.offsetMax = -Vector2.one;
        }
        public float Value { set { float left = Mathf.Clamp01(value); fill.rectTransform.anchorMax = new Vector2(left, 1); fill.enabled = left > 0; fill.color = Colour(left); } }
        public bool Visible { set { if (Rect.gameObject.activeSelf != value) Rect.gameObject.SetActive(value); } }
        public float Alpha { set => fade.alpha = value; }
    }

    /// <summary>Inventory, live survivor preview, and the hand or station recipe sheet.</summary>
    // after CharacterPresentation's LateUpdate so the preview shows this frame's pose; PauseMenu (-200) still sees Esc first
    [DefaultExecutionOrder(1000)]
    public sealed class InventoryPanel : MonoBehaviour
    {
        static readonly Color Ink = HudStyle.Ink, Faint = HudStyle.InkFaint, Gold = HudStyle.Gold, Hurt = HudStyle.InkHurt, Bone = HudStyle.Bone;
        const float SlotSize = 80, Stride = 92, Head = 64, Pad = 24, VitalsH = 58; // window slots, 12 apart; the HUD hotbar keeps SlotPlate.Size
        const float Edge = 16 * Paper.Texel, Gap = 2 * Edge + 10; // each sheet's torn margin lies outside its content; a narrow gap between the two
        const int Columns = 5;
        const float GridW = Stride * (Columns - 1) + SlotSize, GridH = Stride * 4 + SlotSize;
        const float PackW = GridW + 2 * Pad, GridX = Pad, SurvW = 500, SurvH = Head + Pad + GridH + Pad; // both sheets are SurvH tall
        const int PreviewLayer = 30;
        static readonly string[] PartNames = { "Head", "Torso", "Left arm", "Right arm", "Left leg", "Right leg" };
        // four clothing slots down the left of the survivor, four utility slots down the right
        static readonly Wear[] LeftSlots = { Wear.Head, Wear.Torso, Wear.Legs, Wear.Feet }, RightSlots = { Wear.Hands, Wear.Waist, Wear.Back, Wear.Neck };
        static string SlotName(Wear w) => w == Wear.Torso ? "Upper body" : w.ToString();

        Inventory inventory; PlayerInteraction hands; LocalPlayerInput input; AnatomicalHealth health; PlayerSurvival survival; PlayerStamina stamina; GameplayHud hud; Canvas canvas;
        RectTransform[] hits;
        SlotPlate[] plates;
        SlotView[] views;
        Graphic[] placeholders;
        GameObject root, packPage, survivorSheet, stationSheet, stationStorage; RectTransform overlay, bounds, room;
        CraftingPanel handCrafting, stationCrafting;
        PlayerCrafting crafter;
        CraftStation station;
        uint stationId;
        BuildingPiece bench;
        bool showingCrafting;
        Text stationName, stationCapacity, stationNotice, storageTitle;
        GameObject stationTools;
        bool chest; uint lidSite; // the open storage chest, and the one whose lid this player asked to be raised
        Text capacity;
        sealed class TabView { public RectTransform hit; public Text label, key; public Image line; }
        TabView inventoryTab, craftingTab, storageTab, stationCraftTab, stationFindingsTab, survivorTab, findingsTab;
        // a research table's slots sit after the workbench's in the window's slot list, and map to the start of its storage
        static int ResearchUi => Inventory.Size + Workbench.End;
        ResearchStation research; ResearchPanel researchPanel;
        EngramPanel knowledgePage; FindingsPanel findingsPage; GameObject survivorPage;
        // survivor sheet: survivor and findings. Station sheet: storage (or research), recipes (or engrams), findings
        int survivorShown, stationShown;
        bool showingKnowledge => survivorShown > 0;
        // tooltip
        RectTransform tip; Text tipText;
        // durability and sharpness gauges under the tooltip's text
        const float GaugeRow = 18, GaugeLabel = 82;
        readonly Text[] gaugeNames = new Text[2]; readonly ConditionBar[] gauges = new ConditionBar[2];
        // survivor
        Text condition, climateLine;
        sealed class Meter { public Text label; public RectTransform fill; public Image bar; }
        Meter food, water, energy;
        int hoveredPart = -1;
        // drag state
        int dragFrom = -1, dragCount, dragButton; RectTransform ghost; SlotView ghostView;
        Recipe pressedRecipe;
        Vector3 pressPosition;
        bool draggingRecipe;
        // live character preview
        RectTransform previewArea; RawImage previewImage; Camera previewCamera; RenderTexture previewTexture; Light keyLight;
        float yaw, figureHeight = 1.75f; bool rotating; Vector3 lastMouse;

        public bool Open => root.activeSelf;

        public void Bind(Inventory owner, LocalPlayerInput localInput, GameplayHud gameplayHud)
        {
            inventory = owner; hands = owner.GetComponent<PlayerInteraction>(); input = localInput; hud = gameplayHud; canvas = GetComponent<Canvas>();
            int slots = ResearchUi + ResearchTable.Capacity;
            hits = new RectTransform[slots];
            plates = new SlotPlate[slots];
            views = new SlotView[slots];
            placeholders = new Graphic[slots];
            crafter = owner.GetComponent<PlayerCrafting>();
            health = owner.GetComponent<AnatomicalHealth>(); survival = owner.GetComponent<PlayerSurvival>(); stamina = owner.GetComponent<PlayerStamina>();
            root = UIFactory.Stretch(transform, "Inventory").gameObject;
            // the map's veil, lighter: the world stays readable behind the sheets
            var veil = UIFactory.Image(root.transform, "Veil", new Color(.03f, .022f, .015f, .5f)); UIFactory.StretchLabel(veil.rectTransform);
            const float total = PackW + Gap + SurvW;
            room = UIFactory.Stretch(root.transform, "Above the hotbar"); room.offsetMin = new Vector2(0, 160); // the hotbar, its lift and the item name stay clear
            var window = UIFactory.Rect(room, "Inventory window", new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(total, SurvH));
            bounds = window;
            var pack = Section(window, "Pack", 0, PackW, SurvH);
            var survivor = Section(window, "Survivor", PackW + Gap, SurvW, SurvH);
            survivorSheet = survivor.gameObject;
            BuildPack(pack);
            BuildSurvivor(survivor);
            handCrafting = new CraftingPanel(Box(pack, "Hand crafting", 0, Head, PackW, SurvH - Head), inventory, true);
            handCrafting.Hide();
            BuildStation(Section(window, "Workbench", PackW + Gap, SurvW, SurvH));
            for (int i = 0; i < Inventory.HotbarSize; i++) { plates[i] = hud.Plate(i); hits[i] = plates[i].rectTransform; views[i] = hud.HotbarView(i); }

            overlay = UIFactory.Stretch(transform, "Inventory overlay");
            tip = UIFactory.Rect(overlay, "Tooltip", Vector2.zero, new Vector2(0, 1), Vector2.zero, new Vector2(10, 10));
            var sheet = Add<PanelGraphic>(tip); sheet.tear = 5; sheet.burn = 4; sheet.outset = 3;
            tipText = Label(tip, "", Theme.Sans, 16, Ink, 16, 12, 10, 10, TextAnchor.UpperLeft);
            tipText.supportRichText = true; tipText.horizontalOverflow = HorizontalWrapMode.Overflow; tipText.verticalOverflow = VerticalWrapMode.Overflow; tipText.lineSpacing = 1.1f;
            for (int i = 0; i < 2; i++)
            {
                gaugeNames[i] = Label(tip, i == 0 ? "Durability" : "Sharpness", Theme.Sans, 14, Ink, 16, 0, GaugeLabel, GaugeRow);
                gauges[i] = new ConditionBar(tip, i == 0 ? "Durability bar" : "Sharpness bar");
                var g = gauges[i].Rect; g.anchorMin = g.anchorMax = g.pivot = new Vector2(0, 1);
            }
            tip.gameObject.SetActive(false);
            ghost = UIFactory.Rect(overlay, "Dragged item", Vector2.zero, new Vector2(.5f, .5f), Vector2.zero, new Vector2(SlotSize, SlotSize));
            ghostView = new SlotView(ghost); ghost.gameObject.SetActive(false);
            inventory.Changed += Refresh; crafter.Changed += Refresh; Refresh(); root.SetActive(false); overlay.gameObject.SetActive(false);
        }

        // ---------- layout ----------

        static RectTransform Box(Transform parent, string name, float x, float y, float w, float h) =>
            UIFactory.Rect(parent, name, new Vector2(0, 1), new Vector2(0, 1), new Vector2(x, -y), new Vector2(w, h));
        static T Add<T>(RectTransform r) where T : Graphic
        {
            if (!r.GetComponent<CanvasRenderer>()) r.gameObject.AddComponent<CanvasRenderer>();
            var g = r.gameObject.AddComponent<T>(); g.raycastTarget = false; return g;
        }
        static RectTransform Section(Transform parent, string name, float x, float w, float h)
        {
            var r = Box(parent, name, x, 0, w, h); Add<PanelGraphic>(r);
            UIFactory.StretchLabel(UIFactory.Image(Box(r, "Rule", Pad - 6, Head, w - 2 * Pad + 12, 1), "Line", HudStyle.InkRule).rectTransform);
            return r;
        }
        static Text Label(Transform parent, string text, Font font, float size, Color color, float x, float y, float w, float h, TextAnchor align = TextAnchor.MiddleLeft, float spacing = 0)
        {
            var t = UIFactory.Label(parent, text, font, size, color, align, spacing); var r = t.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1); r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
            return t;
        }
        static string KeyName(string action)
        {
            foreach (var b in GameSettings.Data.bindings) if (b.action == action) return b.key.ToString().ToUpperInvariant();
            return "";
        }
        static bool Over(RectTransform r) => RectTransformUtility.RectangleContainsScreenPoint(r, Input.mousePosition, null);
        static string Hex(Color c) => ColorUtility.ToHtmlStringRGBA(c);

        SlotPlate Plate(Transform parent, string name, float x, float y, float size) => Add<SlotPlate>(Box(parent, name, x, y, size, size));

        void Slot(Transform parent, int index, float x, float y, Wear gear = Wear.None)
        {
            var plate = Plate(parent, gear != Wear.None ? SlotName(gear) + " slot" : "Slot " + index, x, y, SlotSize);
            if (gear != Wear.None)
            {
                var glyph = Add<GearGlyph>(UIFactory.Stretch(plate.rectTransform, gear + " silhouette"));
                glyph.kind = gear; glyph.color = new Color(Ink.r, Ink.g, Ink.b, .3f); placeholders[index] = glyph;
            }
            plates[index] = plate; hits[index] = plate.rectTransform; views[index] = new SlotView(plate.transform);
        }

        TabView Tab(Transform panel, string text, string key, float x)
        {
            var hit = Box(panel, text + " tab", x, 0, 10, Head);
            var label = Label(hit, text, Theme.Navigation, 26, Ink, 0, 0, 10, Head); label.fontStyle = FontStyle.Bold;
            float w = label.preferredWidth; label.rectTransform.sizeDelta = new Vector2(w, Head);
            var keyText = Label(hit, key, Theme.Display, 12, Faint, w + 8, 2, 40, Head, TextAnchor.MiddleLeft, 1.2f);
            float total = w + 8 + keyText.preferredWidth; hit.sizeDelta = new Vector2(total, Head);
            var line = UIFactory.Image(Box(hit, "Underline", 0, Head - 3, total, 3), "Line", Gold);
            UIFactory.StretchLabel(line.rectTransform);
            return new TabView { hit = hit, label = label, key = keyText, line = line };
        }

        void BuildPack(RectTransform panel)
        {
            inventoryTab = Tab(panel, "Inventory", KeyName("Inventory"), Pad);
            craftingTab = Tab(panel, "Crafting", KeyName("Crafting"), Pad + inventoryTab.hit.sizeDelta.x + 28);
            capacity = Label(panel, "", Theme.Sans, 16, Faint, PackW - Pad - 80, 0, 80, Head, TextAnchor.MiddleRight);
            capacity.supportRichText = true;

            var page = Box(panel, "Pack page", GridX, Head + Pad, GridW, GridH);
            packPage = page.gameObject;
            for (int i = 0; i < Inventory.PackSize; i++)
                Slot(page, Inventory.HotbarSize + i, i % Columns * Stride, i / Columns * Stride);
        }

        void BuildStation(RectTransform panel)
        {
            stationSheet = panel.gameObject;
            storageTab = Tab(panel, "Inventory", "", Pad);
            stationCraftTab = Tab(panel, "Crafting", "", Pad + storageTab.hit.sizeDelta.x + 28);
            stationFindingsTab = Tab(panel, "Findings", "", 0);
            stationName = Label(panel, "", Theme.Sans, 16, Faint, SurvW - Pad - 172, 0, 172, Head, TextAnchor.MiddleRight);
            stationCrafting = new CraftingPanel(Box(panel, "Station recipes", 0, Head, SurvW, SurvH - Head), inventory, false);
            stationCrafting.Hide();

            var storage = Box(panel, "Workbench inventory", 0, Head, SurvW, SurvH - Head);
            stationStorage = storage.gameObject;
            storageTitle = Label(storage, "Material storage", Theme.Navigation, 20, Ink, Pad, 10, 240, 26);
            stationCapacity = Label(storage, "", Theme.Sans, 16, Faint, SurvW - Pad - 72, 10, 72, 26, TextAnchor.MiddleRight);
            for (int i = 0; i < Workbench.MaterialCount; i++)
                Slot(storage, Inventory.Size + Workbench.First + i, Pad + i % Columns * Stride, 44 + i / Columns * Stride);

            const float toolsTop = 328;
            var tools = Box(storage, "Tool rack", 0, 0, SurvW, SurvH - Head); // a storage chest has no tool rack
            stationTools = tools.gameObject;
            UIFactory.StretchLabel(UIFactory.Image(Box(tools, "Tool section rule", Pad, toolsTop, SurvW - 2 * Pad, 1),
                "Line", HudStyle.InkRule).rectTransform);
            Label(tools, "Installed tools", Theme.Navigation, 20, Ink, Pad, toolsTop + 7, 230, 26);
            for (int i = 0; i < Workbench.Tools.Length; i++)
            {
                int index = Inventory.Size + Workbench.ToolsStart + i;
                float x = Pad + i * (SurvW - 2 * Pad) / Workbench.Tools.Length;
                Slot(tools, index, x, toolsTop + 40);
                var plate = plates[index];
                plate.scrap = true;
                var silhouette = Add<RawImage>(UIFactory.Stretch(plate.transform, "Required tool"));
                silhouette.texture = ItemIcons.Get(Workbench.Tools[i]);
                silhouette.color = new Color(.85f, .75f, .58f, .25f);
                silhouette.transform.SetAsFirstSibling();
                placeholders[index] = silhouette;
                Label(tools, Items.Get(Workbench.Tools[i]).name, Theme.Sans, 15, Ink,
                    x - 7, toolsTop + 121, SlotSize + 14, 20, TextAnchor.MiddleCenter);
            }
            stationNotice = Label(storage, "", Theme.Sans, 14, Ink, Pad, toolsTop + 146, SurvW - 2 * Pad, 18);
            BuildResearch(panel);
            stationSheet.SetActive(false);
        }

        /// <summary>A research table's page: one sample, and an instrument rack laid out like the workbench's tools.</summary>
        // ponytail: built for the first station; give each its own rack when a later age adds a table with other instruments
        void BuildResearch(RectTransform panel)
        {
            var table = Box(panel, "Research table", 0, Head, SurvW, SurvH - Head);
            Slot(table, ResearchUi, Pad, ResearchPanel.SampleTop);
            plates[ResearchUi].scrap = true;
            var uses = KnowledgeCatalog.Stations.Length > 0 ? KnowledgeCatalog.Stations[0].instruments : new string[0];
            for (int i = 0; i < uses.Length; i++)
            {
                int index = ResearchUi + 1 + i; string use = uses[i];
                float x = Pad + i * (SurvW - 2 * Pad) / uses.Length;
                Slot(table, index, x, ResearchPanel.InstrumentsTop + 40);
                var plate = plates[index]; plate.scrap = true;
                var typical = System.Array.Find(KnowledgeCatalog.Instruments, n => n.use == use);
                if (typical != null)
                {
                    var silhouette = Add<RawImage>(UIFactory.Stretch(plate.transform, "Typical instrument"));
                    silhouette.texture = ItemIcons.Get(typical.Item); silhouette.color = new Color(.85f, .75f, .58f, .25f);
                    silhouette.transform.SetAsFirstSibling(); placeholders[index] = silhouette;
                }
                Label(table, KnowledgeCatalog.CapabilityName(use), Theme.Sans, 15, Ink, x - 7, ResearchPanel.InstrumentsTop + 121, SlotSize + 14, 20, TextAnchor.MiddleCenter);
            }
            researchPanel = new ResearchPanel(table, inventory.GetComponent<PlayerResearch>(), inventory.GetComponent<PlayerKnowledge>());
            researchPanel.Hide();
        }

        /// <summary>A window slot as an index into the open station's storage.</summary>
        int Storage(int slot) => slot >= ResearchUi ? (research == null || ResearchTable.First + slot - ResearchUi >= ResearchTable.End(research) ? -1 : ResearchTable.First + slot - ResearchUi)
            : research != null ? -1 : slot - Inventory.Size;

        /// <summary>The storage index as the crafter's transfer takes it (pack slots unchanged).</summary>
        int Transfer(int slot) => slot < Inventory.Size ? slot : Inventory.Size + Storage(slot);

        void BuildSurvivor(RectTransform sheet)
        {
            survivorTab = Tab(sheet, "Survivor", "", Pad);
            findingsTab = Tab(sheet, "Engrams", KeyName("Knowledge"), Pad + survivorTab.hit.sizeDelta.x + 28);
            var mind = inventory.GetComponent<PlayerKnowledge>();
            knowledgePage = new EngramPanel(Box(sheet, "Engrams", 0, Head, SurvW, SurvH - Head), mind);
            findingsPage = new FindingsPanel(Box(sheet, "Findings", 0, Head, SurvW, SurvH - Head), mind, engram =>
            {
                knowledgePage.Select(engram.id);
                ShowStationTab(1);
            }, () => research != null);
            knowledgePage.Hide(); findingsPage.Hide();
            var panel = Box(sheet, "Survivor page", 0, 0, SurvW, SurvH);
            survivorPage = panel.gameObject;
            condition = Label(panel, "", Theme.Display, 13, Faint, SurvW - Pad - 200, 0, 200, Head, TextAnchor.MiddleRight, 1.4f);
            climateLine = Label(panel, "", Theme.Sans, 14, Faint, SurvW - Pad - 320, Head + 6, 320, 20, TextAnchor.MiddleRight); climateLine.supportRichText = true;
            // the figure ends above the vitals row, so nothing is drawn over it
            float bottom = SurvH - VitalsH;
            previewArea = Box(panel, "Preview", 1, Head + 1, SurvW - 2, bottom - Head - 38); // 36 for the level strip under it
            previewImage = Add<RawImage>(UIFactory.Stretch(previewArea, "Character"));
            float column = Stride * (LeftSlots.Length - 1) + SlotSize, top = Head + (bottom - Head - column) / 2;
            for (int i = 0; i < LeftSlots.Length; i++)
            {
                Slot(panel, Inventory.Carry + (int)LeftSlots[i] - 1, Pad, top + i * Stride, LeftSlots[i]);
                Slot(panel, Inventory.Carry + (int)RightSlots[i] - 1, SurvW - Pad - SlotSize, top + i * Stride, RightSlots[i]);
            }

            UIFactory.StretchLabel(UIFactory.Image(Box(panel, "Vitals rule", Pad - 6, bottom, SurvW - 2 * Pad + 12, 1), "Line", HudStyle.InkRule).rectTransform);
            // level and experience, between the gear columns just above the vitals
            float levelX = Pad + SlotSize + 16, levelW = SurvW - 2 * levelX;
            levelLine = Label(panel, "", Theme.Sans, 14, Ink, levelX, bottom - 32, levelW, 20, TextAnchor.MiddleCenter);
            var levelTrack = UIFactory.Image(Box(panel, "Experience", levelX, bottom - 10, levelW, 4), "Track", HudStyle.InkRule);
            UIFactory.StretchLabel(levelTrack.rectTransform);
            levelFill = UIFactory.Image(levelTrack.transform, "Fill", Ink).rectTransform; UIFactory.StretchLabel(levelFill);
            float w = (SurvW - 2 * Pad - 2 * 20) / 3;
            food = Vital(panel, "Food", Pad, bottom + 10, w); water = Vital(panel, "Water", Pad + w + 20, bottom + 10, w); energy = Vital(panel, "Stamina", Pad + 2 * (w + 20), bottom + 10, w);

            var size = previewArea.sizeDelta * 2;
            previewTexture = new RenderTexture((int)size.x, (int)size.y, 24, RenderTextureFormat.ARGB32) { name = "Inventory preview", antiAliasing = 4 };
            previewImage.texture = previewTexture;
            previewCamera = new GameObject("Inventory preview camera").AddComponent<Camera>(); previewCamera.enabled = false;
            previewCamera.clearFlags = CameraClearFlags.SolidColor; previewCamera.backgroundColor = Color.clear; previewCamera.cullingMask = 1 << PreviewLayer;
            previewCamera.fieldOfView = 24; previewCamera.nearClipPlane = .1f; previewCamera.farClipPlane = 20; previewCamera.targetTexture = previewTexture;
            // warm studio key that only touches the preview layer, so the survivor reads the same at noon and at night
            keyLight = new GameObject("Inventory preview key").AddComponent<Light>(); keyLight.transform.SetParent(previewCamera.transform, false);
            keyLight.type = LightType.Directional; keyLight.color = new Color(1f, .88f, .72f); keyLight.intensity = 1.2f; keyLight.shadows = LightShadows.None;
            keyLight.cullingMask = 1 << PreviewLayer; keyLight.transform.localRotation = Quaternion.Euler(30, 34, 0); keyLight.enabled = false;
        }

        // a label and value over a thin inked bar
        Meter Vital(Transform panel, string name, float x, float y, float w)
        {
            var label = Label(panel, name, Theme.Sans, 15, Faint, x, y, w, 22); label.supportRichText = true;
            var track = UIFactory.Image(Box(panel, name + " bar", x, y + 28, w, 6), "Track", HudStyle.InkRule); UIFactory.StretchLabel(track.rectTransform);
            var bar = UIFactory.Image(track.transform, "Fill", Ink); var fill = bar.rectTransform;
            fill.anchorMin = Vector2.zero; fill.anchorMax = Vector2.one; fill.pivot = new Vector2(0, .5f); fill.offsetMin = fill.offsetMax = Vector2.zero;
            return new Meter { label = label, fill = fill, bar = bar };
        }

        // ---------- behaviour ----------

        void ShowTab(bool crafting, bool keepRecipeDrag = false)
        {
            if (!keepRecipeDrag) EndDrag();
            Tip(null);
            rotating = false;
            hoveredPart = -1;
            showingCrafting = crafting;
            packPage.SetActive(!showingCrafting);
            if (showingCrafting) handCrafting.Show(null, 0);
            else handCrafting.Hide();
            survivorSheet.SetActive(station == null);
            if (station == null) FrameFigure();
            stationSheet.SetActive(station != null);
            inventoryTab.key.text = KeyName("Inventory");
            craftingTab.key.text = KeyName("Crafting");
            Style(inventoryTab, !showingCrafting, false);
            Style(craftingTab, showingCrafting, false);
            hud.VitalsVisible = station != null;
        }

        void ShowStationTab(int page)
        {
            EndDrag();
            Tip(null);
            stationShown = page;
            bool table = research != null;
            stationStorage.SetActive(!table && page == 0);
            if (!table && page == 1) stationCrafting.Show(station, stationId); else stationCrafting.Hide();
            if (table && page == 0) researchPanel.Show(); else researchPanel.Hide();
            if (table) ShowKnowledge(page, stationSheet);
            Style(storageTab, page == 0, false);
            Style(stationCraftTab, page == 1, false);
            Style(stationFindingsTab, page == 2, false);
        }

        void ShowSurvivorTab(int page)
        {
            Tip(null);
            rotating = false;
            hoveredPart = -1;
            survivorShown = page;
            survivorPage.SetActive(page == 0);
            ShowKnowledge(page, survivorSheet);
            if (page == 0) FrameFigure();
            findingsTab.key.text = KeyName("Knowledge");
            Style(survivorTab, page == 0, false);
            Style(findingsTab, page == 1, false);
        }

        /// <summary>The engrams (1) or findings (2) on whichever sheet is open.</summary>
        void ShowKnowledge(int page, GameObject sheet)
        {
            if (page == 1) knowledgePage.Show(sheet.transform); else knowledgePage.Hide();
            if (page == 2) findingsPage.Show(sheet.transform); else findingsPage.Hide();
        }

        static void Style(TabView tab, bool active, bool hover)
        {
            tab.label.color = active ? Ink : hover ? new Color(Ink.r, Ink.g, Ink.b, .85f) : Faint;
            tab.line.enabled = active;
        }

        bool MayOpen => inventory.GetComponent<PlayerMotor>().controlsReady && !input.DebugOpen && !input.UiOpen
            && !input.Resting && !health.IsIncapacitated && (!hands || !hands.PickingUp);

        internal bool OpenStation(BuildingPiece piece, CraftStation station)
        {
            if (Open || !MayOpen || !Workbench.Is(station) && ResearchTable.Of(piece) == null && !piece.def.IsChest
                || !CraftingRules.AtStation(piece.Id, station, inventory.transform.position)) return false;
            SetOpen(true, true, station, piece.Id);
            return true;
        }

        /// <summary>Raises the lid of the chest at <paramref name="site"/> for everyone (0: lowers the one raised before).</summary>
        void Lid(uint site)
        {
            if (site == lidSite) return;
            var world = BuildingWorld.Instance;
            var from = inventory.transform.position;
            if (world && lidSite != 0) world.Submit(new BuildOp { kind = BuildOpKind.Toggle, piece = lidSite, count = 0 }, from);
            if (world && site != 0) world.Submit(new BuildOp { kind = BuildOpKind.Toggle, piece = site, count = 1 }, from);
            lidSite = site;
        }

        static void Relabel(TabView tab, string text)
        {
            tab.label.text = text;
            float w = tab.label.preferredWidth; tab.label.rectTransform.sizeDelta = new Vector2(w, Head);
            tab.key.rectTransform.anchoredPosition = new Vector2(w + 8, tab.key.rectTransform.anchoredPosition.y);
            float total = w + 8 + tab.key.preferredWidth; tab.hit.sizeDelta = new Vector2(total, Head);
            tab.line.rectTransform.parent.GetComponent<RectTransform>().sizeDelta = new Vector2(total, 3);
        }

        void SetOpen(bool open, bool crafting = false, CraftStation station = null, uint site = 0)
        {
            if (!open)
            {
                EndDrag(); rotating = false; hoveredPart = -1;
                handCrafting.Hide(); stationCrafting.Hide();
            }
            this.station = station;
            stationId = site;
            bench = null;
            research = null;
            if (station != null) Workbench.TryGetStorage(site, inventory.transform.position, out bench, out research);
            chest = Workbench.IsChest(bench);
            Lid(open && chest ? site : 0);
            if (research != null) researchPanel.Open(bench, research, site);
            else researchPanel.Hide();
            root.SetActive(open); overlay.gameObject.SetActive(open); overlay.SetAsLastSibling(); input.UiOpen = open; // dragged item above the hotbar
            Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked; Cursor.visible = open;
            if (open)
            {
                ShowTab(crafting && station == null);
                if (station == null) ShowSurvivorTab(0);
                if (station != null)
                {
                    Relabel(storageTab, research != null ? "Research" : chest ? "Chest" : "Inventory");
                    Relabel(stationCraftTab, research != null ? "Engrams" : "Crafting");
                    stationFindingsTab.hit.gameObject.SetActive(research != null);
                    storageTab.hit.gameObject.SetActive(bench);
                    stationCraftTab.hit.gameObject.SetActive(!chest);
                    stationTools.SetActive(!chest);
                    storageTitle.text = chest ? "Stored items" : "Material storage";
                    stationCraftTab.hit.anchoredPosition = new Vector2(bench ? Pad + storageTab.hit.sizeDelta.x + 28 : Pad, 0);
                    stationFindingsTab.hit.anchoredPosition = new Vector2(stationCraftTab.hit.anchoredPosition.x + stationCraftTab.hit.sizeDelta.x + 28, 0);
                    stationName.text = research != null ? "" : station.name; // three tabs fill the heading and say what it is
                    ShowStationTab(bench ? 0 : 1);
                }
                yaw = 0;
            }
            else hud.VitalsVisible = true;
            Refresh();
        }

        void Update()
        {
            if (!inventory) return;
            bool typing = Open && pressedRecipe == null && (handCrafting.SearchFocused || stationCrafting.SearchFocused || knowledgePage.SearchFocused || findingsPage.SearchFocused || researchPanel != null && researchPanel.NameFocused);
            bool inventoryKey = !typing && LocalPlayerInput.Pressed("Inventory");
            bool craftingKey = !typing && LocalPlayerInput.Pressed("Crafting");
            bool knowledgeKey = !typing && LocalPlayerInput.Pressed("Knowledge");
            if (!Open)
            {
                if ((inventoryKey || craftingKey || knowledgeKey) && MayOpen) { SetOpen(true, craftingKey); if (knowledgeKey) ShowSurvivorTab(1); }
                else
                {
                    if (crafter.Destination >= 0 && crafter.Destination < Inventory.HotbarSize)
                        views[crafter.Destination].ShowCraft(crafter.Preview, crafter.Progress);
                    return;
                }
            }
            else if (station != null && !CraftingRules.AtStation(stationId, station, inventory.transform.position))
            {
                SetOpen(false);
                return;
            }
            else if (knowledgeKey && station == null)
            {
                if (survivorShown == 1 && pressedRecipe == null) { SetOpen(false); return; }
                ShowSurvivorTab(1);
            }
            else if (inventoryKey || craftingKey)
            {
                if (craftingKey != showingCrafting) ShowTab(craftingKey, pressedRecipe != null);
                else if (pressedRecipe == null && (station == null || inventoryKey)) { SetOpen(false); return; }
            }
            if (Input.GetKeyDown(KeyCode.Escape)) { SetOpen(false); return; }
            if (health.IsIncapacitated) { SetOpen(false); Cursor.lockState = CursorLockMode.None; Cursor.visible = true; return; }
            float scale = Mathf.Min(1, (room.rect.width - 44) / bounds.rect.width, (room.rect.height - 40) / bounds.rect.height);
            bounds.localScale = Vector3.one * Mathf.Max(.2f, scale);
            if (handCrafting.Visible) handCrafting.Tick();
            if (stationCrafting.Visible) stationCrafting.Tick();
            if (knowledgePage.Visible) knowledgePage.Tick();
            if (findingsPage.Visible) findingsPage.Tick();
            if (research != null) researchPanel.Tick();

            int hover = SlotUnderCursor();
            bool recipeInput = RecipeDrag(hover);
            if (!recipeInput && hover >= 0 && hover == crafter.Destination && Input.GetMouseButtonDown(1))
                crafter.Cancel();
            if (!recipeInput)
            {
                Drag(hover);
                if (dragFrom < 0 && !typing) AssignHotbar(hover);
                if (dragFrom < 0 && hover >= 0 && hover < Inventory.Size && hover != crafter.Destination && hands && Input.GetMouseButtonDown(1) && Anatomy.CanSharpen(StackAt(hover))) hands.Sharpen(hover);
                if (dragFrom < 0 && hover >= 0 && hover < Inventory.Size && hands && !typing && LocalPlayerInput.Pressed("Drop Item"))
                    hands.Drop(hover, Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ? int.MaxValue : 1);
                Tabs();
            }
            if (station == null)
            {
                if (!recipeInput && !showingKnowledge) Rotate(hover);
                ShowStats();
            }
            Refresh(hover);
            hoveredPart = !recipeInput && !showingKnowledge && hover < 0 && PartUnderCursor(out var part)
                && (dragFrom < 0 || CanTreatWith(StackAt(dragFrom).item)) ? (int)part : -1;
            if (dragFrom < 0 && hoveredPart >= 0 && hands && Input.GetMouseButtonDown(1)) hands.Unwrap((BodyPart)hoveredPart);
            Tip(recipeInput ? null : dragFrom >= 0 ? TreatTip() : hover >= 0 ? ItemTip(hover)
                : hoveredPart >= 0 ? BodyTip((BodyPart)hoveredPart) : handCrafting.HoverTip(),
                !recipeInput && dragFrom < 0 && hover >= 0 && hover != crafter.Destination ? StackAt(hover) : default);
        }

        void Tabs()
        {
            bool click = dragFrom < 0 && Input.GetMouseButtonDown(0);
            bool overInventory = Over(inventoryTab.hit), overCrafting = Over(craftingTab.hit);
            if (click && overInventory && showingCrafting) ShowTab(false);
            if (click && overCrafting && !showingCrafting) ShowTab(true);
            Style(inventoryTab, !showingCrafting, overInventory);
            Style(craftingTab, showingCrafting, overCrafting);
            if (station == null)
            {
                bool overSurvivor = Over(survivorTab.hit), overFindings = Over(findingsTab.hit);
                int page = overSurvivor ? 0 : overFindings ? 1 : survivorShown;
                if (click && page != survivorShown) ShowSurvivorTab(page);
                Style(survivorTab, survivorShown == 0, overSurvivor);
                Style(findingsTab, survivorShown == 1, overFindings);
                return;
            }

            bool overStorage = bench && Over(storageTab.hit), overStationCraft = !chest && Over(stationCraftTab.hit);
            bool overStationFindings = research != null && Over(stationFindingsTab.hit);
            int wanted = overStorage ? 0 : overStationCraft ? 1 : overStationFindings ? 2 : stationShown;
            if (click && wanted != stationShown) ShowStationTab(wanted);
            Style(storageTab, stationShown == 0, overStorage);
            Style(stationCraftTab, stationShown == 1, overStationCraft);
            Style(stationFindingsTab, stationShown == 2, overStationFindings);
        }

        int SlotUnderCursor()
        {
            for (int i = hits.Length - 1; i >= 0; i--)
                if (hits[i] && hits[i].gameObject.activeInHierarchy && Over(hits[i])) return i;
            return -1;
        }

        bool RecipeDrag(int hover)
        {
            if (pressedRecipe == null)
            {
                if (dragFrom >= 0 || !Input.GetMouseButtonDown(0)) return false;
                pressedRecipe = handCrafting.HoveredRecipe(true);
                if (pressedRecipe == null) return false;
                pressPosition = Input.mousePosition;
                return true;
            }

            if ((Input.mousePosition - pressPosition).sqrMagnitude > 36) draggingRecipe = true;
            if (draggingRecipe)
            {
                ghostView.Show(new ItemStack { item = pressedRecipe.outputs[0].Item, count = pressedRecipe.outputs[0].count });
                ghost.anchoredPosition = Input.mousePosition / canvas.scaleFactor;
                ghost.gameObject.SetActive(true);
                ghost.SetAsLastSibling();
            }
            if (Input.GetMouseButtonUp(0))
            {
                if (draggingRecipe)
                {
                    if (hover >= 0 && hover < Inventory.Size) crafter.StartCraft(pressedRecipe, 0, hover);
                }
                else if (handCrafting.HoveredRecipe() == pressedRecipe) crafter.StartCraft(pressedRecipe, 0);
                EndDrag();
            }
            return true;
        }

        // ---------- tooltip ----------

        string ItemTip(int slot)
        {
            if (slot < 0) return null;
            bool stationSlot = slot >= Inventory.Size;
            if (!stationSlot && slot == crafter.Destination)
                return $"<b>{Items.Name(crafter.Preview)}</b>\nCrafting · {Pct(crafter.Progress)}";
            var s = StackAt(slot);
            if (s.Empty && stationSlot && research != null)
            {
                int at = Storage(slot);
                var use = System.Array.Find(KnowledgeCatalog.Capabilities, c => c.id == ResearchTable.Use(research, at));
                return use == null ? $"<b>Sample</b>\n<color=#{Hex(Faint)}>Place a material or artifact here to study it.</color>"
                    : $"<b>{use.name}</b>\n<color=#{Hex(Faint)}>{use.about}</color>";
            }
            if (s.Empty && stationSlot)
            {
                int tool = slot - Inventory.Size - Workbench.ToolsStart;
                return tool >= 0 ? $"<b>{Items.Get(Workbench.Tools[tool]).name}</b>\nInstall this tool to use it in workbench recipes." : null;
            }
            if (s.Empty) return slot >= Inventory.Carry ? $"<color=#{Hex(Faint)}>{SlotName(Inventory.SlotWear(slot))}</color>" : null;
            var info = Items.Get(s.item);
            // what it is: kind, weight of meat, stack, where it is worn
            var facts = new List<string>();
            if (!string.IsNullOrEmpty(info.kind)) facts.Add(info.kind);
            if (FoodData.Has(s.food) && s.item != ItemId.Pelt) facts.Add($"{s.food.TotalMeat:0.00} kg");
            if (s.count > 1) facts.Add($"{s.count}/{info.maxStack}");
            if (s.item == ItemId.Waterskin) facts.Add(s.water <= 0 ? "Empty" : $"{s.water}/{PlayerInteraction.SkinWashes} washes of {(s.purity >= 95 ? "clean running" : s.purity >= 80 ? "sea" : "still, dirty")} water");

            if (s.item == ItemId.WateringVessel) facts.Add(s.water <= 0 ? "Empty" : $"{s.water}/{PlayerInteraction.WaterCapacity(s.item)} pourings");
            var armour = Anatomy.MaterialOf(s.item);
            if (armour == Anatomy.ArmorMaterial.Steel) facts.Add($"Steel plate: turns blades, points and shot; softens blows. Weighs {Anatomy.WornMass(s.item):0.#} kg: slows you, shortens jumps and tires you faster");
            else if (armour != Anatomy.ArmorMaterial.None) facts.Add(armour == Anatomy.ArmorMaterial.Leather ? "Leather: turns edges, slows points, little against blunt blows"
                : armour == Anatomy.ArmorMaterial.Wool ? "Wool: softens blunt blows, little against edges and points"
                : armour == Anatomy.ArmorMaterial.Wood ? $"Carved wood: turns edges and points, a club still bruises through. Weighs {Anatomy.WornMass(s.item):0.#} kg"
                : armour == Anatomy.ArmorMaterial.Fur ? "Fur: turns edges and slows points about as leather does, a little softer under a club"
                : armour == Anatomy.ArmorMaterial.Thatch ? "Plaited grass: cushions blows, a blade parts it" : "Woven fibre: light padding");
            if (info.wear != Wear.None) facts.Add(SlotName(info.wear));
            if (info.wear != Wear.None) facts.Add(ClimateFacts(s.item));
            var sb = new System.Text.StringBuilder($"<b>{Items.Name(s)}</b>");
            if (facts.Count > 0) sb.Append($"\n<color=#{Hex(Faint)}>{string.Join(" · ", facts)}</color>");
            if (Reserved(slot)) sb.Append($"\n<color=#{Hex(Gold)}>Reserved for crafting</color>");
            if (!string.IsNullOrEmpty(info.about) && !FoodData.Has(s.food)) sb.Append($"\n<color=#{Hex(Faint)}>{info.about}</color>");
            // what it can do, each with its key
            void Action(string key, string what) => sb.Append($"\n<color=#{Hex(Gold)}>{key}</color> <color=#{Hex(Faint)}>{what}</color>");
            if (bench)
            {
                Action("Shift+Click", stationSlot ? "Move to pack" : research != null ? "Move to table" : chest ? "Move to chest" : "Move to workbench");
                if (stationSlot) return sb.ToString();
            }
            else
            {
                bool worn = slot >= Inventory.Carry;
                Action("Shift+Click", worn ? "Unequip" : info.wear != Wear.None ? "Equip" : slot < Inventory.HotbarSize ? "Move to pack" : "Move to hotbar");
            }
            Action($"1-{Inventory.HotbarSize}", "Assign to hotbar slot");
            if (PlayerSurvival.Edible(s)) Action("Right-click", "Eat (held)");
            if (s.item == ItemId.Waterskin) { Action("Right-click", "Fill it (held, standing in water), or drink from it"); Action("Drag", "Onto a bare wound to wash it"); }
            if (s.item == ItemId.WateringVessel) Action("Right-click", "Fill it (held, standing in water)");
            if (s.item == ItemId.Torch) Action(KeyName("Interact"), "Light it (held, at a burning campfire)");
            if (s.item == ItemId.LitTorch) Action("Right-click", "Put it out (held)");
            if (Crop.Planted(s.item) != null) Action("Left-click", "Plant it (held, in cultivated soil)");
            if (Anatomy.CanSharpen(s)) Action("Right-click", inventory.Count(ItemId.Stone) > 0 ? "Sharpen on a stone (wears the tool a little)" : "Sharpen: needs a stone in the pack");
            string drop = KeyName("Drop Item"); Action(drop.Length > 0 ? drop : "Drop", s.count > 1 ? "Drop one · Ctrl all" : "Drop");
            return sb.ToString();
        }

        // ---------- quick moves ----------

        /// <summary>Shift-click: worn gear comes off into the pack, wearables go on, anything else crosses between hotbar and pack.</summary>
        void QuickMove(int slot)
        {
            var stack = StackAt(slot);
            if (stack.Empty) return;
            if (bench)
            {
                if (slot >= Inventory.Size) SendTo(slot, Inventory.HotbarSize, Inventory.Carry);
                else if (research != null)
                {
                    // to the sample if it can be studied, else to the instrument slot it suits
                    for (int i = ResearchUi; i < hits.Length; i++)
                        if (Storage(i) >= 0 && (StackAt(i).Empty || StackAt(i).item == stack.item) && MoveSlot(slot, i)) return;
                }
                else
                {
                    int tool = System.Array.IndexOf(Workbench.Tools, stack.item);
                    if (!chest && tool >= 0 && MoveSlot(slot, Inventory.Size + Workbench.ToolsStart + tool)) return;
                    SendTo(slot, Inventory.Size + Workbench.First, Inventory.Size + Workbench.ToolsStart);
                }
                return;
            }
            if (slot >= Inventory.Carry) { SendTo(slot, Inventory.HotbarSize, Inventory.Carry); SendTo(slot, 0, Inventory.HotbarSize); return; }
            var wear = Items.Get(stack.item).wear;
            if (wear != Wear.None && inventory.Move(slot, Inventory.Carry + (int)wear - 1)) return;
            if (slot < Inventory.HotbarSize) SendTo(slot, Inventory.HotbarSize, Inventory.Carry); else SendTo(slot, 0, Inventory.HotbarSize);
        }

        // stacks first, then empty slots, in [from, to); never swaps with a different item
        void SendTo(int slot, int from, int to)
        {
            var source = StackAt(slot);
            if (source.Empty) return;
            for (int pass = 0; pass < 2; pass++)
                for (int i = from; i < to; i++)
                {
                    var there = StackAt(i);
                    if (pass == 0 ? there.Empty || there.item != source.item : !there.Empty) continue;
                    if (MoveSlot(slot, i)) return;
                }
        }

        /// <summary>A number key exchanges a pack slot and the corresponding hotbar slot.</summary>
        void AssignHotbar(int hover)
        {
            if (hover < Inventory.HotbarSize || hover >= Inventory.Carry) return;
            for (int i = 0; i < Inventory.HotbarSize; i++)
                if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i))) { inventory.SwapHotbar(hover, i); return; }
        }

        void Tip(string text, ItemStack item = default)
        {
            if (string.IsNullOrEmpty(text)) { if (tip.gameObject.activeSelf) tip.gameObject.SetActive(false); return; }
            tip.gameObject.SetActive(true); tipText.text = text;
            tipText.horizontalOverflow = HorizontalWrapMode.Overflow;
            int durability = item.Empty ? 0 : Items.CraftDurability(item.item);
            bool edged = !item.Empty && Anatomy.EdgeLife(item.item) > 0;
            int rows = (durability > 0 ? 1 : 0) + (edged ? 1 : 0);
            float w = Mathf.Min(tipText.preferredWidth, 300) + 2; // long descriptions wrap instead of stretching the tip across the screen
            if (rows > 0) w = Mathf.Max(w, 200);
            tipText.horizontalOverflow = HorizontalWrapMode.Wrap; tipText.rectTransform.sizeDelta = new Vector2(w, 10);
            float h = tipText.preferredHeight;
            tipText.rectTransform.sizeDelta = new Vector2(w, h);
            float below = 12 + h + 4;
            for (int i = 0; i < 2; i++)
            {
                bool shown = i == 0 ? durability > 0 : edged;
                gaugeNames[i].enabled = shown; gauges[i].Visible = shown;
                if (!shown) continue;
                gaugeNames[i].rectTransform.anchoredPosition = new Vector2(16, -below);
                gauges[i].Rect.anchoredPosition = new Vector2(16 + GaugeLabel, -below - 5);
                gauges[i].Rect.sizeDelta = new Vector2(w - GaugeLabel, 8);
                gauges[i].Value = i == 0 ? 1 - item.craftWear / (float)durability : Anatomy.Sharpness(item);
                below += GaugeRow;
            }
            var size = new Vector2(w + 32, h + 24 + (rows > 0 ? 4 + rows * GaugeRow : 0)); if (tip.sizeDelta != size) tip.sizeDelta = size;
            var screen = overlay.rect.size; var p = (Vector2)Input.mousePosition / canvas.scaleFactor + new Vector2(18, -18);
            if (p.x + tip.sizeDelta.x > screen.x) p.x -= tip.sizeDelta.x + 36; // flip left at the screen edge
            if (p.y - tip.sizeDelta.y < 0) p.y = tip.sizeDelta.y;
            tip.anchoredPosition = p; tip.SetAsLastSibling();
        }

        ItemStack StackAt(int slot) => slot < Inventory.Size ? inventory.slots[slot] : !bench || Storage(slot) < 0 ? default : Workbench.Slots(bench)[Storage(slot)];
        bool Reserved(int slot) => slot < Inventory.Size ? inventory.Reserved(slot)
            : bench && Storage(slot) >= 0 && CraftPlan.Contains(bench.CraftReservation, Storage(slot));
        bool MoveSlot(int from, int to, int count = int.MaxValue, bool apply = true)
        {
            if (apply && from < Inventory.Size && to >= Inventory.Size) inventory.SetTorch(from, false); // put away in a chest, it goes out
            return from < Inventory.Size && to < Inventory.Size ? inventory.Move(from, to, count, apply)
            : (from < Inventory.Size || Storage(from) >= 0) && (to < Inventory.Size || Storage(to) >= 0) && crafter.MoveAtBench(stationId, Transfer(from), Transfer(to), count, apply);
        }

        // ---------- dragging ----------

        void Drag(int hover)
        {
            if (dragFrom >= 0)
            {
                var source = StackAt(dragFrom);
                if (source.Empty) { EndDrag(); return; }
                dragCount = Mathf.Min(dragCount, source.count);
                ghost.anchoredPosition = Input.mousePosition / canvas.scaleFactor;
                if (Input.GetMouseButtonUp(dragButton))
                {
                    if (hover >= 0) MoveSlot(dragFrom, hover, dragCount);
                    else if (WoundUnderCursor(out var part) && hands) { if (inventory.slots[dragFrom].item == ItemId.Waterskin) hands.Pour(dragFrom, part); else hands.Treat(dragFrom, part); }
                    // let go outside the window and the hotbar: onto the ground
                    else if (dragFrom < Inventory.Size && hands && !Over(bounds) && !Over((RectTransform)plates[0].transform.parent)) hands.Drop(dragFrom, dragCount);
                    EndDrag();
                }
                return;
            }
            int button = Input.GetMouseButtonDown(0) ? 0 : Input.GetMouseButtonDown(1) ? 1 : -1;
            if (button < 0 || hover < 0 || StackAt(hover).Empty || Reserved(hover)) return;
            if (button == 0 && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))) { QuickMove(hover); return; }
            var stack = StackAt(hover);
            dragFrom = hover; dragButton = button;
            dragCount = button == 1 ? (stack.count + 1) / 2 : Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ? 1 : stack.count;
            ghostView.Show(stack, dragCount); ghost.anchoredPosition = Input.mousePosition / canvas.scaleFactor;
            ghost.gameObject.SetActive(true); ghost.SetAsLastSibling();
        }

        // the body part drawn under the cursor on the live figure
        bool PartUnderCursor(out BodyPart part)
        {
            part = default;
            if (station != null || !Over(previewArea)) return false;
            var body = inventory.GetComponentInChildren<CharacterPresentation>();
            RectTransformUtility.ScreenPointToLocalPointInRectangle(previewArea, Input.mousePosition, null, out var local);
            return body && body.PartAt(previewCamera, Rect.PointToNormalized(previewArea.rect, local), out part);
        }
        static bool CanTreatWith(ItemId item) => item == ItemId.Waterskin || MedicalCare.Is(item);

        // A treatment dragged over the live figure aims at the body part under the cursor.
        bool WoundUnderCursor(out BodyPart part)
        {
            part = default;
            return dragFrom >= 0 && dragFrom < Inventory.Size && CanTreatWith(inventory.slots[dragFrom].item) && PartUnderCursor(out part);
        }
        string TreatTip()
        {
            if (!WoundUnderCursor(out var part)) return null;
            string title = $"<b>{PartNames[(int)part]}</b>\n";
            var item = inventory.slots[dragFrom].item;
            if (item == ItemId.Waterskin)
                return title + (hands && hands.CanPour(dragFrom, part) ? $"<color=#{Hex(Gold)}>Release to wash the wound</color>" : $"<color=#{Hex(Faint)}>{(inventory.slots[dragFrom].water <= 0 ? "The waterskin is empty" : health.Bandaged(part) ? "Take the bandage off first" : "No open wound to wash")}</color>");
            string refusal = MedicalCare.Refusal(health, part, item);
            return title + (refusal == null ? $"<color=#{Hex(Gold)}>{MedicalCare.Promise(item)}</color>" : $"<color=#{Hex(Faint)}>{refusal}</color>");
        }

        void EndDrag()
        {
            dragFrom = -1;
            pressedRecipe = null;
            draggingRecipe = false;
            if (ghost) ghost.gameObject.SetActive(false);
        }

        void Rotate(int hover)
        {
            if (dragFrom < 0 && hover < 0 && Input.GetMouseButtonDown(0) && Over(previewArea)) { rotating = true; lastMouse = Input.mousePosition; }
            if (!rotating) return;
            if (!Input.GetMouseButton(0)) { rotating = false; return; }
            yaw += (Input.mousePosition.x - lastMouse.x) * .45f; lastMouse = Input.mousePosition;
        }

        void Refresh() => Refresh(-1);
        void Refresh(int hover)
        {
            if (!root) return;
            bool dragging = Open && (dragFrom >= 0 || draggingRecipe);
            int used = 0, stored = 0;
            int end = bench ? hits.Length : Inventory.Size;
            for (int i = 0; i < end; i++)
            {
                if (views[i] == null || i >= Inventory.Size && Storage(i) < 0) continue;
                var stack = StackAt(i);
                if (i >= Inventory.HotbarSize && i < Inventory.Carry && !stack.Empty) used++;
                if (research == null && i >= Inventory.Size + Workbench.First && i < Inventory.Size + Workbench.ToolsStart && !stack.Empty) stored++;
                var preview = i == crafter.Destination ? crafter.Preview : default;
                views[i].Show(stack);
                views[i].Alpha = Open && i == dragFrom ? (dragCount >= stack.count ? .3f : .65f) : 1;
                views[i].ShowCraft(preview, crafter.Progress);
                if (placeholders[i]) placeholders[i].enabled = stack.Empty && preview.Empty;
                bool ok = dragging && i != dragFrom && (draggingRecipe
                    ? i < Inventory.Size && !inventory.Reserved(i) && CraftPlan.CanTarget(inventory.slots, pressedRecipe, i)
                    : MoveSlot(dragFrom, i, dragCount, false));
                var plate = plates[i];
                if (i >= ResearchUi ? ResearchTable.IsInstrument(research, Storage(i)) : i >= Inventory.Size + Workbench.ToolsStart) plate.Emphasis = stack.Empty ? 0 : .75f;
                plate.State = !dragging ? (Open && i == hover ? SlotPlate.Mark.Hover : SlotPlate.Mark.None)
                    : i == dragFrom ? SlotPlate.Mark.None : i == hover ? (ok ? SlotPlate.Mark.Target : SlotPlate.Mark.Refused)
                    : ok ? SlotPlate.Mark.Candidate : SlotPlate.Mark.None;
                var tint = dragging && !ok && i != dragFrom && i != hover ? new Color(.55f, .55f, .55f) : Color.white;
                if (plate.color != tint) plate.color = tint;
            }
            capacity.text = $"<color=#{Hex(Ink)}>{used}</color> / {Inventory.PackSize}";
            if (bench && research == null)
            {
                stationCapacity.text = $"{stored} / {Workbench.MaterialCount}";
                stationNotice.text = crafter.Active != null && crafter.Site == stationId
                    ? $"Making {crafter.Active.Name.ToLowerInvariant()} · {Pct(crafter.Progress)}"
                    : crafter.Notice ?? "";
            }
        }

        // ---------- survivor ----------

        void ShowStats()
        {
            float lowest = 1;
            for (int i = 0; i < 6; i++)
            {
                lowest = Mathf.Min(lowest, health.GetNormalized((BodyPart)i));
                if (health.Bleeding((BodyPart)i) > 0) lowest = Mathf.Min(lowest, .99f);
            }
            condition.text = lowest >= .995f ? "HEALTHY" : lowest > health.criticalThreshold ? "INJURED" : "CRITICAL";
            condition.color = lowest >= .995f ? Faint : lowest > health.criticalThreshold ? Gold : Hurt;
            // felt temperature, how it feels, the air, and what the clothes worn give
            if (health.TryGetComponent(out PlayerTemperature climate))
                climateLine.text = $"<color=#{Hex(climate.Strain >= 1 ? Hurt : climate.Stress != 0 ? Gold : Ink)}>{climate.Describe()}  {climate.Felt:0}°C</color>  ·  air {climate.Air:0}°C  ·  clothing +{climate.Warmth:0.#}°C";

            Show(food, survival ? survival.hunger : 1, survival && survival.hunger < PlayerSurvival.Low);
            Show(water, survival ? survival.thirst : 1, survival && survival.thirst < PlayerSurvival.Low);
            Show(energy, stamina.Current / stamina.maximum, false);
        }

        void Show(Meter m, float v, bool low)
        {
            v = Mathf.Clamp01(v);
            string name = m == food ? "Food" : m == water ? "Water" : "Stamina";
            m.label.text = $"{name}  <color=#{Hex(low ? Hurt : Ink)}>{Mathf.RoundToInt(v * 100)}%</color>";
            m.fill.anchorMax = new Vector2(v, 1); m.bar.color = low ? Hurt : Ink;
        }

        /// <summary>A garment's warmth and weight, and what its material does in wind, rain and sun once the survivor has found it out.</summary>
        string ClimateFacts(ItemId item)
        {
            var c = ClothingClimate.Of(item); var mind = inventory.GetComponent<PlayerKnowledge>();
            bool Knows(string id) => !mind || mind.State.Discovered(id) || health.creative;
            var parts = new List<string> { $"Warmth +{c.warmth:0.#}°C" };
            float kg = Anatomy.WornMass(item); if (kg > 0 && Anatomy.MaterialOf(item) != Anatomy.ArmorMaterial.Steel) parts.Add($"{kg:0.#} kg");
            var m = Anatomy.MaterialOf(item);
            if (m == Anatomy.ArmorMaterial.Leather && Knows("leather.windproof")) parts.Add("keeps out wind and rain, chills when soaked");
            else if (m == Anatomy.ArmorMaterial.Wool && Knows("wool.damp")) parts.Add("stays warm when wet, lets the wind through");
            else if ((m == Anatomy.ArmorMaterial.Fibre || m == Anatomy.ArmorMaterial.Thatch) && Knows("fiber.breathes")) parts.Add("shades and breathes, cool in the heat");
            else if (m == Anatomy.ArmorMaterial.Fur && Knows("driedpelt.warm")) parts.Add("very warm, keeps some warmth when wet");
            else if (m == Anatomy.ArmorMaterial.Steel) parts.Add("heats in the sun");
            return string.Join(", ", parts);
        }

        /// <summary>One body part as the damage system has it: health, wounds, and what the injury costs right now.</summary>
        string BodyTip(BodyPart part)
        {
            var region = health.GetRegion(part); float v = health.GetNormalized(part);
            var sb = new System.Text.StringBuilder($"<b>{PartNames[(int)part]}</b>");
            if (health.Severed(part)) sb.Append($"\n<color=#{Hex(Hurt)}>Severed</color>");
            else
            {
                var tone = v <= health.criticalThreshold ? Hurt : v < .5f ? Gold : Ink;
                sb.Append($"\n<color=#{Hex(tone)}>{(v >= .995f ? "Healthy" : State(v))}  {Mathf.CeilToInt(region.current)} / {Mathf.RoundToInt(region.maximum)}</color>");
            }
            float bleed = health.Bleeding(part), bruise = health.Bruising(part);
            if (bleed > 0) sb.Append($"\n<color=#{Hex(Hurt)}>{(bleed >= .99f ? "Bleeding heavily" : bleed < .4f ? "Bleeding lightly" : "Bleeding")}</color>");
            if (health.Bandaged(part))
            {
                float soaked = health.BandageBlood(part), dirt = health.BandageDirt(part);
                string state = health.Soaked(part) ? "soaked through, replace it" : soaked > .4f ? "bloody" : health.WoundBleeding(part) > 0 ? "holding the bleeding" : "wound closed";
                if (dirt > .5f) state += ", filthy"; else if (dirt > .2f) state += ", dirty";
                sb.Append($"\n<color=#{Hex(health.Soaked(part) ? Hurt : Faint)}>Bandaged · {state}</color>\n<color=#{Hex(Faint)}>Right-click to remove</color>");
            }
            if (bruise > .02f) sb.Append($"\n<color=#{Hex(Faint)}>{(bruise > .4f ? "Badly bruised" : "Bruised")}</color>");
            Lasting(sb, part);
            int arrows = health.Embedded(part);
            var lodged = health.LodgedItem(part); string missile = lodged == ItemId.Arrow ? "arrow" : Items.Get(lodged).name.ToLower();
            if (arrows > 0) sb.Append($"\n<color=#{Hex(Hurt)}>{(arrows > 1 ? arrows + " missiles lodged" : char.ToUpper(missile[0]) + missile.Substring(1) + " lodged")}</color>\n<color=#{Hex(Faint)}>It stems the bleeding, but moving tears the wound."
                + (health.Bandaged(part) ? "" : "\nRight-click to pull it out") + "</color>");
            foreach (Zone zone in System.Enum.GetValues(typeof(Zone)))
                if (health.Pierced(zone) && (zone <= Zone.Face ? part == BodyPart.Head : zone <= Zone.Pelvis ? part == BodyPart.Torso : AnatomicalHealth.IsLimb(part) && (zone <= Zone.Forearm) == (part <= BodyPart.RightArm))) sb.Append($"\n<color=#{Hex(Hurt)}>{Anatomy.Name(zone)}</color>");
            string effect = Effect((int)part);
            if (effect.Length > 0) sb.Append($"\n<color=#{Hex(Faint)}>{effect}</color>");
            return sb.ToString();
        }

        // open wound, broken bone, dirt, infection and how long until it has all mended
        void Lasting(System.Text.StringBuilder sb, BodyPart part)
        {
            float wound = health.Wound(part), bone = health.Fracture(part), dirt = health.Contamination(part), infection = health.Infection(part);
            if (wound > .02f) sb.Append($"\n<color=#{Hex(wound >= .5f ? Hurt : Gold)}>{(health.Severed(part) ? "Open stump" : wound >= .5f ? "Deep wound" : "Cut")}</color>");
            if (bone > .02f) sb.Append($"\n<color=#{Hex(health.Crushed(part) ? Hurt : Gold)}>{(health.Crushed(part) ? "Crushed" : bone < .15f ? "Cracked bone" : "Fractured")}</color>");
            if (health.Splinted(part)) sb.Append($"\n<color=#{Hex(Faint)}>Splinted{(health.Bandaged(part) || health.Embedded(part) > 0 ? "" : " · right-click to remove")}</color>");
            var medicine = health.MedicineItem(part);
            if (medicine != ItemId.None && health.Medicine(part) > 0) sb.Append($"\n<color=#{Hex(Faint)}>{Items.Get(medicine).name} applied</color>");
            if (dirt > .1f) sb.Append($"\n<color=#{Hex(dirt > AnatomicalHealth.InfectionStart ? Hurt : Faint)}>Wound {(dirt > AnatomicalHealth.InfectionStart ? "filthy, festering" : "dirty")} {Pct(dirt)}</color>");
            if (infection > .02f) sb.Append($"\n<color=#{Hex(Hurt)}>{(infection >= .5f ? "Badly infected" : "Infected")} {Pct(infection)}</color>");
            if (part == BodyPart.Torso && health.Fever > 0) sb.Append($"\n<color=#{Hex(Hurt)}>Fever</color>");
            if (wound > .02f || bone > .02f)
            {
                float left = health.RecoveryEstimate(part);
                string mend = float.IsInfinity(left) ? (health.WoundBleeding(part) > 0 ? "cannot close while it bleeds" : "not mending") : "mends in ~" + Mathf.Max(1, Mathf.CeilToInt(left / 60)) + " min";
                sb.Append($"\n<color=#{Hex(Faint)}>Recovery: {mend}{(health.recovery < .7f ? " · slowed: eat, drink, keep warm, sleep" : "")}</color>");
            }
            if (dirt > .1f && health.CanWash(part))
                sb.Append($"\n<color=#{Hex(Faint)}>{(hands && hands.CanRinse(part) ? "Right-click to wash it here" : "Wash it in running water, or with a waterskin")}</color>");
        }

        static string Pct(float v) => Mathf.RoundToInt(v * 100) + "%";

        // what an injury to this part is costing right now
        string Effect(int part)
        {
            if (part == 0) return health.HeadImpairment > .005f ? "Clarity " + Pct(1 - health.HeadImpairment) : "";
            if (part == 1) return health.StaminaCapacity < .995f ? "Max stamina " + Pct(health.StaminaCapacity)
                                : health.StaminaCostMultiplier > 1.01f ? "Effort ×" + health.StaminaCostMultiplier.ToString("0.0") : "";
            if (part < 4) return health.PhysicalEffectiveness < .995f ? "Grip " + Pct(health.PhysicalEffectiveness) : "";
            if (health.Mode != LocomotionMode.Standing) return health.Mode + "  " + Pct(health.MovementMultiplier);
            return health.MovementMultiplier < .995f ? "Speed " + Pct(health.MovementMultiplier) : "";
        }

        string State(float v) => v <= 0 ? "Disabled" : v <= health.criticalThreshold ? "Critical" : v < .5f ? "Injured" : "Weakened";

        // ---------- live preview ----------

        Text levelLine; RectTransform levelFill;
        void ShowLevel()
        {
            var state = inventory.GetComponent<PlayerKnowledge>().State;
            int level = state.Level; bool top = level == KnowledgeState.MaxLevel;
            double from = KnowledgeState.XpFor(level), to = KnowledgeState.XpFor(level + 1);
            levelLine.text = top ? $"Level {level}  ·  {state.xp:0.#} XP" : $"Level {level}  ·  {state.xp:0.#} / {to:0} XP";
            levelFill.anchorMax = new Vector2(top ? 1 : Mathf.Clamp01((float)((state.xp - from) / (to - from))), 1);
        }

        void FrameFigure()
        {
            var renderers = inventory.GetComponentsInChildren<SkinnedMeshRenderer>();
            if (renderers.Length == 0) return;
            var b = renderers[0].bounds; foreach (var r in renderers) b.Encapsulate(r.bounds);
            figureHeight = Mathf.Clamp(b.max.y - inventory.transform.position.y, 1, 2.5f);
        }

        void LateUpdate()
        {
            if (!inventory || !Open || station != null) return;
            ShowLevel();
            var body = inventory.transform;
            var focus = body.position + Vector3.up * figureHeight * .5f;
            float distance = figureHeight * .6f / Mathf.Tan(previewCamera.fieldOfView * .5f * Mathf.Deg2Rad);
            var direction = Quaternion.AngleAxis(yaw, Vector3.up) * Vector3.ProjectOnPlane(body.forward, Vector3.up).normalized;
            previewCamera.transform.position = focus + direction * distance + Vector3.up * figureHeight * .08f;
            previewCamera.transform.LookAt(focus);
            Highlight(hoveredPart); // clears the shell when nothing is hovered
            // only this survivor and what they carry: move their renderers onto the preview layer for this one render
            var renderers = inventory.GetComponentsInChildren<Renderer>();
            var layers = new int[renderers.Length];
            for (int i = 0; i < renderers.Length; i++) { layers[i] = renderers[i].gameObject.layer; renderers[i].gameObject.layer = PreviewLayer; }
            // studio lighting: the world's sun skips the preview layer, a warm sky-over-ground ambient and the key take over
            if (sceneLights == null) sceneLights = FindObjectsOfType<Light>();
            var masks = new int[sceneLights.Length];
            for (int i = 0; i < sceneLights.Length; i++) if (sceneLights[i] && sceneLights[i] != keyLight) { masks[i] = sceneLights[i].cullingMask; sceneLights[i].cullingMask &= ~(1 << PreviewLayer); }
            var ambient = RenderSettings.ambientLight; var ground = Shader.GetGlobalColor(AmbientGround);
            RenderSettings.ambientLight = new Color(.46f, .43f, .40f); Shader.SetGlobalColor(AmbientGround, new Color(.24f, .17f, .11f, 1));
            keyLight.enabled = true;
            try { ItemIcons.RenderClean(previewCamera); }
            finally
            {
                keyLight.enabled = false; RenderSettings.ambientLight = ambient; Shader.SetGlobalColor(AmbientGround, ground);
                for (int i = 0; i < sceneLights.Length; i++) if (sceneLights[i] && sceneLights[i] != keyLight) sceneLights[i].cullingMask = masks[i];
                for (int i = 0; i < renderers.Length; i++) if (renderers[i]) renderers[i].gameObject.layer = layers[i];
            }
        }
        static readonly int AmbientGround = Shader.PropertyToID("_PS1_AmbientGround");
        Light[] sceneLights;

        // ---------- body part highlight ----------


        readonly Dictionary<Mesh, int[][]> partTriangles = new Dictionary<Mesh, int[][]>();
        readonly List<Mesh> shells = new List<Mesh>();
        Mesh baked; UnityEngine.Rendering.CommandBuffer highlightPass;

        /// <summary>
        /// Redraws the hovered part of the body and of each worn piece, in its own material with a warm amber glow, for the next
        /// preview render: their triangles in this frame's pose, pushed a couple of millimetres out so they sit over the surface.
        /// </summary>
        void Highlight(int part)
        {
            if (!baked) baked = new Mesh { name = "Highlight bake" };
            // a command buffer, not Graphics.DrawMesh: the preview camera only renders by hand, and queued meshes skip that
            if (highlightPass == null) { highlightPass = new UnityEngine.Rendering.CommandBuffer { name = "Body part highlight" }; previewCamera.AddCommandBuffer(UnityEngine.Rendering.CameraEvent.AfterForwardOpaque, highlightPass); }
            highlightPass.Clear();
            if (part < 0) return;
            int used = 0;
            foreach (var skin in inventory.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!skin.enabled || !skin.sharedMesh || !skin.sharedMaterial) continue;
                var triangles = Triangles(skin)[part]; if (triangles.Length == 0) continue;
                skin.BakeMesh(baked, true);
                var v = baked.vertices; var n = baked.normals;
                float push = .002f / Mathf.Max(1e-4f, skin.transform.lossyScale.x); // 2 mm in world
                for (int i = 0; i < v.Length && i < n.Length; i++) v[i] += n[i] * push;
                if (used == shells.Count) { shells.Add(new Mesh { name = "Highlight shell" }); glows.Add(new MaterialPropertyBlock()); }
                var shell = shells[used]; var glow = glows[used++];
                shell.Clear(); shell.indexFormat = v.Length > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                shell.vertices = v; shell.normals = n; shell.uv = baked.uv; shell.colors32 = White(v.Length); shell.triangles = triangles;
                skin.GetPropertyBlock(glow); glow.SetColor(TintId, Tint); glow.SetColor(EmissionId, Glow); // clothes keep their own colour through the block; the tint shows even where the key light is at full strength
                highlightPass.DrawMesh(shell, skin.transform.localToWorldMatrix, skin.sharedMaterial, 0, 0, glow); // as CharacterInjuries.Posed: the bake is in the renderer's local space
            }
        }
        static readonly int EmissionId = Shader.PropertyToID("_Emission");
        static readonly int TintId = Shader.PropertyToID("_Color");
        static readonly Color Tint = new Color(1, .8f, .5f, 1), Glow = new Color(.16f, .09f, .02f, 1); // amber, as the selection accents
        readonly List<MaterialPropertyBlock> glows = new List<MaterialPropertyBlock>();

        Color32[] white = new Color32[0];
        Color32[] White(int n) { if (white.Length != n) { white = new Color32[n]; for (int i = 0; i < n; i++) white[i] = new Color32(255, 255, 255, 255); } return white; }

        // each triangle of a mesh goes to the body part of its first vertex's main bone, as the body's own injuries do
        int[][] Triangles(SkinnedMeshRenderer skin)
        {
            var mesh = skin.sharedMesh;
            if (partTriangles.TryGetValue(mesh, out var parts)) return parts;
            if (partTriangles.Count > 16) partTriangles.Clear(); // the body mesh is rebuilt with each new wound
            var lists = new List<int>[6]; for (int i = 0; i < 6; i++) lists[i] = new List<int>();
            var weights = mesh.boneWeights; var triangles = mesh.triangles; var rig = skin.bones;
            var byBone = new int[rig.Length]; for (int b = 0; b < rig.Length; b++) byBone[b] = rig[b] ? AnatomyGraphic.Classify(rig[b]) : 1;
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                int bone = weights.Length > triangles[t] ? weights[triangles[t]].boneIndex0 : -1;
                int p = bone >= 0 && bone < byBone.Length ? byBone[bone] : 1;
                lists[p].Add(triangles[t]); lists[p].Add(triangles[t + 1]); lists[p].Add(triangles[t + 2]);
            }
            parts = new int[6][]; for (int i = 0; i < 6; i++) parts[i] = lists[i].ToArray();
            partTriangles[mesh] = parts; return parts;
        }

        void OnDestroy()
        {
            handCrafting?.Dispose();
            stationCrafting?.Dispose();
            if (crafter) crafter.Changed -= Refresh;
            if (inventory) inventory.Changed -= Refresh;
            if (previewCamera) Destroy(previewCamera.gameObject);
            if (previewTexture) previewTexture.Release();

            highlightPass?.Release();
            if (baked) Destroy(baked);
            foreach (var s in shells) if (s) Destroy(s);
        }
    }

    /// <summary>
    /// Faint inked silhouette of what an empty equipment slot takes: fur hat, tunic, mitten, trousers, boot, belt and
    /// buckle, backpack, necklace. Where two shapes overlap the ink doubles, which draws the pocket, flap and strap.
    /// </summary>
    public sealed class GearGlyph : HudGraphic
    {
        public Wear kind;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); var c = color;
            void P(params float[] xy) { var p = new Vector2[xy.Length / 2]; for (int i = 0; i < p.Length; i++) p[i] = new Vector2(xy[i * 2], xy[i * 2 + 1]); Polygon(vh, c, p); }
            void Box(float x0, float y0, float x1, float y1) => P(x0, y0, x1, y0, x1, y1, x0, y1);
            void Dome(float cx, float cy, float rx, float ry, float from, float to)
            {
                const int n = 16; var p = new Vector2[n + 1]; p[0] = new Vector2(cx, cy);
                for (int i = 0; i < n; i++) { float a = Mathf.Lerp(from, to, i / (n - 1f)) * Mathf.Deg2Rad; p[i + 1] = new Vector2(cx + Mathf.Cos(a) * rx, cy + Mathf.Sin(a) * ry); }
                Polygon(vh, c, p);
            }
            switch (kind)
            {
                case Wear.Head: // fur hat: crown, brim, ear flaps
                    Dome(.5f, .47f, .25f, .27f, 0, 180);
                    Box(.22f, .37f, .78f, .45f);
                    P(.23f, .35f, .33f, .35f, .31f, .17f, .25f, .19f);
                    P(.67f, .35f, .77f, .35f, .75f, .19f, .69f, .17f);
                    break;
                case Wear.Torso: // tunic with a slit neck and long sleeves
                    P(.34f, .14f, .5f, .14f, .5f, .68f, .43f, .76f, .32f, .7f);
                    P(.5f, .14f, .66f, .14f, .68f, .7f, .57f, .76f, .5f, .68f);
                    P(.29f, .72f, .12f, .42f, .2f, .36f, .31f, .58f);
                    P(.71f, .72f, .88f, .42f, .8f, .36f, .69f, .58f);
                    break;
                case Wear.Hands: // mitten with its thumb, over a cuff
                    Box(.35f, .1f, .63f, .18f);
                    P(.35f, .21f, .63f, .21f, .64f, .6f, .34f, .6f);
                    Dome(.49f, .6f, .15f, .17f, 0, 180);
                    P(.66f, .34f, .74f, .4f, .78f, .52f, .72f, .56f, .66f, .48f);
                    break;
                case Wear.Legs: // trousers under a waistband
                    Box(.28f, .76f, .72f, .84f);
                    P(.28f, .14f, .46f, .14f, .49f, .73f, .28f, .73f);
                    P(.54f, .14f, .72f, .14f, .72f, .73f, .51f, .73f);
                    break;
                case Wear.Feet: // boot: shaft, foot, sole
                    Box(.34f, .44f, .58f, .84f);
                    P(.34f, .22f, .76f, .22f, .84f, .28f, .82f, .36f, .6f, .42f, .34f, .42f);
                    Box(.32f, .13f, .86f, .19f);
                    break;
                case Wear.Waist: // belt: strap, square buckle with its pin, punched holes and a pointed tip
                    Box(.06f, .44f, .34f, .56f);
                    Box(.36f, .34f, .41f, .66f); Box(.51f, .34f, .56f, .66f); Box(.41f, .61f, .51f, .66f); Box(.41f, .34f, .51f, .39f);
                    Box(.41f, .48f, .57f, .52f);
                    Box(.58f, .44f, .69f, .56f);
                    Box(.69f, .44f, .72f, .47f); Box(.69f, .53f, .72f, .56f);
                    Box(.72f, .44f, .78f, .56f);
                    Box(.78f, .44f, .81f, .47f); Box(.78f, .53f, .81f, .56f);
                    Box(.81f, .44f, .88f, .56f);
                    P(.88f, .44f, .94f, .48f, .94f, .52f, .88f, .56f);
                    break;
                case Wear.Back: // backpack: body and pocket, a rounded flap with its strap, carry loop, shoulder straps
                    P(.27f, .14f, .73f, .14f, .74f, .43f, .26f, .43f);
                    Box(.36f, .18f, .64f, .36f);
                    Box(.25f, .46f, .75f, .6f);
                    Dome(.5f, .6f, .25f, .17f, 0, 180);
                    Box(.47f, .34f, .53f, .52f);
                    Box(.45f, .78f, .47f, .83f); Box(.53f, .78f, .55f, .83f); Box(.45f, .83f, .55f, .87f);
                    Box(.18f, .18f, .23f, .6f); Box(.77f, .18f, .82f, .6f);
                    break;
                case Wear.Neck: // cord of beads with a tooth pendant
                    for (int i = 0; i < 9; i++)
                    {
                        float a = Mathf.Lerp(200, 340, i / 8f) * Mathf.Deg2Rad;
                        Dome(.5f + Mathf.Cos(a) * .27f, .72f + Mathf.Sin(a) * .3f, .035f, .035f, 0, 360);
                    }
                    P(.45f, .42f, .55f, .42f, .5f, .2f);
                    break;
            }
        }
    }
}

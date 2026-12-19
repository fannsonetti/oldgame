using System;
using System.Collections.Generic;
using System.Linq;
using Primal.UI;
using Primal.WorldGen;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

namespace Primal
{
    /// <summary>Create World: name, seed, which land and a survival preset. Procedural land and the looping planet have the ten sliders and a live preview
    /// (flat for a bounded world; a globe or a Mercator map, in four views, for a planet).
    /// Characters are chosen in the world lobby.</summary>
    public class NewGamePage : MenuPage
    {
        const float Width = 720, CardHeight = 96, FieldX = MenuController.Margin - 18; // field text inset is 18
        const float Right = MenuController.Margin + 740, PreviewSize = 420;
        InputField worldName, seed;
        MenuButton[] presets; OptionSelector survival;
        readonly List<MenuButton> tabs = new List<MenuButton>(), creates = new List<MenuButton>(), views = new List<MenuButton>();
        readonly List<Selectable> shared = new List<Selectable>(), cards = new List<Selectable>(), procedural = new List<Selectable>(), roundOnly = new List<Selectable>();
        RectTransform projectionRow; MenuButton[] projections; bool fresh;
        RectTransform cardSide, sliderSide, shade; Text notice, stats;
        SaveData pendingSave;
        static readonly WorldMode[] Lands = { WorldMode.Preset, WorldMode.Procedural, WorldMode.Planet };

        /// <summary>One slider and the setting it moves.</summary>
        sealed class Knob { public string name, unit; public int min, max; public Func<WorldSettings, int> get; public Action<WorldSettings, int> set; public MenuSlider slider; }
        readonly Knob[] knobs =
        {
            new Knob { name = "World Size", unit = " km²", min = WorldSettings.MinSize, max = WorldSettings.MaxSize, get = s => s.sizeKm2, set = (s, v) => s.sizeKm2 = v },
            new Knob { name = "Sea Level", unit = " %", min = WorldSettings.MinSea, max = WorldSettings.MaxSea, get = s => s.sea, set = (s, v) => s.sea = v },
            new Knob { name = "Continent Scale", unit = " %", max = 100, get = s => s.continents, set = (s, v) => s.continents = v },
            new Knob { name = "Terrain Roughness", unit = " %", max = 100, get = s => s.roughness, set = (s, v) => s.roughness = v },
            new Knob { name = "Mountain Density", unit = " %", max = 100, get = s => s.mountains, set = (s, v) => s.mountains = v },
            new Knob { name = "Temperature", unit = " %", max = 100, get = s => s.temperature, set = (s, v) => s.temperature = v },
            new Knob { name = "Humidity", unit = " %", max = 100, get = s => s.humidity, set = (s, v) => s.humidity = v },
            new Knob { name = "Vegetation Density", unit = " %", min = WorldSettings.MinVegetation, max = WorldSettings.MaxVegetation, get = s => s.vegetation, set = (s, v) => s.vegetation = v },
            new Knob { name = "River Density", unit = " %", max = 100, get = s => s.rivers, set = (s, v) => s.rivers = v },
            new Knob { name = "Island Frequency", unit = " %", max = 100, get = s => s.islands, set = (s, v) => s.islands = v },
        };

        public int Difficulty { get; private set; }
        public WorldMode Land { get; private set; }
        public WorldPreview Preview { get; private set; }

        protected override void Build()
        {
            Header("Create World", 960); shade = (RectTransform)root.Find("Page shade");
            var row = UIFactory.Rect(root, "Land", new Vector2(0, 1), new Vector2(0, 1), new Vector2(MenuController.Margin, -196), new Vector2(Width, 40)).gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 28; row.childControlWidth = true; row.childForceExpandWidth = false; row.childControlHeight = true;
            foreach (var land in Lands)
                tabs.Add(Add(UIFactory.Tab(row.transform, land == WorldMode.Preset ? "Preset Map" : land == WorldMode.Procedural ? "Procedural" : "Looping Planet", () => ChooseLand(land), out _), shared));

            Eyebrow("World name", -256, Theme.Muted);
            worldName = Add(UIFactory.LargeField(root, "World name", "Untamed Valley", 28, new Vector2(FieldX, -280), new Vector2(400, 56), Theme.Navigation, 28), shared);
            Eyebrow("Seed", -256, Theme.Muted, MenuController.Margin + 416);
            seed = Add(UIFactory.LargeField(root, "Seed", "Random", 16, new Vector2(FieldX + 416, -280), new Vector2(190, 56), Theme.Sans, 20), shared);
            var random = Add(UIFactory.Button(root, "Random", RandomSeed, 118, 18, 44), shared); Place((RectTransform)random.transform, new Vector2(FieldX + 616, -286), new Vector2(118, 44));
            worldName.onValueChanged.AddListener(_ => pendingSave = null);
            seed.onValueChanged.AddListener(_ => Changed());

            // the handcrafted map and the planet: survival cards
            cardSide = Side("Preset choices"); sliderSide = Side("Procedural choices");
            notice = UIFactory.Label(cardSide, "", Theme.Sans, 16, Theme.Muted, TextAnchor.UpperLeft); Place(notice.rectTransform, new Vector2(MenuController.Margin, -352), new Vector2(Width, 24));
            var col = UIFactory.Column(cardSide, "Presets and actions", new Vector2(MenuController.Margin - UIFactory.Inset, -386), Width, 4).transform;
            presets = new MenuButton[Primal.Difficulty.All.Length];
            for (int i = 0; i < presets.Length; i++) presets[i] = Add(Preset(col, i), cards);
            UIFactory.Spacer(col, 24); Finish(col, Width, cards);

            var dim = UIFactory.Image(sliderSide, "Dim", new Color(0, 0, 0, .5f)).rectTransform; dim.anchorMin = new Vector2(-1, -1); dim.anchorMax = new Vector2(3, 2); // the fire would burn through the text
            UIFactory.Panel(sliderSide, new Vector2(Right - 44, -96), new Vector2(PreviewSize + 88, 812)); dim.SetAsFirstSibling();
            // procedural worlds: sliders on the left, what they make on the right
            col = UIFactory.Column(sliderSide, "Sliders", new Vector2(MenuController.Margin - UIFactory.Inset, -352), UIFactory.ColumnWidth, 1).transform;
            foreach (var knob in knobs)
                knob.slider = Add(UIFactory.Slider(col, knob.name, knob.get(WorldSettings.Procedural()), knob.min, knob.max, 1, _ => Changed(), v => Mathf.RoundToInt(v) + knob.unit), procedural);
            survival = Add(UIFactory.Option(col, "Survival", Primal.Difficulty.All.Select(d => d.name).ToArray(), 0, Choose), procedural);
            Preview = WorldPreview.Create(sliderSide, new Vector2(Right, -120), PreviewSize); Preview.Ready += Describe;
            // a planet is a globe or a map: its own row, above the four views
            projectionRow = UIFactory.Rect(sliderSide, "Projections", new Vector2(0, 1), new Vector2(0, 1), new Vector2(Right, -120 - PreviewSize - 6), new Vector2(PreviewSize, 40));
            row = projectionRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 22; row.childControlWidth = true; row.childForceExpandWidth = false; row.childControlHeight = true;
            projections = new MenuButton[2];
            foreach (WorldPreview.Projection view in Enum.GetValues(typeof(WorldPreview.Projection)))
            { var tab = Add(UIFactory.Tab(row.transform, view == WorldPreview.Projection.Globe ? "Globe (drag to turn)" : "Mercator map", () => Project(view), out _), procedural); projections[(int)view] = tab; roundOnly.Add(tab); }
            row = UIFactory.Rect(sliderSide, "Views", new Vector2(0, 1), new Vector2(0, 1), new Vector2(Right, -120 - PreviewSize - 6 - 44), new Vector2(PreviewSize, 40)).gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 22; row.childControlWidth = true; row.childForceExpandWidth = false; row.childControlHeight = true;
            foreach (PreviewMode mode in Enum.GetValues(typeof(PreviewMode))) views.Add(Add(UIFactory.Tab(row.transform, mode.ToString(), () => View(mode), out _), procedural));
            stats = UIFactory.Label(sliderSide, "", Theme.Sans, 17, Theme.Text, TextAnchor.UpperLeft); Place(stats.rectTransform, new Vector2(Right, -120 - PreviewSize - 6 - 44 - 44), new Vector2(PreviewSize, 24));
            col = UIFactory.Column(sliderSide, "Actions", new Vector2(Right - UIFactory.Inset, -668), PreviewSize + UIFactory.Inset, 2).transform;
            Add(UIFactory.Button(col, "Regenerate preview", () => Redraw(true), PreviewSize + UIFactory.Inset, 18, 40), procedural);
            Add(UIFactory.Button(col, "Reset to defaults", ResetSliders, PreviewSize + UIFactory.Inset, 18, 40), procedural);
            UIFactory.Spacer(col, 12); Finish(col, PreviewSize + UIFactory.Inset, procedural);
        }

        RectTransform Side(string name)
        {
            var side = UIFactory.Stretch(root, name); side.pivot = new Vector2(0, 1); return side;
        }

        void Finish(Transform col, float width, List<Selectable> group)
        {
            creates.Add(Add(UIFactory.PrimaryButton(col, "Create World", Begin, width), group));
            UIFactory.Spacer(col, 2); Add(UIFactory.BackButton(col, menu.Back), group);
        }

        MenuButton Preset(Transform col, int i)
        {
            var rules = Primal.Difficulty.All[i];
            var card = UIFactory.Button(col, rules.name, () => Choose(i), Width, 26, CardHeight);
            var visual = card.GetComponent<RowVisual>(); visual.restColor = Theme.Muted;
            var label = visual.label; label.font = Theme.Navigation; label.alignment = TextAnchor.UpperLeft;
            label.rectTransform.offsetMax = new Vector2(-20, -12);
            CardLine(card.transform, rules.summary, Theme.Sans, 17, Theme.Muted, 48);
            CardLine(card.transform, rules.effects, Theme.Display, 16, Theme.Amber, 70);
            return card;
        }

        static void CardLine(Transform card, string text, Font font, float size, Color color, float top)
        {
            var line = UIFactory.Label(card, text, font, size, color, TextAnchor.UpperLeft);
            var r = line.rectTransform; r.anchorMin = new Vector2(0, 1); r.anchorMax = Vector2.one; r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(UIFactory.Inset, -top); r.sizeDelta = new Vector2(-UIFactory.Inset - 20, 22);
        }

        T Add<T>(T s, List<Selectable> group) where T : Selectable { group.Add(s); Stagger(s); return s; }

        // ------------------------------------------------------------------ choices
        public void Choose(int index)
        {
            if (index != Difficulty) pendingSave = null;
            Difficulty = index;
            for (int i = 0; i < presets.Length; i++) presets[i].GetComponent<RowVisual>().active = i == index;
            if (survival.index != index) survival.SetIndex(index, false);
        }

        public void ChooseLand(WorldMode land)
        {
            if (land != Land) pendingSave = null;
            bool changed = land != Land || fresh; Land = land; bool made = land != WorldMode.Preset; bool round = land == WorldMode.Planet;
            if (made && changed) { fresh = false; knobs[0].slider.max = round ? WorldSettings.MaxPlanet : WorldSettings.MaxSize; Settings = round ? WorldSettings.Planet() : WorldSettings.Procedural(); } // each land starts from its own defaults
            projectionRow.gameObject.SetActive(round); Project(projection);
            if (round) System.Threading.Tasks.Task.Run(PlanetMap.Warm); // the table behind the turning globe, made once
            for (int i = 0; i < tabs.Count; i++) tabs[i].GetComponent<RowVisual>().active = Lands[i] == land;
            cardSide.gameObject.SetActive(!made); sliderSide.gameObject.SetActive(made); shade.sizeDelta = new Vector2(made ? 2100 : 960, 0);
            notice.text = "The handcrafted map.";
            navOrder.Clear(); navOrder.AddRange(shared); navOrder.AddRange(made ? procedural.Where(c => round || !roundOnly.Contains(c)) : cards); RefreshNav();
            if (!made) return;
            if (string.IsNullOrWhiteSpace(seed.text)) RandomSeed(); // the preview has to show the world that will be made
            else Redraw(true);
        }

        void RandomSeed() => seed.text = Random.Range(100000000, 999999999).ToString();

        /// <summary>What the sliders say now.</summary>
        public WorldSettings Settings
        {
            get
            {
                var settings = Land == WorldMode.Planet ? WorldSettings.Planet() : WorldSettings.Procedural(); settings.generator = WorldGenerator.Version;
                foreach (var knob in knobs) knob.set(settings, Mathf.RoundToInt(knob.slider.value));
                if (Land == WorldMode.Planet && SecretSeeds.TryParse(seed.text, out var secret, out _)) settings.sizeKm2 = secret.SizeKm2;
                return settings;
            }
            set { foreach (var knob in knobs) knob.slider.SetValue(knob.get(value), false); Changed(); }
        }

        void ResetSliders() => Settings = Land == WorldMode.Planet ? WorldSettings.Planet() : WorldSettings.Procedural();

        void Changed() { pendingSave = null; if (Land != WorldMode.Preset) Redraw(false); }
        void Redraw(bool now)
        {
            stats.color = Theme.Dim;
            // a secret seed fixes a planet's area: the size slider shows the effective area and stops responding
            bool secret = SecretSeeds.TryParse(seed.text, out var entry, out _) && Land == WorldMode.Planet;
            knobs[0].slider.interactable = !secret;
            if (secret) knobs[0].slider.valueText.text = entry.SizeKm2 + " km²";
            else knobs[0].slider.SetValue(knobs[0].slider.value, false);
            Preview.Request(SaveSystem.SeedToInt(seed.text), Settings, now);
        }

        WorldPreview.Projection projection;

        void Project(WorldPreview.Projection view)
        {
            projection = view;
            for (int i = 0; i < projections.Length; i++) projections[i].GetComponent<RowVisual>().active = i == (int)view;
            Preview.Show(view);
        }

        void View(PreviewMode mode)
        {
            for (int i = 0; i < views.Count; i++) views[i].GetComponent<RowVisual>().active = i == (int)mode;
            Preview.Show(mode);
        }

        void Describe(WorldPlan plan)
        {
            int dry = 0, sea = 0; for (int i = 0; i < plan.Cells; i++) { if (plan.IsSea(i)) sea++; else if (!plan.IsLake(i)) dry++; }
            int land = Mathf.RoundToInt(100f * dry / plan.Cells); float side = plan.N * WorldPlan.Cell / 1000f; stats.color = Theme.Text;
            if (plan.Settings.Round)
            {
                // the ground a player can walk, which is half the period squared (the sphere's area)
                int salt = Mathf.RoundToInt(100f * sea / plan.Cells); float area = (float)plan.Surface.Period * plan.Surface.Period / 2e6f;
                stats.text = $"Land {land} %     Sea {salt} %     Lakes {100 - land - salt} %     {area:0.0} km²";
            }
            else stats.text = $"Land {land} %     Water {100 - land} %     {side:0.00} × {side:0.00} km";
        }

        protected override void OnShown()
        {
            pendingSave = null;
            worldName.text = ""; seed.text = "";
            Choose(Mathf.Clamp(GameSettings.Data.difficulty, 0, presets.Length - 1));
            string[] scenes = { menu.gameSceneName, MenuController.ProceduralScene, MenuController.PlanetScene };
            for (int i = 0; i < tabs.Count; i++) tabs[i].interactable = Application.CanStreamedLevelBeLoaded(scenes[i]); // a build may hold only one of them
            fresh = true; Settings = WorldSettings.Procedural(); View(PreviewMode.Natural);
            int first = tabs.FindIndex(t => t.interactable); ChooseLand(Lands[Mathf.Max(0, first)]);
            foreach (var create in creates) create.interactable = menu.CanManageWorlds;
        }

        protected override void OnHidden() => Preview.Cancel();

        void Begin()
        {
            if (!menu.CanManageWorlds) { menu.ShowStatus("Only the party leader can create a world."); return; }
            try
            {
                WorldSettings land = null;
                if (Land != WorldMode.Preset) land = Settings; // the sliders as they stand, whatever the preview has reached
                if (pendingSave == null)
                {
                    if (string.IsNullOrWhiteSpace(seed.text)) RandomSeed();
                    pendingSave = SaveSystem.Create(worldName.text, seed.text, Difficulty, land);
                }
                GameSettings.Data.difficulty = Difficulty; GameSettings.NotifyChanged();
                menu.OpenLobby(pendingSave);
            }
            catch (Exception e) { menu.ShowStatus("Could not create world: " + e.Message); }
        }
    }
}

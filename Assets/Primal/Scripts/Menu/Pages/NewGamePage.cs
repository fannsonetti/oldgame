using Primal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Primal
{
    /// <summary>Create World: name, seed, which land and a survival preset. Characters are chosen in the world lobby.</summary>
    public class NewGamePage : MenuPage
    {
        const float Width = 720, CardHeight = 96;
        InputField worldName, seed;
        MenuButton create;
        MenuButton[] presets, lands;
        SaveData pendingSave;
        public int Difficulty { get; private set; }
        /// <summary>True for a looping planet, false for the handcrafted map.</summary>
        public bool Planet { get; private set; }

        protected override void Build()
        {
            Header("Create World", 960);
            const float fieldX = MenuController.Margin - 18; // field text inset is 18
            Eyebrow("World name", -200, Theme.Muted);
            worldName = Add(UIFactory.LargeField(root, "World name", "Untamed Valley", 28, new Vector2(fieldX, -226), new Vector2(480, 60), Theme.Navigation, 30));
            Eyebrow("Seed", -200, Theme.Muted, MenuController.Margin + 500);
            seed = Add(UIFactory.LargeField(root, "Seed", "Random", 16, new Vector2(fieldX + 500, -226), new Vector2(Width - 500 - 18, 60), Theme.Sans, 22));
            worldName.onValueChanged.AddListener(_ => pendingSave = null);
            seed.onValueChanged.AddListener(_ => pendingSave = null);

            Eyebrow("Land", -318, Theme.Muted);
            lands = new[] { Add(Land(0, "Handcrafted map", "The full game.")), Add(Land(1, "Looping planet", "Early prototype: no animals, survival or combat yet.")) };

            Eyebrow("Survival", -452, Theme.Muted);
            var col = UIFactory.Column(root, "Presets and actions", new Vector2(MenuController.Margin - UIFactory.Inset, -480), Width, 4).transform;
            presets = new MenuButton[Primal.Difficulty.All.Length];
            for (int i = 0; i < presets.Length; i++) presets[i] = Add(Preset(col, i));

            UIFactory.Spacer(col, 24);
            create = Add(UIFactory.PrimaryButton(col, "Create World", Begin, Width));
            UIFactory.Spacer(col, 2);
            Add(UIFactory.BackButton(col, menu.Back));
        }

        MenuButton Land(int i, string name, string summary)
        {
            const float gap = 8, width = (Width - gap) / 2;
            var card = UIFactory.Button(root, name, () => ChooseLand(i == 1), width, 24, 82);
            var r = (RectTransform)card.transform; r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(MenuController.Margin - UIFactory.Inset + i * (width + gap), -346); r.sizeDelta = new Vector2(width, 82);
            var visual = card.GetComponent<RowVisual>(); visual.restColor = Theme.Muted;
            var label = visual.label; label.font = Theme.Navigation; label.alignment = TextAnchor.UpperLeft; label.rectTransform.offsetMax = new Vector2(-20, -12);
            CardLine(card.transform, summary, Theme.Sans, 16, Theme.Muted, 46);
            return card;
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

        T Add<T>(T s) where T : Selectable { navOrder.Add(s); Stagger(s); return s; }

        public void Choose(int index)
        {
            if (index != Difficulty) pendingSave = null;
            Difficulty = index;
            for (int i = 0; i < presets.Length; i++) presets[i].GetComponent<RowVisual>().active = i == index;
        }

        public void ChooseLand(bool planet)
        {
            if (planet != Planet) pendingSave = null;
            Planet = planet;
            for (int i = 0; i < lands.Length; i++) lands[i].GetComponent<RowVisual>().active = planet == (i == 1);
        }

        protected override void OnShown()
        {
            pendingSave = null;
            worldName.text = ""; seed.text = "";
            Choose(Mathf.Clamp(GameSettings.Data.difficulty, 0, presets.Length - 1));
            lands[0].interactable = Application.CanStreamedLevelBeLoaded(menu.gameSceneName); // a build may hold only the planet
            ChooseLand(!lands[0].interactable);
            create.interactable = menu.CanManageWorlds;
        }

        void Begin()
        {
            if (!menu.CanManageWorlds) { menu.ShowStatus("Only the party leader can create a world."); return; }
            try
            {
                WorldGen.WorldSettings land = null;
                if (Planet) { land = WorldGen.WorldSettings.Procedural(); land.generator = WorldGen.WorldGenerator.Version; }
                if (pendingSave == null)
                    pendingSave = SaveSystem.Create(worldName.text, string.IsNullOrWhiteSpace(seed.text) ? Random.Range(100000000, 999999999).ToString() : seed.text, Difficulty, land);
                GameSettings.Data.difficulty = Difficulty; GameSettings.NotifyChanged();
                menu.OpenLobby(pendingSave);
            }
            catch (System.Exception e) { menu.ShowStatus("Could not create world: " + e.Message); }
        }
    }
}

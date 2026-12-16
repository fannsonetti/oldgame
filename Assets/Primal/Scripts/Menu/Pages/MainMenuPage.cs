using Primal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Primal
{
    public class MainMenuPage : MenuPage
    {
        const string LogoName = "Stone logo and hunting pictographs";
        MenuButton loadButton, createButton;
        /// <summary>Builds the logo and buttons, or, when they were saved in the scene, only connects them.</summary>
        protected override void Build()
        {
            var texture = Resources.Load<Texture2D>("Menu/PrimalLogo");
            if (texture && !root.Find(LogoName))
            {
                var logo = new GameObject(LogoName, typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                logo.transform.SetParent(root, false); logo.texture = texture; logo.raycastTarget = false;
                Place(logo.rectTransform, new Vector2(48, -34), new Vector2(680, 340));
            }
            var saved = root.Find("Navigation");
            var col = saved ? saved : UIFactory.Column(root, "Navigation", new Vector2(MenuController.Margin - UIFactory.Inset, -400), 580, 8).transform;
            loadButton = Item(col, "Load World", () => menu.Open<LoadGamePage>());
            createButton = Item(col, "Create World", () => menu.Open<NewGamePage>());
            if (!saved) UIFactory.Spacer(col, 18);
            Item(col, "Settings", () => menu.Open<SettingsPage>());
            Item(col, "Credits", () => menu.Open<CreditsPage>());
            Item(col, "Quit", menu.Quit).backSound = true;
        }
        MenuButton Item(Transform col, string text, System.Action action)
        {
            var found = col.Find(text);
            var button = found ? found.GetComponent<MenuButton>() : null;
            if (button) button.Clicked += action; else button = UIFactory.NavButton(col, text, action, 580, 44, 76);
            navOrder.Add(button); Stagger(button); return button;
        }
        protected override void OnShown() => RefreshPermissions();
        void Update() => RefreshPermissions();
        void RefreshPermissions()
        {
            bool allowed = menu.CanManageWorlds;
            if (loadButton.interactable != allowed || createButton.interactable != allowed)
            { loadButton.interactable = createButton.interactable = allowed; RefreshNav(); }
        }
    }
}

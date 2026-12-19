using Primal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Primal
{
    /// <summary>Title screen: VESTIGE, one ENTER, and Settings / Credits / Quit along the bottom, over pure black.</summary>
    public class MainMenuPage : MenuPage
    {
        const string Title = "VESTIGE";
        // shared canvas pieces the title screen hides while it is open
        static readonly string[] Shade = { "Left Gradient", "Top Vignette", "Bottom Vignette" };
        MenuTextAction enterButton;
        RectTransform keyHints;

        /// <summary>Builds the title screen. Anything saved in the scene under these names is replaced.</summary>
        protected override void Build()
        {
            foreach (var stale in new[] { "Navigation", "Stone logo and hunting pictographs", "Title", "Footer" })
            { var old = root.Find(stale); if (old) Destroy(old.gameObject); }
            Backdrop();
            var version = menu.Canvas.Find("Version");
            if (version)
            {
                var vr = (RectTransform)version;
                vr.anchorMin = vr.anchorMax = vr.pivot = new Vector2(1, 0); vr.anchoredPosition = new Vector2(-72, 20);
                version.GetComponent<Text>().alignment = TextAnchor.MiddleRight;
            }
            keyHints = menu.Canvas.Find("Key hints") as RectTransform;

            var title = UIFactory.Label(root, Title, Theme.Navigation, 150, Theme.Text, TextAnchor.MiddleCenter, 36);
            title.name = "Title"; TopCenter(title.rectTransform, -250, new Vector2(1400, 220));

            enterButton = MenuTextAction.Create(root, "Enter", Theme.Navigation, 34, 6f, new Vector2(360, 68), () => SolarMenuPage.Enter(menu));
            TopCenter((RectTransform)enterButton.transform, -560, new Vector2(360, 68));
            navOrder.Add(enterButton); Stagger(enterButton);

            // equal 200-px cells in a centred row: the group is centred and every gap is the same
            var footer = UIFactory.Rect(root, "Footer", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 110), new Vector2(744, 40));
            var row = footer.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 72; row.childAlignment = TextAnchor.MiddleCenter; row.childControlWidth = row.childControlHeight = false;
            Secondary(footer, "Settings", () => menu.Open<SettingsPage>());
            Secondary(footer, "Credits", () => menu.Open<CreditsPage>());
            Secondary(footer, "Quit", menu.Quit).backSound = true;
        }

        MenuTextAction Secondary(Transform row, string text, System.Action action)
        {
            var b = MenuTextAction.Create(row, text, Theme.Sans, 18, 3f, new Vector2(200, 40), action);
            navOrder.Add(b); Stagger(b); return b;
        }

        /// <summary>Solid black behind the page, hiding the 3D camp beneath the overlay.</summary>
        void Backdrop()
        {
            var old = menu.Canvas.Find("Backdrop"); if (old) Destroy(old.gameObject);
            var image = UIFactory.Image(menu.Canvas, "Backdrop", Color.black);
            UIFactory.StretchLabel(image.rectTransform);
            image.transform.SetAsFirstSibling();
        }

        static void TopCenter(RectTransform r, float y, Vector2 size)
        {
            r.anchorMin = r.anchorMax = new Vector2(.5f, 1); r.pivot = new Vector2(.5f, 1);
            r.anchoredPosition = new Vector2(0, y); r.sizeDelta = size;
        }

        protected override Selectable FirstSelection() => enterButton.interactable ? enterButton : base.FirstSelection();

        protected override void OnShown()
        {
            SetShade(false); SetKeyHints(false);
            RefreshPermissions();
        }

        protected override void OnHidden() { SetShade(true); SetKeyHints(true); }

        /// <summary>Title screen on: gradients off. The black backdrop is never toggled, so no page change can flash the camp.</summary>
        void SetShade(bool shared)
        {
            foreach (var name in Shade) { var g = menu.Canvas.Find(name); if (g) g.gameObject.SetActive(shared); }
            var black = menu.Canvas.Find("Backdrop"); if (black && !black.gameObject.activeSelf) black.gameObject.SetActive(true);
        }

        void SetKeyHints(bool on) { if (keyHints && keyHints.gameObject.activeSelf != on) keyHints.gameObject.SetActive(on); }

        void Update()
        {
            RefreshPermissions();
            if (!IsOpen) return;
            // prompts appear only once keyboard or controller input is seen, and leave on mouse use
            if (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetAxisRaw("Mouse X") != 0 || Input.GetAxisRaw("Mouse Y") != 0) SetKeyHints(false);
            else if (Input.inputString.Length > 0 || Input.GetButtonDown("Submit") || Input.GetButtonDown("Cancel") || Input.GetAxisRaw("Horizontal") != 0 || Input.GetAxisRaw("Vertical") != 0) SetKeyHints(true);
        }

        void RefreshPermissions()
        {
            bool allowed = menu.CanManageWorlds;
            if (enterButton.interactable != allowed) { enterButton.interactable = allowed; RefreshNav(); }
        }
    }
}

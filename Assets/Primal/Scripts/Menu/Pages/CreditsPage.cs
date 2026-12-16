using Primal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Primal
{
    public class CreditsPage : MenuPage
    {
        static readonly (string role, string names)[] Credits =
        {
            ("Game direction", "Attribution pending"),
            ("Characters", "Cave Folk — attribution pending"),
            ("Environment", "Attribution pending"),
            ("Sound", "Attribution pending"),
            ("Engine", "Unity"),
        };

        protected override void Build()
        {
            Header("Credits");
            var note = UIFactory.Label(root, "Team and asset attributions are being finalized.", Theme.Sans, 18, Theme.Muted);
            Place(note.rectTransform, new Vector2(MenuController.Margin, -196));
            var col = UIFactory.Column(root, "Credits", new Vector2(MenuController.Margin - UIFactory.Inset, -256), UIFactory.ColumnWidth, 4).transform;
            foreach (var (role, names) in Credits)
            {
                var row = UIFactory.Rect(col, role, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(600, 52));
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 52;
                var title = UIFactory.Label(row, role, Theme.Sans, 18, Theme.Muted);
                UIFactory.StretchLabel(title.rectTransform); title.rectTransform.offsetMin = new Vector2(UIFactory.Inset, 0); title.rectTransform.offsetMax = new Vector2(-360, 0);
                var value = UIFactory.Label(row, names, Theme.Sans, 21, Theme.Text);
                UIFactory.StretchLabel(value.rectTransform); value.rectTransform.offsetMin = new Vector2(UIFactory.Inset + 220, 0);
                value.horizontalOverflow = HorizontalWrapMode.Wrap;
                Stagger(row);
            }
            UIFactory.Spacer(col, 28);
            var back = UIFactory.BackButton(col, menu.Back);
            navOrder.Add(back);
        }
    }
}

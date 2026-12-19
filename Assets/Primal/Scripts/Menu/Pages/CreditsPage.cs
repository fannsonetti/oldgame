using Primal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Primal
{
    /// <summary>Centred, cinematic credits in the title screen's style, with Back at bottom centre.</summary>
    public class CreditsPage : MenuPage
    {
        static readonly (string role, string name)[] Credits =
        {
            ("Creator & Game Director", "Fannar"),
            ("Planetary Generation", "Dagur"),
            ("AI-Assisted Development", "Claude & Codex"),
            ("Game Engine", "Unity"),
        };

        // Required by the SIL Open Font License 1.1 for the bundled fonts: their copyright notices are kept with them.
        static readonly string[] Notices =
        {
            "Barlow and Barlow Condensed: Copyright 2017 The Barlow Project Authors",
            "Spectral: Copyright 2017 The Spectral Project Authors",
            "VT323: Copyright 2011 The VT323 Project Authors",
            "All licensed under the SIL Open Font License, Version 1.1",
        };

        const float BlockHeight = 84, BlockGap = 28;

        protected override void Build()
        {
            var bg = UIFactory.Image(root, "Backdrop", Color.black);
            UIFactory.StretchLabel(bg.rectTransform);
            bg.transform.SetAsFirstSibling();

            var heading = UIFactory.Label(root, "CREDITS", Theme.Navigation, 64, Theme.Text, TextAnchor.MiddleCenter, 14);
            var hr = heading.rectTransform;
            hr.anchorMin = hr.anchorMax = new Vector2(.5f, 1); hr.pivot = new Vector2(.5f, 1);
            hr.anchoredPosition = new Vector2(0, -92); hr.sizeDelta = new Vector2(1200, 90);

            var col = UIFactory.Column(root, "Credits", Vector2.zero, 900, BlockGap);
            col.childAlignment = TextAnchor.UpperCenter;
            var cr = (RectTransform)col.transform;
            cr.anchorMin = cr.anchorMax = new Vector2(.5f, 1); cr.pivot = new Vector2(.5f, 1); cr.anchoredPosition = new Vector2(0, -236);

            foreach (var (role, name) in Credits)
            {
                var block = UIFactory.Rect(col.transform, role, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(900, BlockHeight));
                block.gameObject.AddComponent<LayoutElement>().preferredHeight = BlockHeight;
                Line(block, role, Theme.Sans, 15, Theme.Muted, 3f, 0, 22, upper: true);
                Line(block, name, Theme.Navigation, 44, Theme.Text, 1.5f, 28, 56, upper: false);
                Stagger(block);
            }

            var notices = UIFactory.Rect(col.transform, "Third-party licenses", Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(900, 30));
            notices.gameObject.AddComponent<LayoutElement>().preferredHeight = 30;
            Line(notices, "Third-party licenses", Theme.Sans, 15, Theme.Muted, 3f, 0, 22, upper: true);
            foreach (var notice in Notices)
            {
                var row = UIFactory.Rect(col.transform, notice, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(900, 26));
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 26;
                Line(row, notice, Theme.Sans, 16, Theme.Muted, 0, 0, 24, upper: false);
                Stagger(row);
            }

            var back = MenuTextAction.Create(root, "Back", Theme.Sans, 18, 3f, new Vector2(220, 40), Back);
            back.backSound = true;
            var br = back.GetComponent<RectTransform>();
            br.anchorMin = br.anchorMax = new Vector2(.5f, 0); br.pivot = new Vector2(.5f, .5f); br.anchoredPosition = new Vector2(0, 70);
            navOrder.Add(back); Stagger(back);
        }

        /// <summary>Centred text across the top of a block, at a fixed offset from it.</summary>
        static void Line(RectTransform block, string text, Font font, int size, Color color, float spacing, float top, float height, bool upper)
        {
            var label = UIFactory.Label(block, upper ? text.ToUpperInvariant() : text, font, size, color, TextAnchor.UpperCenter, spacing);
            var r = label.rectTransform;
            r.anchorMin = new Vector2(0, 1); r.anchorMax = new Vector2(1, 1); r.pivot = new Vector2(.5f, 1);
            r.anchoredPosition = new Vector2(0, -top); r.sizeDelta = new Vector2(0, height);
        }
    }
}

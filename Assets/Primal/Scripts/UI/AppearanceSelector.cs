using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal.UI
{
    /// <summary>Quiet text, pictographs and pigment swatches, marked with the menu's ochre rule.</summary>
    public sealed class AppearanceSelector : Selectable, IPointerClickHandler, ISubmitHandler
    {
        public int index { get; private set; }
        public Action<int> Changed;
        Image[] tiles;
        Graphic[] marks;
        float choiceWidth;
        const float StartX = 202;
        public bool Hovered { get; private set; }
        public override void OnPointerEnter(PointerEventData e) { base.OnPointerEnter(e); Hovered = true; }
        public override void OnPointerExit(PointerEventData e) { base.OnPointerExit(e); Hovered = false; }
        protected override void OnDisable() { Hovered = false; base.OnDisable(); }

        public static AppearanceSelector Create(Transform parent, string label, string[] names, Color32[] colors = null, bool gender = false)
        {
            var rect = UIFactory.Rect(parent, label, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(560, 76));
            var layout = rect.gameObject.AddComponent<LayoutElement>(); layout.preferredWidth = 560; layout.preferredHeight = 76;
            var hit = rect.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            var row = rect.gameObject.AddComponent<AppearanceSelector>(); row.targetGraphic = hit; row.transition = Transition.None;
            rect.gameObject.AddComponent<HoverSelect>();
            var title = UIFactory.Label(rect, label.ToUpperInvariant(), Theme.Sans, 16, Theme.Muted, TextAnchor.MiddleLeft, .8f);
            UIFactory.StretchLabel(title.rectTransform); title.rectTransform.offsetMin = new Vector2(30, 0); title.rectTransform.offsetMax = new Vector2(-358, 0);
            row.tiles = new Image[names.Length]; row.marks = new Graphic[names.Length];
            row.choiceWidth = 330f / names.Length;
            for (int i = 0; i < names.Length; i++)
            {
                var tile = UIFactory.Image(rect, names[i], Color.clear);
                var tr = tile.rectTransform; tr.anchorMin = tr.anchorMax = new Vector2(0, .5f); tr.pivot = new Vector2(0, .5f);
                tr.anchoredPosition = new Vector2(StartX + i * row.choiceWidth, 0); tr.sizeDelta = new Vector2(row.choiceWidth - 8, 60);
                row.tiles[i] = tile;
                if (gender)
                {
                    var icon = UIFactory.Icon(tr, names[i] + " symbol", i == 0 ? MenuGlyph.Kind.Male : MenuGlyph.Kind.Female, Theme.Text);
                    icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(.5f, .5f);
                    icon.rectTransform.pivot = new Vector2(.5f, .5f); icon.rectTransform.anchoredPosition = Vector2.zero; icon.rectTransform.sizeDelta = new Vector2(38, 38);
                    row.marks[i] = icon;
                }
                else if (colors != null)
                {
                    var swatch = UIFactory.Image(tr, names[i] + " swatch", colors[i]);
                    swatch.rectTransform.anchorMin = swatch.rectTransform.anchorMax = new Vector2(.5f, .5f);
                    swatch.rectTransform.pivot = new Vector2(.5f, .5f); swatch.rectTransform.anchoredPosition = Vector2.zero; swatch.rectTransform.sizeDelta = new Vector2(30, 30);
                    swatch.raycastTarget = false;
                }
                else
                {
                    var text = UIFactory.Label(tr, names[i], Theme.Navigation, 19, Theme.Text, TextAnchor.MiddleCenter);
                    UIFactory.StretchLabel(text.rectTransform); row.marks[i] = text;
                }
                // The small bone marker makes the selection readable even on dark or similar swatches.
                var mark = UIFactory.Image(tr, "Chosen", Theme.Text).rectTransform;
                mark.anchorMin = mark.anchorMax = new Vector2(.5f, 0); mark.pivot = new Vector2(.5f, 0); mark.sizeDelta = new Vector2(30, 2); mark.anchoredPosition = new Vector2(0, 5);
                mark.GetComponent<Image>().raycastTarget = false;
            }
            row.SetIndex(0, false); return row;
        }

        public void SetIndex(int value, bool notify)
        {
            index = (value % tiles.Length + tiles.Length) % tiles.Length;
            Paint(); if (notify) Changed?.Invoke(index);
        }
        void Paint()
        {
            if (tiles == null) return;
            bool focused = EventSystem.current && EventSystem.current.currentSelectedGameObject == gameObject;
            for (int i = 0; i < tiles.Length; i++)
            {
                bool chosen = i == index;
                if (marks[i]) marks[i].color = chosen ? Theme.Text : Theme.Dim; // ivory, as the rest of the menu
                tiles[i].transform.Find("Chosen").gameObject.SetActive(chosen);
            }
        }
        public override void OnSelect(BaseEventData e) { base.OnSelect(e); Paint(); }
        public override void OnDeselect(BaseEventData e) { base.OnDeselect(e); Paint(); }
        public override void OnMove(AxisEventData e)
        {
            if (e.moveDir == MoveDirection.Left || e.moveDir == MoveDirection.Right)
            { SetIndex(index + (e.moveDir == MoveDirection.Left ? -1 : 1), true); UIAudio.Hover(); e.Use(); }
            else base.OnMove(e);
        }
        public void OnSubmit(BaseEventData e) { SetIndex(index + 1, true); UIAudio.Select(); }
        public void OnPointerClick(PointerEventData e)
        {
            if (!IsInteractable() || e.button != PointerEventData.InputButton.Left) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, e.position, e.pressEventCamera, out var point);
            float x = point.x - ((RectTransform)transform).rect.xMin - StartX;
            if (x < 0 || x >= choiceWidth * tiles.Length || x % choiceWidth > choiceWidth - 8) return;
            SetIndex((int)(x / choiceWidth), true); UIAudio.Select();
        }
    }
}

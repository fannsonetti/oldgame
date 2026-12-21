using System;
using Primal.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal
{
    /// <summary>One choice on a creator page, or one icon of its bar. Hover, keyboard and controller share the selection highlight.</summary>
    public sealed class CreatorTile : Selectable, IPointerClickHandler, ISubmitHandler
    {
        public bool chosen;
        /// <summary>An icon of the bar: no plate, only its picture lights up.</summary>
        public bool bare;
        public Func<bool> isChosen;
        /// <summary>The pointer has moved off, though the selection stays until something else takes it.</summary>
        public bool PointerLeft { get; private set; }
        Action click;
        Image plate, mark;
        RawImage picture;
        Text caption;
        bool swatch;
        float hot, lit;

        public static CreatorTile Create(Transform parent, string name, Rect at, Action onClick)
        {
            var r = UIFactory.Rect(parent, name, new Vector2(0, 1), new Vector2(0, 1), at.position, at.size);
            var plate = r.gameObject.AddComponent<Image>(); plate.color = Color.clear;
            var t = r.gameObject.AddComponent<CreatorTile>();
            t.transition = Transition.None; t.targetGraphic = t.plate = plate; t.click = onClick;
            t.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            r.gameObject.AddComponent<HoverSelect>();
            t.mark = UIFactory.Image(r, "Chosen", Theme.Text);
            t.mark.rectTransform.sizeDelta = Vector2.zero;
            return t;
        }

        /// <summary>Shows pixel art at a whole-number scale; never stretched.</summary>
        public void Picture(Texture art, int scale)
        {
            if (!picture)
            {
                picture = new GameObject("Picture", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                picture.transform.SetParent(transform, false); picture.raycastTarget = false;
            }
            picture.texture = art; picture.enabled = art;
            if (art) picture.rectTransform.sizeDelta = new Vector2(art.width, art.height) * scale;
        }

        public void Swatch(Color c)
        {
            swatch = true;
            Picture(Texture2D.whiteTexture, 1);
            picture.rectTransform.sizeDelta = ((RectTransform)transform).sizeDelta - new Vector2(8, 10);
            picture.color = new Color(c.r, c.g, c.b, 1);
        }

        public void Caption(string text)
        {
            caption = UIFactory.Label(transform, text, Theme.Sans, 17, Theme.Muted, TextAnchor.MiddleCenter);
            UIFactory.StretchLabel(caption.rectTransform);
        }

        void Update()
        {
            bool on = IsInteractable();
            bool focused = on && EventSystem.current && EventSystem.current.currentSelectedGameObject == gameObject;
            float step = Time.unscaledDeltaTime / .16f;
            hot = Mathf.MoveTowards(hot, focused ? 1 : 0, step); lit = Mathf.MoveTowards(lit, chosen ? 1 : 0, step);
            float h = Mathf.SmoothStep(0, 1, hot), l = Mathf.SmoothStep(0, 1, lit);
            var tone = Theme.Text;
            tone.a = bare ? .06f * h : swatch ? .14f * h : .045f + .05f * h + .06f * l;
            plate.color = tone;
            var size = ((RectTransform)transform).sizeDelta;
            var m = mark.rectTransform;
            m.anchorMin = m.anchorMax = m.pivot = bare ? new Vector2(0, .5f) : new Vector2(.5f, 0);
            m.sizeDelta = bare ? new Vector2(2, size.y * .5f * l) : new Vector2((size.x - (swatch ? 8 : 0)) * l, swatch ? 3 : 2);
            m.anchoredPosition = Vector2.zero;
            if (picture)
            {
                // a small lift instead of a scale, which would break the pixels
                picture.rectTransform.anchoredPosition = new Vector2(0, swatch ? 1 : bare ? 0 : 2 * h);
                if (!swatch) picture.color = new Color(1, 1, 1, bare ? Mathf.Lerp(.5f, 1, Mathf.Max(h, l)) : on ? 1 : .25f);
            }
            if (caption) caption.color = Color.Lerp(Theme.Muted, Theme.Text, Mathf.Max(h, l));
        }

        public override void OnPointerEnter(PointerEventData e) { base.OnPointerEnter(e); PointerLeft = false; }
        public override void OnPointerExit(PointerEventData e) { base.OnPointerExit(e); PointerLeft = true; }
        public override void OnSelect(BaseEventData e) { base.OnSelect(e); PointerLeft = false; }
        public void OnPointerClick(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) Press(); }
        public void OnSubmit(BaseEventData e) => Press();
        void Press()
        {
            if (!IsActive() || !IsInteractable()) return;
            UIAudio.Select();
            click?.Invoke();
        }
    }
}

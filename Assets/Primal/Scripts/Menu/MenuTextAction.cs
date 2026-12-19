using Primal.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal
{
    /// <summary>
    /// Text-only action for the menus. Rest: muted grey text. Hover, keyboard focus and controller focus all select it
    /// and show one state: warm off-white text with a thin underline, half the text width, centred under the label and
    /// growing outward from its centre on select (shrinking inward on deselect). Colour and underline ease over 180 ms.
    /// No glow, shadow, outline, duplicate text, scaling, fill or accent colour. Deliberately not built on the shared
    /// <see cref="UIFactory"/> rows, so no legacy row styling is inherited.
    /// </summary>
    public class MenuTextAction : Selectable, IPointerClickHandler, ISubmitHandler, IPointerEnterHandler
    {
        public static readonly Color RestColor = new Color32(0x85, 0x85, 0x85, 0xFF);
        public static readonly Color SelectedColor = new Color32(0xEE, 0xEA, 0xE2, 0xFF);
        const float FadeTime = .18f;
        const float UnderlineFraction = .5f;
        const float UnderlineThickness = 1.5f;

        /// <summary>Apply the same focus animation to a control that already owns its input.</summary>
        public static void AnimateLabel(Selectable control, Text text)
        {
            if (!control || !text) return;
            var old = control.GetComponent<RowVisual>();
            if (old) old.enabled = false;
            var animation = control.gameObject.AddComponent<MenuLabelAnimation>();
            animation.Init(control, text);
            if (!control.GetComponent<HoverSelect>()) control.gameObject.AddComponent<HoverSelect>();
        }

        public event System.Action Clicked;
        public bool backSound;
        /// <summary>The page's current choice (a tab): stays lit at rest.</summary>
        public bool chosen;

        Text label;
        Image underline;
        RectTransform underlineRect;
        float t;

        protected override void Awake() { base.Awake(); transition = Transition.None; }

        /// <summary>Builds the action with a transparent hitbox of the given size, centred on its own pivot.</summary>
        public static MenuTextAction Create(Transform parent, string text, Font font, int size, float spacing, Vector2 hitbox, System.Action onClick)
        {
            var go = new GameObject(text, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var r = (RectTransform)go.transform; r.sizeDelta = hitbox;
            var hit = go.GetComponent<Image>(); hit.color = Color.clear; // invisible pointer target
            var action = go.AddComponent<MenuTextAction>();
            action.targetGraphic = hit;
            action.Clicked += onClick;

            action.label = UIFactory.Label(go.transform, text.ToUpperInvariant(), font, size, RestColor, TextAnchor.MiddleCenter, spacing);
            UIFactory.StretchLabel(action.label.rectTransform);

            var line = UIFactory.Image(go.transform, "Underline", SelectedColor);
            action.underline = line;
            action.underlineRect = line.rectTransform;
            action.underlineRect.anchorMin = action.underlineRect.anchorMax = new Vector2(.5f, 0);
            action.underlineRect.pivot = new Vector2(.5f, 1);
            action.underlineRect.anchoredPosition = new Vector2(0, 6);
            action.underlineRect.sizeDelta = new Vector2(0, UnderlineThickness);
            return action;
        }

        void Update()
        {
            bool on = IsActive() && IsInteractable();
            bool focused = on && EventSystem.current && EventSystem.current.currentSelectedGameObject == gameObject;
            t = Mathf.MoveTowards(t, focused ? 1 : 0, Time.unscaledDeltaTime / FadeTime);
            float e = Mathf.SmoothStep(0, 1, t);
            float lit = Mathf.Max(e, chosen ? 1 : 0);
            label.color = !on ? Theme.Disabled : Color.Lerp(RestColor, SelectedColor, lit);
            underline.color = Color.Lerp(RestColor, SelectedColor, lit);
            underlineRect.sizeDelta = new Vector2(label.preferredWidth * UnderlineFraction * lit, UnderlineThickness);
        }

        // Hover selects, so mouse, keyboard and controller share one state.
        public override void OnPointerEnter(PointerEventData e)
        {
            if (IsInteractable() && EventSystem.current && EventSystem.current.currentSelectedGameObject != gameObject)
                EventSystem.current.SetSelectedGameObject(gameObject);
        }

        public override void OnSelect(BaseEventData e)
        {
            base.OnSelect(e);
            if (!Nav.SuppressSound) UIAudio.Hover();
        }

        public void OnPointerClick(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) Press(); }
        public void OnSubmit(BaseEventData e) => Press();

        void Press()
        {
            if (!IsActive() || !IsInteractable()) return;
            if (backSound) UIAudio.Back(); else UIAudio.Select();
            Clicked?.Invoke();
        }
    }

    public sealed class MenuLabelAnimation : MonoBehaviour
    {
        Selectable control;
        Text label;
        Image line;
        float t;
        public void Init(Selectable target, Text text)
        {
            control = target; label = text;
            line = UIFactory.Image(text.transform, "Menu underline", MenuTextAction.SelectedColor);
            line.raycastTarget = false;
            var r = line.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(0, .5f); r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(0, -text.fontSize * .6f);
        }
        void Update()
        {
            bool on = control.IsActive() && control.IsInteractable();
            bool focused = on && EventSystem.current && EventSystem.current.currentSelectedGameObject == control.gameObject;
            t = Mathf.MoveTowards(t, focused ? 1 : 0, Time.unscaledDeltaTime / .18f);
            float lit = Mathf.SmoothStep(0, 1, t);
            label.color = on ? Color.Lerp(MenuTextAction.RestColor, MenuTextAction.SelectedColor, lit) : Theme.Disabled;
            line.color = label.color;
            float width = label.preferredWidth;
            line.rectTransform.anchoredPosition = new Vector2(width * .25f, -label.fontSize * .6f);
            line.rectTransform.sizeDelta = new Vector2(width * .5f * lit, 1.5f);
        }
    }
}

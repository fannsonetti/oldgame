using System.Collections;
using System.Collections.Generic;
using Primal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Primal
{
    /// <summary>One screen of the menu. Pages build their widgets once, then fade/slide in and out.</summary>
    public abstract class MenuPage : MonoBehaviour
    {
        public enum CameraShot { Campfire, Lobby, Character, Face }

        protected MenuController menu;
        protected RectTransform root;
        protected readonly List<Selectable> navOrder = new List<Selectable>();
        protected readonly List<CanvasGroup> stagger = new List<CanvasGroup>();
        CanvasGroup group;
        Coroutine anim;

        public virtual CameraShot Shot => CameraShot.Campfire;
        public bool IsOpen { get; private set; }
        /// <summary>Return false to swallow Back (e.g. while listening for a key binding).</summary>
        public virtual bool CanGoBack => true;
        /// <summary>Where Back leads when the page is hosted outside the main menu.</summary>
        public System.Action BackAction;
        protected void Back() { if (BackAction != null) BackAction(); else menu.Back(); }

        /// <summary>Closes without the fade, for hosts that may disable the page at once.</summary>
        public void HideNow()
        {
            IsOpen = false;
            if (anim != null) StopCoroutine(anim);
            group.alpha = 0; group.interactable = false; group.blocksRaycasts = false;
            OnHidden();
            gameObject.SetActive(false);
        }

        public void Init(MenuController controller)
        {
            menu = controller;
            root = (RectTransform)transform;
            root.pivot = new Vector2(0, 1);
            UIFactory.StretchLabel(root);
            group = GetComponent<CanvasGroup>(); if (!group) group = gameObject.AddComponent<CanvasGroup>(); // a page saved in the scene already has one
            group.alpha = 0; group.interactable = false; group.blocksRaycasts = false;
            Build();
            gameObject.SetActive(false);
        }

        protected abstract void Build();
        protected virtual void OnShown() { }
        protected virtual void OnHidden() { }
        void LateUpdate()
        {
            float fit = Mathf.Min(1, root.rect.height / 1020f, root.rect.width / 1340f);
            root.localScale = Vector3.one * fit;
        }
        protected virtual Selectable FirstSelection() { foreach (var s in navOrder) if (s && s.IsInteractable()) return s; return null; }

        /// <summary>Sub-page header: soft left shade, uppercase serif title and one short ochre rule. Content starts at y = -200.</summary>
        protected Text Header(string title, float shadeWidth = 860)
        {
            var shade = UIFactory.Image(root, "Page shade", Color.black, UIFactory.Gradient(true, new AnimationCurve(new Keyframe(0,.82f),new Keyframe(.7f,.7f),new Keyframe(1,0))));
            var sr=shade.rectTransform;sr.anchorMin=Vector2.zero;sr.anchorMax=new Vector2(0,1);sr.pivot=new Vector2(0,.5f);sr.sizeDelta=new Vector2(shadeWidth,0);sr.anchoredPosition=Vector2.zero;
            var t = UIFactory.Label(root, title.ToUpperInvariant(), Theme.Navigation, 56, Theme.Text, TextAnchor.UpperLeft, 2);
            Place(t.rectTransform, new Vector2(MenuController.Margin, -84));
            var rule = UIFactory.Image(root, "Rule", Theme.Amber).rectTransform;
            Place(rule, new Vector2(MenuController.Margin + 2, -164), new Vector2(72, 3));
            return t;
        }

        /// <summary>Quiet supporting label for a group of controls.</summary>
        protected Text Eyebrow(string text, float y, Color color, float x = MenuController.Margin)
        {
            var label = UIFactory.Label(root, text.ToUpperInvariant(), Theme.Display, 18, color, TextAnchor.UpperLeft, 1.2f);
            Place(label.rectTransform, new Vector2(x, y), new Vector2(600, 24));
            return label;
        }

        protected static void Place(RectTransform r, Vector2 topLeft) => Place(r, topLeft, new Vector2(900, 60));

        protected static void Place(RectTransform r, Vector2 topLeft, Vector2 size)
        {
            r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 1);
            r.anchoredPosition = topLeft; r.sizeDelta = size;
        }

        /// <summary>Adds a CanvasGroup to a row so it can ripple in when the page opens.</summary>
        protected T Stagger<T>(T c) where T : Component
        {
            var g = c.GetComponent<CanvasGroup>();
            if (!g) g = c.gameObject.AddComponent<CanvasGroup>(); // not ??: Unity's fake-null defeats it
            stagger.Add(g);
            return c;
        }

        protected void RefreshNav() => Nav.Vertical(navOrder);

        public void Show(Selectable preferred = null)
        {
            gameObject.SetActive(true);
            IsOpen = true;
            RefreshNav();
            OnShown();
            RefreshNav();
            if (anim != null) StopCoroutine(anim);
            anim = StartCoroutine(Fade(true));
            var sel = preferred && preferred.IsInteractable() ? preferred : FirstSelection();
            if (sel) Nav.Select(sel.gameObject);
        }

        public void SelectDefault()
        {
            var sel = FirstSelection();
            if (sel) Nav.Select(sel.gameObject);
        }

        public IEnumerator Hide()
        {
            IsOpen = false;
            if (anim != null) StopCoroutine(anim);
            yield return anim = StartCoroutine(Fade(false));
            OnHidden();
            gameObject.SetActive(false);
        }

        IEnumerator Fade(bool show)
        {
            group.interactable = false; group.blocksRaycasts = show;
            float dur = show ? 0.45f : 0.2f;
            float a0 = group.alpha;
            var basePos = Vector2.zero;
            for (float t = 0; t < 1; t += Time.unscaledDeltaTime / dur)
            {
                float e = 1 - Mathf.Pow(1 - Mathf.Clamp01(t), 3);
                group.alpha = show ? Mathf.Lerp(a0, 1, e) : Mathf.Lerp(a0, 0, e);
                root.anchoredPosition = basePos + new Vector2(show ? Mathf.Lerp(18, 0, e) : Mathf.Lerp(0, -12, e), 0);
                if (show)
                    for (int i = 0; i < stagger.Count; i++)
                        stagger[i].alpha = Mathf.Clamp01((t * dur - i * 0.045f) / 0.3f);
                yield return null;
            }
            group.alpha = show ? 1 : 0;
            root.anchoredPosition = basePos;
            foreach (var g in stagger) g.alpha = 1;
            group.interactable = show;
        }
    }
}

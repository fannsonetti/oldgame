using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal.UI
{
    /// <summary>
    /// The one highlight every row shares, taken from the main menu: a burnt-ochre wash fading to the right,
    /// a thin warm frame and a marker growing from the left edge. Primary and chosen rows keep a faint wash at rest.
    /// Underline mode (tabs, quiet text actions) draws only a short rule under the label.
    /// </summary>
    public class RowVisual : MonoBehaviour
    {
        public Selectable target;
        public Text label;
        public RectTransform labelRect;
        public Image bar;
        public bool underline;      // tab / quiet style: no wash
        public bool active;         // chosen tab, preset or save
        public bool primary;        // the page's main action
        public Color restColor = Theme.Text;
        public List<Graphic> accents = new List<Graphic>();   // turn amber when hot
        public List<Graphic> reveals = new List<Graphic>();   // fade in when hot
        public float shift = 6f, grow;
        public Graphic border;
        /// <summary>Title-screen style (settings rows): off-white on hover, soft glow, centred underline. No wash, marker or frame.</summary>
        public bool cinematic;

        public float speed = 11f;
        float t;
        Vector2 rest;
        bool init;
        Outline glow;

        public bool Hot => target && target.IsInteractable() && EventSystem.current && EventSystem.current.currentSelectedGameObject == target.gameObject;

        void LateUpdate()
        {
            if (!init && labelRect) { rest = labelRect.anchoredPosition; init = true; }
            t = Mathf.Lerp(t, Hot ? 1 : 0, 1 - Mathf.Exp(-Time.unscaledDeltaTime * speed));
            bool on = target == null || target.IsInteractable();
            if (cinematic) { CinematicLook(on); return; }
            if (labelRect && init) labelRect.anchoredPosition = rest + new Vector2(underline ? 0 : shift * t, 0);
            if (labelRect && grow > 0) labelRect.localScale = Vector3.one * (1 + grow * t);
            foreach (var g in accents) if (g) g.color = Color.Lerp(Theme.Text, Theme.Amber, t);
            foreach (var g in reveals) if (g) { var c = g.color; c.a = Mathf.Lerp(0.55f, 1f, t); g.color = c; }

            if (underline)
            {
                if (label) label.color = !on ? Theme.Disabled : Color.Lerp(active ? Theme.Text : restColor, Theme.Amber, t);
                if (!bar) return;
                bar.rectTransform.sizeDelta = new Vector2((label ? label.preferredWidth : 40) * Mathf.Max(t, active ? 1 : 0), 2);
                bar.color = new Color(Theme.Amber.r, Theme.Amber.g, Theme.Amber.b, Mathf.Max(t, active ? 0.6f : 0));
                return;
            }

            float level = on ? Mathf.Max(t, active ? .32f : primary ? .2f : 0) : 0;
            if (label) label.color = !on ? Theme.Disabled : Color.Lerp(restColor, Theme.Text, Mathf.Max(t, primary || active ? 1 : 0));
            if (target && target.targetGraphic) { var c = Theme.Ember; c.a = .96f * level; target.targetGraphic.color = c; }
            if (border) border.color = new Color(1f, .62f, .28f, level);
            if (bar)
            {
                float h = ((RectTransform)transform).rect.height, k = Mathf.Clamp01(level * 2.5f);
                bar.rectTransform.sizeDelta = new Vector2(Mathf.Max(3, Mathf.Round(h * .13f)) * k, h * k);
                bar.color = new Color(1f, .76f, .38f, k);
            }
        }

        void CinematicLook(bool on)
        {
            if (label)
            {
                label.color = !on ? Theme.Disabled : Color.Lerp(restColor, Theme.Text, t);
                if (!glow) glow = label.gameObject.AddComponent<Outline>();
                glow.effectDistance = new Vector2(3, 3);
                glow.effectColor = new Color(Theme.Text.r, Theme.Text.g, Theme.Text.b, .3f * t);
            }
            foreach (var g in accents) if (g) g.color = on ? Theme.Text : Theme.Disabled;
            foreach (var g in reveals) if (g) { var c = g.color; c.a = Mathf.Lerp(0.55f, 1f, t); g.color = c; }
            if (target && target.targetGraphic) target.targetGraphic.color = Color.clear;
            if (border) border.color = Color.clear;
            if (bar)
            {
                bar.rectTransform.sizeDelta = new Vector2((label ? label.preferredWidth : 0) * t, 1.5f);
                bar.color = new Color(Theme.Text.r, Theme.Text.g, Theme.Text.b, t);
            }
        }
    }
}

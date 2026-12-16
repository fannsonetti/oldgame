using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal.UI
{
    public class MenuSlider : Selectable, IPointerDownHandler, IDragHandler
    {
        public RectTransform track, fill;
        public Text valueText;
        public float value = 0.5f, min, max = 1f, step = 0.05f;
        public Func<float, string> format = v => Mathf.RoundToInt(v * 100).ToString();
        public event Action<float> Changed;

        protected override void Awake() { base.Awake(); transition = Transition.None; }

        public void SetValue(float v, bool notify)
        {
            value = Mathf.Clamp(Mathf.Round(v / step) * step, min, max);
            float k = Mathf.InverseLerp(min, max, value);
            if (fill) fill.anchorMax = new Vector2(k, 1);
            if (valueText) valueText.text = format(value);
            if (notify) Changed?.Invoke(value);
        }

        public override void OnMove(AxisEventData e)
        {
            if (e.moveDir == MoveDirection.Left || e.moveDir == MoveDirection.Right)
            {
                SetValue(value + (e.moveDir == MoveDirection.Left ? -step : step), true);
                UIAudio.Hover();
                e.Use();
            }
            else base.OnMove(e);
        }

        public override void OnPointerDown(PointerEventData e) { base.OnPointerDown(e); Drag(e); }
        public void OnDrag(PointerEventData e) => Drag(e);

        void Drag(PointerEventData e)
        {
            if (!IsInteractable() || !track) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(track, e.position, e.pressEventCamera, out var p))
                SetValue(Mathf.Lerp(min, max, Mathf.InverseLerp(track.rect.xMin, track.rect.xMax, p.x)), true);
        }
    }
}

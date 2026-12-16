using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal.UI
{
    /// <summary>Left/right cycles through options. Clicking the value (or an arrow) steps too.</summary>
    public class OptionSelector : Selectable, IPointerClickHandler, ISubmitHandler
    {
        public Text valueText;
        public string[] options = Array.Empty<string>();
        public int index;
        public event Action<int> Changed;

        protected override void Awake() { base.Awake(); transition = Transition.None; }

        public void SetIndex(int i, bool notify)
        {
            if (options.Length == 0) return;
            index = (i % options.Length + options.Length) % options.Length;
            if (valueText) valueText.text = options[index];
            if (notify) Changed?.Invoke(index);
        }

        public void Step(int d) { SetIndex(index + d, true); UIAudio.Hover(); }

        public override void OnMove(AxisEventData e)
        {
            if (e.moveDir == MoveDirection.Left) { Step(-1); e.Use(); }
            else if (e.moveDir == MoveDirection.Right) { Step(1); e.Use(); }
            else base.OnMove(e);
        }

        public void OnSubmit(BaseEventData e) => Step(1);

        public void OnPointerClick(PointerEventData e)
        {
            if (!IsInteractable()) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, e.position, e.pressEventCamera, out var p);
            float x = p.x - ((RectTransform)transform).rect.xMin;
            Step(x > UIFactory.ValueX - 12 && x < UIFactory.ValueX + 40 ? -1 : 1); // left arrow steps back, anything else forward
        }
    }
}

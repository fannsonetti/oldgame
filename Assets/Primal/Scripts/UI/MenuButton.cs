using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal.UI
{
    public class MenuButton : Selectable, IPointerClickHandler, ISubmitHandler
    {
        public event Action Clicked;
        public bool backSound;

        protected override void Awake() { base.Awake(); transition = Transition.None; }

        public void OnPointerClick(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) Press(); }
        public void OnSubmit(BaseEventData e) => Press();

        void Press()
        {
            if (!IsActive() || !IsInteractable()) return;
            if (backSound) UIAudio.Back(); else UIAudio.Select();
            Clicked?.Invoke();
        }
    }
}

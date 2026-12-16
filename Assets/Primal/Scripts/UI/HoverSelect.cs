using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal.UI
{
    /// <summary>Hover selects (so mouse and keyboard share one highlight) and selection plays the hover tick.</summary>
    public class HoverSelect : MonoBehaviour, IPointerEnterHandler, ISelectHandler
    {
        Selectable s;
        void Awake() => s = GetComponent<Selectable>();
        public void OnPointerEnter(PointerEventData e)
        {
            if (s && s.IsInteractable() && EventSystem.current.currentSelectedGameObject != gameObject)
                EventSystem.current.SetSelectedGameObject(gameObject);
        }
        public void OnSelect(BaseEventData e) { if (!Nav.SuppressSound) UIAudio.Hover(); }
    }
}

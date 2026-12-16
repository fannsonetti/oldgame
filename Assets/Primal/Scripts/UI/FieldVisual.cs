using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal.UI
{
    /// <summary>Underline of a free-standing field warms to amber while it is selected.</summary>
    public class FieldVisual : MonoBehaviour
    {
        public Selectable target;
        public Graphic line;
        float t;
        void LateUpdate()
        {
            bool hot = target && EventSystem.current && EventSystem.current.currentSelectedGameObject == target.gameObject;
            t = Mathf.Lerp(t, hot ? 1 : 0, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 11));
            if (line) line.color = Color.Lerp(Theme.Line, Theme.Amber, t);
        }
    }
}

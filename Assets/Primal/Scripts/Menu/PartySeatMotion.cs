using UnityEngine;

namespace Primal
{
    public sealed class PartySeatMotion : MonoBehaviour
    {
        public Vector3 position;
        public Quaternion rotation;
        float arrival;
        void Awake() { position = transform.position; rotation = transform.rotation; }
        void LateUpdate()
        {
            float ease = 1 - Mathf.Exp(-Time.unscaledDeltaTime * 10);
            transform.position = Vector3.Lerp(transform.position, position, ease);
            transform.rotation = Quaternion.Slerp(transform.rotation, rotation, ease);
            arrival = Mathf.MoveTowards(arrival, 1, Time.unscaledDeltaTime * 4);
            transform.localScale = Vector3.one * Mathf.Lerp(.96f, 1, Mathf.SmoothStep(0, 1, arrival));
        }
    }
}

using UnityEngine;

namespace Primal
{
    /// <summary>
    /// One of the five places a survivor can take in the menu camp, as a scene object so it can be moved in the editor.
    /// The marker's position is where they stand or sit (on the ground) and its yaw is the way they face; a sleeper stands at the
    /// bed's edge facing away from it, then lies back onto the bed. <see cref="CampSeating"/> reads these when they exist.
    /// </summary>
    public sealed class CampSeatMarker : MonoBehaviour
    {
        public int slot;
        public CampActivity activity;

        void OnDrawGizmos()
        {
            Gizmos.color = activity == CampActivity.Sleep ? new Color(.45f, .6f, 1f) : activity == CampActivity.Sit ? new Color(1f, .75f, .3f) : new Color(.5f, 1f, .5f);
            var p = transform.position; var f = Quaternion.Euler(0, transform.eulerAngles.y, 0) * Vector3.forward;
            float height = activity == CampActivity.Sit ? 1.1f : 1.7f;
            Gizmos.DrawWireSphere(p + Vector3.up * (height - .12f), .12f);   // head
            Gizmos.DrawLine(p, p + Vector3.up * (height - .12f));
            Gizmos.DrawLine(p + Vector3.up * .9f, p + Vector3.up * .9f + f * .5f); // facing
            Gizmos.DrawWireCube(p + Vector3.up * .02f, new Vector3(.5f, .04f, .5f));
#if UNITY_EDITOR
            UnityEditor.Handles.Label(p + Vector3.up * (height + .1f), $"Seat {slot} · {activity}");
#endif
        }
    }
}

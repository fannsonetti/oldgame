using UnityEngine;

namespace Primal.Wildlife
{
    /// <summary>Development-only: cycles the rabbit through every Animator state without animal AI.
    /// F9 next · F10 previous · F7 toggles walking a circle at the clip's ground speed (checks foot sliding).</summary>
    // the Animator sits on the model child
    public sealed class RabbitAnimationPreview : MonoBehaviour
    {
        // ground speeds the in-place Hop and Run cycles were authored for (m/s); the blend tree uses the same values
        public const float HopSpeed = 0.36f, RunSpeed = 1.786f;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        static readonly string[] Names = { "Idle", "Alert", "Graze", "Hop (slow movement)", "Run", "Jump + Landing", "Turn left", "Turn right", "Hit reaction", "Death" };
        public float circleRadius = 1.6f;
        Animator animator;
        int index;
        float timer;
        bool walking, grounded;
        Vector3 centre;

        void Awake() { animator = GetComponentInChildren<Animator>(); centre = transform.position; }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.F9)) Select(index + 1);
            if (Input.GetKeyDown(KeyCode.F10)) Select(index - 1);
            if (Input.GetKeyDown(KeyCode.F7)) walking = !walking;
            if (!grounded) grounded = Snap(); // the session adds terrain colliders a frame after load

            float speed = index == 3 ? HopSpeed : index == 4 ? RunSpeed : 0;
            animator.SetFloat("Speed", speed, 0.12f, Time.deltaTime);
            timer += Time.deltaTime;
            string trigger = index == 5 ? "Jump" : index == 6 ? "TurnLeft" : index == 7 ? "TurnRight" : index == 8 ? "Hit" : null;
            float period = index == 5 ? 2.2f : 1.6f;
            if (trigger != null && timer > period) { timer = 0; animator.SetTrigger(trigger); }

            if (walking && speed > 0)
            {
                transform.Rotate(0, -speed / circleRadius * Mathf.Rad2Deg * Time.deltaTime, 0);
                transform.position += transform.forward * speed * Time.deltaTime;
                Snap();
            }
        }

        void Select(int i)
        {
            index = (i % Names.Length + Names.Length) % Names.Length;
            timer = 99;
            animator.SetBool("Alert", index == 1);
            animator.SetBool("Grazing", index == 2);
            animator.SetBool("Dead", index == 9);
            animator.SetBool("Grounded", true);
        }

        bool Snap()
        {
            var p = transform.position;
            if (!Physics.Raycast(p + Vector3.up * 2, Vector3.down, out var hit, 6, 1, QueryTriggerInteraction.Ignore)) return false;
            transform.position = new Vector3(p.x, hit.point.y, p.z);
            return true;
        }

        void OnGUI()
        {
            var r = new Rect(24, Screen.height - 58, 520, 40);
            GUI.Box(r, GUIContent.none);
            GUI.Label(new Rect(r.x + 10, r.y + 4, r.width - 20, 34),
                $"RABBIT PREVIEW  {Names[index]}  ({index + 1}/{Names.Length})\nF9 next · F10 previous · F7 walk circle: {(walking ? "on" : "off")}");
        }
#endif
    }
}

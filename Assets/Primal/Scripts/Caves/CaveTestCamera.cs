using UnityEngine;

namespace Primal.Caves
{
    /// <summary>Free-flying camera for the cave test scene.</summary>
    public sealed class CaveTestCamera : MonoBehaviour
    {
        public float speed = 14f;
        public float lookSpeed = 3f;

        void Update()
        {
            var torch = GetComponent<Light>();
            if (torch != null && Input.GetKeyDown(KeyCode.F)) torch.enabled = !torch.enabled;
            if (Input.GetMouseButton(1))
            {
                var angles = transform.eulerAngles;
                float pitch = Mathf.DeltaAngle(0f, angles.x) - Input.GetAxis("Mouse Y") * lookSpeed;
                transform.rotation = Quaternion.Euler(Mathf.Clamp(pitch, -89f, 89f), angles.y + Input.GetAxis("Mouse X") * lookSpeed, 0f);
            }
            float up = (Input.GetKey(KeyCode.E) ? 1f : 0f) - (Input.GetKey(KeyCode.Q) ? 1f : 0f);
            var move = transform.right * Input.GetAxisRaw("Horizontal") + transform.forward * Input.GetAxisRaw("Vertical") + Vector3.up * up;
            transform.position += move * (speed * (Input.GetKey(KeyCode.LeftShift) ? 3f : 1f) * Time.unscaledDeltaTime);
        }
    }
}

using UnityEngine;

namespace Primal.Caves
{
    /// <summary>A bare first-person walker for the cave mouth test scene, with the size, step and slope limits of the game's player.</summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class CaveWalker : MonoBehaviour
    {
        public Camera eye;
        public Light torch;
        public float walk = 3.2f, run = 6.5f, jump = 4.5f, look = 2.2f;

        CharacterController body;
        float pitch, fall;
        bool placed;
        Vector3 startAt;
        float startYaw;

        void Awake() { body = GetComponent<CharacterController>(); body.enabled = false; }

        /// <summary>Stands the walker somewhere, looking level.</summary>
        public void Place(Vector3 feet, float yaw)
        {
            startAt = feet;
            startYaw = yaw;
            body.enabled = false;
            transform.SetPositionAndRotation(feet, Quaternion.Euler(0f, yaw, 0f));
            body.enabled = true;
            pitch = fall = 0f;
            placed = true;
            Cursor.lockState = CursorLockMode.Locked;
        }

        void Update()
        {
            if (!placed) return;
            if (Input.GetKeyDown(KeyCode.Tab)) Cursor.lockState = Cursor.lockState == CursorLockMode.Locked ? CursorLockMode.None : CursorLockMode.Locked;
            if (Input.GetKeyDown(KeyCode.F)) torch.enabled = !torch.enabled;
            if (Input.GetKeyDown(KeyCode.R)) { Place(startAt, startYaw); return; }
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                transform.Rotate(0f, Input.GetAxis("Mouse X") * look, 0f);
                pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * look, -85f, 85f);
                eye.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }
            var move = Vector3.ClampMagnitude(transform.right * Input.GetAxisRaw("Horizontal") + transform.forward * Input.GetAxisRaw("Vertical"), 1f) * (Input.GetKey(KeyCode.LeftShift) ? run : walk);
            if (body.isGrounded) fall = Input.GetKeyDown(KeyCode.Space) ? jump : -3f;
            else fall += Physics.gravity.y * Time.deltaTime;
            body.Move((move + Vector3.up * fall) * Time.deltaTime);
        }
    }
}

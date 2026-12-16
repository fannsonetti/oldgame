using UnityEngine;

namespace Primal.Gameplay
{
    [DefaultExecutionOrder(-120), RequireComponent(typeof(Camera))]
    public sealed class ThirdPersonCamera : MonoBehaviour
    {
        public PlayerMotor target;
        public LocalPlayerInput input;
        public Vector3 pivotOffset = new Vector3(.5f, 1.35f, 0);
        [Min(0)] public float sensitivity = 2.5f, followSmoothing = 20, distanceSmoothing = 7;
        public float minimumPitch = -28, maximumPitch = 68;
        public float collisionRadius = .24f, collisionPadding = .12f;
        public LayerMask collisionMask = ~0;
        [Min(0)] public float verticalSmoothing = 12, sprintFov = 4;
        [Tooltip("Degrees of shake from a heavy hit; the Camera Shake setting turns it off.")]
        [Min(0)] public float shakeAngle = 3, shakeDecay = 1.8f;
        [Tooltip("Drawing a bow pulls the camera in over the shoulder and narrows the view by this many degrees.")]
        [Min(.5f)] public float aimDistance = 1.15f; [Min(0)] public float aimZoom = 16;
        PlayerInteraction hands; float aimBlend;
        float bowReleased = -10, bowKick;
        public void BowRelease(float draw) { bowReleased = Time.time; bowKick = Mathf.Lerp(1.2f, 4.5f, Mathf.Clamp01(draw)); }
        readonly RaycastHit[] hits = new RaycastHit[64];
        CharacterPresentation presentation;
        AnatomicalHealth health;
        public float Yaw { get; private set; }
        public float Pitch => pitch;
        /// <summary>Detached from the player and flown with the movement keys.</summary>
        public bool Free { get => free; set { free = value; snap = true; if (!value) pitch = Mathf.Clamp(pitch, minimumPitch, maximumPitch); else Shader.SetGlobalVector("_PrimalCameraFocus", Vector4.zero); } }
        bool free;
        const float FlySpeed = 8, FlyBoost = 4;
        float pitch = 15, actualDistance, shoulder = 1, trauma;
        Vector3 pivot;
        bool snap = true;
        uint teleportVersion;
        void OnEnable() => snap = true;
        void Start()
        {
            if (!target) return;
            Yaw = target.transform.eulerAngles.y; GetComponent<Camera>().fieldOfView = GameSettings.Data.fieldOfView;
            health = target.GetComponent<AnatomicalHealth>(); if (health) health.Damaged += OnDamaged;
        }
        void OnDestroy() { if (health) health.Damaged -= OnDamaged; }
        void OnDamaged(BodyPart part, float amount) => trauma = Mathf.Clamp01(trauma + amount / 40);
        void Update()
        {
            if (!target || !input || !input.isLocalPlayer) return;
            if (target.controlsReady && Cursor.lockState == CursorLockMode.Locked && !input.DebugOpen)
            {
                float s = sensitivity * GameSettings.Data.mouseSensitivity;
                Yaw = Mathf.Repeat(Yaw + Input.GetAxisRaw("Mouse X") * s, 360);
                pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y") * s * (GameSettings.Data.invertY ? -1 : 1), free ? -89 : minimumPitch, free ? 89 : maximumPitch);
            }
        }
        void LateUpdate()
        {
            if (!target || !input || !input.isLocalPlayer) return;
            if (free) { Fly(); return; }
            if (teleportVersion != target.TeleportVersion) { teleportVersion = target.TeleportVersion; snap = true; }
            // Only the follow point over the character is smoothed; the shoulder offset turns with the mouse at once.
            Vector3 desired = target.transform.position + Vector3.up * (target.CameraHeight + pivotOffset.y - 1.35f);
            if (!presentation) presentation = target.GetComponentInChildren<CharacterPresentation>();
            if (presentation && presentation.Ragdolled) desired = presentation.RagdollFocus;
            if (target.Mode == LocomotionMode.Hopping) desired.y -= Mathf.Min(.25f, target.GroundDistance);
            Vector3 smoothed = Vector3.Lerp(pivot, desired, Ease(followSmoothing));
            smoothed.y = Mathf.Lerp(pivot.y, desired.y, Ease(verticalSmoothing));
            pivot = snap ? desired : smoothed;
            Quaternion rotation = Quaternion.Euler(pitch, Yaw, 0);
            if (!hands) hands = target.GetComponent<PlayerInteraction>();
            aimBlend = Mathf.MoveTowards(aimBlend, hands && hands.Aiming ? 1 : 0, Time.deltaTime * 5);
            int solidMask = collisionMask & ~(1 << 8);
            // Sweep sideways first, so the shoulder pivot never ends up inside or behind a wall.
            Vector3 side = Quaternion.Euler(0, Yaw, 0) * new Vector3(GameSettings.Data.cameraShoulderOffset, 0, pivotOffset.z) * target.BodySize;
            float length = side.magnitude;
            float open = length > .001f ? Clear(pivot, side / length, length, solidMask) / length : 1;
            shoulder = snap || open < shoulder ? open : Mathf.Lerp(shoulder, open, Ease(distanceSmoothing));
            Vector3 from = pivot + side * shoulder, back = rotation * Vector3.back;
            float distance = GameSettings.Data.cameraDistance * Mathf.Pow(target.BodySize, .4f);
            float allowed = Mathf.Max(.05f, Clear(from, back, Mathf.Lerp(distance, Mathf.Min(aimDistance, distance), Mathf.SmoothStep(0, 1, aimBlend)), solidMask));
            actualDistance = snap || allowed < actualDistance ? allowed : Mathf.Lerp(actualDistance, allowed, Ease(distanceSmoothing));
            transform.SetPositionAndRotation(from + back * actualDistance, rotation * Sway() * Shake() * BowRecoil());
            Vector3 focus = presentation && presentation.Ragdolled ? presentation.RagdollFocus : target.transform.position + Vector3.up * target.CameraHeight;
            Shader.SetGlobalVector("_PrimalCameraFocus", new Vector4(focus.x, focus.y, focus.z, 1));
            if (!presentation) presentation = target.GetComponentInChildren<CharacterPresentation>();
            if (presentation) presentation.SetCameraVisibility(Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.15f, .65f, actualDistance)));
            // Widen only while actually running, not while pushing against a wall.
            float fov = GameSettings.Data.fieldOfView + (target.Sprinting && target.Speed > target.walkSpeed ? sprintFov : 0) - aimZoom * aimBlend;
            var view = GetComponent<Camera>(); view.fieldOfView = Mathf.Lerp(view.fieldOfView, fov, Ease(6));
            snap = false;
        }
        void Fly()
        {
            if (!presentation) presentation = target.GetComponentInChildren<CharacterPresentation>();
            if (presentation) presentation.SetCameraVisibility(1);
            var move = Vector3.zero;
            if (Cursor.lockState == CursorLockMode.Locked && !input.UiOpen && !input.DebugOpen)
            {
                move = Quaternion.Euler(pitch, Yaw, 0) * new Vector3(Axis("Move Right", "Move Left"), 0, Axis("Move Forward", "Move Back")) + Vector3.up * Axis("Jump", "Crouch");
                move *= FlySpeed * (LocalPlayerInput.Held("Sprint") ? FlyBoost : 1);
            }
            transform.SetPositionAndRotation(transform.position + move * Time.unscaledDeltaTime, Quaternion.Euler(pitch, Yaw, 0));
        }
        static float Axis(string plus, string minus) => (LocalPlayerInput.Held(plus) ? 1 : 0) - (LocalPlayerInput.Held(minus) ? 1 : 0);
        static float Ease(float rate) => 1 - Mathf.Exp(-rate * Time.deltaTime);
        // A short string-release impulse, with a soft return; never changes the player's chosen aim.
        Quaternion BowRecoil()
        {
            float t = (Time.time - bowReleased) / .28f;
            if (!GameSettings.Data.cameraShake || t < 0 || t >= 1) return Quaternion.identity;
            float kick = Mathf.Clamp01(t / .12f) * Mathf.Pow(1 - t, 2) * bowKick;
            return Quaternion.Euler(-kick, kick * .18f, kick * .3f);
        }
        /// <summary>How far the camera sphere can travel before something solid; 0 if it starts inside it.</summary>
float Clear(Vector3 origin, Vector3 direction, float length, int mask)
        {
            float clear = length;
            int count = Physics.SphereCastNonAlloc(origin, collisionRadius, direction, hits, length, mask, QueryTriggerInteraction.Ignore);
            Vector3 end = origin + direction * length;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].transform.IsChildOf(target.transform)) continue;
                // thin tree trunks only pull the camera in if it would end up inside one
                var c = hits[i].collider;
                if (c is CapsuleCollider && c.name == "Tree" && (c.ClosestPoint(end) - end).sqrMagnitude > collisionRadius * collisionRadius) continue;
                clear = Mathf.Min(clear, Mathf.Max(0, hits[i].distance - collisionPadding));
            }
            return clear;
        }
        // A tiring archer's sway. It moves the view, and an arrow flies down the middle of the view, so it moves the aim too.
        Quaternion Sway()
        {
            float w = hands ? hands.Wobble : 0, t = Time.time * .9f;
            return w <= 0 ? Quaternion.identity : Quaternion.Euler((Mathf.PerlinNoise(t, 1.7f) - .5f) * 2 * w, (Mathf.PerlinNoise(4.2f, t) - .5f) * 2 * w, 0);
        }
        // View only: Yaw and pitch, and so movement and interaction, are unaffected.
        Quaternion Shake()
        {
            trauma = Mathf.Max(0, trauma - shakeDecay * Time.deltaTime);
            if (!GameSettings.Data.cameraShake || trauma <= 0) return Quaternion.identity;
            float angle = trauma * trauma * shakeAngle, t = Time.time * 25;
            return Quaternion.Euler((Mathf.PerlinNoise(t, 0) - .5f) * 2 * angle, (Mathf.PerlinNoise(0, t) - .5f) * 2 * angle, (Mathf.PerlinNoise(t, t) - .5f) * angle);
        }
        void OnDisable() { bowReleased = -10; Shader.SetGlobalVector("_PrimalCameraFocus", Vector4.zero); if (presentation) presentation.SetCameraVisibility(1); }
    }
}

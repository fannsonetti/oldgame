using UnityEngine;

namespace Primal.Gameplay
{
    [RequireComponent(typeof(PlayerMotor))]
    public sealed class LocalPlayerInput : MonoBehaviour
    {
        public ThirdPersonCamera view;
        public bool isLocalPlayer;
        PlayerMotor motor;
        PlayerRest rest;
        struct Pending { public PlayerCommand command; public float time; }
        readonly System.Collections.Generic.Queue<Pending> pending = new System.Collections.Generic.Queue<Pending>();
        PlayerCommand delayed;
        void Awake() => motor = GetComponent<PlayerMotor>();
        public static bool Held(string action) { foreach (var b in GameSettings.Data.bindings) if (b.action == action) return Input.GetKey(b.key); return false; }
        public static bool Pressed(string action) { foreach (var b in GameSettings.Data.bindings) if (b.action == action) return Input.GetKeyDown(b.key); return false; }
        /// <summary>True while the cursor is captured for play (no menu, console or inventory open).</summary>
        public bool Active => active && !Resting;
        internal bool Resting => rest && rest.BlocksInput;
        bool active;
        void Start() => rest = GetComponent<PlayerRest>();
        void Update()
        {
            if (!isLocalPlayer || !motor.controlsReady) { active = false; return; }
            if (Input.GetMouseButtonDown(0) && !DebugOpen && !UiOpen && !GetComponent<AnatomicalHealth>().IsDead) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            active = Cursor.lockState == CursorLockMode.Locked && Application.isFocused && !DebugOpen && !UiOpen && !(view && view.Free);
            var command = new PlayerCommand();
            if (Active) { command.move = new Vector2((Held("Move Right") ? 1 : 0) - (Held("Move Left") ? 1 : 0), (Held("Move Forward") ? 1 : 0) - (Held("Move Back") ? 1 : 0)); command.cameraYaw = view ? view.Yaw : transform.eulerAngles.y; command.sprint = Held("Sprint"); command.crouch = Held("Crouch"); command.jump = Pressed("Jump") || (motor.flying || motor.Swimming) && Held("Jump"); command.cameraPitch = view ? view.Pitch : 0; command.faceView = view && view.FirstPerson; if (TryGetComponent(out PlayerInteraction hands)) { command.aim = hands.Aiming; command.attacking = hands.Attacking; } }
            float delay = GetComponent<AnatomicalHealth>().ActionDelay;
            if(!Active || delay < .005f) { pending.Clear(); delayed=command; }
            else
            {
                pending.Enqueue(new Pending {command=command,time=Time.time+delay});
                bool jump=false;
                while(pending.Count>0 && pending.Peek().time<=Time.time) { var next=pending.Dequeue(); delayed=next.command; jump|=delayed.jump; }
                delayed.jump=jump;
                delayed.cameraYaw=command.cameraYaw; delayed.cameraPitch=command.cameraPitch;
            }
            motor.Simulate(delayed, Time.deltaTime);
        }
        /// <summary>Set by play-mode checks to hold the camera and controls still.</summary>
        public bool DebugOpen { get; set; }
        public bool UiOpen { get; set; }
        void OnDisable() { if (isLocalPlayer) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; } }
    }
}

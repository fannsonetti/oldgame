using UnityEngine;

namespace Primal.Gameplay
{
    [DefaultExecutionOrder(-75), RequireComponent(typeof(AnatomicalHealth))]
    public sealed class PlayerRest : MonoBehaviour
    {
        public uint Bed { get; internal set; }
        public float Restedness { get; internal set; }
        public bool IsNight => session.clock.IsNight;
        public float WorldSpeed => session.clock.Speed;
        internal bool Refused => Time.unscaledTime < refusedUntil;
        public bool Sleeping => Bed != 0 && !waking && !health.IsIncapacitated;
        internal bool Lying => Sleeping && Body && Body.SleepLying;
        internal bool Waiting { get; private set; }
        // Getting up is part of sleeping: nothing moves the body until it stands on the spot it lay down from.
        internal bool BlocksInput => Sleeping || Waiting || wakeFrame == Time.frameCount || Body && Body.SleepBusy && !health.IsIncapacitated;
        internal AnatomicalHealth health;
        GameplaySession session;
        LocalPlayerInput input;
        CharacterPresentation body;
        CharacterPresentation Body => body ? body : body = GetComponentInChildren<CharacterPresentation>();
        internal int sleepDay; // world day this sleep began (authority only); a new day wakes the sleeper
        bool waking;
        int wakeFrame = -1;
        float refusedUntil;

        internal void Bind(GameplaySession owner, LocalPlayerInput controls, float rested)
        {
            session = owner; input = controls; health = GetComponent<AnatomicalHealth>();
            Restedness = Mathf.Clamp01(rested);
        }

        internal string Refusal(BuildingPiece piece) => session.SleepSpots.Refusal(piece);

        internal void Request(uint bed)
        {
            Waiting = bed != 0;
            refusedUntil = 0;
            if (bed == 0) { waking = true; wakeFrame = Time.frameCount; }
            session.RequestRest(this, bed);
        }

        internal void Mirror(uint bed, float rested, bool reply)
        {
            if (reply && Waiting && bed == 0) refusedUntil = Time.unscaledTime + 2;
            bool lying = bed != 0 && bed != Bed;
            Bed = bed; Restedness = Mathf.Clamp01(rested);
            if (bed == 0) waking = false;
            if (reply || bed != 0) Waiting = false;
            if (!input || !input.isLocalPlayer || !Body) return;
            // The owner steps to the bed's side, facing away, where the clips lie back onto it; observers follow the motor.
            if (lying && session.Buildings && session.Buildings.pieces.TryGetValue(bed, out var piece) && piece)
            {
                // Glide there (no teleport, so the camera follows smoothly); the clip holds on the stand until we arrive.
                SleepSpots.Anchor(piece, transform.position, Body.BodyScale, out var stand);
                glideTo = stand;
            }
            if (bed == 0) glideTo = null;
            Body.SleepBed = Sleeping ? Bed : 0;
        }

        Pose? glideTo;
        const float GlideSpeed = 1.1f, GlideTurn = 200f; // m/s, deg/s

        void Update()
        {
            if (input && input.isLocalPlayer && Body)
            {
                if (glideTo is Pose goal)
                {
                    var motor = GetComponent<PlayerMotor>();
                    motor.Glide(Vector3.MoveTowards(transform.position, goal.position, GlideSpeed * Time.deltaTime),
                        Quaternion.RotateTowards(transform.rotation, goal.rotation, GlideTurn * Time.deltaTime));
                    if ((transform.position - goal.position).sqrMagnitude < 1e-4f && Quaternion.Angle(transform.rotation, goal.rotation) < .5f) glideTo = null;
                }
                Body.SleepHold = glideTo != null;
                Body.SleepBed = Sleeping ? Bed : 0;
                GetComponent<PlayerMotor>().Anchored = Sleeping || Body.SleepBusy;
            }
            if (!input || !input.isLocalPlayer || (Bed == 0 && !Waiting)) return;
            if (!waking && (health.IsIncapacitated || !input.UiOpen && !input.DebugOpen && Application.isFocused
                && (LocalPlayerInput.Pressed("Interact") || LocalPlayerInput.Pressed("Jump"))))
                Request(0);
        }
    }
}

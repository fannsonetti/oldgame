using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Lying down, sleeping and getting up, from the baked Sleep_Bed_{LieDown,Idle,GetUp} clips
    /// (Modeling/Animations/clips_sleep.py). The clips stand at the bed's long side facing away and lie back onto a surface
    /// authored <see cref="SleepSpots.AuthoredBehind"/> behind; the owner's motor is moved to that spot (SleepSpots.Anchor) and the
    /// body is raised or lowered to the real surface as it goes down. Observers get the bed id with the body state.
    /// </summary>
    public sealed partial class CharacterPresentation
    {
        /// <summary>The bed this body sleeps in, or 0. Set by the owner's PlayerRest and from the network.</summary>
        public uint SleepBed;
        /// <summary>Set while the owner's motor glides to the bed's side: the lie-down clip waits on its first frame.</summary>
        public bool SleepHold;
        /// <summary>Lying down, asleep or still getting up.</summary>
        public bool SleepBusy => sleepPhase != SleepPhase.None;
        internal bool SleepLying => sleepPhase == SleepPhase.Idle;
        public float BodyScale => restHipHeight > .1f ? restHipHeight / .87f : 1;

        enum SleepPhase { None, Down, Idle, Up }
        SleepPhase sleepPhase;
        string sleepClipName;
        float sleepStarted, sleepWeight, sleepTime, sleepSurface;
        // A step to the bed's side (the owner's motor moves there) is absorbed here and eased out, never popped.
        Vector3 sleepShift, sleepLastRoot; Quaternion sleepTurn = Quaternion.identity, sleepLastTurn = Quaternion.identity;
        static GameplaySession sleepSession;
        // BedSink: the sleeper settles this far (m, male Avg) into the straw; raise it to lie lower.
        const float AuthoredBed = .37f, BedSink = .12f;

        string SleepClip(SleepPhase phase) => "Sleep_Bed" + (phase == SleepPhase.Down ? "_LieDown" : phase == SleepPhase.Idle ? "_Idle" : "_GetUp");
        float SleepLength(SleepPhase phase) => combatClips.TryGetValue(SleepClip(phase), out var c) ? c.length : 1;

        void BeginSleep(SleepPhase phase, float at) { sleepPhase = phase; sleepStarted = Time.time - at; }

        BuildingPiece SleepPiece(uint id)
        {
            if (!sleepSession) sleepSession = FindObjectOfType<GameplaySession>();
            return sleepSession && sleepSession.Buildings && sleepSession.Buildings.pieces.TryGetValue(id, out var p) ? p : null;
        }

        void PlaySleepClip(float dt)
        {
            var root = motor.transform;
            bool want = SleepBed != 0 && !health.IsIncapacitated && !health.IsDead;
            if (want && sleepPhase == SleepPhase.None || want && sleepPhase == SleepPhase.Up)
            {
                var piece = SleepPiece(SleepBed);
                if (piece && LoadCombatClips())
                {
                    // Lying back down while still getting up starts from the matching point of the way down.
                    float at = sleepPhase == SleepPhase.Up
                        ? (1 - Mathf.Clamp01((Time.time - sleepStarted) / SleepLength(SleepPhase.Up))) * SleepLength(SleepPhase.Down) : 0;
                    sleepSurface = SleepSpots.SurfaceTop(piece);
                    BeginSleep(SleepPhase.Down, at);
                }
            }
            else if (!want && (sleepPhase == SleepPhase.Down || sleepPhase == SleepPhase.Idle))
            {
                // Hurt or killed: let go at once (crawl or ragdoll takes over). Woken or cancelled: get up from where the body is.
                if (health.IsIncapacitated || health.IsDead) sleepPhase = SleepPhase.None;
                else BeginSleep(SleepPhase.Up, sleepPhase == SleepPhase.Down
                    ? (1 - Mathf.Clamp01((Time.time - sleepStarted) / SleepLength(SleepPhase.Down))) * SleepLength(SleepPhase.Up) : 0);
            }
            if (SleepHold && sleepPhase == SleepPhase.Down) sleepStarted = Time.time; // still walking to the bed: hold on the stand
            float t = Time.time - sleepStarted;
            if (sleepPhase == SleepPhase.Down && t >= SleepLength(SleepPhase.Down)) { BeginSleep(SleepPhase.Idle, 0); t = 0; }
            if (sleepPhase == SleepPhase.Up && t >= SleepLength(SleepPhase.Up)) sleepPhase = SleepPhase.None;
            if (sleepPhase != SleepPhase.None) { sleepClipName = SleepClip(sleepPhase); sleepTime = t; }
            // Each clip starts and ends on the relaxed stand; blend in over the procedural stance (and out the same way) so nothing pops.
            sleepWeight = Mathf.MoveTowards(sleepWeight, sleepPhase != SleepPhase.None && !SleepHold ? 1 : 0, dt * (sleepPhase != SleepPhase.None ? 3 : health.IsIncapacitated ? 3 : 5)); // walking to the bed: the walk shows, the clip fades in on arrival

            if ((SleepBed != 0 || sleepPhase != SleepPhase.None) && !SleepHold)
            {
                sleepShift += sleepLastRoot - root.position;
                sleepTurn = sleepLastTurn * Quaternion.Inverse(root.rotation) * sleepTurn;
            }
            sleepLastRoot = root.position; sleepLastTurn = root.rotation;
            if (sleepShift.sqrMagnitude > 4) { sleepShift = Vector3.zero; sleepTurn = Quaternion.identity; } // a real teleport: no slide back
            float ease = 1 - Mathf.Exp(-2.5f * dt); // the step to the bed's side glides in over ~1 s
            sleepShift = Vector3.Lerp(sleepShift, Vector3.zero, ease); sleepTurn = Quaternion.Slerp(sleepTurn, Quaternion.identity, ease);

            if (sleepWeight > 0 && sleepClipName != null && combatClips.TryGetValue(sleepClipName, out var clip))
            {
                for (int i = 0; i < combatBones.Length; i++) { combatBefore[i] = combatBones[i].localRotation; combatPositions[i] = combatBones[i].localPosition; }
                clip.SampleAnimation(combatRig.gameObject, clip.wrapMode == WrapMode.Loop ? Mathf.Repeat(sleepTime, clip.length) : Mathf.Clamp(sleepTime, 0, clip.length));
                if (sleepWeight < 1)
                    for (int i = 0; i < combatBones.Length; i++)
                    {
                        combatBones[i].localRotation = Quaternion.Slerp(combatBefore[i], combatBones[i].localRotation, sleepWeight);
                        combatBones[i].localPosition = Vector3.Lerp(combatPositions[i], combatBones[i].localPosition, sleepWeight);
                    }
                // Lay the body on the real surface: the lower the hips have gone, the more of the height difference applies.
                float lowered = Mathf.Clamp01((restHipHeight - (hips.position.y - root.position.y)) / (.3f * Mathf.Max(.1f, restHipHeight)));
                float authored = (AuthoredBed + BedSink) * BodyScale;
                hips.position += Vector3.up * ((sleepSurface - root.position.y - authored) * lowered * sleepWeight);
            }
            if (sleepShift.sqrMagnitude > 1e-6f || Quaternion.Angle(sleepTurn, Quaternion.identity) > .05f)
            {
                hips.position = root.position + sleepTurn * (hips.position - root.position) + sleepShift;
                hips.rotation = sleepTurn * hips.rotation;
            }
        }
    }
}

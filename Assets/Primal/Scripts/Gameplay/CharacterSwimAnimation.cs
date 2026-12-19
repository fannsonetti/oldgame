using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Swimming, from the baked Swim_* clips (Modeling/Animations/clips_swim.py): treading and a head-up crawl at the surface, hovering and a breaststroke
    /// under it, and the dive and the rise between them. The whole body follows the clip and turns about its hips to the way it swims; arms busy with a
    /// blow, a pickup or food keep their own pose. Observers work it all out from the mirrored motor.
    /// </summary>
    public sealed partial class CharacterPresentation
    {
        const string Tread = "Swim_Surface_Idle", Crawl = "Swim_Surface_Stroke", Hover = "Swim_Under_Idle", Stroke = "Swim_Under_Stroke", DiveDown = "Swim_Dive", RiseUp = "Swim_Rise";
        /// <summary>Arm cycles a second at a speed; both arms pull once in each.</summary>
        internal static float StrokeRate(float speed) => Mathf.Lerp(.45f, 1.05f, Mathf.InverseLerp(.5f, 3.1f, speed));
        float swimWeight, swimMove, swimPhase, swimArms, swimBent, swimTurned = -10, swimBlend = 1; bool swimUnder; string swimClip; Quaternion[] swimPose, swimFrom; Vector3 swimHips, swimHipsFrom;

        void PlaySwimClip(float dt)
        {
            bool on = motor.Swimming && !health.IsDead; swimWeight = Mathf.MoveTowards(swimWeight, on ? 1 : 0, dt * (on ? 3.5f : 4.5f));
            if (swimWeight <= 0) { swimClip = null; swimUnder = false; return; }
            if (!LoadCombatClips() || !combatClips.ContainsKey(Tread)) return;
            float speed = motor.ActualVelocity.magnitude; swimMove = Mathf.MoveTowards(swimMove, Mathf.InverseLerp(.35f, .8f, speed), dt * 3);
            if (on && swimUnder != motor.Dive > .35f) { swimUnder = motor.Dive > .35f; swimTurned = Time.time; }
            swimPhase = Mathf.Repeat(swimPhase + dt * StrokeRate(speed) * (swimUnder ? .75f : 1), 1);
            // one clip at a time; a change is eased from the pose it left
            string turn = swimUnder ? DiveDown : RiseUp; float since = Time.time - swimTurned; bool turning = since < ClipLength(turn) && swimClip != null;
            string name = turning ? turn : swimUnder ? swimMove > .5f ? Stroke : Hover : swimMove > .5f ? Crawl : Tread;
            if (!combatClips.TryGetValue(name, out var clip)) return;
            int n = combatBones.Length; if (swimPose == null || swimPose.Length != n) { swimPose = new Quaternion[n]; swimFrom = new Quaternion[n]; swimClip = null; }
            for (int i = 0; i < n; i++) { combatBefore[i] = combatBones[i].localRotation; combatPositions[i] = combatBones[i].localPosition; }
            int hip = System.Array.IndexOf(combatBones, hips);
            if (name != swimClip) { if (swimClip == null) { System.Array.Copy(combatBefore, swimFrom, n); swimHipsFrom = combatPositions[hip]; } else { System.Array.Copy(swimPose, swimFrom, n); swimHipsFrom = swimHips; } swimClip = name; swimBlend = 0; }
            swimBlend = Mathf.MoveTowards(swimBlend, 1, dt / (turning ? .18f : .3f)); float ease = Mathf.SmoothStep(0, 1, swimBlend), w = Mathf.SmoothStep(0, 1, swimWeight);
            SampleGameplayClip(clip, turning ? since : name == Crawl || name == Stroke ? swimPhase * clip.length : Mathf.Repeat(Time.time, clip.length));
            bool busy = Swinging || EatTime >= 0 || Gathering || PickingUp || BowPose || ThrowCharge >= 0 || ThrowReleasing || health.IsIncapacitated; swimArms = Mathf.MoveTowards(swimArms, busy ? 0 : 1, dt * 7);
            for (int i = 0; i < n; i++)
            {
                swimPose[i] = Quaternion.Slerp(swimFrom[i], combatBones[i].localRotation, ease); string b = combatBones[i].name; int side = b.EndsWith(".L") ? 0 : b.EndsWith(".R") ? 1 : -1;
                bool arm = b.StartsWith("UpperArm") || b.StartsWith("LowerArm") || b.StartsWith("Hand") || b.StartsWith("Shoulder") || b.StartsWith("Clavicle") || b.StartsWith("Fingers") || b.StartsWith("Thumb"), leg = b.StartsWith("UpperLeg") || b.StartsWith("LowerLeg") || b.StartsWith("Foot") || b.StartsWith("Toes");
                float share = w * (arm ? swimArms : 1); if (arm && Held != ItemId.None && (b.StartsWith("Fingers") || b.StartsWith("Thumb"))) share = 0; // what is in the hand stays gripped
                if (side >= 0 && (arm && !health.Functional(Arm(side)) || leg && !health.Functional(side == 0 ? BodyPart.LeftLeg : BodyPart.RightLeg))) share *= .35f; // a broken limb trails
                combatBones[i].localRotation = Quaternion.Slerp(combatBefore[i], swimPose[i], share);
                if (i == hip) { swimHips = Vector3.Lerp(swimHipsFrom, combatBones[i].localPosition, ease); combatBones[i].localPosition = Vector3.Lerp(combatPositions[i], swimHips, w); } else combatBones[i].localPosition = combatPositions[i];
            }
            // head first, up or down, the way the body goes
            swimBent = motor.SwimPitch * motor.Dive * swimMove * w; if (Mathf.Abs(swimBent) > .1f) hips.rotation = Quaternion.AngleAxis(swimBent, motor.transform.right) * hips.rotation;
            if (gatherWeight > .01f && (Gathering || PickingUp))
            {
                string s = HoldingHand == 0 ? ".L" : ".R"; // reaches for what it picks up from where it floats
                if (bones.TryGetValue("Hand" + s, out var hand)) Solve("UpperArm" + s, "LowerArm" + s, "Hand" + s, Vector3.Lerp(hand.position, gatherPoint, gatherWeight), -motor.transform.up + motor.transform.right * (HoldingHand == 0 ? -1 : 1));
            }
            initializedContacts = false; // the feet find the ground afresh when it stands
        }
    }
}

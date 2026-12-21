using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Swimming, from the baked Swim_* clips (Modeling/Pipeline/Animations/clips_swim.py): treading and a head-up crawl at the surface, hovering and a breaststroke
    /// under it, and the dive and the rise between them. The whole body follows the clip and turns about its hips to the way it swims; arms busy with a
    /// blow, a pickup or food keep their own pose. Observers work it all out from the mirrored motor.
    /// </summary>
    public sealed partial class CharacterPresentation
    {
        const string Tread = "Swim_Surface_Idle", Crawl = "Swim_Surface_Stroke", Hover = "Swim_Under_Idle", Stroke = "Swim_Under_Stroke", DiveDown = "Swim_Dive", RiseUp = "Swim_Rise";
        /// <summary>The dive from land (PlayerDiving): off the legs and out into the glide the underwater stroke begins with. Another clip of any body's set can be named here.</summary>
        [Header("Diving from land")] public string shoreDiveClip = "Swim_Shore_Dive";
        bool leaped, splashed; float leapAt; static ParticleSystem drops;
        /// <summary>Arm cycles a second at a speed; both arms pull once in each.</summary>
        internal static float StrokeRate(float speed) => Mathf.Lerp(.45f, 1.05f, Mathf.InverseLerp(.5f, 3.1f, speed));
        float swimWeight, swimMove, swimPhase, swimArms, swimBent, swimTurned = -10, swimBlend = 1; bool swimUnder; string swimClip; Quaternion[] swimPose, swimFrom; Vector3 swimHips, swimHipsFrom;

        void PlaySwimClip(float dt)
        {
            bool leaping = motor.Diving && !health.IsDead, on = (motor.Swimming || leaping) && !health.IsDead; swimWeight = Mathf.MoveTowards(swimWeight, on ? 1 : 0, dt * (leaping ? 10 : on ? 3.5f : 4.5f));
            if (leaping && !leaped) { leapAt = Time.time; splashed = false; swimClip = null; } leaped = leaping;
            if (leaping && motor.Swimming && !splashed) { splashed = true; Splash(); }
            if (swimWeight <= 0) { swimClip = null; swimUnder = false; return; }
            if (!LoadCombatClips() || !combatClips.ContainsKey(Tread)) return;
            float speed = motor.ActualVelocity.magnitude; swimMove = Mathf.MoveTowards(swimMove, Mathf.InverseLerp(.35f, .8f, speed), dt * 3);
            if (leaping) { swimUnder = true; swimTurned = -10; swimMove = 1; } // comes out of the leap already gliding
            else if (on && swimUnder != motor.Dive > .35f) { swimUnder = motor.Dive > .35f; swimTurned = Time.time; }
            swimPhase = Mathf.Repeat(swimPhase + dt * StrokeRate(speed) * (swimUnder ? .75f : 1), 1); if (leaping) swimPhase = 0;
            // one clip at a time; a change is eased from the pose it left
            string turn = swimUnder ? DiveDown : RiseUp; float since = Time.time - swimTurned; bool turning = since < ClipLength(turn) && swimClip != null;
            string name = leaping && combatClips.ContainsKey(shoreDiveClip) ? shoreDiveClip : turning ? turn : swimUnder ? swimMove > .5f ? Stroke : Hover : swimMove > .5f ? Crawl : Tread;
            if (!combatClips.TryGetValue(name, out var clip)) return;
            int n = combatBones.Length; if (swimPose == null || swimPose.Length != n) { swimPose = new Quaternion[n]; swimFrom = new Quaternion[n]; swimClip = null; }
            for (int i = 0; i < n; i++) { combatBefore[i] = combatBones[i].localRotation; combatPositions[i] = combatBones[i].localPosition; }
            int hip = System.Array.IndexOf(combatBones, hips);
            if (name != swimClip) { if (swimClip == null) { System.Array.Copy(combatBefore, swimFrom, n); swimHipsFrom = combatPositions[hip]; } else { System.Array.Copy(swimPose, swimFrom, n); swimHipsFrom = swimHips; } swimClip = name; swimBlend = 0; }
            swimBlend = Mathf.MoveTowards(swimBlend, 1, dt / (leaping ? .1f : turning ? .18f : .3f)); float ease = Mathf.SmoothStep(0, 1, swimBlend), w = Mathf.SmoothStep(0, 1, swimWeight);
            SampleGameplayClip(clip, name == shoreDiveClip ? Mathf.Min(Time.time - leapAt, clip.length - .001f) : turning ? since : name == Crawl || name == Stroke ? swimPhase * clip.length : Mathf.Repeat(Time.time, clip.length));
            bool busy = !leaping && (Swinging || EatTime >= 0 || Gathering || PickingUp || BowPose || ThrowCharge >= 0 || ThrowReleasing || health.IsIncapacitated); swimArms = Mathf.MoveTowards(swimArms, busy ? 0 : 1, dt * 7);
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

        /// <summary>Water thrown up where a diver goes in.</summary>
        void Splash()
        {
            var at = motor.transform.position + motor.transform.forward * .4f; if (!World.Current.SurfaceAt(at, out float level, out _, out _)) return; at.y = level;
            if (!drops)
            {
                drops = new GameObject("Splash drops").AddComponent<ParticleSystem>(); drops.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = drops.main; main.playOnAwake = false; main.loop = false; main.startLifetime = new ParticleSystem.MinMaxCurve(.45f, .95f); main.gravityModifier = 1.3f; main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 240;
                main.startSize = new ParticleSystem.MinMaxCurve(.04f, .13f);
                var emission = drops.emission; emission.enabled = false; var shape = drops.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 34; shape.radius = .35f;
                drops.GetComponent<ParticleSystemRenderer>().sharedMaterial = new Material(Shader.Find("Primal/PS1 Unlit")) { name = "Splash drops", color = Color.white };
            }
            float force = Mathf.InverseLerp(3, 16, motor.ActualVelocity.magnitude); var burst = drops.main; burst.startSpeed = new ParticleSystem.MinMaxCurve(1.5f + force, 4 + 5 * force);
            var sun = RenderSettings.sun; float light = Mathf.Clamp(RenderSettings.ambientLight.grayscale + (sun && sun.isActiveAndEnabled ? sun.intensity * sun.color.grayscale * .7f : 0), .06f, 1); // drops are unlit: dark at night
            burst.startColor = new ParticleSystem.MinMaxGradient(new Color(.55f * light, .72f * light, .76f * light), new Color(.9f * light, .96f * light, .97f * light));
            drops.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.up + motor.transform.forward * .25f)); drops.Emit(Mathf.RoundToInt(Mathf.Lerp(50, 130, force)));
        }
    }
}

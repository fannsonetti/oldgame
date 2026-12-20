using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// A jump that becomes a dive. On the press the motor looks along the way it would jump: deep water where the leap comes down, and no land to
    /// walk on past the water within <see cref="diveClearance"/>, and it goes in head first; a stream with a bank in reach, a puddle, shallows or plain ground
    /// and it jumps as ever. Beaches shelve gently, so it may be off the dry sand at a run or out of water up to the thighs, and in thin water the dive is flat. The leap and the first moment under water are played out here, then <see cref="Swim"/> has the body.
    /// </summary>
    public sealed partial class PlayerMotor
    {
        [Header("Diving from land")]
        [Tooltip("Metres ahead in which land past the water makes it a jump across instead of a dive.")]
        [Min(1)] public float diveClearance = 5;
        [Tooltip("Least metres of water where the body goes in and runs on. A harder fall asks for more.")]
        [Min(1.2f)] public float diveDepth = 1.35f;
        [Tooltip("Metres a second off the legs: the least, and the most when deep water is a little farther out.")]
        [Min(0)] public float divePush = 3.2f, divePushMost = 5;
        [Min(0)] public float diveHeight = .75f, diveWindupTime = .22f;

        /// <summary>In a dive from land: from the takeoff until the body has spent its way in the water. <see cref="Swimming"/> tells the air from the water.</summary>
        public bool Diving { get; private set; }

        /// <summary>One thing the look ahead met, for the debug view.</summary>
        public enum DiveMark { OwnGround, Water, Bank, Blocked, Path, Entry }
        public struct DiveProbe { public Vector3 from, to; public DiveMark mark; }
        /// <summary>When set, filled by <see cref="CanDive"/> with every ray it cast (DiveDebug).</summary>
        [System.NonSerialized] public List<DiveProbe> diveProbes;
        /// <summary>Why the last look ahead ended as it did.</summary>
        public string DiveVerdict { get; private set; } = "";

        const float Wading = .95f, Reach = 2.2f, Stride = .4f, EntryDepth = .35f;
        bool leapIntent; Vector3 leapWay; float leapPush, leapDepth, leapTime, plungeTime, plungeDrag;

        float LeapSpeed(Vector3 way, float push) => Mathf.Max(push * Mathf.Clamp(Anatomy.BurdenSpeed(Anatomy.Burden(inventory)), .5f, 1), Vector3.Dot(new Vector3(velocity.x, 0, velocity.z), way));
        float LeapRise => Mathf.Sqrt(diveHeight * -2 * EffectiveGravity) * Mathf.Min(1, Anatomy.BurdenJump(Anatomy.Burden(inventory)));

        /// <summary>The way a jump would go: where the keys point, else where the body is moving, else where it faces.</summary>
        Vector3 LeapWay(in PlayerCommand command)
        {
            var keys = Quaternion.Euler(0, command.cameraYaw, 0) * new Vector3(command.move.x, 0, command.move.y); if (keys.sqrMagnitude > .01f) return keys.normalized;
            var going = new Vector3(velocity.x, 0, velocity.z); if (going.sqrMagnitude > 1) return going.normalized;
            return Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        }

        bool Verdict(bool dive, string why) { DiveVerdict = why; return dive; }
        void Mark(Vector3 from, Vector3 to, DiveMark mark) => diveProbes?.Add(new DiveProbe { from = from, to = to, mark = mark });

        /// <summary>Whether a jump from here, this way, would be a dive.</summary>
        public bool CanDive(Vector3 feet, Vector3 way)
        {
            diveProbes?.Clear(); float size = BodySize; var world = World.Current; if (!inventory) inventory = GetComponent<Inventory>();
            if (Swimming || Diving || Mode != LocomotionMode.Standing || inventory && inventory.Hauling || Reaction && Reaction.Petrified) return Verdict(false, "cannot dive now");
            if (world.DepthAt(feet) > Wading * size) return Verdict(false, "already in the water");

            // the land: rays straight down on three lanes, from over the head. Each lane leaves the near shore, meets water, and must meet no ground after it.
            bool water = false; var side = Vector3.Cross(Vector3.up, way);
            for (int lane = -1; lane <= 1; lane++)
            {
                var along = Quaternion.AngleAxis(lane * 12, Vector3.up) * way; bool wet = false;
                for (float d = Stride; d <= diveClearance + .01f; d += Stride)
                {
                    var over = feet + side * (lane * .35f * size) + along * d; over.y = feet.y + Reach * size; bool sea = world.SurfaceAt(over, out float level, out _, out _);
                    bool hit = Physics.SphereCast(over, .15f, Vector3.down, out var ground, over.y - Mathf.Min(level, feet.y) + 6, environmentMask, QueryTriggerInteraction.Ignore);
                    if (sea && (!hit || ground.point.y < level)) { wet = water = true; Mark(over, new Vector3(over.x, level, over.z), DiveMark.Water); continue; } // what is under water is no bank
                    if (!hit) continue;
                    bool walkable = Vector3.Angle(ground.normal, Vector3.up) <= controller.slopeLimit;
                    Mark(over, ground.point, wet && walkable ? DiveMark.Bank : DiveMark.OwnGround);
                    if (wet && walkable) return Verdict(false, $"land {d:0.0} m ahead");
                }
            }

            // the leap itself: a body thrown along the arc it will take, until it meets the water
            int seen = diveProbes?.Count ?? 0; float last = -1;
            for (int i = 0; i <= 3; i++)
            {
                leapPush = Mathf.Lerp(divePush, Mathf.Max(divePush, divePushMost), i / 3f); float speed = LeapSpeed(way, leapPush); if (speed <= last) continue; last = speed; // a runner has that and more already
                if (diveProbes != null) diveProbes.RemoveRange(seen, diveProbes.Count - seen);
                if (Arc(feet, way, speed, size, water, out bool thin)) return true; if (!thin) return false;
            }
            return false;
        }

        /// <summary>One leap at one speed. Thin: it came down in water, but too little of it.</summary>
        bool Arc(Vector3 feet, Vector3 way, float speed, float size, bool water, out bool thin)
        {
            thin = false; float rise = LeapRise, gravityNow = EffectiveGravity; var at = feet; var chest = Vector3.up * (.75f * size);
            for (float t = 0; t < 4;)
            {
                t += .06f; var next = feet + way * (speed * t) + Vector3.up * (rise * t + .5f * gravityNow * t * t); var step = next - at;
                if (Physics.SphereCast(at + chest, .28f * size, step.normalized, out var wall, step.magnitude, environmentMask, QueryTriggerInteraction.Ignore)) { Mark(at + chest, wall.point, DiveMark.Blocked); return Verdict(false, water ? "something in the way" : "no water ahead"); }
                Mark(at + chest, next + chest, DiveMark.Path); at = next;
                if (rise + gravityNow * t < 0 && World.Current.SurfaceAt(at, out float level, out _, out _) && level > at.y) { bool deep = Entry(at, level, way, rise + gravityNow * t, size); thin = !deep && leapDepth > .3f; return deep; }
            }
            return Verdict(false, "no water ahead");
        }

        /// <summary>The water where the leap comes down: deep enough there and as far as the body runs on under it.</summary>
        bool Entry(Vector3 at, float level, Vector3 way, float fall, float size)
        {
            leapDepth = 0; if (World.Current.IceOver(at)) return Verdict(false, "ice over the water");
            float need = Mathf.Max(diveDepth, .75f + .085f * Mathf.Abs(fall)) * size, least = float.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                var over = at + way * (i * .7f * size); over.y = level; float depth = Bed(over, Mathf.Max(need, 2.4f * size) + .5f); least = Mathf.Min(least, depth);
                Mark(over, over + Vector3.down * Mathf.Min(depth, need), depth < need ? DiveMark.Blocked : DiveMark.Entry);
            }
            leapDepth = least / size;
            return least < need ? Verdict(false, $"too shallow: {least:0.0} of {need:0.0} m") : Verdict(true, $"dive: {(least > need + .4f ? "over " : "")}{least:0.0} m deep");
        }

        /// <summary>Metres from a point on the water down to whatever lies under it.</summary>
        float Bed(Vector3 surface, float most)
        {
            float depth = World.Current.GroundAt(surface.x, surface.z, out float ground) ? surface.y - ground : most;
            if (Physics.Raycast(surface + Vector3.up * .5f, Vector3.down, out var hit, most + .5f, environmentMask, QueryTriggerInteraction.Ignore)) depth = Mathf.Min(depth, surface.y - hit.point.y);
            return Mathf.Clamp(depth, 0, most);
        }

        /// <summary>On the press: settles whether this jump is a dive, as seen from where it will leave the ground.</summary>
        void Intend(in PlayerCommand command)
        {
            leapWay = LeapWay(command); var carried = new Vector3(velocity.x, 0, velocity.z) * jumpWindupTime;
            leapIntent = CanDive(transform.position + carried, leapWay);
        }

        float WindupTime => leapIntent ? Mathf.Lerp(diveWindupTime, jumpWindupTime, Mathf.InverseLerp(.5f, walkSpeed, Speed)) : jumpWindupTime;

        /// <summary>Off the ground and into the dive.</summary>
        void Leap()
        {
            float speed = LeapSpeed(leapWay, leapPush); Diving = true; leapIntent = false; leapTime = plungeTime = 0; Grounded = Crouching = Sprinting = false; windup = -1;
            velocity = leapWay * speed + Vector3.up * LeapRise; SwimPitch = 0; Dive = 0;
        }

        /// <summary>Takes the step over during a dive, in the air and for the first moment under water.</summary>
        bool DiveStep(in PlayerCommand command, float dt)
        {
            if (!Diving) return false;
            float size = BodySize; leapTime += dt; bool wet = World.Current.SurfaceAt(transform.position, out float level, out _, out _); float deep = wet ? level - transform.position.y : -100;
            if (health.IsIncapacitated || Mode != LocomotionMode.Standing || !Swimming && leapTime > 6) { Diving = false; return false; }
            if (!Swimming && velocity.y < 0 && deep > EntryDepth * size)
            {
                Swimming = true; diving = true; plungeTime = 0; float fall = Mathf.Max(0, -velocity.y); // a soft entry goes about two metres down, a fall from a cliff deeper, and neither into the bed
                float room = Mathf.Max(.3f, Bed(new Vector3(transform.position.x, level, transform.position.z), 12) - (EntryDepth + .4f) * size); plungeDrag = Mathf.Max(2.4f, fall / Mathf.Min(room, 1 + .17f * fall));
            }
            if (Swimming)
            {
                plungeTime += dt; var flat = new Vector3(velocity.x, 0, velocity.z); flat *= Mathf.Exp(-1.5f * dt * Mathf.InverseLerp(diveSpeed * .8f, sprintSpeed, flat.magnitude) * 2);
                float down = velocity.y * Mathf.Exp(-plungeDrag * dt) + (plungeTime > .35f ? 1.6f * dt : 0); velocity = flat + Vector3.up * down; DesiredVelocity = velocity;
            }
            else { velocity.y = Mathf.Max(-45, velocity.y + EffectiveGravity * dt); DesiredVelocity = velocity; }
            Grounded = false; // thin water has ground right under it, but nobody stands
            // stretched out, head along the way it flies
            Dive = Mathf.MoveTowards(Dive, 1, dt / .36f); float climb = velocity.sqrMagnitude > .04f ? -Mathf.Asin(Mathf.Clamp(velocity.y / velocity.magnitude, -1, 1)) * Mathf.Rad2Deg : 0;
            SwimPitch = Mathf.Lerp(SwimPitch, Mathf.Clamp(climb, -40, Mathf.Lerp(26, 72, Mathf.InverseLerp(1.3f, 2.4f, leapDepth))) * Dive, 1 - Mathf.Exp(-(Swimming ? 5 : 9) * dt));
            controller.height = Mathf.MoveTowards(controller.height, Mathf.Lerp(standingHeight, 1, Dive) * size, dt * 3); controller.center = Vector3.up * (controller.height * .5f + .02f * size); controller.stepOffset = .3f * size;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(leapWay), 1 - Mathf.Exp(-rotationSpeed * dt));

            var before = transform.position; var flags = controller.Move(velocity * dt); ActualVelocity = (transform.position - before) / dt;
            MoveDirection = leapWay; GroundNormal = Vector3.up; GroundDistance = 3; PlanarAcceleration = Vector3.zero; previousActual = ActualVelocity; Speed = Vector3.ProjectOnPlane(ActualVelocity, Vector3.up).magnitude;
            if ((flags & CollisionFlags.Sides) != 0) { velocity.x = ActualVelocity.x; velocity.z = ActualVelocity.z; }
            if ((flags & CollisionFlags.Above) != 0 && velocity.y > 0) velocity.y = 0;
            stamina.Simulate(dt, false); health.SimulateRecovery(dt, false);
            if ((flags & CollisionFlags.Below) != 0 && velocity.y < 0)
            {
                if (Swimming) velocity.y = 0; else { Land(velocity.y); velocity.y = -2; Diving = false; } // came down on something after all
            }
            // spent: from here the player swims, up to the surface unless the keys say down
            if (Swimming && plungeTime > .55f && velocity.y > -.35f || plungeTime > 1.6f) { Diving = false; diving = command.crouch || command.move.y > .1f && command.cameraPitch > divePitch; }
            return true;
        }
    }
}

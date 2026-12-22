using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// The motor in water deep enough to lift it. At the surface the body floats with its head out and rides tide and waves; crouch, or a steep look
    /// down while swimming on, takes it under. There it goes where the camera looks and stays down, weightless but for a slight lift in the last half metre,
    /// until it swims up again. Jump climbs, and at the surface pulls the body up onto a low edge in front of it.
    /// </summary>
    public sealed partial class PlayerMotor
    {
        [Header("Swimming")]
        [Min(0)] public float swimSpeed = 1.9f, swimSprintSpeed = 3.1f, diveSpeed = 1.8f, diveSprintSpeed = 2.9f, climbSpeed = 1.5f;
        [Min(0)] public float swimAcceleration = 5, waterDrag = 1.4f, swimTurn = 5;
        [Tooltip("Degrees below the horizon at which swimming forward at the surface becomes a dive.")]
        [Range(10, 80)] public float divePitch = 32;
        /// <summary>Metres from feet to surface: where the body starts to swim, where it stands again, and how deep it floats.</summary>
        const float SwimFrom = 1.3f, WadeFrom = 1.12f, Float = 1.38f, LowFrom = .72f, Ledge = .95f;

        public bool Swimming { get; private set; }
        /// <summary>0 upright with the head out of the water, 1 stretched out under it.</summary>
        public float Dive { get; private set; }
        /// <summary>Where the body heads under water, in degrees below the horizon, eased.</summary>
        public float SwimPitch { get; private set; }
        /// <summary>The mouth's height over the feet: under water there, no breath is to be had.</summary>
        public float MouthHeight => (Swimming ? Mathf.Lerp(1.52f, .6f, Dive) : Mode == LocomotionMode.Crawling || Mode == LocomotionMode.Immobilized ? LowFrom : Crouching ? 1.05f : 1.52f) * BodySize;
        bool diving; float leaping;

        /// <summary>Takes the step over when the water carries the body. False leaves it to the legs.</summary>
        bool Swim(in PlayerCommand command, float dt)
        {
            leaping = Mathf.Max(0, leaping - dt);
            float size = BodySize; var at = transform.position; bool low = Mode == LocomotionMode.Crawling || Mode == LocomotionMode.Immobilized;
            bool water = World.Current.SurfaceAt(at, out float level, out _, out _); float deep = water ? level - at.y : -100, from = (low ? LowFrom : SwimFrom) * size;
            if (Swimming && Dive > .05f && deep < from && water) deep = Mathf.Min(from, Bed(new Vector3(at.x, level, at.z), from)); // stretched out near the surface it has not stood up: the water under it counts
            bool lid = Swimming && at.y < level - .5f * size && World.Current.IceOver(at); // under ice nobody stands up: the body would jam between it and the bed
            if (leaping > 0 && velocity.y > 0 || !lid && deep < (Swimming ? from - (SwimFrom - WadeFrom) * size : from)) { Leave(dt); return false; }
            if (!Swimming) { Swimming = true; diving = false; windup = -1; velocity.y = Mathf.Max(velocity.y, -9); }

            float rest = Float * size, over = rest - deep; // over: metres above the floating height, negative below it
            bool ahead = command.move.y > .1f && command.cameraPitch > divePitch;
            if (over > -.06f && !command.crouch && !ahead) diving = false; else if (command.crouch || ahead) diving = true;
            if (command.jump && over > -.3f) { diving = false; if (!World.Current.IceOver(at) && Climb(command, level, size)) return false; } // out through a hole in the ice, not through the ice

            // strong limbs swim, a lost or broken one slows the body but never strands it
            float limbs = (Limb(BodyPart.LeftArm) + Limb(BodyPart.RightArm) + Limb(BodyPart.LeftLeg) + Limb(BodyPart.RightLeg)) * .25f;
            if (!inventory) inventory = GetComponent<Inventory>(); bool hauling = inventory && inventory.Hauling; float burden = Anatomy.Burden(inventory); stamina.burden = burden;
            float able = Mathf.Lerp(.3f, 1, limbs) * speedScale * Anatomy.BurdenSpeed(burden) * (hauling ? .5f : 1);
            var flat = Vector3.ClampMagnitude(Quaternion.Euler(0, command.cameraYaw, 0) * new Vector3(command.move.x, 0, command.move.y), 1);
            Sprinting = command.sprint && !hauling && flat.sqrMagnitude > .01f && stamina.CanSprint && stamina.Current > 1;
            Vector3 want;
            if (diving)
            {
                want = Vector3.ClampMagnitude(Quaternion.Euler(command.cameraPitch, command.cameraYaw, 0) * new Vector3(command.move.x, 0, command.move.y), 1) * (Sprinting ? diveSprintSpeed : diveSpeed);
                want.y += ((command.jump ? 1 : 0) - (command.crouch ? 1 : 0)) * climbSpeed;
                if (want.y >= 0 && over > -.6f * size) want.y += .35f; // the last half metre lifts
                want *= able;
            }
            else { want = flat * (Sprinting ? swimSprintSpeed : swimSpeed) * able; want.y = Mathf.Clamp(-over * 3.5f, -2.5f, 2.2f); }
            if (health.IsIncapacitated) { want = Vector3.down * .25f; diving = deep > rest + .1f; } // a body that cannot swim goes down
            MoveDirection = flat; DesiredVelocity = want;
            velocity *= Mathf.Exp(-waterDrag * Mathf.Max(0, velocity.magnitude - swimSprintSpeed) * .5f * dt); // a plunge is spent in a few metres
            velocity = Vector3.MoveTowards(velocity, want, (diving ? swimAcceleration : swimAcceleration * 1.6f) * dt);

            Dive = Mathf.MoveTowards(Dive, diving || lid || deep > rest + .55f ? 1 : 0, dt * 2.2f);
            float climb = velocity.sqrMagnitude > .04f ? -Mathf.Asin(Mathf.Clamp(velocity.y / velocity.magnitude, -1, 1)) * Mathf.Rad2Deg : 0;
            SwimPitch = Mathf.Lerp(SwimPitch, Mathf.Clamp(climb, -75, 75) * Dive, 1 - Mathf.Exp(-5 * dt));
            controller.height = Mathf.MoveTowards(controller.height, Mathf.Lerp(low ? 1 : standingHeight, 1, Dive) * size, dt * 3);
            float bed = 0; bool tight = lid && World.Current.GroundAt(at.x, at.z, out bed); if (tight) controller.height = Mathf.Min(controller.height, Mathf.Max(controller.radius * 2, level - bed - .3f)); // flat enough for the gap over the bed
            controller.center = Vector3.up * (controller.height * .5f + .02f * size); controller.stepOffset = lid ? 0 : .3f * size; // a step up on a steep bed would lift it through the ice

            var motion = velocity * dt;
            if (World.Current.IceOver(at)) motion.y = Mathf.Min(motion.y, level - .12f - controller.height - at.y); // ice is a lid
            if (tight && World.Current.GroundAt(at.x + motion.x, at.z + motion.z, out float next) && next > bed && level - next < controller.radius * 2 + .3f) motion.x = motion.z = 0; // no further where the gap closes, only back
            var before = transform.position; var flags = controller.Move(motion); ActualVelocity = (transform.position - before) / dt;
            if (flags != CollisionFlags.None) velocity = Vector3.ClampMagnitude(ActualVelocity, velocity.magnitude); // what it ran into took the speed
            Grounded = false; Crouching = false; GroundNormal = Vector3.up; GroundDistance = 3; PlanarAcceleration = Vector3.zero; previousActual = ActualVelocity;
            Speed = Vector3.ProjectOnPlane(ActualVelocity, Vector3.up).magnitude;
            if (!health.IsIncapacitated && (command.aim || command.faceView || !command.attacking && flat.sqrMagnitude > .01f))
                transform.rotation = Quaternion.Slerp(transform.rotation, command.aim || command.faceView ? Quaternion.Euler(0, command.cameraYaw, 0) : Quaternion.LookRotation(flat), 1 - Mathf.Exp(-swimTurn * (command.faceView ? 2 : 1) * dt));
            bool effort = DesiredVelocity.sqrMagnitude > .3f;
            stamina.Simulate(dt, Sprinting, hauling, hauling ? inventory.HaulEffort : 1); health.SimulateRecovery(dt, !effort);
            return true;
        }

        float Limb(BodyPart part) => health.Functional(part) ? Mathf.Lerp(.4f, 1, health.GetNormalized(part)) : 0;

        void Leave(float dt)
        {
            if (Swimming) { Swimming = diving = false; velocity.y = Mathf.Clamp(velocity.y, -2, leaping > 0 ? 20 : 1); }
            Dive = Mathf.MoveTowards(Dive, 0, dt * 4); SwimPitch = Mathf.MoveTowards(SwimPitch, 0, dt * 180);
        }

        /// <summary>Up from the surface onto ice, a rock or a bank in front, if its top is low enough and can be stood on.</summary>
        bool Climb(in PlayerCommand command, float level, float size)
        {
            if (health.IsIncapacitated || Mode != LocomotionMode.Standing) return false;
            var way = Quaternion.Euler(0, command.cameraYaw, 0) * Vector3.forward; var over = new Vector3(transform.position.x, level + (Ledge + .05f) * size, transform.position.z) + way * .75f * size;
            if (!Physics.Raycast(over, Vector3.down, out var top, (Ledge + .35f) * size, environmentMask, QueryTriggerInteraction.Ignore) || top.normal.y < .7f) return false;
            if (Physics.CheckSphere(top.point + Vector3.up * .5f * size, .28f * size, environmentMask, QueryTriggerInteraction.Ignore) || !stamina.Consume(stamina.jumpCost)) return false;
            float rise = top.point.y - transform.position.y + .25f; velocity = way * 2.6f + Vector3.up * Mathf.Sqrt(2 * -EffectiveGravity * Mathf.Max(.3f, rise));
            leaping = .6f; Leave(0); return true;
        }

        void Dry() { Swimming = diving = Diving = leapIntent = false; Dive = SwimPitch = leaping = 0; }
    }
}

using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>aim: face the camera yaw (drawing a bow) instead of the way being walked. attacking: hold the facing the blow was started with. faceView: first person, the body turns with the view; it changes nothing else.</summary>
    public struct PlayerCommand { public Vector2 move; public float cameraYaw, cameraPitch; public bool sprint, jump, crouch, aim, attacking, faceView; }
    public struct MotorState
    {
        public bool grounded, crouching, sprinting, swimming, diving;
        public float dive, swimPitch;
        public float speed, crawlPhase, groundDistance, verticalSpeed, jumpWindup;
        public Vector3 velocity, acceleration, moveDirection, desiredVelocity, groundNormal;
    }

    [RequireComponent(typeof(CharacterController), typeof(AnatomicalHealth), typeof(PlayerStamina))]
    public sealed partial class PlayerMotor : MonoBehaviour
    {
        [Min(0)] public float walkSpeed = 2.8f, sprintSpeed = 6.4f, crouchSpeed = 1.7f;
        [Min(0)] public float acceleration = 19, deceleration = 24, rotationSpeed = 14, jumpHeight = 1.1f;
        public float gravity = -25;
        [Range(0, 1)] public float airControl = .18f;
        public float standingHeight = 1.8f, crouchingHeight = 1.2f;
        public LayerMask environmentMask = 1;
        public bool controlsReady;
        /// <summary>Held where it stands (set by PlayerRest while the body lies down, sleeps or gets up).</summary>
        [System.NonSerialized] public bool Anchored;
        /// <summary>Console multipliers.</summary>
        [System.NonSerialized] public float speedScale = 1, jumpScale = 1;
        /// <summary>Console fly mode: no falling; jump climbs, crouch drops. flySpeed in metres a second.</summary>
        [System.NonSerialized] public bool flying;
        [System.NonSerialized] public float flySpeed = 10;
        internal Vector3 flyVelocity;
        public bool Grounded { get; private set; }
        public bool Crouching { get; private set; }
        public bool Sprinting { get; private set; }
        public float Speed { get; private set; }
        public Vector3 ActualVelocity { get; private set; }
        public Vector3 GroundNormal { get; private set; } = Vector3.up;
        public Vector3 PlanarAcceleration { get; private set; }
        public Vector3 MoveDirection { get; private set; }
        public Vector3 DesiredVelocity { get; private set; }
        public float CrawlPhase { get; private set; }
        public float GroundDistance { get; private set; }
        public uint TeleportVersion { get; private set; }
        [Header("Contact locomotion")]
        [Min(0)] public float reversalAcceleration = 36, hopHeight = .10f, hopGroundPause = .16f;
        [Min(0)] public float jumpWindupTime = .1f;
        /// <summary>0..1 progress of the crouch before takeoff; 0 when no jump is winding up.</summary>
        public float JumpWindup => windup < 0 ? 0 : Mathf.Clamp01(windup / Mathf.Max(.001f, WindupTime));
        float hopCooldown, windup = -1;
        Vector3 previousActual;
        int glideFrame = -9;
        public LocomotionMode Mode => health.Mode;
        /// <summary>In another player's arms: placed by them, not simulated.</summary>
        public bool Carried { get; private set; }
        public void Held(bool carried)
        {
            Carried = carried; velocity = ActualVelocity = previousActual = PlanarAcceleration = MoveDirection = DesiredVelocity = Vector3.zero; Speed = 0; Sprinting = Crouching = false; Grounded = true; windup = -1;
            if (!controller) controller = GetComponent<CharacterController>();
            controller.enabled = !carried && !GetComponent<AnatomicalHealth>().IsDead;
        }
        MushroomEffects reaction;
        internal MushroomEffects Reaction => reaction ? reaction : (reaction = GetComponent<MushroomEffects>());
        public float BodySize => Reaction ? Reaction.Size : 1;
        public float Strength => Reaction ? Reaction.Strength : 1;
        internal float EffectiveGravity => gravity * (Reaction ? Reaction.GravityScale : 1);
        public float CameraHeight => (Carried || Reaction && Reaction.Petrified ? 1.35f
            : Mode == LocomotionMode.Dead || Mode == LocomotionMode.Crawling || Mode == LocomotionMode.Immobilized ? .48f
            : Swimming || Diving ? Mathf.Lerp(Diving ? 1.35f : 1.55f, .6f, Dive) : Crouching ? 1 : Mode == LocomotionMode.Hopping ? 1.18f : 1.35f) * BodySize
            + (Reaction ? .30f * BodySize * Reaction.Level(MushroomProperty.Longfaced) : 0);
        float originalRadius, originalSkinWidth;
        public float VerticalSpeed => velocity.y;
        CharacterController controller;
        AnatomicalHealth health;
        PlayerStamina stamina;
        Inventory inventory;
        Vector3 velocity;
        void Awake() { controller = GetComponent<CharacterController>(); health = GetComponent<AnatomicalHealth>(); stamina = GetComponent<PlayerStamina>(); originalRadius = controller.radius; originalSkinWidth = controller.skinWidth; }
        public void Simulate(PlayerCommand command, float dt)
        {
            if (!controlsReady || dt <= 0 || float.IsNaN(dt) || float.IsInfinity(dt)) return;
            if(float.IsNaN(command.cameraYaw)||float.IsInfinity(command.cameraYaw)||float.IsNaN(command.move.x)||float.IsInfinity(command.move.x)||float.IsNaN(command.move.y)||float.IsInfinity(command.move.y)) command=default;
            // equal steps: a leftover of microseconds would measure the speed over less than a position can hold
            dt = Mathf.Min(dt, 1); int steps = Mathf.CeilToInt(dt * 60);
            for (int i = 0; i < steps; i++) { SimulateStep(command, dt / steps); if (!flying && !Swimming) command.jump = false; } // flying and swimming hold jump for every step
        }
        void SimulateStep(PlayerCommand command, float dt)
        {
            if (health.IsDead) { controller.enabled = false; Sprinting = false; return; }
            if (Carried || Anchored || flying) Dry();
            if (Carried) { controller.enabled = false; stamina.Simulate(dt, false); health.SimulateRecovery(dt, false); return; } // wounds run their course in someone's arms
            // Lying down, asleep or getting up: the body is beside (and over) a bed, so the capsule must not push off it.
            if (Anchored && !health.IsIncapacitated && Time.frameCount - glideFrame <= 1) { Grounded = true; return; } // walking to the bed: keep the speed Glide reported so the legs walk
            if (Anchored && !health.IsIncapacitated) { velocity = ActualVelocity = previousActual = PlanarAcceleration = Vector3.zero; Speed = 0; Sprinting = false; Grounded = true; return; }
            if (!controller.enabled) controller.enabled = true;
            bool statue = Reaction && Reaction.Petrified;
            if (statue && command.move.sqrMagnitude > .01f) Reaction.TryStruggle(dt);
            if (health.IsIncapacitated) command = default;
            float size = BodySize;
            controller.radius = Mathf.MoveTowards(controller.radius, originalRadius * size, dt * 2);
            controller.skinWidth = originalSkinWidth * size;
            bool groundHit = Physics.SphereCast(transform.position + Vector3.up * (.36f * size), .24f * size, Vector3.down, out var ground, .20f * size, environmentMask, QueryTriggerInteraction.Ignore);
            bool walkable = groundHit && Vector3.Angle(ground.normal,Vector3.up) <= controller.slopeLimit;
            GroundNormal=walkable?ground.normal:Vector3.up;
            GroundDistance=Physics.Raycast(transform.position+Vector3.up*.5f,Vector3.down,out var below,3,environmentMask,QueryTriggerInteraction.Ignore)?Mathf.Max(0,transform.position.y-below.point.y):3;
            Grounded = velocity.y <= 0 && (controller.isGrounded || walkable);
            Crouching = command.crouch || Physics.CheckCapsule(transform.position + Vector3.up * (1.15f * size), transform.position + Vector3.up * ((standingHeight - .28f) * size), .27f * size, environmentMask, QueryTriggerInteraction.Ignore);
            bool low = !statue && (Mode == LocomotionMode.Crawling || Mode == LocomotionMode.Immobilized || Mode == LocomotionMode.Dead);
            if (!Swimming && !Diving) controller.height = Mathf.MoveTowards(controller.height, (low ? .58f : Crouching && !statue ? crouchingHeight : standingHeight) * size, dt * 5);
            controller.center = Vector3.up * (controller.height * .5f + .02f * size);
            controller.stepOffset = Mathf.Min((low ? .08f : .32f) * size, controller.height * .45f);
            var direction = Quaternion.Euler(0, command.cameraYaw, 0) * new Vector3(command.move.x, 0, command.move.y);
            direction = Vector3.ClampMagnitude(direction, 1);
            MoveDirection=direction;
            if (flying && !Carried)
            {
                // the view's pitch and yaw give the way; jump climbs, crouch drops; speed eases in and out
                var look = Quaternion.Euler(command.cameraPitch, command.cameraYaw, 0) * new Vector3(command.move.x, 0, command.move.y);
                var want = Vector3.ClampMagnitude(look, 1) * flySpeed;
                want.y += ((command.jump ? 1 : 0) - (command.crouch ? 1 : 0)) * flySpeed;
                want = Vector3.ClampMagnitude(want, flySpeed);
                flyVelocity = Vector3.MoveTowards(flyVelocity, want, flySpeed * 4 * dt);
                Vector3 start = transform.position;
                controller.Move(flyVelocity * dt);
                ActualVelocity = (transform.position - start) / dt; PlanarAcceleration = Vector3.zero; Speed = Vector3.ProjectOnPlane(ActualVelocity, Vector3.up).magnitude;
                velocity = Vector3.zero; Grounded = false; Sprinting = false; DesiredVelocity = want;
                if (!health.IsIncapacitated) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0, command.cameraYaw, 0), 1 - Mathf.Exp(-rotationSpeed * dt));
                return;
            }
            if (!statue && (DiveStep(command, dt) || Swim(command, dt))) return;
            if (!inventory) inventory = GetComponent<Inventory>();
            bool carryingLog = inventory && inventory.Hauling;
            float burden = Anatomy.Burden(inventory); stamina.burden = burden; // heavy armour: slower, lower jumps, costlier effort
            Sprinting = !carryingLog && Grounded && !Crouching && direction.sqrMagnitude > .01f && command.sprint && (!(command.aim || command.attacking) || command.move.y > 0) && stamina.CanSprint && health.CanSprint;
            var target = direction * (Crouching ? crouchSpeed : Sprinting ? sprintSpeed : walkSpeed) * speedScale * Anatomy.BurdenSpeed(burden) * health.MovementMultiplier * (carryingLog ? Mathf.Clamp(1 / (1 + .67f * inventory.HaulEffort), .2f, .95f) : 1);
            if(Mode==LocomotionMode.Crawling && direction.sqrMagnitude>.01f)
            {
                float pullCadence=Mathf.Clamp(Mathf.Max(Speed,walkSpeed*health.MovementMultiplier*.35f)/.32f,.2f,1.1f);
                CrawlPhase=Mathf.Repeat(CrawlPhase+dt*pullCadence,1);
                float pull=0;int arms=0;
                for(int i=0;i<2;i++)if(health.Functional(i==0?BodyPart.LeftArm:BodyPart.RightArm))
                { float phase=Mathf.Repeat(CrawlPhase+(health.Functional(BodyPart.LeftArm)&&health.Functional(BodyPart.RightArm)?i*.5f:0),1);pull+=phase<.65f?Mathf.Sin(phase/.65f*Mathf.PI):.08f;arms++; }
                target*=arms>0?Mathf.Lerp(.18f,1.65f,Mathf.Clamp01(pull/arms)):0;
            }
            DesiredVelocity=target;
            var horizontal = new Vector3(velocity.x, 0, velocity.z);
            if(health.IsIncapacitated) horizontal=Vector3.zero;
            float control = Mode == LocomotionMode.Hopping ? .30f : low ? .12f : 1;
            if (Reaction) control /= 1 + .45f * (Reaction.Weight - 1) + .6f * Reaction.Balance;
            float response=Vector3.Dot(horizontal,target)<0?reversalAcceleration:acceleration;
            horizontal = Vector3.MoveTowards(horizontal, target, (direction.sqrMagnitude > 0 ? response * control : deceleration) * (Grounded ? 1 : airControl) * dt);
            if (leapIntent && windup >= 0 && Grounded) horizontal = Vector3.MoveTowards(new Vector3(velocity.x, 0, velocity.z), leapWay * LeapSpeed(leapWay, leapPush), acceleration * dt); // the legs drive the body forward before it leaves
            velocity.x = horizontal.x; velocity.z = horizontal.z;
            if ((command.aim || !command.attacking && (command.faceView || direction.sqrMagnitude > .01f)) && !health.IsIncapacitated)
            {
                var facing = command.aim || command.faceView ? Quaternion.Euler(0, command.cameraYaw, 0) : Quaternion.LookRotation(direction);
                var turn = Quaternion.Slerp(transform.rotation, facing, 1 - Mathf.Exp(-rotationSpeed * (command.aim || command.faceView ? Mathf.Max(control, .5f) * 1.5f : control) * dt));
                transform.rotation = carryingLog ? Quaternion.RotateTowards(transform.rotation, turn, 120 * dt) : turn;
            }
            hopCooldown=Mathf.Max(0,hopCooldown-dt);
            float currentGravity = EffectiveGravity;
            if (Grounded && velocity.y < 0) { Land(velocity.y); velocity.y = -2; }
            if(Mode==LocomotionMode.Hopping && Grounded && direction.sqrMagnitude>.01f && hopCooldown<=0)
            { velocity.y=Mathf.Sqrt(hopHeight*-2*currentGravity);Grounded=false;hopCooldown=hopGroundPause+2*velocity.y/-currentGravity; }
            // Jump is committed (stamina spent) on press, but leaves the ground after a short crouch.
            if (command.jump && windup < 0 && Grounded && !Crouching && Mode == LocomotionMode.Standing && stamina.Consume(stamina.jumpCost)) { windup = 0; Intend(command); }
            if (windup >= 0)
            {
                windup += dt; bool edge = !Grounded && leapIntent; // a diver who runs out of ground on the last step is already leaping
                if (leapIntent && Mode == LocomotionMode.Standing && (edge || windup >= WindupTime))
                {
                    if (edge || CanDive(transform.position, leapWay)) { Leap(); DiveStep(command, dt); JumpStress(); return; }
                    leapIntent = false;
                }
                if (!Grounded || Mode != LocomotionMode.Standing) { windup = -1; leapIntent = false; }
            }
            if (windup >= WindupTime) { windup = -1; velocity.y = Mathf.Sqrt(jumpHeight * -2 * currentGravity) * jumpScale * Anatomy.BurdenJump(burden); Grounded = false; JumpStress(); }
            velocity.y = Mathf.Max(-45, velocity.y + currentGravity * dt);
            Vector3 motion = new Vector3(velocity.x,0,velocity.z);
            if(Grounded && walkable) motion = Vector3.ProjectOnPlane(motion,ground.normal).normalized * motion.magnitude;
            if(groundHit && !walkable && velocity.y <= 0) motion += Vector3.ProjectOnPlane(Vector3.down,ground.normal) * 4;
            motion.y += velocity.y;
            Vector3 horizontalMotion=Vector3.ProjectOnPlane(motion,Vector3.up);
            if(low && horizontalMotion.sqrMagnitude>.001f && Physics.SphereCast(transform.position+Vector3.up*.30f+transform.forward*.4f,.22f,horizontalMotion.normalized,out var obstacle,horizontalMotion.magnitude*dt+.08f,environmentMask,QueryTriggerInteraction.Ignore) && Vector3.Dot(obstacle.normal,Vector3.up)<.6f)
            { motion.x=0;motion.z=0; }
            Vector3 before = transform.position;
            var flags = controller.Move(motion * dt);
            if ((flags & CollisionFlags.Below) != 0 && velocity.y < 0) { Land(velocity.y); velocity.y = -2; }
            ActualVelocity = (transform.position-before)/dt;
            Vector3 measured=Vector3.ProjectOnPlane((ActualVelocity-previousActual)/dt,Vector3.up);
            PlanarAcceleration=Vector3.Lerp(PlanarAcceleration,Vector3.ClampMagnitude(measured,40),1-Mathf.Exp(-12*dt));previousActual=ActualVelocity;
            Speed = Vector3.ProjectOnPlane(ActualVelocity,Vector3.up).magnitude;
            if((flags & CollisionFlags.Sides)!=0) { velocity.x=ActualVelocity.x;velocity.z=ActualVelocity.z; }
            if ((flags & CollisionFlags.Above) != 0 && velocity.y > 0) velocity.y = 0;
            stamina.Simulate(dt, Sprinting, carryingLog, carryingLog ? inventory.HaulEffort : 1);
            health.SimulateRecovery(dt, Speed <= .1f);
            if(Speed > .1f)
            {
                if(Mode==LocomotionMode.Crawling || Mode==LocomotionMode.Hopping) stamina.Consume((Mode==LocomotionMode.Hopping?8:5)*dt);
                if(Mode == LocomotionMode.Crawling) { health.Stress(BodyPart.LeftArm,2.5f,dt);health.Stress(BodyPart.RightArm,2.5f,dt); }
                else { float stress=Mode==LocomotionMode.Hopping?4:Sprinting?2.5f:.25f; health.Stress(BodyPart.LeftLeg,stress,dt);health.Stress(BodyPart.RightLeg,stress,dt); }
                if(Sprinting || Mode != LocomotionMode.Standing) health.Stress(BodyPart.Torso,1.5f,dt);
            }
        }
        /// <summary>Another machine simulates this player; mirror what presentation reads.</summary>
        public void Mirror(in MotorState s)
        {
            Grounded = s.grounded; Crouching = s.crouching; Sprinting = s.sprinting; Speed = s.speed; CrawlPhase = s.crawlPhase; GroundDistance = s.groundDistance;
            ActualVelocity = s.velocity; PlanarAcceleration = s.acceleration; MoveDirection = s.moveDirection; DesiredVelocity = s.desiredVelocity; GroundNormal = s.groundNormal;
            Swimming = s.swimming; Diving = s.diving; Dive = s.dive; SwimPitch = s.swimPitch;
            velocity = new Vector3(s.velocity.x, s.verticalSpeed, s.velocity.z); windup = s.jumpWindup > 0 ? s.jumpWindup * jumpWindupTime : -1;
        }
        public MotorState Capture() => new MotorState
        {
            grounded = Grounded, crouching = Crouching, sprinting = Sprinting, speed = Speed, crawlPhase = CrawlPhase, groundDistance = GroundDistance, verticalSpeed = VerticalSpeed, jumpWindup = JumpWindup,
            swimming = Swimming, diving = Diving, dive = Dive, swimPitch = SwimPitch,
            velocity = ActualVelocity, acceleration = PlanarAcceleration, moveDirection = MoveDirection, desiredVelocity = DesiredVelocity, groundNormal = GroundNormal,
        };
        /// <summary>Moves the body without a teleport: no contact reset or camera snap, for slow deliberate repositioning.</summary>
        public void Glide(Vector3 position, Quaternion rotation)
        {
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            ActualVelocity = (position - transform.position) / dt; Speed = Vector3.ProjectOnPlane(ActualVelocity, Vector3.up).magnitude; glideFrame = Time.frameCount;
            controller.enabled = false; transform.SetPositionAndRotation(position, rotation); controller.enabled = true;
        }

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            TeleportVersion++; Dry();
            controller.enabled = false; transform.SetPositionAndRotation(position, rotation); velocity = ActualVelocity = previousActual = PlanarAcceleration = Vector3.zero; hopCooldown=0;windup=-1;CrawlPhase=0; Speed=0; controller.enabled = true;
        }

        void JumpStress() { health.Stress(BodyPart.LeftLeg,4,1);health.Stress(BodyPart.RightLeg,4,1);health.Stress(BodyPart.Torso,2,1); }

void Land(float verticalSpeed)
        {
            if (verticalSpeed >= -10) return;
            float impact = (verticalSpeed * verticalSpeed - 100) * .12f;
            health.ApplyImpactDamage(BodyPart.LeftLeg, impact);
            health.ApplyImpactDamage(BodyPart.RightLeg, impact);
            health.ApplyImpactDamage(BodyPart.Torso, impact * .5f);
        }
}
}

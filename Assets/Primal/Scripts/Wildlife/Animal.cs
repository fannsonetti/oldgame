using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// One living (or dead) animal: its state, its hurtboxes and its physical body. The species' hitbox list doubles
    /// as the ragdoll: one rigidbody per listed bone, kinematic while alive, set loose with the motion it had on death.
    /// </summary>
    public sealed class Animal : MonoBehaviour, IOriginShift
    {
        /// <summary>The origin moved (see <see cref="IOriginShift"/>): positions kept from earlier frames move with the world.</summary>
        public void OriginMoved(Vector3 by) { home += by; netPosition += by; pendingPoint += by; brain?.OriginMoved(by); }

        public int id;
        public AnimalSpecies species;
        public AnimalAnatomy anatomy;
        public AnimalBrain brain;
        public AnimalAnimationDriver driver;
        /// <summary>Where it appeared; on guests, where the host says it is.</summary>
        public Vector3 home, netPosition;
        public float heading, netYaw, missing;
        public AnimalMotion motion;
        /// <summary>A survivor has hurt it; the guest who did so last, or null for the host's own.</summary>
        [System.NonSerialized] public bool hunted;
        [System.NonSerialized] public string hunter;
        /// <summary>Whose leg its jaws are shut on.</summary>
        [System.NonSerialized] public PlayerMotor grip;
        public bool dead;
        public ResourceField.Source corpse;
        [System.NonSerialized] public int pack;
        /// <summary>On a planet, the canonical tile whose quota it belongs to (see AnimalField's planet part); -1 elsewhere.</summary>
        [System.NonSerialized] public int tile = -1;
        [System.NonSerialized] public float detourUntil, detourYaw;
        /// <summary>Fleece growth 0..1 (-1: none) and its colour (an <see cref="ItemStack.tint"/>).</summary>
        public float wool = -1;
        public int woolTint;
        /// <summary>Held still for shearing until this time (host).</summary>
        [System.NonSerialized] public float heldUntil, shorn;
        AnimalCoat coat;
        /// <summary>Shows the fleece as it is now.</summary>
        public void ShowWool() { if (!coat) coat = GetComponentInChildren<AnimalCoat>(); if (coat) coat.Show(wool, woolTint); }
        public bool Ragdolled { get; private set; }
        public bool Settled { get; private set; }

        sealed class Part
        {
            public Rigidbody body; public Collider collider; public AnimalSpecies.Hitbox config; public Transform bone;
            public Vector3 position, velocity, angular, recoil, recoilVelocity; public Quaternion rotation;
        }
        readonly List<Part> parts = new List<Part>();
        Animator animator; bool sampled; float collapsedFor, calmFor;
        /// <summary>A settled pose handed to it (a saved body, or the host's).</summary>
        public bool Restored { get; private set; }

        /// <summary>World poses of the ragdoll's bones, for saving and sharing.</summary>
        public void Capture(out Vector3[] at, out Quaternion[] turn)
        {
            at = new Vector3[parts.Count]; turn = new Quaternion[parts.Count];
            for (int i = 0; i < parts.Count; i++) { at[i] = parts[i].bone.position; turn[i] = parts[i].bone.rotation; }
        }

        /// <summary>Freezes the body in captured poses.</summary>
        public bool Restore(Vector3[] at, Quaternion[] turn)
        {
            if (parts.Count == 0 || at == null || turn == null || at.Length != parts.Count || turn.Length != parts.Count) return false;
            Ragdolled = Settled = Restored = true; collapseAt = -1; if (animator) animator.enabled = false;
            transform.position = at[0];
            for (int i = 0; i < parts.Count; i++)   // parents come before children in the hitbox list
            {
                var p = parts[i]; p.collider.enabled = true; p.body.isKinematic = true; p.body.interpolation = RigidbodyInterpolation.None;
                p.bone.SetPositionAndRotation(at[i], turn[i]);
            }
            Physics.SyncTransforms();
            return true;
        }

        /// <summary>Where the carcass lies: the first ragdoll part once collapsed.</summary>
        public Vector3 Centre => Ragdolled && parts.Count > 0 ? parts[0].body.worldCenterOfMass : transform.position;
        public Rigidbody PartBody(int hitbox) => hitbox >= 0 && hitbox < parts.Count ? parts[hitbox].body : null;
        public Collider PartCollider(int hitbox) => hitbox >= 0 && hitbox < parts.Count ? parts[hitbox].collider : null;

        public void Initialize(AnimalSpecies kind, int number)
        {
            species = kind; id = number; anatomy = new AnimalAnatomy(kind);
            var custom = kind.behaviour.behaviourOverride;
            brain = custom ? custom.CreateBrain(this) : new AnimalBrain(kind.behaviour);
            animator = GetComponentInChildren<Animator>();
            driver = GetComponent<AnimalAnimationDriver>(); if (!driver) driver = gameObject.AddComponent<AnimalAnimationDriver>();
            home = netPosition = transform.position; heading = netYaw = brain.Yaw = transform.eulerAngles.y;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false; // hurtboxes only; nobody trips over a small one
            var bones = new Dictionary<string, Transform>();
            foreach (var t in GetComponentsInChildren<Transform>()) bones[t.name] = t;
            for (int i = 0; i < kind.body.hitboxes.Length; i++) AddPart(i, kind.body.hitboxes[i], bones);
        }

        // Built in the spawn pose, which is the neutral pose the joint limits are measured from.
        void AddPart(int index, AnimalSpecies.Hitbox config, Dictionary<string, Transform> bones)
        {
            if (!bones.TryGetValue(config.bone, out var bone) || !bones.TryGetValue(config.to, out var end))
            { Debug.LogError($"[Primal] {species.displayName}: missing hitbox bone {config.bone} or {config.to}", this); return; }
            var body = bone.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true; body.useGravity = false; body.mass = config.mass; body.drag = .05f; body.angularDrag = .5f;
            body.maxAngularVelocity = 15; body.maxDepenetrationVelocity = 2; body.solverIterations = 12; body.solverVelocityIterations = 6;
            var go = new GameObject(config.bone + " Hitbox") { layer = 2 }; go.transform.SetParent(bone, false);
            var scale = bone.lossyScale; go.transform.localScale = new Vector3(1 / scale.x, 1 / scale.y, 1 / scale.z);
            Vector3 segment = (end.position - bone.position) * config.reach;
            go.transform.position = bone.position + segment * .5f; go.transform.rotation = Quaternion.FromToRotation(Vector3.up, segment);
            var capsule = go.AddComponent<CapsuleCollider>(); capsule.direction = 1; capsule.radius = config.radius;
            capsule.height = segment.magnitude + config.radius; capsule.sharedMaterial = Limp;
            if (species.body.LocalHits)
            {
                var kind = species.anatomy.regions[config.region].kind;
                var box = go.AddComponent<BodyPartHitbox>();
                box.animal = this; box.index = index;
                // only the damage weighting of the shared combat code reads this: head, trunk or limb
                box.part = kind == AnimalRegionKind.Head ? BodyPart.Head : kind == AnimalRegionKind.Mobility || kind == AnimalRegionKind.Limb ? BodyPart.LeftLeg : BodyPart.Torso;
            }
            else capsule.enabled = false;   // ragdoll only: solid once it dies
            foreach (var other in parts) Physics.IgnoreCollision(capsule, other.collider); // ponytail: no self-collision; legs may overlap in a heap
            for (var up = bone.parent; up && up != transform.parent; up = up.parent)
            {
                var parent = up.GetComponent<Rigidbody>(); if (!parent) continue;
                var joint = bone.gameObject.AddComponent<CharacterJoint>(); joint.connectedBody = parent;
                joint.enableProjection = true; joint.projectionDistance = .03f; joint.projectionAngle = 10;
                joint.axis = bone.InverseTransformDirection(segment.normalized);
                joint.swingAxis = bone.InverseTransformDirection(Vector3.ProjectOnPlane(transform.right, segment.normalized).normalized);
                joint.lowTwistLimit = new SoftJointLimit { limit = -config.twist }; joint.highTwistLimit = new SoftJointLimit { limit = config.twist };
                joint.swing1Limit = new SoftJointLimit { limit = config.swing }; joint.swing2Limit = new SoftJointLimit { limit = config.swing };
                break;
            }
            parts.Add(new Part { body = body, collider = capsule, config = config, bone = bone });
        }

        Collider passing;
        /// <summary>Stops its hurtboxes shoving this person, so its jaws can close round them. Null: solid again.</summary>
        public void PassThrough(Collider other)
        {
            if (other == passing) return;
            foreach (var part in parts)
            {
                if (passing) Physics.IgnoreCollision(part.collider, passing, false);
                if (other) Physics.IgnoreCollision(part.collider, other, true);
            }
            passing = other;
        }

        /// <summary>A hitbox on the pool of this kind, or -1 (the blow then lands on the trunk).</summary>
        public int HitboxFor(AnimalRegionKind kind) => System.Array.FindIndex(species.body.hitboxes, h => species.anatomy.regions[h.region].kind == kind);

        /// <summary>The struck bone jolts; the clip keeps playing.</summary>
        public void Recoil(int hitbox, Vector3 point, Vector3 impulse)
        {
            if (Ragdolled || hitbox < 0 || hitbox >= parts.Count) return;
            var part = parts[hitbox];
            var torque = Vector3.Cross(point - part.bone.position, impulse);
            if (torque.sqrMagnitude < .001f) torque = Vector3.Cross(transform.up * .12f, impulse);
            part.recoilVelocity = Vector3.ClampMagnitude(part.recoilVelocity + part.bone.InverseTransformDirection(torque) * (10 / part.body.mass), 5);
        }

        /// <summary>Dead flesh grips and does not bounce, so a body comes to rest on a slope instead of sliding off it.</summary>
        static PhysicMaterial limp;
        static PhysicMaterial Limp => limp ? limp : limp = new PhysicMaterial("Limp body")
        { dynamicFriction = .9f, staticFriction = 1.1f, bounciness = 0, frictionCombine = PhysicMaterialCombine.Maximum, bounceCombine = PhysicMaterialCombine.Minimum };

        /// <summary>Angular drag of a limp body: high enough that a carcass settles where it falls on a slope.</summary>
        public static float LimpAngularDrag = 4;
        Vector3 glide; float collapseAt = -1; int pendingHit; Vector3 pendingPoint, pendingImpulse;
        /// <summary>Lets the Death clip play for `delay` seconds, then hands over to physics mid-fall (0: at once).</summary>
        public void CollapseAfter(float delay, int hitbox, Vector3 point, Vector3 impulse)
        {
            if (delay <= 0 || !animator || !animator.enabled) { Collapse(hitbox, point, impulse); return; }
            collapseAt = Time.time + delay; pendingHit = hitbox; pendingPoint = point; pendingImpulse = impulse;
            // a body on the run does not stop dead: it carries on while the clip falls, so the ragdoll inherits it
            glide = parts.Count > 0 ? Vector3.ProjectOnPlane(parts[0].velocity, Vector3.up) : Vector3.zero;
        }

        /// <summary>Hands the body to physics, keeping the velocity every part had, plus the blow that did it.</summary>
        public void Collapse(int hitbox, Vector3 point, Vector3 impulse)
        {
            if (Ragdolled || parts.Count == 0) return;
            Ragdolled = true; collapseAt = -1; if (animator) animator.enabled = false;
            Physics.SyncTransforms();
            foreach (var part in parts)
            {
                part.collider.enabled = true;
                part.body.isKinematic = false; part.body.useGravity = true;
                part.body.drag = .15f; part.body.angularDrag = LimpAngularDrag;   // slack flesh soaks up the tumble: it slumps, it does not roll on down a slope
                part.body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                part.body.interpolation = RigidbodyInterpolation.Interpolate;
                // a small limb has almost no rotational inertia and the solver spins it up: give every part at least a 5 cm-radius worth
                part.body.inertiaTensor = Vector3.Max(part.body.inertiaTensor, Vector3.one * (part.body.mass * .0025f));
                part.body.velocity = part.velocity; part.body.angularVelocity = part.angular; part.body.WakeUp();
            }
            if (hitbox >= 0 && hitbox < parts.Count && impulse != Vector3.zero) parts[hitbox].body.AddForceAtPosition(impulse, point, ForceMode.Impulse);
            else if (impulse != Vector3.zero)
            {
                // a blow with no one place (a small animal) throws the whole body the way it came
                float mass = 0; foreach (var part in parts) mass += part.body.mass;
                var shove = Vector3.ClampMagnitude(impulse / Mathf.Max(.1f, mass), 4);
                foreach (var part in parts) part.body.velocity += shove;
                parts[0].body.angularVelocity += Vector3.Cross(Vector3.up, shove) * 2;
            }
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (parts.Count == 0 || dt <= 0) return;
            if (Ragdolled)
            {
                if (Settled) return;
                collapsedFor += dt;
                // it tumbles freely as it goes down; only a body still rocking after a few seconds is damped harder
                float stiff = Mathf.SmoothStep(0, 1, (collapsedFor - 3) / 3);
                bool calm = true;
                foreach (var part in parts)
                {
                    part.body.drag = Mathf.Lerp(.15f, 3, stiff); part.body.angularDrag = Mathf.Lerp(LimpAngularDrag, 14, stiff);
                    calm &= part.body.velocity.sqrMagnitude < FoodBody.SettleSpeed * FoodBody.SettleSpeed && part.body.angularVelocity.sqrMagnitude < FoodBody.SettleSpin * FoodBody.SettleSpin;
                }
                calmFor = calm ? calmFor + dt : 0;
                if (collapsedFor < FoodBody.Timeout && !(calmFor >= FoodBody.SettleTime && collapsedFor > .8f)) return;
                Settled = true; // frozen for good: a carcass should not twitch
                foreach (var part in parts) { part.body.interpolation = RigidbodyInterpolation.None; part.body.collisionDetectionMode = CollisionDetectionMode.Discrete; part.body.isKinematic = true; }
                return;
            }
            if (collapseAt >= 0) { transform.position += glide * dt; glide *= Mathf.Exp(-1.4f * dt); }
            float limit = species.body.recoil * Mathf.Deg2Rad;
            foreach (var part in parts)
            {
                for (float left = dt; left > .00001f;)
                {
                    float step = Mathf.Min(left, .01f); left -= step;
                    part.recoilVelocity += (-144 * part.recoil - 24 * part.recoilVelocity) * step;
                    part.recoil = Vector3.ClampMagnitude(part.recoil + part.recoilVelocity * step, limit);
                }
                if (part.recoil.sqrMagnitude > 1e-7f) part.bone.localRotation *= Quaternion.Euler(part.recoil * Mathf.Rad2Deg);
                // the motion the ragdoll will inherit, measured from what is actually seen (movement and animation both)
                var position = part.body.transform.TransformPoint(part.body.centerOfMass); var rotation = part.bone.rotation;
                bool continuous = sampled && (position - part.position).sqrMagnitude < 1;
                Vector3 velocity = continuous ? Vector3.ClampMagnitude((position - part.position) / dt, 12) : Vector3.zero;
                var delta = rotation * Quaternion.Inverse(part.rotation); if (delta.w < 0) delta = new Quaternion(-delta.x, -delta.y, -delta.z, -delta.w);
                var axis = new Vector3(delta.x, delta.y, delta.z); float sine = axis.magnitude;
                Vector3 angular = continuous && sine > 1e-7f ? Vector3.ClampMagnitude(axis * (2 * Mathf.Atan2(sine, delta.w) / (sine * dt)), 12) : Vector3.zero;
                float blend = continuous ? 1 - Mathf.Exp(-dt / .03f) : 1;
                part.velocity = Vector3.Lerp(part.velocity, velocity, blend); part.angular = Vector3.Lerp(part.angular, angular, blend);
                part.position = position; part.rotation = rotation;
            }
            sampled = true;
            if (collapseAt >= 0 && Time.time >= collapseAt) Collapse(pendingHit, pendingPoint, pendingImpulse);   // motion sampled from this frame's pose
        }
    }
}

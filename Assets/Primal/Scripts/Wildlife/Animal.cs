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
            public Rigidbody body; public Collider collider; public AnimalSpecies.Hitbox config; public Transform bone; public Part parent;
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
        /// <summary>A body with a solid skin slides for a moment before it grips: one that dies running skids out, it does not trip over itself into a somersault.</summary>
        const float SlackDrag = .3f, SlideTime = 1.2f; bool sliding;
        /// <summary>Hangs loose from the trunk: a leg, the neck, the head, a tail or a wing.</summary>
        bool Slack(Part part) => skins != null && part.parent != null && (part.config.bend != Vector2.zero || part.config.swing >= 25);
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
            if (kind.body.solidSkin && kind.body.ragdoll && parts.Count > 0)
            {
                coat = GetComponentInChildren<AnimalCoat>();
                if (coat && coat.coats.Length > 0) { fleeces = System.Array.ConvertAll(coat.coats, Skins); skins = fleeces[fleeces.Length - 1]; }
                else skins = Skins(GetComponentInChildren<SkinnedMeshRenderer>());
            }
            if (skins != null)
                foreach (var t in parts[0].bone.GetComponentsInChildren<Transform>())
                    if (!t.GetComponentInChildren<Rigidbody>() && !t.GetComponent<Collider>()) { ends.Add(t); neutral.Add(t.localRotation); }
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
            Part holder = null;
            if (!string.IsNullOrEmpty(config.on)) holder = parts.Find(p => p.config.bone == config.on);
            else for (var up = bone.parent; up && up != transform.parent && holder == null; up = up.parent) holder = parts.Find(p => p.bone == up);
            // legs may overlap in a heap; a body that lies over itself only lets through the parts next to each other
            foreach (var other in parts)
                if (!species.body.selfCollision || other == holder || holder != null && (other == holder.parent || other.parent == holder)) Physics.IgnoreCollision(capsule, other.collider);
            if (holder != null)
            {
                var parent = holder.body;
                var joint = bone.gameObject.AddComponent<CharacterJoint>(); joint.connectedBody = parent;
                joint.enableProjection = true; joint.projectionDistance = .03f; joint.projectionAngle = 10;
                joint.axis = bone.InverseTransformDirection(segment.normalized);
                joint.swingAxis = bone.InverseTransformDirection(Vector3.ProjectOnPlane(transform.right, segment.normalized).normalized);
                if (config.bend != Vector2.zero)
                {
                    // a hinge across the body, with a little play sideways and about the leg
                    joint.enablePreprocessing = false; body.solverIterations = 40; body.solverVelocityIterations = 12;   // thin bones under a heavy trunk
                    joint.axis = bone.InverseTransformDirection(transform.right); joint.swingAxis = bone.InverseTransformDirection(Vector3.ProjectOnPlane(segment, transform.right).normalized);
                    joint.lowTwistLimit = new SoftJointLimit { limit = config.bend.x }; joint.highTwistLimit = new SoftJointLimit { limit = config.bend.y };
                    joint.swing1Limit = new SoftJointLimit { limit = config.twist }; joint.swing2Limit = new SoftJointLimit { limit = config.swing };
                }
                else
                {
                    joint.lowTwistLimit = new SoftJointLimit { limit = -config.twist }; joint.highTwistLimit = new SoftJointLimit { limit = config.twist };
                    joint.swing1Limit = new SoftJointLimit { limit = config.swing }; joint.swing2Limit = new SoftJointLimit { limit = config.swing };
                }
            }
            parts.Add(new Part { body = body, collider = capsule, config = config, bone = bone, parent = holder });
        }

        /// <summary>Bones with no part of their own nor below them (paws, ears, feathers), and how they hang when nothing moves them, as their part's skin has them.</summary>
        readonly List<Transform> ends = new List<Transform>(); readonly List<Quaternion> neutral = new List<Quaternion>();
        const float RelaxTime = .25f;
        Mesh[] skins; Mesh[][] fleeces;   // one per coat of a sheep: it lies on the wool it has
        static readonly Dictionary<Mesh, Mesh[]> skinsOf = new Dictionary<Mesh, Mesh[]>();
        /// <summary>Per part, the skin it carries (its own bone's and that of the bones below it with no part), in the bone's space. Made once per model.</summary>
        Mesh[] Skins(SkinnedMeshRenderer skin)
        {
            if (!skin || !skin.sharedMesh || !skin.sharedMesh.isReadable) { Debug.LogError($"[Primal] {species.displayName}: its mesh must be readable for a solid skin", this); return null; }
            var mesh = skin.sharedMesh;
            if (skinsOf.TryGetValue(mesh, out var made) && made.Length == parts.Count && made[0]) return made;
            made = new Mesh[parts.Count];
            var vertices = mesh.vertices; var weights = mesh.boneWeights; var bind = mesh.bindposes; var bones = skin.bones;
            var holder = new int[bones.Length]; var points = new HashSet<Vector3>[parts.Count];
            for (int i = 0; i < parts.Count; i++) points[i] = new HashSet<Vector3>();
            for (int i = 0; i < bones.Length; i++)
            {
                holder[i] = -1;
                for (var up = bones[i]; up && up != transform && holder[i] < 0; up = up.parent) holder[i] = parts.FindIndex(p => p.bone == up);
            }
            for (int i = 0; i < vertices.Length; i++)
            {
                int bone = weights[i].boneIndex0, part = holder[bone]; if (part < 0) continue;
                points[part].Add(parts[part].bone.InverseTransformPoint(bones[bone].TransformPoint(bind[bone].MultiplyPoint3x4(vertices[i]))));
            }
            for (int i = 0; i < parts.Count; i++)
            {
                if (points[i].Count < 4) continue;
                var at = new Vector3[points[i].Count]; points[i].CopyTo(at);
                var triangles = new int[(at.Length - 2) * 3];   // only the points matter: the collider is their hull
                for (int k = 0; k < at.Length - 2; k++) { triangles[k * 3] = 0; triangles[k * 3 + 1] = k + 1; triangles[k * 3 + 2] = k + 2; }
                made[i] = new Mesh { name = species.displayName + " " + parts[i].config.bone, vertices = at, triangles = triangles, hideFlags = HideFlags.DontSave };
            }
            return skinsOf[mesh] = made;
        }

        /// <summary>The ground is a sheet with nothing under it: a thin part flung through it is brought back up to the trunk's side.</summary>
        void Surface()
        {
            var trunk = parts[0].body.worldCenterOfMass;
            if (!World.Current.GroundAt(trunk.x, trunk.z, out float under) || trunk.y < under) return;   // indoors or below ground: nothing to go by
            for (int i = 1; i < parts.Count; i++)
            {
                var body = parts[i].body; var at = body.worldCenterOfMass;
                if (!World.Current.GroundAt(at.x, at.z, out float ground) || at.y > ground - .02f) continue;
                var v = body.velocity; v.y = Mathf.Max(v.y, Mathf.Min(3, (ground - at.y) / .1f + .3f)); body.velocity = v;
            }
        }

        /// <summary>Makes the falling body solid out to its skin. Its weight sits in the middle of each hitbox: horns weigh little.</summary>
        void Harden()
        {
            var solid = new List<Collider>(); sliding = true;
            if (fleeces != null) skins = fleeces[Mathf.Max(0, System.Array.FindIndex(coat.coats, c => c && c.enabled))] ?? skins;
            for (int i = 0; i < parts.Count; i++)
            {
                parts[i].collider.sharedMaterial = Sliding;
                if (parts[i].config.bend != Vector2.zero && parts[i].config.swing < 30) parts[i].body.mass *= 6;   // legs: too light for the trunk on them, their joints would be forced past their limits
                if (!skins[i]) continue;
                var body = parts[i].body;
                var go = new GameObject(parts[i].config.bone + " Skin") { layer = 2 }; go.transform.SetParent(parts[i].bone, false);
                var hull = go.AddComponent<MeshCollider>(); hull.convex = true; hull.sharedMaterial = Sliding; hull.sharedMesh = skins[i];
                foreach (var other in parts) Physics.IgnoreCollision(hull, other.collider);
                foreach (var other in solid) Physics.IgnoreCollision(hull, other);
                solid.Add(hull);
                body.ResetInertiaTensor(); body.centerOfMass = parts[i].collider.transform.localPosition;
            }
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

        static PhysicMaterial slide;
        static PhysicMaterial Sliding => slide ? slide : slide = new PhysicMaterial("Sliding body")
        { dynamicFriction = .2f, staticFriction = .2f, bounciness = 0, frictionCombine = PhysicMaterialCombine.Minimum, bounceCombine = PhysicMaterialCombine.Minimum };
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
            if (skins != null) Harden();
            // which way it topples: with the blow, else to a side of its own
            float across = Vector3.Dot(impulse, transform.right); float lean = Mathf.Abs(across) > .01f ? Mathf.Sign(across) : (id & 1) == 0 ? 1 : -1;
            foreach (var part in parts)
            {
                part.collider.enabled = true;
                part.body.isKinematic = false; part.body.useGravity = true;
                part.body.drag = .15f; part.body.angularDrag = Slack(part) ? SlackDrag : LimpAngularDrag;   // slack flesh soaks up the tumble: it slumps, it does not roll on down a slope
                part.body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                part.body.interpolation = RigidbodyInterpolation.Interpolate;
                // a small limb has almost no rotational inertia and the solver spins it up: give every part at least a 5 cm-radius worth
                // (a solid skin weighs its own, down to 2 cm: 5 would have a fox's legs fold in slow motion)
                part.body.inertiaTensor = Vector3.Max(part.body.inertiaTensor, Vector3.one * (part.body.mass * (skins != null ? .0004f : .0025f)));
                // a thin hinged part is whipped past its limits by the shock of landing: it turns as if four times as heavy, which does not slow the fall
                if (skins != null && part.config.bend != Vector2.zero) part.body.inertiaTensor *= 4;
                part.body.velocity = part.velocity; part.body.angularVelocity = part.angular;
                if (skins != null) Unrein(part, lean);
                part.body.WakeUp();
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

        const float Topple = 1.2f;   // rad/s: enough that it does not come down square and sit on its folded legs
        /// <summary>
        /// Nothing holds a dead body up: it keeps its way, but not the rise of the stride it died in (that would throw a running animal's head up as its
        /// chest drops), and it leans to one side.
        /// </summary>
        void Unrein(Part part, float lean)
        {
            var body = part.body; var v = body.velocity; v.y = Mathf.Min(v.y, 0);
            if (part.config.bend == Vector2.zero || part.config.swing >= 30)   // the trunk, neck and head; legs swing on
            { float rise = -Vector3.Dot(body.angularVelocity, transform.right); if (rise > 0) body.angularVelocity += transform.right * rise; }
            var spin = transform.forward * (-lean * Topple);
            body.angularVelocity += spin; body.velocity = v + Vector3.Cross(spin, body.worldCenterOfMass - transform.position);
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
                float stiff = skins != null ? Mathf.SmoothStep(0, 1, (collapsedFor - SlideTime) / 1.5f) : Mathf.SmoothStep(0, 1, (collapsedFor - 3) / 3);
                float slack = Mathf.Lerp(SlackDrag, LimpAngularDrag, (collapsedFor - .7f) / .6f);
                if (sliding && collapsedFor > SlideTime) { sliding = false; foreach (var c in GetComponentsInChildren<Collider>()) if (c.sharedMaterial == Sliding) c.sharedMaterial = Limp; }
                if (collapsedFor < RelaxTime * 2) for (int i = 0; i < ends.Count; i++) ends[i].localRotation = Quaternion.Slerp(ends[i].localRotation, neutral[i], collapsedFor >= RelaxTime ? 1 : dt / (RelaxTime - collapsedFor + dt));
                if (skins != null) Surface();
                bool calm = true;
                foreach (var part in parts)
                {
                    part.body.drag = Mathf.Lerp(.15f, 3, stiff); part.body.angularDrag = Mathf.Lerp(Slack(part) ? slack : LimpAngularDrag, Slack(part) ? 30 : 14, stiff);
                    float still = !Slack(part) ? collapsedFor < 3 ? 1 : 3 : collapsedFor < 2.5f ? 4 : 1000;   // a leg pinned under the trunk never quite stops: once the trunk lies still, it is over
                    calm &= part.body.velocity.magnitude < FoodBody.SettleSpeed * still && part.body.angularVelocity.magnitude < FoodBody.SettleSpin * still;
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

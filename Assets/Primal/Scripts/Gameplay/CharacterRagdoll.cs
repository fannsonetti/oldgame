using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    public sealed partial class CharacterPresentation
    {
        // Every collider is fitted to the skin its bone carries on this body (box: flat or odd shapes; capsule: limbs),
        // so no body, lean or broad, lying on its back or side, sinks into the ground.
        static readonly (string bone, string to, bool box, float mass, float twist, float swing)[] RagdollParts =
        {
            ("Hips", "Spine", true, 12, 0, 0), ("Spine", "Chest", true, 8, 20, 35), ("Chest", "Neck", true, 12, 20, 35), ("Head", null, true, 5, 35, 45),
            ("UpperArm.L", "LowerArm.L", false, 2.5f, 60, 95), ("LowerArm.L", "Hand.L", false, 1.5f, 0, 0),
            ("UpperArm.R", "LowerArm.R", false, 2.5f, 60, 95), ("LowerArm.R", "Hand.R", false, 1.5f, 0, 0),
            ("Hand.L", "Fingers.L", true, .5f, 15, 40), ("Hand.R", "Fingers.R", true, .5f, 15, 40),
            ("UpperLeg.L", "LowerLeg.L", false, 7, 30, 75), ("LowerLeg.L", "Foot.L", false, 4, 0, 0),
            ("UpperLeg.R", "LowerLeg.R", false, 7, 30, 75), ("LowerLeg.R", "Foot.R", false, 4, 0, 0),
            ("Foot.L", "Toes.L", true, 1, 10, 25), ("Foot.R", "Toes.R", true, 1, 10, 25),
        };
        sealed class BonePhysics
        {
            public Rigidbody body;
            public Collider collider;
            public BodyPart region;
            public CharacterJoint joint;
            public Rigidbody connectedBody;
            public Vector3 connectedAnchor;
            public Vector3 position, centre, velocity, angularVelocity;
            public Quaternion rotation;
            public Vector3 recoil, recoilVelocity;
        }
        readonly List<BonePhysics> ragdoll = new List<BonePhysics>();
        PhysicMaterial ragdollMaterial;
        public bool Ragdolled { get; private set; }
        public Vector3 RagdollFocus => hips ? hips.position + Vector3.up * .2f : transform.position;
        int poseSamples;
        uint sampledTeleport;
        Vector3 sampledRootVelocity;
        Vector3 pendingImpulse, pendingPoint;
        BonePhysics pendingBone;
        float pendingImpactTime;

        static BodyPart RegionOf(string bone) => bone.Contains("Arm") || bone.Contains("Hand") ? (bone.EndsWith(".L") ? BodyPart.LeftArm : BodyPart.RightArm) :
            bone.Contains("Leg") || bone.Contains("Foot") ? (bone.EndsWith(".L") ? BodyPart.LeftLeg : BodyPart.RightLeg) : bone == "Head" ? BodyPart.Head : BodyPart.Torso;

        // the rest-pose skin each part carries, in its bone's own space: its own and that of children no other part takes (fingers, toes, neck)
        Dictionary<Transform, List<Vector3>> RagdollSkin()
        {
            var skin = new Dictionary<Transform, List<Vector3>>(); if (!body || !intact) return skin;
            foreach (var part in RagdollParts) if (bones.TryGetValue(part.bone, out var b)) skin[b] = new List<Vector3>();
            var rig = body.bones; var binds = intact.bindposes; var v = intact.vertices; var w = intact.boneWeights;
            var index = new Dictionary<Transform, int>(); for (int i = 0; i < rig.Length; i++) if (rig[i]) index[rig[i]] = i;
            for (int i = 0; i < v.Length; i++)
            {
                var owner = rig[w[i].boneIndex0]; while (owner && !skin.ContainsKey(owner)) owner = owner.parent;
                if (owner && index.TryGetValue(owner, out int at)) skin[owner].Add(binds[at].MultiplyPoint3x4(v[i]));
            }
            return skin;
        }

        // Joint reference frames belong to the neutral pose, never the bent pose at the instant of death.
        void PrepareRagdoll()
        {
            ragdollMaterial = new PhysicMaterial("Body friction") { dynamicFriction = .35f, staticFriction = .35f, bounciness = 0,
                frictionCombine = PhysicMaterialCombine.Minimum, bounceCombine = PhysicMaterialCombine.Minimum };
            var made = new Dictionary<Transform, Rigidbody>();
            var skin = RagdollSkin();
            foreach (var part in RagdollParts)
            {
                if (!bones.TryGetValue(part.bone, out var bone) || !skin.TryGetValue(bone, out var points) || points.Count == 0) continue;
                Vector3 along = bone.InverseTransformPoint(part.to != null && bones.TryGetValue(part.to, out var to) ? to.position : 2 * bone.position - bone.parent.position);
                Collider collider;
                if (part.box)
                {
                    var bounds = new Bounds(points[0], Vector3.zero); foreach (var p in points) bounds.Encapsulate(p);
                    var box = bone.gameObject.AddComponent<BoxCollider>(); box.center = bounds.center; box.size = bounds.size;
                    along = along.normalized; collider = box;
                }
                else
                {
                    // along the bone's main axis, wide enough for all of its skin
                    int axis = 0; for (int i = 1; i < 3; i++) if (Mathf.Abs(along[i]) > Mathf.Abs(along[axis])) axis = i;
                    float low = float.MaxValue, high = float.MinValue, r = 0;
                    foreach (var p in points) { low = Mathf.Min(low, p[axis]); high = Mathf.Max(high, p[axis]); var off = p; off[axis] = 0; r = Mathf.Max(r, off.magnitude); }
                    var capsule = bone.gameObject.AddComponent<CapsuleCollider>();
                    var centre = Vector3.zero; centre[axis] = (low + high) / 2;
                    capsule.direction = axis; capsule.center = centre; capsule.radius = r; capsule.height = Mathf.Max(2 * r, high - low);
                    float sign = Mathf.Sign(along[axis]); along = Vector3.zero; along[axis] = sign; collider = capsule;
                }
                collider.sharedMaterial = ragdollMaterial;
                var body = bone.gameObject.AddComponent<Rigidbody>();
                body.isKinematic = true; body.useGravity = false; body.mass = part.mass;
                body.drag = .05f; body.angularDrag = .4f; body.maxAngularVelocity = 15;
                body.maxDepenetrationVelocity = 2; body.solverIterations = 12; body.solverVelocityIterations = 6;
                body.interpolation = RigidbodyInterpolation.None;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                body.ResetCenterOfMass(); body.ResetInertiaTensor();
                var state = new BonePhysics { body = body, collider = collider, region = RegionOf(part.bone) };
                ragdoll.Add(state);
                for (var up = bone.parent; up; up = up.parent)
                {
                    if (!made.TryGetValue(up, out var parent)) continue;
                    var joint = bone.gameObject.AddComponent<CharacterJoint>(); joint.connectedBody = parent;
                    joint.enableProjection = true; joint.projectionDistance = .03f; joint.projectionAngle = 10;
                    Vector3 side = bone.InverseTransformDirection(motor.transform.right);
                    bool hinge = part.twist == 0;
                    joint.axis = hinge ? (part.bone.StartsWith("LowerArm") ? -side : side) : along;
                    joint.swingAxis = Vector3.ProjectOnPlane(hinge ? along : side, joint.axis).normalized;
                    joint.lowTwistLimit = new SoftJointLimit { limit = hinge ? -5 : -part.twist };
                    joint.highTwistLimit = new SoftJointLimit { limit = hinge ? 140 : part.twist };
                    joint.swing1Limit = new SoftJointLimit { limit = hinge ? 5 : part.swing };
                    joint.swing2Limit = new SoftJointLimit { limit = hinge ? 5 : part.swing };
                    joint.autoConfigureConnectedAnchor = false;
                    joint.anchor = Vector3.zero;
                    joint.connectedAnchor = parent.transform.InverseTransformPoint(bone.position);
                    state.joint = joint; state.connectedBody = parent; state.connectedAnchor = joint.connectedAnchor;
                    break;
                }
                made[bone] = body;
            }
            for (int i = 0; i < ragdoll.Count; i++)
            {
                var a = ragdoll[i];
                for (int j = i + 1; j < ragdoll.Count; j++)
                {
                    var b = ragdoll[j];
                    bool adjacent = b.body.TryGetComponent<CharacterJoint>(out var joint) && joint.connectedBody == a.body;
                    // parts already touching in the neutral pose (inner thighs) would only shove each other apart
                    bool touching = Physics.ComputePenetration(a.collider, a.collider.transform.position, a.collider.transform.rotation,
                        b.collider, b.collider.transform.position, b.collider.transform.rotation, out _, out _);
                    if (adjacent || touching || a.region == BodyPart.Torso && b.region == BodyPart.Torso) Physics.IgnoreCollision(a.collider, b.collider);
                }
                foreach (var hitbox in hitboxes) if (hitbox) Physics.IgnoreCollision(a.collider, hitbox);
                a.collider.enabled = false;
            }
        }

        void SamplePhysicalPose(float dt)
        {
            bool continuous = poseSamples > 0 && sampledTeleport == motor.TeleportVersion;
            foreach (var part in ragdoll)
            {
                var bone = part.body.transform;
                Vector3 centre = bone.TransformPoint(part.body.centerOfMass);
                Vector3 localVelocity = continuous ? (centre - part.centre) / dt - motor.ActualVelocity : Vector3.zero;
                localVelocity = Vector3.ClampMagnitude(localVelocity, AnatomicalHealth.IsLimb(part.region) ? 6 : 2.5f);
                float blend = 1 - Mathf.Exp(-dt / .03f);
                // Filter procedural contact corrections, while preserving the controller's current momentum exactly.
                part.velocity = motor.ActualVelocity + (continuous ? Vector3.Lerp(part.velocity - sampledRootVelocity, localVelocity, blend) : localVelocity);
                Quaternion delta = bone.rotation * Quaternion.Inverse(part.rotation);
                if (delta.w < 0) delta = new Quaternion(-delta.x, -delta.y, -delta.z, -delta.w);
                var imaginary = new Vector3(delta.x, delta.y, delta.z);
                float sine = imaginary.magnitude;
                // atan2 preserves small rotations at high frame rates; acos(w) rounds them to zero.
                Vector3 angular = continuous && sine > .0000001f ? Vector3.ClampMagnitude(imaginary * (2 * Mathf.Atan2(sine, delta.w) / (sine * dt)), 12) : Vector3.zero;
                part.angularVelocity = continuous ? Vector3.Lerp(part.angularVelocity, angular, blend) : angular;
                part.position = bone.position; part.rotation = bone.rotation; part.centre = centre;
            }
            poseSamples = continuous ? poseSamples + 1 : 1; sampledTeleport = motor.TeleportVersion;
            sampledRootVelocity = motor.ActualVelocity;
            // A survived hit is now represented by the sampled recoil, so a later death must not apply it twice.
            pendingBone = null; pendingImpulse = Vector3.zero;
        }

        public void ReceiveImpact(BodyPart region, Vector3 point, Vector3 impulse)
        {
            if (!FiniteVector(point) || !FiniteVector(impulse)) return;
            impulse = Vector3.ClampMagnitude(impulse, 25);
            BonePhysics nearest = null; float distance = float.MaxValue;
            foreach (var part in ragdoll)
            {
                if (part.region != region || health.Severed(region)) continue;
                float d = (part.body.worldCenterOfMass - point).sqrMagnitude;
                if (d < distance) { nearest = part; distance = d; }
            }
            if (nearest == null) return;
            if (Ragdolled) { nearest.body.AddForceAtPosition(impulse, point, ForceMode.Impulse); return; }
            pendingBone = nearest; pendingPoint = point; pendingImpulse = impulse; pendingImpactTime = Time.time;
            // A rotational spring preserves joint lengths and movement control while the struck bone recoils.
            Vector3 torque = Vector3.Cross(point - nearest.body.transform.position, impulse);
            if (torque.sqrMagnitude < .001f) torque = Vector3.Cross(motor.transform.up * .12f, impulse);
            nearest.recoilVelocity += nearest.body.transform.InverseTransformDirection(torque) * (10 / nearest.body.mass);
            nearest.recoilVelocity = Vector3.ClampMagnitude(nearest.recoilVelocity, 5);
            if (region == BodyPart.Torso && ragdoll.Count > 0)
                ragdoll[0].recoilVelocity += motor.transform.InverseTransformDirection(Vector3.Cross(Vector3.up, impulse)) * .025f;
        }
        static bool FiniteVector(Vector3 v) => !float.IsNaN(v.sqrMagnitude) && !float.IsInfinity(v.sqrMagnitude);

        void ApplyHitReactions(float dt)
        {
            foreach (var part in ragdoll)
            {
                for (float remaining = dt; remaining > .00001f;)
                {
                    float step = Mathf.Min(remaining, .01f); remaining -= step;
                    part.recoilVelocity += (-144 * part.recoil - 24 * part.recoilVelocity) * step;
                    part.recoil += part.recoilVelocity * step;
                    float limit = (part.region == BodyPart.Head ? 18 : part.region == BodyPart.Torso ? 9 : 14) * Mathf.Deg2Rad;
                    part.recoil = Vector3.ClampMagnitude(part.recoil, limit);
                }
                part.body.transform.localRotation *= Quaternion.Euler(part.recoil * Mathf.Rad2Deg);
            }
        }

        void BeginRagdoll()
        {
            if (animationPlayer) animationPlayer.Stop();
            motor.GetComponent<CharacterController>().enabled = false;
            foreach (var hitbox in hitboxes) if (hitbox)
            {
                hitbox.isTrigger = true;
                if (hitbox.TryGetComponent<Rigidbody>(out var proxy)) DestroyImmediate(proxy);
            }
            foreach (var part in ragdoll)
            {
                if (poseSamples > 0 && sampledTeleport == motor.TeleportVersion)
                    part.body.transform.SetPositionAndRotation(part.position, part.rotation);
                part.collider.enabled = !health.Severed(part.region);
                if (!part.collider.enabled && part.joint) part.joint.connectedBody = null;
            }
            Physics.SyncTransforms();
            foreach (var part in ragdoll)
            {
                if (!part.collider.enabled) continue;
                part.body.interpolation = RigidbodyInterpolation.Interpolate;
                part.body.isKinematic = false; part.body.useGravity = true;
                part.body.velocity = poseSamples > 1 ? part.velocity : motor.ActualVelocity;
                part.body.angularVelocity = part.angularVelocity; part.body.WakeUp();
            }
            Ragdolled = true;
            if (pendingBone != null && pendingBone.collider.enabled && Time.time - pendingImpactTime < .2f)
                pendingBone.body.AddForceAtPosition(pendingImpulse, pendingPoint, ForceMode.Impulse);
            pendingBone = null; pendingImpulse = Vector3.zero;
        }

        void EndRagdoll()
        {
            foreach (var part in ragdoll)
            {
                if (!part.body.isKinematic) { part.body.velocity = Vector3.zero; part.body.angularVelocity = Vector3.zero; }
                part.body.isKinematic = true; part.body.useGravity = false; part.collider.enabled = false;
                part.body.interpolation = RigidbodyInterpolation.None;
                part.recoil = part.recoilVelocity = Vector3.zero;
            }
            foreach (var pair in bones) { pair.Value.localRotation = rest[pair.Key]; pair.Value.localPosition = restPositions[pair.Key]; }
            foreach (var part in ragdoll)
                if (part.joint && part.joint.connectedBody != part.connectedBody)
                { part.joint.connectedBody = part.connectedBody; part.joint.connectedAnchor = part.connectedAnchor; }
            foreach (var hitbox in hitboxes) if (hitbox)
            {
                hitbox.isTrigger = carryHitboxes;
                if (!hitbox.GetComponent<Rigidbody>())
                { var proxy = hitbox.gameObject.AddComponent<Rigidbody>(); proxy.isKinematic = true; proxy.useGravity = false; }
            }
            Ragdolled = false; poseSamples = 0; initializedContacts = false; pendingBone = null;
            motor.GetComponent<CharacterController>().enabled = !motor.Carried;
        }

        bool UpdateRagdoll()
        {
            if (health.IsDead && !Ragdolled && ragdoll.Count > 0) BeginRagdoll();
            else if (!health.IsDead && Ragdolled) EndRagdoll();
            if (!Ragdolled) return false;
            ShowHeld(motor.transform.forward); ShowNock(); ShowInjuries(); return true;
        }
    }
}

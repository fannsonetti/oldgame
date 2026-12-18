using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// An item thrown by hand, in flight. It is simulated on the thrower's machine (other machines fly a visual copy from
    /// the same seed); its hits go through the same path as melee blows. Once it lands it becomes an ordinary loose
    /// item on the ground (saved and shared like any dropped stack), so everything thrown can be picked up again. A spear
    /// or knife that goes in stays in the body until it is drawn out (<see cref="AnatomicalHealth.Embed"/>).
    /// </summary>
    public sealed class ThrownItem : MonoBehaviour, IOriginShift
    {
        /// <summary>The origin moved (see <see cref="IOriginShift"/>): positions kept from earlier frames move with the world.</summary>
        public void OriginMoved(Vector3 by) => position += by;

        public const float Gravity = 9.81f, Flight = 10, Sink = .12f;
        static readonly List<ThrownItem> active = new List<ThrownItem>();
        static uint nextId;
        public uint Id { get; private set; }

        PlayerInteraction thrower; AnatomicalHealth self; ResourceField field;
        ItemStack stack; bool returns, visualOnly, done; // returns: a real item is on its way back to the ground (not creative)
        Throwables.Profile profile; WeaponMove move; Mesh mesh;
        Vector3 centre, tip, position, velocity, spinAxis; Quaternion rotation;
        float age, phase, radius, stuckAt; bool sawLodged;
        AnatomicalHealth inBody; BodyPart inPart; Transform anchor; Vector3 anchorPoint; Quaternion anchorRotation;

        /// <summary>Flies <paramref name="stack"/> (one item) from <paramref name="origin"/>. <paramref name="thrower"/> is null for another machine's copy.</summary>
        public static ThrownItem Launch(PlayerInteraction thrower, AnatomicalHealth self, ResourceField field, ItemStack stack, Vector3 origin, Vector3 direction, float speed, bool returns, uint id = 0)
        {
            if (!Throwables.TryGet(stack.item, out var profile)) return null;
            var go = new GameObject(stack.item + " thrown", typeof(MeshFilter), typeof(MeshRenderer));
            var t = go.AddComponent<ThrownItem>();
            t.Id = id != 0 ? id : ++nextId; active.Add(t);
            t.thrower = thrower; t.self = self; t.field = field; t.stack = stack; t.returns = returns && thrower != null; t.visualOnly = thrower == null; t.profile = profile;
            t.move = Throwables.MoveFor(stack.item);
            t.mesh = ItemModels.Build(stack.item, new System.Random(1)); var bounds = t.mesh.bounds;
            go.GetComponent<MeshFilter>().sharedMesh = t.mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = ItemModels.HeldMaterial(stack);
            t.centre = bounds.center; t.tip = new Vector3(0, bounds.max.y, 0) - bounds.center;
            t.radius = profile.pointFirst ? .04f : Mathf.Clamp(bounds.size.magnitude * .25f, .04f, .2f);
            // one seed, so every machine tumbles it the same way
            var rng = new System.Random((int)t.Id * 7919 + (int)stack.item);
            t.phase = (float)rng.NextDouble() * 6.28f;
            direction.Normalize();
            t.rotation = Quaternion.FromToRotation(Vector3.up, direction) * (profile.pointFirst ? Quaternion.identity : Quaternion.AngleAxis((float)rng.NextDouble() * 360, Vector3.up));
            var side = Vector3.Cross(direction, Vector3.up); if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
            // long things go end over end; light, ragged ones turn about any axis
            t.spinAxis = profile.flutter > 0 ? Random.onUnitSphere : Quaternion.AngleAxis((float)rng.NextDouble() * 40 - 20, direction) * side.normalized;
            if (rng.NextDouble() < .5) t.spinAxis = -t.spinAxis;
            t.position = origin; t.velocity = direction * speed;
            t.Place();
            return t;
        }

        /// <summary>Another machine's thrower's item, for show: it flies and vanishes where it lands (the real item is a dropped stack).</summary>
        public static ThrownItem Visual(AnatomicalHealth shooter, ItemId item, Vector3 origin, Vector3 direction, float speed, uint id) =>
            Launch(null, shooter, null, new ItemStack { item = item, count = 1 }, origin, direction, speed, false, id);

        Vector3 Probe => position + (profile.pointFirst ? rotation * tip : Vector3.zero);

        void Place() => transform.SetPositionAndRotation(position - rotation * centre, rotation);

        void Update()
        {
            float dt = Time.deltaTime; age += dt;
            if (done) { Lodged(); return; }
            if (age > Flight || !thrower && !visualOnly) { Land(position); return; }

            velocity += Vector3.down * Gravity * dt;
            velocity -= velocity * Mathf.Min(.9f, profile.drag * velocity.magnitude * dt); // paper stops, a stone barely notices
            if (profile.flutter > 0) velocity += new Vector3(Mathf.Sin(age * 9 + phase), Mathf.Sin(age * 7 + phase * 1.7f), Mathf.Cos(age * 5 + phase * .6f)) * profile.flutter * dt;
            if (profile.pointFirst) rotation = Quaternion.Slerp(rotation, Quaternion.FromToRotation(Vector3.up, velocity), 1 - Mathf.Exp(-12 * dt)); // nose follows the path
            else rotation = Quaternion.AngleAxis(profile.spin * Mathf.Rad2Deg * dt, spinAxis) * rotation;

            var step = velocity * dt; float length = step.magnitude;
            if (length < 1e-5f) return;
            var from = Probe; var dir = step / length;
            float closest = length; bool struck = false; BodyPartHitbox body = null; Transform into = null; var point = from + step; var normal = -dir;
            foreach (var hit in Physics.SphereCastAll(from, radius, dir, length, 1 | 1 << 2, QueryTriggerInteraction.Collide))
            {
                var c = hit.collider; var part = c.GetComponent<BodyPartHitbox>();
                if (hit.distance > closest || (self && c.transform.IsChildOf(self.transform))) continue;
                if (part ? !part.Victim || part.owner && part.owner == self : c.isTrigger || BodyPartHitbox.OnBody(c)) continue; // bodies are only hit on their part colliders
                closest = hit.distance; struck = true; body = part; into = c.transform;
                point = hit.distance > 0 ? hit.point : from; normal = hit.distance > 0 ? hit.normal : -dir;
            }
            var end = from + dir * closest;
            if (!visualOnly)
            {
                var prey = thrower.animals ? thrower.animals.Struck(from, end) : null;
                if (prey) { HitAnimal(prey, end); return; }
                if (body)
                {
                    normal = (point - body.GetComponent<Collider>().bounds.center).normalized;
                    if (HitBody(body, point, normal)) return;
                }
            }
            else if (body && body.owner && Throwables.Lodges(stack.item) && velocity.magnitude > 8) { Stick(point, body); return; } // the real one decides; this is for show
            if (struck) { if (visualOnly) { Destroy(gameObject); return; } Land(point + normal * .05f); return; }
            position += step;
            Place();
        }

        // how the item meets what it hits: which end leads, whether the edge faces forward, and how fast it is still going
        (float along, Vector3 axis, Vector3 edge) Attitude()
        {
            var axis = rotation * Vector3.up; float lead = Vector3.Dot(axis, velocity.normalized);
            return (profile.pointFirst || lead > .3f ? 1 : lead < -.3f ? .1f : .7f, axis, rotation * Vector3.right);
        }

        bool HitBody(BodyPartHitbox box, Vector3 point, Vector3 normal)
        {
            var (along, axis, edge) = Attitude();
            if (!Combat.Resolve(move, stack.item, box, along, velocity, axis, edge, point, normal, out var contact, profile.mass)) return false;
            contact.thrown = true;
            thrower.ThrownBlow(stack.item, contact.point); // before the blow is reported, so its damage is known to be a thrown one
            thrower.Deliver(contact);
            if (box.owner && Throwables.Lodges(stack.item) && contact.weapon != ItemId.None && contact.penetration >= .02f) { Stick(point, box); return true; }
            return false;
        }

        void HitAnimal(Animal prey, Vector3 end)
        {
            var (along, axis, edge) = Attitude();
            if (Combat.Evaluate(move, stack.item, BodyPart.Torso, along, velocity, axis, edge, out float damage, out var weapon))
            {
                thrower.ThrownBlow(stack.item, end);
                float lost = thrower.animals.Strike(prey.id, weapon, damage * Mathf.Pow(profile.mass, .15f), velocity.normalized * 3.5f, true);
                if (lost >= 0) thrower.GetComponent<PlayerKnowledge>()?.Discover("concept.projectiles");
                if (lost >= 0) thrower.Mark(end, lost);
                if (thrower.Creative) thrower.animals.Kill(prey.id);
            }
            Land(end);
        }

        // buried point-first a little way into a person, and carried along by them until drawn out
        void Stick(Vector3 point, BodyPartHitbox box)
        {
            var dir = velocity.normalized;
            rotation = Quaternion.FromToRotation(Vector3.up, dir);
            position = point + dir * Sink - rotation * tip; Place();
            inBody = box.owner; inPart = box.part; anchor = box.transform;
            anchorPoint = anchor.InverseTransformPoint(transform.position); anchorRotation = Quaternion.Inverse(anchor.rotation) * transform.rotation;
            done = true; stuckAt = age;
        }

        void Lodged()
        {
            if (!anchor || !inBody || inBody.IsDead) { Land(transform.position); return; } // they died or left: it falls where it hung
            transform.SetPositionAndRotation(anchor.TransformPoint(anchorPoint), anchor.rotation * anchorRotation);
            if (inBody.Embedded(inPart) > 0) { sawLodged = true; return; }
            if (age - stuckAt < 2.5f) return; // time for the hit to reach the victim and come back in their state
            // never took hold (armour turned it): it falls. Taken hold, then gone: they drew it out and have it.
            if (sawLodged) { returns = false; Destroy(gameObject); } else Land(transform.position);
        }

        /// <summary>Back to the ground as an ordinary loose item, where anyone can pick it up.</summary>
        void Land(Vector3 at)
        {
            if (returns && field && !stack.Empty) field.DropStack(stack, at + Vector3.up * .1f, Random.Range(0f, 360f));
            returns = false; Destroy(gameObject);
        }

        void OnDestroy() { active.Remove(this); if (mesh) Destroy(mesh); }
    }
}

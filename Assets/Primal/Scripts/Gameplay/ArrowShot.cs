using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// An arrow in flight, then stuck where it landed (ground, tree or body) until picked up. Simulated only on the
    /// archer's machine; hits go through the same path as melee blows. A slingshot's stone flies the same way but never
    /// sticks: it drops to the ground where it struck as an ordinary loose stone, and is lost if it struck flesh.
    /// </summary>
    public sealed class ArrowShot : MonoBehaviour, IOriginShift
    {
        /// <summary>The origin moved (see <see cref="IOriginShift"/>): positions kept from earlier frames move with the world.</summary>
        public void OriginMoved(Vector3 by) => position += by;

        public const float Speed = 56, Gravity = 6, Flight = 8, Lifetime = 300, Tip = .46f, Sink = .1f; // Speed: full draw. Tip: grip to point, Sink: how deep it buries, metres
        const float StoneSpeed = 38, StoneScale = .35f; // a pebble, against the fist-sized item
        /// <summary>Metres per second off a full draw.</summary>
        public static float FullSpeed(ItemId ammo) => ammo == ItemId.Stone ? StoneSpeed : Speed;
        ItemId ammo;
        ItemId Weapon => ammo == ItemId.Stone ? ItemId.Slingshot : ItemId.Arrow; // what the blow counts as: a slung pebble is not a stone thrown by hand
        /// <summary>Arrows stuck somewhere, waiting to be picked up.</summary>
        public static readonly List<ArrowShot> Lying = new List<ArrowShot>();
        PlayerInteraction archer; AnatomicalHealth self;
        Vector3 position, velocity; float damage, age; bool done; Mesh mesh;
        bool visualOnly;
        static uint nextId;
        static readonly List<ArrowShot> active = new List<ArrowShot>();
        public uint Id { get; private set; }
        WeaponMove impact;
        public static void Visual(AnatomicalHealth shooter, Vector3 origin, Vector3 direction, float damage, float speed, uint id, ItemId ammo = ItemId.Arrow)
        {
            var arrow = Fire(null, shooter, origin, direction, damage, speed, ammo); arrow.visualOnly = true;arrow.Id=id;
        }
        public static void RemoveVisual(AnatomicalHealth shooter,uint id)
        {foreach(var arrow in active)if(arrow&&arrow.visualOnly&&arrow.self==shooter&&arrow.Id==id){Object.Destroy(arrow.gameObject);return;}}

        public static ArrowShot Fire(PlayerInteraction archer, AnatomicalHealth self, Vector3 origin, Vector3 direction, float damage, float speed = Speed, ItemId ammo = ItemId.Arrow)
        {
            var go = new GameObject(ammo + " in flight", typeof(MeshFilter), typeof(MeshRenderer));
            var arrow = go.AddComponent<ArrowShot>();
            arrow.Id=++nextId;active.Add(arrow);
            arrow.ammo = ammo; if (ammo == ItemId.Stone) go.transform.localScale = Vector3.one * StoneScale;
            arrow.mesh = ItemModels.Build(ammo, new System.Random(1));
            go.GetComponent<MeshFilter>().sharedMesh = arrow.mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = ItemModels.HeldMaterial(ammo);
            arrow.archer = archer; arrow.self = self; arrow.position = origin; arrow.velocity = direction.normalized * speed; arrow.damage = damage;
            arrow.impact = new WeaponMove { style = ammo == ItemId.Stone ? BlowStyle.Blunt : BlowStyle.Point, head = 0, damage = damage, fullSpeed = FullSpeed(ammo) };
            arrow.Place();
            return arrow;
        }

        /// <summary>The stuck arrow nearest in front of someone standing at <paramref name="from"/>, within reach; null if none.</summary>
        public static ArrowShot Near(Vector3 from, Vector3 forward, float reach)
        {
            ArrowShot best = null; float nearest = reach;
            foreach (var arrow in Lying)
            {
                if (arrow.visualOnly || arrow.InLivingBody) continue;
                var to = arrow.transform.position - from; float up = to.y; to.y = 0; float d = to.magnitude;
                if (d < nearest && up > -.5f && up < 2 && (d < .5f || Vector3.Dot(to / d, forward) > .3f)) { best = arrow; nearest = d; }
            }
            return best;
        }

        /// <summary>The stuck arrow within reach that the view points straight at, or null.</summary>
        public static ArrowShot LookedAt(Ray view, Vector3 from, float reach)
        {
            ArrowShot best = null; float closest = .25f; // metres off the line of sight
            foreach (var arrow in Lying)
            {
                if (arrow.visualOnly || arrow.InLivingBody) continue;
                var at = arrow.transform.position; var to = at - from; float up = to.y; to.y = 0;
                float along = Vector3.Dot(at - view.origin, view.direction);
                if (to.magnitude > reach || up < -.5f || up > 2 || along <= 0) continue;
                float off = Vector3.Distance(view.GetPoint(along), at);
                if (off < closest) { closest = off; best = arrow; }
            }
            return best;
        }

        void Place()
        {
            if (ammo == ItemId.Stone) { transform.position = position; return; }
            var rotation = Quaternion.FromToRotation(Vector3.up, velocity);
            transform.SetPositionAndRotation(position - rotation * Vector3.up * Tip, rotation);
        }

        void Update()
        {
            age += Time.deltaTime;
            if (done) { if (age > Lifetime && !InLivingBody || Drawn()) Destroy(gameObject); return; }
            if (age > Flight || (!archer && !visualOnly)) { Destroy(gameObject); return; }
            velocity += Vector3.down * Gravity * Time.deltaTime;
            var step = velocity * Time.deltaTime; float length = step.magnitude;
            if (length < 1e-5f) return;

            float closest = length; bool struck = false; BodyPartHitbox body = null; Transform into = null; var point = position + step;
            foreach (var hit in Physics.SphereCastAll(position, .04f, step / length, length, 1 | 1 << 2, QueryTriggerInteraction.Collide))
            {
                var c = hit.collider; var part = c.GetComponent<BodyPartHitbox>();
                if (hit.distance > closest || (self && c.transform.IsChildOf(self.transform))) continue;
                // bodies are only hit on their part colliders
                if (part ? !part.Victim || part.owner && part.owner == self : c.isTrigger || BodyPartHitbox.OnBody(c)) continue;
                closest = hit.distance; struck = true; body = part; into = c.transform;
                point = hit.distance > 0 ? hit.point : position;
            }

            var end = position + step / length * closest;
            var prey = archer && archer.animals ? archer.animals.Struck(position, end) : null;
            if (prey) { float lost = archer.animals.Strike(prey.id, Weapon, damage, (end - position).normalized * 3.5f); if (lost >= 0) archer.Mark(end, lost); if (archer.Creative) archer.animals.Kill(prey.id); Destroy(gameObject); return; }
            if (body && !visualOnly)
            {
                Vector3 normal = (point - body.GetComponent<Collider>().bounds.center).normalized;
                if (Combat.Resolve(impact, Weapon, body, 1, velocity, velocity.normalized, Vector3.up, point, normal, out var contact))
                    archer.Deliver(contact);
            }
            if (struck && ammo == ItemId.Stone)
            {
                // a hand's width back off what it struck, so it falls on the near side of a wall or trunk
                if (!body && archer && archer.field && !archer.Creative) archer.field.DropItem(ammo, point - velocity.normalized * .15f, Random.Range(0f, 360f));
                Destroy(gameObject); return;
            }
            if (struck) { Stick(point, into, body); return; }
            position += step;
            Place();
        }

        // buried point-first a little way into whatever it hit, and carried along by it (a body, a falling tree)
        void Stick(Vector3 point, Transform into, BodyPartHitbox body = null)
        {
            if (body && body.owner) { inBody = body.owner; inPart = body.part; }
            position = point + velocity.normalized * Sink; Place();
            if (into) transform.SetParent(into, true);
            done = true; age = 0; Lying.Add(this);
        }

        // whoever it is stuck in owns whether it is still there: once their count drops, the surplus goes, on every machine
        AnatomicalHealth inBody; BodyPart inPart;
        /// <summary>Stuck in someone alive: theirs to draw out, not anyone's to pick up.</summary>
        public bool InLivingBody => inBody && !inBody.IsDead;
        bool Drawn()
        {
            if (!InLivingBody || age < 2) return false; // time for the hit to reach the victim and come back in their state
            int here = 0; foreach (var arrow in Lying) if (arrow.inBody == inBody && arrow.inPart == inPart) here++;
            return here > inBody.Embedded(inPart);
        }

        void OnDestroy() { active.Remove(this);Lying.Remove(this); if (mesh) Destroy(mesh); }
    }
}

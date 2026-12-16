using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>A hurtbox: one bone's worth of a body that weapons can land on.</summary>
    public sealed class BodyPartHitbox : MonoBehaviour
    {
        public AnatomicalHealth owner;
        /// <summary>Set instead of <see cref="owner"/> on an animal's hurtbox, with which of its species' hitboxes this is.</summary>
        public Animal animal;
        public int index;
        public BodyPart part;
        [Min(.1f)] public float materialResistance = 1;
        public void ApplyDamage(float amount) { if (owner) owner.ApplyImpactDamage(part, amount); }
        /// <summary>Whoever this hurtbox belongs to, person or animal.</summary>
        public Component Victim => animal ? (Component)animal : owner;
        public bool Dead => animal ? animal.dead : owner && owner.IsDead;
        /// <summary>A person's or animal's collider: never scenery.</summary>
        public static bool OnBody(Collider c) => c.GetComponentInParent<AnatomicalHealth>() || c.GetComponentInParent<Animal>();
    }

    /// <summary>What a blow does to flesh.</summary>
    public enum BlowKind { Blunt, Cut, Stab }

    /// <summary>A weapon's hitbox meeting a hurtbox. <see cref="weapon"/> is None when it only bruises (haft, flat, fist).</summary>
    public struct WeaponContact { public BodyPartHitbox hurtbox; public Vector3 point, normal, direction, impulse; public ItemId weapon; public float damage, energy, penetration; public bool piercing, thrown; }

    /// <summary>What a landed weapon does to a body. Every hit goes through here, on the machine that owns the victim.</summary>
    public static class Combat
    {
        /// <summary>How well a blade chops through flesh and bone: 0 never takes a limb off (points, spikes, blunt).</summary>
        public static float Cleave(ItemId weapon)
        {
            switch (weapon)
            {
                case ItemId.StoneAxe: return 1;
                case ItemId.HandAxe: return .7f;
                case ItemId.BoneKnife: case ItemId.FlintKnife: return .35f; // saws through only what is nearly off already
                case ItemId.JawboneClub: return .3f;
                default: return 0;
            }
        }

        /// <summary>
        /// Odds that a cut takes the limb off: the blade's cleave times the blow's damage against what still holds the limb on.
        /// A fresh limb never comes off; a limb at 0 health from blunt blows is crushed, not loose, and still needs a heavy chop.
        /// </summary>
        public static float SeverChance(ItemId weapon, float damage, float limbHealth) =>
            Mathf.Clamp01((Cleave(weapon) * damage * 2 - limbHealth) / 40);
        /// <summary>The most any single blow can do: the heaviest weapon, at top speed, to the head.</summary>
        public const float MaxDamage = 90;
        /// <summary>Slower than this fraction of the weapon's full speed is only a touch.</summary>
        public const float MinimumSpeed = .25f;

        /// <summary>
        /// How effective a contact is, from how fast the weapon was moving, which bit of it touched (0 grip .. 1 tip),
        /// whether edge or point led, and where on the body it landed. False when it is too weak to count.
        /// </summary>
        public static bool Evaluate(WeaponMove move, ItemId item, BodyPart part, float along, Vector3 velocity, Vector3 axis, Vector3 edge, out float damage, out ItemId weapon)
        {
            if (move == null || !Finite(velocity.x) || !Finite(velocity.y) || !Finite(velocity.z)) { damage = 0; weapon = ItemId.None; return false; }
            float speed = velocity.magnitude / move.fullSpeed;
            weapon = move == WeaponMove.Fist ? ItemId.None : item;
            damage = 0;
            if (speed < MinimumSpeed) return false;
            float quality = Mathf.Min(speed, 1.25f);
            if (along < move.head) { quality *= .4f; weapon = ItemId.None; } // the haft
            else if (move.style != BlowStyle.Blunt)
            {
                bool point=move.style==BlowStyle.Point||Items.IsKnife(item)&&along>.7f&&Vector3.Dot(velocity.normalized,axis)>.65f;
                float lined = Vector3.Dot(velocity.normalized, point ? axis : edge);
                float needed = move.style == BlowStyle.Point || move.style == BlowStyle.Spike ? .55f : .35f;
                if (lined < needed) { quality *= .5f; weapon = ItemId.None; } // the flat, or a spear swept sideways
                else quality *= Mathf.Lerp(.75f, 1.1f, Mathf.InverseLerp(needed, 1, lined));
            }
            float region = part == BodyPart.Head ? 1.5f : part == BodyPart.Torso ? 1 : .85f;
            damage = Mathf.Min(MaxDamage, move.damage * quality * region);
            return true;
        }

        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>The kind of wound a weapon leaves, on people and animals alike.</summary>
        public static BlowKind KindOf(ItemId weapon, bool piercing)
        {
            if (piercing && weapon != ItemId.None) return BlowKind.Stab;
            switch (weapon)
            {
                case ItemId.Spear: case ItemId.Harpoon: case ItemId.Arrow: case ItemId.AntlerPick: return BlowKind.Stab;
                case ItemId.BoneKnife: case ItemId.FlintKnife: case ItemId.JawboneClub: case ItemId.HandAxe: case ItemId.SpikedClub: case ItemId.StoneAxe: return BlowKind.Cut;
                default: return BlowKind.Blunt; // fists, club and maul only bruise
            }
        }

        public static bool Resolve(WeaponMove move, ItemId item, BodyPartHitbox box, float along, Vector3 velocity, Vector3 axis, Vector3 edge, Vector3 point, Vector3 normal, out WeaponContact contact, float mass = 0)
        {
            contact = default;
            if (!box || !Evaluate(move, item, box.part, along, velocity, axis, edge, out float damage, out var weapon)) return false;
            var properties = WeaponProperties.For(item);
            float incidence = Mathf.Clamp01(Vector3.Dot(velocity.normalized, -normal));
            float resistance = Mathf.Max(.1f, box.materialResistance) * (box.part == BodyPart.Head ? 1.8f : 1);
            // mass: what a thrown item really weighs, when that is not the weapon's own
            float weight = move == WeaponMove.Fist ? 1.5f : (mass > 0 ? mass : properties.mass) * Mathf.Lerp(.25f, 1, along);
            float momentum = weight * velocity.magnitude;
            float energy = .5f * weight * velocity.sqrMagnitude;
            float transfer = Mathf.Lerp(.2f, 1, incidence);
            bool piercing = move.style==BlowStyle.Point || move.style==BlowStyle.Spike || Items.IsKnife(item)&&along>.7f&&Vector3.Dot(velocity.normalized,axis)>.65f;
            damage = Mathf.Min(MaxDamage, damage * Mathf.Pow(weight, .15f) * transfer / Mathf.Sqrt(resistance));
            // metres in: saturates toward MaxDepth; a thin point needs far less energy than a broad edge
            float penetration = weapon != ItemId.None && move.style != BlowStyle.Blunt && incidence > .4f
                ? Anatomy.MaxDepth * (1 - Mathf.Exp(-Mathf.Max(0, energy * transfer - resistance * .3f) * Anatomy.Point(item) / (resistance * 40))) : 0;
            if (penetration < .008f && piercing) weapon = ItemId.None;
            contact = new WeaponContact { hurtbox = box, point = point, normal = normal, direction = velocity.normalized,
                weapon = weapon, damage = damage, energy = energy, penetration = penetration, piercing=piercing&&weapon!=ItemId.None,
                impulse = velocity.normalized * Mathf.Min(25, momentum * transfer) };
            return damage > .5f;
        }

        /// <summary>
        /// A landed blow, on the machine that owns the victim: worn armour takes its share, then the zone struck and how
        /// deep the point or edge got decide the wound. <paramref name="depth"/> in metres; negative: estimate from damage.
        /// </summary>
        /// <returns>The health the victim actually lost to this blow, after armour and wounds.</returns>
        public static float Strike(AnatomicalHealth victim, BodyPart part, ItemId weapon, float damage, Vector3 point, bool piercing=false, Vector3 impulse=default, float depth=-1, bool thrown=false)
        {
            if (!victim) return 0;
            float before = Total(victim);
            Wound(victim, part, weapon, damage, point, piercing, impulse, depth, thrown);
            return Mathf.Max(0, before - Total(victim));
        }

        static float Total(AnatomicalHealth victim) { float sum = 0; for (int i = 0; i < 6; i++) sum += victim.GetHealth((BodyPart)i); return sum; }

        static void Wound(AnatomicalHealth victim, BodyPart part, ItemId weapon, float damage, Vector3 point, bool piercing, Vector3 impulse, float depth, bool thrown = false)
        {
            if (!victim || !victim.hasStateAuthority || !Finite(damage) || damage <= 0 || (int)part < 0 || (int)part > 5) return;
            var presentation = victim.GetComponentInChildren<CharacterPresentation>();
            if (presentation) presentation.ReceiveImpact(part, point, impulse);
            if (victim.IsDead) return;
            var kind = weapon == ItemId.None ? BlowKind.Blunt : KindOf(weapon, piercing);
            if (kind == BlowKind.Blunt) depth = 0; else if (!Finite(depth) || depth < 0) depth = Anatomy.EstimateDepth(damage);
            depth = Mathf.Min(depth, Anatomy.MaxDepth);
            var zone = presentation ? presentation.ZoneAt(part, point) : Anatomy.DefaultZone(part);
            if (!victim.creative) Anatomy.Absorb(victim.GetComponent<Inventory>(), zone, ref kind, ref damage, ref depth);
            if (kind == BlowKind.Blunt) { weapon = ItemId.None; piercing = false; } // turned by armour
            if (presentation) presentation.MarkContact(part, point, weapon, damage, piercing && kind == BlowKind.Stab);
            var bruiser = victim.GetComponent<BruiserBody>(); if (bruiser) bruiser.Provoke();
            if (damage <= 0) return;
            victim.Aggravate(part); // a blow on an arrow still in the part works it about
            switch (kind)
            {
                case BlowKind.Stab:
                    if (presentation) presentation.StabAt(part, point, damage); else victim.Stab(part, -1, damage);
                    if (weapon == ItemId.Arrow && depth >= .02f) victim.Embed(part); // deep enough to stay in
                    else if (thrown && Throwables.Lodges(weapon) && depth >= .02f) victim.Embed(part, weapon); // a thrown spear or knife stays in too
                    break;
                case BlowKind.Cut:
                    if (AnatomicalHealth.IsLimb(part) && Random.value < SeverChance(weapon, damage, victim.GetHealth(part))) { victim.Sever(part); return; }
                    victim.Cut(part, damage);
                    break;
                default: victim.ApplyImpactDamage(part, damage * Anatomy.BluntScale(zone)); return;
            }
            victim.Vital(part, zone, depth, damage);
        }
    }
}

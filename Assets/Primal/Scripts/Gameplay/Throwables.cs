using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// What can be thrown by hand and how each thing flies: how hard a healthy arm can put it away (energy, so a heavy thing
    /// goes slower), how much the air holds it back, how it tumbles, and how hard it hits. Nothing here is researched: any
    /// listed material or weapon can be thrown. <see cref="ThrownItem"/> flies them and <see cref="PlayerInteraction"/> aims them.
    /// </summary>
    public static class Throwables
    {
        public struct Profile
        {
            public float mass;      // kg
            public float energy;    // joules a healthy arm gives it at a full charge
            public float maxSpeed;  // m/s: the fastest anyone can send it
            public float drag;      // 1/m: air slows it by drag * speed^2 (paper ~1.5, a stone ~0.003)
            public float spin;      // rad/s of tumble
            public float flutter;   // m/s^2 of sideways wander
            public float damage;    // the blow at <see cref="fullSpeed"/>; 0 is harmless
            public float fullSpeed; // impact speed that does that full damage
            public bool pointFirst; // flies along its length instead of tumbling
        }

        static Profile P(float mass, float energy, float maxSpeed, float drag, float spin, float flutter, float damage, float fullSpeed, bool pointFirst = false) =>
            new Profile { mass = mass, energy = energy, maxSpeed = maxSpeed, drag = drag, spin = spin, flutter = flutter, damage = damage, fullSpeed = fullSpeed, pointFirst = pointFirst };

        static readonly Dictionary<ItemId, Profile> table = new Dictionary<ItemId, Profile>
        {
            // light stuff: thrown like paper, it gives up its speed within a metre or two and drifts down
            { ItemId.Fiber,       P(.03f, 12, 12, 1.6f, 6, 3, 0, 10) },
            { ItemId.Thatch,      P(.12f, 18, 12, 1.1f, 4, 2, 0, 10) },
            { ItemId.Cord,        P(.05f, 12, 12, 1.0f, 5, 1.5f, 0, 10) },
            { ItemId.Feather,     P(.004f, 6, 8, 3.0f, 3, 4, 0, 10) },
            { ItemId.Wildflower,  P(.01f, 6, 8, 2.5f, 3, 3, 0, 10) },
            { ItemId.Wool,        P(.06f, 10, 10, 2.0f, 3, 2, 0, 10) },
            { ItemId.HideOffcut,  P(.08f, 12, 12, 1.3f, 5, 2, 0, 10) },
            { ItemId.Leather,     P(.4f, 30, 14, .7f, 5, 1, 0, 10) },
            { ItemId.Pelt,        P(1.5f, 50, 12, .6f, 4, 1, 0, 10) },
            { ItemId.DriedPelt,   P(.8f, 40, 13, .35f, 5, 1, 2, 10) },
            { ItemId.AnimalFat,   P(.3f, 35, 14, .1f, 5, 0, 1, 12) },
            { ItemId.ArrowShaft,  P(.04f, 15, 16, .15f, 9, .5f, 1, 14) },
            { ItemId.BarbedPoint, P(.03f, 15, 16, .12f, 9, .5f, 2, 14) },
            // sticks and wood tumble end over end
            { ItemId.Stick,       P(.12f, 25, 18, .05f, 11, 0, 5, 14) },
            { ItemId.Wood,        P(1.0f, 70, 14, .04f, 7, 0, 12, 12) },
            { ItemId.Bone,        P(.25f, 30, 16, .03f, 8, 0, 7, 12) },
            { ItemId.Antler,      P(.5f, 40, 16, .04f, 7, 0, 10, 12) },
            // stones are small and dense: they carry their weight a short way and hit hard
            { ItemId.Stone,       P(.5f, 60, 22, .003f, 3, 0, 26, 16) },
            { ItemId.Flint,       P(.35f, 55, 22, .003f, 3, 0, 24, 16) },
            { ItemId.FlintFlake,  P(.05f, 25, 18, .02f, 6, 0, 6, 14) },
            // weapons
            { ItemId.Spear,       P(1.4f, 260, 24, .002f, 0, 0, 32, 16, true) },
            { ItemId.Harpoon,     P(1.7f, 260, 24, .002f, 0, 0, 36, 16, true) },
            { ItemId.BoneKnife,   P(.25f, 35, 20, .02f, 8, 0, 14, 14) },
            { ItemId.FlintKnife,  P(.25f, 35, 20, .02f, 8, 0, 15, 14) },
        };

        public static bool TryGet(ItemId item, out Profile profile) => table.TryGetValue(ForageArt.Family(item), out profile);

        /// <summary>Weapons whose point can stay in a body: they hang there until drawn out, like an arrow.</summary>
        public static bool Lodges(ItemId item) => item == ItemId.Spear || item == ItemId.Harpoon || Items.IsKnife(item);

        static readonly Dictionary<ItemId, WeaponMove> moves = new Dictionary<ItemId, WeaponMove>();
        /// <summary>How a thrown item hurts: the weapon's own edge or point, with the throw's damage and speed.</summary>
        public static WeaponMove MoveFor(ItemId item)
        {
            if (moves.TryGetValue(item, out var move)) return move;
            var profile = table[ForageArt.Family(item)]; var weapon = WeaponMove.For(item);
            return moves[item] = new WeaponMove { style = weapon != null ? weapon.style : BlowStyle.Blunt, head = weapon != null ? weapon.head : 0, damage = profile.damage, fullSpeed = profile.fullSpeed };
        }

        /// <summary>
        /// Metres per second off a throw. The arm gives a fixed amount of energy, so a light thing goes faster (up to
        /// what a hand can manage) and a heavy one slower; <paramref name="strength"/> is 0..1 from stamina and arm injuries, <paramref name="charge"/> how long it was wound up.
        /// </summary>
        public static float Speed(Profile p, float strength, float charge) =>
            Mathf.Min(p.maxSpeed, Mathf.Sqrt(2 * p.energy * Mathf.Clamp01(strength) / p.mass)) * Mathf.Lerp(.3f, 1, Mathf.Clamp01(charge));

        /// <summary>The direction that lobs a throw of <paramref name="speed"/> through <paramref name="aim"/> (low arc), or the farthest-reaching arc when it cannot get there.</summary>
        public static Vector3 Loft(Vector3 origin, Vector3 aim, float speed)
        {
            var d = aim - origin; var flat = new Vector3(d.x, 0, d.z); float x = flat.magnitude;
            if (x < 1) return d.normalized;
            float g = ThrownItem.Gravity, v2 = speed * speed, disc = v2 * v2 - g * (g * x * x + 2 * d.y * v2);
            float angle = disc >= 0 ? Mathf.Atan((v2 - Mathf.Sqrt(disc)) / (g * x)) : Mathf.PI / 4;
            return (flat.normalized * Mathf.Cos(angle) + Vector3.up * Mathf.Sin(angle)).normalized;
        }

        /// <summary>
        /// A stone a player threw has hurt a creature or another player: the hook for the inspiration system, which
        /// teaches that stones can be thrown as weapons. Raised on the thrower's machine with the damage it really did.
        /// </summary>
        public static event System.Action<PlayerInteraction, float> ThrownStoneHurt;
        public static void RaiseThrownStoneHurt(PlayerInteraction thrower, float damage) => ThrownStoneHurt?.Invoke(thrower, damage);
    }
}

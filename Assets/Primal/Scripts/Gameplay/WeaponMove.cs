using UnityEngine;

namespace Primal.Gameplay
{
    public enum BlowStyle { Blunt, Edge, Point, Spike }

    /// <summary>
    /// How a weapon is fought with: its keyframes (ready, wound up, through the target, follow-through) and how long each
    /// part takes. <see cref="WeaponSwing"/> plays them back.
    /// Vectors are (outward, up, forward) of the swinging side; hand positions are from that shoulder in arm lengths.
    /// WeaponGeometry scales them to the actual mesh and load.
    /// </summary>
    public sealed class WeaponMove
    {
        public struct Target
        {
            public float twist, pitch;       // twist: -1 shoulder drawn back .. 1 driven through; pitch: torso degrees
            public Vector3 hand, axis, edge; // axis: grip to business end; edge: the way the blade faces
        }

        public float windup, strike, recover, interval, stamina; // seconds, seconds, seconds, seconds, stamina
        public float offHand;           // two-handed: metres up the shaft for the other hand, else 0
        public float damage = 25;
        public float head = .6f;        // fraction along the weapon where its business end starts
        public float fullSpeed = 6;     // m/s at the contact point for a full-strength blow
        public BlowStyle style;
        public bool ranged;             // looses a shot at <see cref="ImpactTime"/> instead of hitting with itself
        public float inertia = 1;
        public Vector3 pointAxis=Vector3.right, point;
        public Target ready, wound, struck, through;
        public float Duration => windup + strike + recover;
        /// <summary>When a healthy arm drives the weapon across the front.</summary>
        public float ImpactTime => windup + strike * .5f;

        static Target Aim(float twist, float pitch, Vector3 hand, Vector3 axis, Vector3 edge) =>
            new Target { twist = twist, pitch = pitch, hand = hand, axis = axis.normalized, edge = edge.normalized };
        static Vector3 V(float outward, float up, float forward) => new Vector3(outward, up, forward);
        static readonly Target carry = Aim(0, 0, V(.10f, -.65f, .35f), V(0, .6f, .8f), V(0, -.8f, .6f));

        /// <summary>A jab from the shoulder, driven across the centreline.</summary>
        public static readonly WeaponMove Fist = new WeaponMove { windup = .17f, strike = .21f, recover = .16f, interval = .6f, stamina = 6, damage = 20, head = 0, fullSpeed = 8,
            ready = Aim(0, 0, V(0, -.45f, .45f), V(0, 0, 1), V(0, -1, 0)),
            wound = Aim(-.5f, 0, V(.05f, -.35f, .10f), V(0, 0, 1), V(0, -1, 0)),
            struck = Aim(1, 9, V(-.18f, -.08f, 1), V(-.1f, 0, 1), V(0, -1, 0)),
            through = Aim(.8f, 8, V(-.20f, -.15f, .9f), V(-.1f, 0, 1), V(0, -1, 0)) };
        // overhead diagonal chop
        static readonly WeaponMove axe = new WeaponMove { windup = .28f, strike = .24f, recover = .28f, interval = .82f, stamina = 7, style = BlowStyle.Edge, head = .65f, fullSpeed = 16, ready = carry,
            wound = Aim(-.6f, -8, V(.30f, .45f, -.05f), V(.2f, .7f, -.7f), V(0, .7f, .7f)),
            struck = Aim(1, 18, V(-.15f, -.15f, .85f), V(0, .15f, 1), V(0, -1, .15f)),
            through = Aim(.9f, 22, V(-.25f, -.55f, .60f), V(-.1f, -.7f, .7f), V(0, -.7f, -.7f)) };
        // two-handed thrust: drawn back at the hip, driven straight out; carried across the body in both hands
        static readonly WeaponMove spear = new WeaponMove { windup = .28f, strike = .20f, recover = .26f, interval = .76f, stamina = 7, offHand = .36f, damage = 30, style = BlowStyle.Point, head = .75f, fullSpeed = 7,
            ready = Aim(0, 3, V(.08f, -.62f, .18f), V(-.25f, .22f, .94f), V(1, 0, 0)),
            wound = Aim(-.8f, -2, V(.15f, -.55f, -.20f), V(-.15f, .05f, 1), V(1, 0, 0)),
            struck = Aim(1, 15, V(-.10f, -.30f, .92f), V(-.05f, -.02f, 1), V(1, 0, 0)),
            through = Aim(.9f, 14, V(-.10f, -.32f, .85f), V(-.05f, -.05f, 1), V(1, 0, 0)) };
        // wide, flat side swing
        static readonly WeaponMove club = new WeaponMove { windup = .30f, strike = .28f, recover = .30f, interval = .92f, stamina = 8, damage = 30, head = .45f, fullSpeed = 16, ready = carry,
            wound = Aim(-1, 0, V(.65f, -.05f, -.15f), V(.8f, .35f, -.5f), V(.5f, 0, .85f)),
            struck = Aim(.6f, 9, V(.05f, -.15f, .85f), V(.1f, .15f, 1), V(-1, 0, .1f)),
            through = Aim(1.3f, 11, V(-.55f, -.15f, .45f), V(-1, .2f, .1f), V(-.1f, 0, -1)) };
        // short, fast cross-body jab and slash
        static readonly WeaponMove knife = new WeaponMove { windup = .11f, strike = .15f, recover = .12f, interval = .4f, stamina = 3, damage = 18, style = BlowStyle.Edge, head = .25f, fullSpeed = 9, ready = carry,
            wound = Aim(-.35f, 0, V(.30f, -.35f, .20f), V(.1f, .35f, 1), V(1, 0, 0)),
            struck = Aim(.8f, 7, V(-.20f, -.15f, .95f), V(-.35f, .1f, .95f), V(-1, 0, -.35f)),
            through = Aim(.6f, 7, V(-.50f, -.30f, .65f), V(-.85f, 0, .5f), V(-.5f, 0, -.85f)) };
        // slow two-handed overhead slam, whole body behind it
        static readonly WeaponMove maul = new WeaponMove { windup = .55f, strike = .34f, recover = .42f, interval = 1.36f, stamina = 14, offHand = .20f, damage = 45, head = .7f, fullSpeed = 18,
            ready = Aim(0, 4, V(-.02f, -.62f, .28f), V(-.6f, .65f, .45f), V(0, -.5f, .85f)),
            wound = Aim(-.2f, -18, V(-.25f, .68f, .08f), V(0, .6f, -.8f), V(0, .8f, .6f)),
            struck = Aim(.5f, 34, V(-.35f, -.45f, .75f), V(0, -.3f, 1), V(0, -1, -.3f)),
            through = Aim(.4f, 38, V(-.35f, -.65f, .60f), V(0, -.65f, .75f), V(0, -.75f, -.65f)) };
        // diagonal swing from above the shoulder down across the body
        static readonly WeaponMove spiked = new WeaponMove { windup = .32f, strike = .28f, recover = .32f, interval = .96f, stamina = 9, damage = 35, head = .45f, fullSpeed = 17, ready = carry,
            wound = Aim(-.9f, -6, V(.55f, .45f, -.05f), V(.55f, .75f, -.4f), V(-.2f, .5f, .85f)),
            struck = Aim(.7f, 14, V(-.05f, -.15f, .80f), V(-.25f, .25f, .95f), V(-.7f, -.7f, 0)),
            through = Aim(1.2f, 22, V(-.55f, -.60f, .35f), V(-.7f, -.55f, .45f), V(-.3f, -.5f, -.8f)) };

        // a bow is aimed and drawn (PlayerInteraction), never swung: only its numbers live here
        static readonly WeaponMove bow = new WeaponMove { interval = .5f, stamina = 6, damage = 30, ranged = true };
        static readonly WeaponMove slingshot = new WeaponMove { interval = .45f, stamina = 4, damage = 18, ranged = true };
        // the second pack reuses those swings with its own weight
        static readonly WeaponMove jawbone = spiked.With(32, .5f), pick = axe.With(30, .7f), handAxe = axe.With(20, .35f), harpoon = spear.With(34, .75f), hammer = axe.With(14, .75f), sickle = knife.With(16, .45f);
        // a hoe comes down like the maul, with far less behind it
        static readonly WeaponMove hoe = Light(maul.With(16, .8f));
        static WeaponMove Light(WeaponMove m) { m.windup = .40f; m.strike = .28f; m.recover = .30f; m.interval = 1; m.stamina = 6; m.offHand = .34f; m.fullSpeed = 14; return m; }
        WeaponMove With(float hit, float business) { var m = (WeaponMove)MemberwiseClone(); m.damage = hit; m.head = business; return m; }

        /// <summary>The weapon's move; null for anything that is not a weapon.</summary>
        static WeaponMove Intent(ItemId id)
        {
            switch (id)
            {
                case ItemId.StoneAxe: return axe;
                case ItemId.Spear: return spear;
                case ItemId.Club: return club;
                case ItemId.BoneKnife: case ItemId.FlintKnife: return knife;
                case ItemId.StoneMaul: return maul;
                case ItemId.SpikedClub: return spiked;
                case ItemId.JawboneClub: return jawbone;
                case ItemId.AntlerPick: return pick;
                case ItemId.HandAxe: return handAxe;
                case ItemId.Harpoon: return harpoon;
                case ItemId.Bow: return bow;
                case ItemId.Slingshot: return slingshot;
                case ItemId.WoodHammer: return hammer;
                case ItemId.StoneHoe: return hoe;
                case ItemId.StoneSickle: return sickle;
                default: return null;
            }
        }

        static readonly System.Collections.Generic.Dictionary<ItemId, WeaponMove> measured = new System.Collections.Generic.Dictionary<ItemId, WeaponMove>();
        public static WeaponMove For(ItemId id)
        {
            if (measured.TryGetValue(id, out var result)) return result;
            var intent = Intent(id); if (intent == null) return null;
            result = (WeaponMove)intent.MemberwiseClone();
            var mesh = ItemModels.Build(id, new System.Random(1)); var bounds = mesh.bounds;
            var properties = WeaponProperties.For(id);
            result.stamina *= Mathf.Clamp(Mathf.Sqrt(properties.mass), .7f, 1.3f);
            float length = Mathf.Max(.15f, bounds.max.y);
            if(length<.4f)result.fullSpeed=Mathf.Min(result.fullSpeed,4+length*12);
            result.inertia = Mathf.Clamp(properties.mass * length * length * properties.balance, .15f, 5);
            float load = Mathf.Clamp(Mathf.Sqrt(result.inertia), .65f, 1.6f);
            result.windup *= load; result.strike *= Mathf.Sqrt(load); result.recover *= load;
            if(length<.4f){result.windup=Mathf.Max(.14f,result.windup);result.strike=Mathf.Max(.2f,result.strike);result.recover=Mathf.Max(.18f,result.recover);}
            if(result.style==BlowStyle.Point)result.fullSpeed=4.5f;
            result.interval = Mathf.Max(result.interval * load, result.Duration + .04f);
            result.offHand = Mathf.Min(result.offHand, length * result.head - .1f);
            result.offHand = Mathf.Max(0, result.offHand);
            if (id == ItemId.AntlerPick)
            {
                result.style=BlowStyle.Spike;result.fullSpeed=Mathf.Clamp(bounds.size.x*18,4,9);
                var vertices=mesh.vertices;result.point=vertices[0];
                foreach(var v in vertices)if(v.x>result.point.x)result.point=v;
                Vector3 basePoint=Vector3.zero;int count=0;
                foreach(var v in vertices){float d=Vector3.Distance(v,result.point);if(d>.025f&&d<bounds.size.x*.36f){basePoint+=v;count++;}}
                if(count>0)result.pointAxis=(result.point-basePoint/count).normalized;
                result.head=Mathf.Max(0,result.point.y/length-.05f);
            }
            if (id == ItemId.SpikedClub || id == ItemId.JawboneClub) result.style = BlowStyle.Edge;
            // A longer point needs less hand travel; a short blade needs the arm to close the distance.
            if (!result.ranged)
            {
                float travel = Mathf.Clamp(1 / Mathf.Sqrt(length + .25f), .7f, 1.15f);
                result.struck.hand.z *= travel; result.through.hand.z *= travel;
            }
            if(Application.isPlaying)Object.Destroy(mesh);else Object.DestroyImmediate(mesh);
            measured[id] = result; return result;
        }
    }

    /// <summary>
    /// The clock every swing runs on (wind-up, strike, recovery, a beat of hit-stop when it lands, a rebound off scenery),
    /// and the pose for any move that has no Blender clip: its keyframes joined by one smooth spline. Swings with a clip
    /// (SwingClips) take their pose from the clip at <see cref="time"/>; nothing here is simulated.
    /// </summary>
    public struct WeaponSwing
    {
        public Vector3 hand, axis, edge;
        public float twist, pitch, time; // time: seconds of the swing played so far
        float hitStop, sag;
        WeaponMove.Target current, from; // the keyed pose before any sag; the pose this swing began at
        bool started, rebound;

        /// <summary>How fast an arm of this effectiveness (0.25 badly hurt .. 1) gets through a swing.</summary>
        public static float Speed(float effectiveness) => Mathf.Lerp(.4f, 1, Mathf.InverseLerp(.25f, 1, effectiveness));

        /// <summary>A new swing starts from wherever the last one left the weapon.</summary>
        public void Begin() { time = 0; hitStop = 0; from = current; rebound = false; }
        public bool Swinging(WeaponMove move) => started && time < move.Duration;
        /// <summary>True while the weapon is being driven forward: only then can it hurt.</summary>
        public bool Striking(WeaponMove move) => Swinging(move) && time >= move.windup && !rebound;
        /// <summary>Playing back the way it came after meeting something solid.</summary>
        public bool Rebounding => rebound;

        public void Rest(WeaponMove move)
        {
            current = from = move.ready; Show(current);
            time = float.MaxValue; started = true; rebound = false; hitStop = 0;
        }

        /// <summary>The weapon met something: hold the pose for a beat (less the more momentum it keeps).</summary>
        public void Recoil(float keep) => hitStop = Mathf.Max(hitStop, .07f * (1 - Mathf.Clamp01(keep)));
        /// <summary>The weapon met scenery it cannot go through: after the hit-stop the swing plays back to its start.</summary>
        public void Rebound() { if (started && time < float.MaxValue) { rebound = true; Recoil(0); } }

        /// <param name="support">1 a sound second hand (or none needed) .. 0 a two-handed weapon held in one: it sags.</param>
        public void Step(WeaponMove move, float dt, float support = 1)
        {
            if (!started) Rest(move);
            sag = Mathf.MoveTowards(sag, 1 - support, dt * 4);
            float held = Mathf.Min(hitStop, dt); hitStop -= held;
            if (rebound) { time -= (dt - held) * 1.5f; if (time <= 0) { time = float.MaxValue; rebound = false; } }
            else if (time < float.MaxValue) time += dt - held;
            current = Sample(move); Show(current);
            hand.y -= .22f * sag; axis = (axis + Vector3.down * (.55f * sag)).normalized; Vector3.OrthoNormalize(ref axis, ref edge);
        }

        void Show(WeaponMove.Target t) { hand = t.hand; axis = t.axis; edge = t.edge; twist = t.twist; pitch = t.pitch; }

        WeaponMove.Target Sample(WeaponMove m)
        {
            if (time >= m.Duration) return m.ready;
            float struckAt = m.windup + m.strike;
            if (time >= struckAt)
            {
                float r = Ease((time - struckAt) / m.recover);
                return Spline(m, 3 + r);
            }
            if (time >= m.windup) return Spline(m, 1 + 2 * Whip((time - m.windup) / m.strike)); // struck at the middle
            return Spline(m, Ease(time / (m.windup * .9f))); // reach the wind-up early and hold it
        }

        // keys 0 start, 1 wound, 2 struck, 3 through, 4 ready; g runs 0..4 along them
        WeaponMove.Target Key(WeaponMove m, int i)
        {
            switch (Mathf.Clamp(i, 0, 4)) { case 0: return from; case 1: return m.wound; case 2: return m.struck; case 3: return m.through; default: return m.ready; }
        }

        WeaponMove.Target Spline(WeaponMove m, float g)
        {
            int i = Mathf.Clamp((int)g, 0, 3); float u = Mathf.Clamp01(g - i);
            var a = Key(m, i - 1); var b = Key(m, i); var c = Key(m, i + 1); var d = Key(m, i + 2);
            var body = CatmullRom(new Vector3(a.twist, a.pitch), new Vector3(b.twist, b.pitch), new Vector3(c.twist, c.pitch), new Vector3(d.twist, d.pitch), u);
            var t = new WeaponMove.Target
            {
                hand = CatmullRom(a.hand, b.hand, c.hand, d.hand, u),
                axis = Direction(CatmullRom(a.axis, b.axis, c.axis, d.axis, u), b.axis, c.axis, u),
                edge = Direction(CatmullRom(a.edge, b.edge, c.edge, d.edge, u), b.edge, c.edge, u),
                twist = body.x, pitch = body.y,
            };
            Vector3.OrthoNormalize(ref t.axis, ref t.edge);
            return t;
        }

        static Vector3 CatmullRom(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u) =>
            .5f * (2 * b + (c - a) * u + (2 * a - 5 * b + 4 * c - d) * (u * u) + (3 * b - a - 3 * c + d) * (u * u * u));
        /// <summary>A splined direction, or a plain turn between the keys if the spline cut too close to the centre.</summary>
        static Vector3 Direction(Vector3 splined, Vector3 b, Vector3 c, float u) => splined.sqrMagnitude > .04f ? splined.normalized : Vector3.Slerp(b, c, u);
        static float Ease(float u) { u = Mathf.Clamp01(u); return u * u * (3 - 2 * u); }
        /// <summary>Slow out of the wind-up, fastest (1.9x average) at the middle, slow into the follow-through.</summary>
        static float Whip(float u) { u = Mathf.Clamp01(u); return u * u * u * (u * (u * 6 - 15) + 10); }
    }
}

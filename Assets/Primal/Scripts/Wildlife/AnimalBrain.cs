using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>What an animal is doing. Sent over the network as a number: append only.</summary>
    public enum AnimalActivity : byte { Idle, Wander, Rest, Eat, Drink, Alert, Flee, Chase, Attack, LegBite }

    // Host-only decisions map to the original clip and snapshot activities.
    public enum Encounter { Calm, Aware, Stalk, Pursuit, Strike, Search, Retreat }

    public struct Threat
    {
        public int id;
        public bool seen, heard, crouching, predator, rushing;
        public Vector3 position;
        public float distance, speed;
    }

    // Shared asset. Keep per-animal timers and decisions on the brain it creates.
    public abstract class AnimalBehaviour : ScriptableObject
    {
        public abstract AnimalBrain CreateBrain(Animal self);
        public virtual bool ResolveAttack(AnimalField field, Animal self, PlayerMotor person, Animal prey) => false;
    }

    public class AnimalBrain
    {
        /// <summary>The origin moved (see <see cref="IOriginShift"/>): positions kept from earlier frames move with the world.</summary>
        public virtual void OriginMoved(Vector3 by) { Home += by; start += by; }

        protected readonly AnimalSpecies.BehaviourConfig config;
        public AnimalActivity Activity;
        public float Yaw, Timer;
        /// <summary>Walking to water before drinking.</summary>
        public bool Seeking { get; protected set; }
        public Vector3 Goal { get; protected set; }
        /// <summary>Supplied by the field: the nearest water edge within a range.</summary>
        public System.Func<Vector3, float, Vector3?> FindWater;

        public AnimalBrain(AnimalSpecies.BehaviourConfig behaviour) => config = behaviour;

        public bool Moving => Activity == AnimalActivity.Flee || Activity == AnimalActivity.Chase || Activity == AnimalActivity.Wander || Seeking;
        public bool Running => Activity == AnimalActivity.Flee || Activity == AnimalActivity.Chase;
        /// <summary>Raised once per attack, as the jaws close; whoever moves the animal clears it and applies the damage.</summary>
        public bool Bite;
        // the clips' timing: Attack 24 frames, LegBite 36 frames (jaws shut on 13, let go after 25), both at 24 fps
        float BiteAt => Activity == AnimalActivity.LegBite ? 13 / 24f : .5f;
        float AttackLength => Activity == AnimalActivity.LegBite ? 1.5f : 1;
        bool Attacking => Activity == AnimalActivity.Attack || Activity == AnimalActivity.LegBite;
        /// <summary>Throwing itself at a leg.</summary>
        public bool Lunging => Activity == AnimalActivity.LegBite && !bitten;
        /// <summary>The jaws are shut and holding on.</summary>
        public bool Clenched => Activity == AnimalActivity.LegBite && bitten && attackTime < 25 / 24f;
        float attackTime, cooldown;
        bool bitten;
        /// <summary>What to animate while not moving: on the way to water it is only walking.</summary>
        public AnimalActivity Shown => Seeking ? AnimalActivity.Wander : Activity;

        public float FleeDistance(Threat t) => t.crouching ? config.crouching : t.speed > 3.5f ? config.sprinting : t.speed > .2f ? config.walking : config.still;

        public Encounter Phase { get; private set; }
        public int Target { get; private set; }
        public Vector3 LastKnown { get; private set; }
        public float Aggression { get; private set; }
        public float Condition = 1;
        public Vector3 Home;
        public int Wing;
        float elapsed, unseen, exertion, recovery, provoked, stagger;
        Vector3 start;
        public bool Engaged => Target != 0;
        public bool CanHunt => config.aggroRadius > 0 && recovery <= 0 && Condition > config.retreatHealth;

        static float Bearing(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;

        public virtual void Think(Vector3 at, Threat t, float dt)
        {
            cooldown -= dt; recovery -= dt; provoked -= dt; stagger -= dt;
            Timer -= dt;
            if (Engaged)
            {
                elapsed += dt;
                if (Running) exertion += dt;
                if (!CanHunt || elapsed >= config.pursuitSeconds || exertion >= config.endurance ||
                    Vector3.Distance(at, start) >= config.leash ||
                    (t.id == Target && t.distance > config.giveUpRadius))
                {
                    Withdraw(at);
                    return;
                }
                if (Attacking && (attackTime += dt) < AttackLength)
                {
                    if (!bitten && attackTime >= BiteAt)
                    {
                        bitten = true;
                        Bite = t.id == Target && t.seen;
                    }
                    return;
                }
                if (t.id != Target || !t.seen)
                {
                    unseen += dt;
                    Aggression = Mathf.Max(0, Aggression - config.aggressionDecay * dt);
                    if (unseen >= config.memorySeconds || Aggression <= 0) { Withdraw(at); return; }
                    if (t.id == Target && t.heard) LastKnown = t.position;
                    Investigate(at, dt);
                    return;
                }
                Hunt(at, t);
                return;
            }
            if (Phase == Encounter.Retreat && Timer > 0)
            {
                if (t.predator && Vector3.Dot(Quaternion.Euler(0, Yaw, 0) * Vector3.forward, at - t.position) < 0)
                    Yaw = Bearing(at - t.position);
                return;
            }
            if (t.id != 0 && React(at, t, dt)) return;
            if (Phase == Encounter.Search && Timer > 0) { Investigate(at, dt); return; }
            Phase = Encounter.Calm;
            if (Activity == AnimalActivity.Alert) Begin(AnimalActivity.Idle, 1.5f);
            if (Timer <= 0)
            {
                if (Activity == AnimalActivity.Flee) Begin(AnimalActivity.Idle, Random.Range(1.5f, 5f));
                else Choose(at);
            }
            if (Seeking)
            {
                var to = Goal - at; to.y = 0;
                if (to.magnitude < .8f) { Seeking = false; Timer = Random.Range(config.drink.minimum, config.drink.maximum); }
                else { Yaw = Bearing(to); Timer = Mathf.Max(Timer, 1); }
            }
        }

        void Investigate(Vector3 at, float dt)
        {
            Phase = Encounter.Search;
            var to = LastKnown - at; to.y = 0;
            Activity = to.magnitude > .8f ? AnimalActivity.Wander : AnimalActivity.Alert;
            Yaw = Moving ? Bearing(to) : Yaw + dt * 85;
        }

        protected virtual bool React(Vector3 at, Threat t, float dt)
        {
            var nature = config.temperament;
            bool rush = t.rushing && t.distance < config.rushRange;
            bool timid = nature == AnimalSpecies.Temperament.Skittish;
            if (t.predator || (timid && t.distance < FleeDistance(t)) || (rush && !CanHunt))
            {
                Flee(at, t.position);
                return true;
            }
            if (CanHunt && t.seen && t.distance <= config.aggroRadius && WillAttack(t, rush))
            {
                Target = t.id; start = at; elapsed = exertion = 0;
                Hunt(at, t);
                return true;
            }
            if (recovery > 0 || (timid && t.distance >= FleeDistance(t) * config.alertRange)) return false;
            bool curious = nature == AnimalSpecies.Temperament.Curious;
            if (!curious && !timid && config.aggroRadius <= 0) return false;
            if (!t.seen && CanHunt)
            {
                InvestigateCall(t.position);
                Investigate(at, dt);
                return true;
            }
            Phase = Encounter.Aware;
            Begin(curious && t.seen && t.distance > 4 ? AnimalActivity.Wander : AnimalActivity.Alert, 1);
            Yaw = Bearing(t.position - at);
            return true;
        }

        protected virtual bool WillAttack(Threat t, bool rush)
        {
            switch (config.temperament)
            {
                case AnimalSpecies.Temperament.Defensive: return provoked > 0 || rush;
                case AnimalSpecies.Temperament.Territorial: return Vector3.Distance(Home, t.position) < config.aggroRadius;
                case AnimalSpecies.Temperament.Ambush: return t.distance <= config.aggroRadius * .45f;
                case AnimalSpecies.Temperament.Aggressive:
                case AnimalSpecies.Temperament.Opportunistic: return true;
                default: return false;
            }
        }

        void Hunt(Vector3 at, Threat t)
        {
            unseen = 0; LastKnown = t.position;
            bool stalking = config.temperament == AnimalSpecies.Temperament.Opportunistic &&
                elapsed < config.stalkSeconds && t.distance > 6 && provoked <= 0;
            Aggression = stalking ? Mathf.Clamp01(.5f + elapsed / config.stalkSeconds) : 1;
            var to = t.position - at; to.y = 0;
            float offset = Wing * config.flank * Mathf.Clamp01((t.distance - 3) / 6);
            Yaw = Bearing(to + Vector3.Cross(Vector3.up, to.normalized) * offset);
            Phase = stalking ? Encounter.Stalk : Encounter.Pursuit;
            if (stagger > 0) Begin(AnimalActivity.Alert, 1);
            else if (t.distance > config.biteReach) Begin(stalking ? AnimalActivity.Wander : AnimalActivity.Chase, 1);
            else if (cooldown > 0) Begin(AnimalActivity.Alert, 1);
            else
            {
                Phase = Encounter.Strike;
                Begin(ChooseAttack(t), 1);
                attackTime = 0; bitten = false; cooldown = config.biteCooldown;
            }
        }

        protected virtual AnimalActivity ChooseAttack(Threat target) =>
            Random.value < config.legBiteChance ? AnimalActivity.LegBite : AnimalActivity.Attack;

        void InvestigateCall(Vector3 where)
        {
            if (Engaged || !CanHunt) return;
            LastKnown = where; Phase = Encounter.Search;
            Begin(AnimalActivity.Alert, config.memorySeconds);
        }

        public void Hurt(Vector3 at, Vector3 from)
        {
            if (config.aggroRadius <= 0) { Timer = 0; Flee(at, from); return; }
            if (!CanHunt) { if (Phase != Encounter.Retreat) { LastKnown = from; Withdraw(at); } return; }
            provoked = config.memorySeconds;
            InvestigateCall(from);
        }

        void Withdraw(Vector3 at)
        {
            var awayFrom = LastKnown;
            ResetEncounter();
            recovery = config.recovery;
            Flee(at, awayFrom);
            Phase = Encounter.Retreat;
        }

        public void ResetEncounter()
        {
            Target = 0; Aggression = 0; Bite = false; LastKnown = default;
            Phase = Encounter.Calm;
            Begin(AnimalActivity.Idle, 1);
        }

        /// <summary>Drifts back toward the pack: wanders in the given direction.</summary>
        public void Regroup(float yaw)
        {
            if (Phase != Encounter.Calm || Activity != AnimalActivity.Idle && Activity != AnimalActivity.Wander || Seeking) return;
            Activity = AnimalActivity.Wander; Yaw = yaw; Timer = Mathf.Max(Timer, 1.5f);
        }

        /// <summary>A heavy blow interrupts an attack before it lands.</summary>
        public void Stagger() { stagger = .65f; if (Attacking) Begin(AnimalActivity.Alert, 1); Bite = false; }

        /// <summary>Bolt away from a point: a person seen too close, or whatever just hurt it.</summary>
        public void Flee(Vector3 at, Vector3 from)
        {
            if (Activity != AnimalActivity.Flee || Timer < 1)
            {
                var away = at - from;
                Yaw = Mathf.Atan2(away.x, away.z) * Mathf.Rad2Deg + Random.Range(-config.fleeScatter, config.fleeScatter);
                Timer = Random.Range(config.fleeMinimum, config.fleeMaximum);
            }
            Phase = Encounter.Retreat;
            Activity = AnimalActivity.Flee; Seeking = false;
        }

        protected virtual void Choose(Vector3 at)
        {
            var options = new[] { config.idle, config.wander, config.rest, config.eat, config.drink }; // in AnimalActivity order
            float total = 0; foreach (var o in options) total += o.weight;
            int pick = 0;
            for (float roll = Random.value * total; pick < options.Length - 1; pick++) if ((roll -= options[pick].weight) <= 0 && options[pick].weight > 0) break;
            var activity = total > 0 ? (AnimalActivity)pick : AnimalActivity.Idle;
            var chosen = options[(int)activity];
            Begin(activity, Random.Range(chosen.minimum, chosen.maximum));
            if (activity == AnimalActivity.Wander) Yaw += Random.Range(-config.wanderTurn, config.wanderTurn);
            if (activity != AnimalActivity.Drink) return;
            var water = FindWater?.Invoke(at, config.drinkSearch);
            if (water == null) Begin(AnimalActivity.Idle, 1.5f);
            else { Seeking = true; Goal = water.Value; Timer = config.drinkSearch; } // generous: walking time
        }

        protected void Begin(AnimalActivity activity, float seconds) { Activity = activity; Timer = seconds; Seeking = false; }
        /// <summary>Stands still and calm (held for the shears).</summary>
        public void Hold() { if (Phase != Encounter.Calm) ResetEncounter(); if (Activity != AnimalActivity.Idle || Seeking) Begin(AnimalActivity.Idle, 1); Timer = Mathf.Max(Timer, .5f); }
        /// <summary>Gives up on a goal it cannot reach.</summary>
        public void Blocked() { if (Seeking) Begin(AnimalActivity.Idle, 1.5f); }
    }
}

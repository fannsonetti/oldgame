using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>How well an animal can still move.</summary>
    public enum MobilityStage : byte { Healthy, Injured, Limping, Crippled, Downed }

    /// <summary>
    /// An animal's health pools and wounds, shaped by its species. Plain data and rules: no scene objects.
    /// Wounds follow the player's (<see cref="AnatomicalHealth"/>): blunt blows bruise, edges and points bleed,
    /// bleeding drains the torso. Fractures cap how well the animal moves.
    /// </summary>
    public sealed class AnimalAnatomy
    {
        [System.Serializable] public struct RegionState { public float health, bleed, bruising; public bool fractured; }
        /// <summary>The pools as they are, for saving, and back.</summary>
        public RegionState[] Save() => (RegionState[])state.Clone();
        public void Load(RegionState[] saved)
        {
            if (saved == null || saved.Length != state.Length) return;
            for (int i = 0; i < state.Length; i++)
            {
                var s = saved[i]; float max = config.regions[i].health;
                if (float.IsNaN(s.health + s.bleed + s.bruising)) continue;
                state[i] = new RegionState { health = Mathf.Clamp(s.health, 1, max), bleed = Mathf.Max(0, s.bleed), bruising = Mathf.Max(0, s.bruising), fractured = s.fractured };
            }
        }

        readonly AnimalSpecies.AnatomyConfig config;
        readonly AnimalSpecies.MovementConfig movement;
        readonly RegionState[] state;
        float rested;
        public bool Dead { get; private set; }
        public int Count => state.Length;
        public RegionState this[int region] => state[region];
        public AnimalSpecies.Region Region(int region) => config.regions[region];
        public float Normalized(int region) => Mathf.Clamp01(state[region].health / config.regions[region].health);

        public AnimalAnatomy(AnimalSpecies species) : this(species.anatomy, species.movement) { }
        public AnimalAnatomy(AnimalSpecies.AnatomyConfig anatomy, AnimalSpecies.MovementConfig moving)
        {
            config = anatomy; movement = moving; state = new RegionState[config.regions.Length];
            for (int i = 0; i < state.Length; i++) state[i].health = config.regions[i].health;
        }

        /// <summary>The first pool of this kind, else the torso, else the first pool.</summary>
        public int Find(AnimalRegionKind kind)
        {
            int torso = 0;
            for (int i = 0; i < state.Length; i++)
            {
                if (config.regions[i].kind == kind) return i;
                if (config.regions[i].kind == AnimalRegionKind.Torso) torso = i;
            }
            return torso;
        }

        /// <summary>One blow. Returns the health it took.</summary>
        public float Damage(int region, float amount, BlowKind kind)
        {
            if (Dead || region < 0 || region >= state.Length || float.IsNaN(amount) || float.IsInfinity(amount) || amount <= 0) return 0;
            var pool = config.regions[region];
            bool blunt = kind == BlowKind.Blunt;
            amount *= (blunt ? config.blunt : kind == BlowKind.Stab ? config.pierce : config.cut) / pool.resistance;
            ref var s = ref state[region];
            if (config.wounds)
            {
                if (blunt) s.bruising = Mathf.Clamp01(s.bruising + amount / 100);
                else s.bleed = Mathf.Max(s.bleed, kind == BlowKind.Stab ? config.stabBleed : config.cutBleed);
                if (blunt && pool.fractureDamage > 0 && amount >= pool.fractureDamage) s.fractured = true;
            }
            float lost = Mathf.Min(s.health, amount);
            s.health -= lost; rested = 0;
            if (s.health <= 0 && pool.vital) Dead = true;
            return lost;
        }

        public void Kill()
        {
            for (int i = 0; i < state.Length; i++) if (config.regions[i].vital) state[i].health = 0;
            Dead = true;
        }

        public override string ToString()
        {
            var parts = new string[state.Length];
            for (int i = 0; i < state.Length; i++) parts[i] = $"{config.regions[i].name.ToLowerInvariant()} {Normalized(i) * 100:0}{(state[i].bleed > 0 ? "(bleeding)" : "")}{(state[i].fractured ? "(broken)" : "")}";
            return string.Join(" ", parts) + $"  {(Dead ? "dead" : Stage.ToString().ToLowerInvariant())}";
        }

        public float Bleeding { get { float total = 0; foreach (var s in state) total += s.bleed; return total; } }

        /// <summary>Bleeding, clotting, and slow recovery of anything not emptied or broken.</summary>
        public void Tick(float dt)
        {
            if (Dead || !(dt > 0)) return;
            float loss = Bleeding;
            if (loss > 0)
            {
                int torso = Find(AnimalRegionKind.Torso);
                state[torso].health = Mathf.Max(0, state[torso].health - loss * config.bleedDrain * dt);
                if (state[torso].health <= 0 && config.regions[torso].vital) { Dead = true; return; }
                for (int i = 0; i < state.Length; i++) state[i].bleed = Mathf.MoveTowards(state[i].bleed, 0, config.clotRate * dt);
                rested = 0; return;
            }
            if ((rested += dt) < config.restTime) return;
            for (int i = 0; i < state.Length; i++)
            {
                state[i].bruising = Mathf.MoveTowards(state[i].bruising, 0, config.recoveryRate * .01f * dt);
                // a destroyed leg stays destroyed
                if (state[i].health > 0) state[i].health = Mathf.Min(config.regions[i].health, state[i].health + config.recoveryRate * dt);
            }
        }

        /// <summary>
        /// 1 sound .. 0 unable to stand. A shared Mobility pool and individual Limb pools both count; with limbs, too
        /// few working ones drops it to 0. Without either (small animals) it is always 1.
        /// </summary>
        public float Mobility
        {
            get
            {
                float shared = 1, limbs = 0; int count = 0, working = 0;
                for (int i = 0; i < state.Length; i++)
                {
                    var kind = config.regions[i].kind;
                    if (kind != AnimalRegionKind.Mobility && kind != AnimalRegionKind.Limb) continue;
                    float m = Normalized(i);
                    if (state[i].fractured) m = Mathf.Min(m, config.fracturedMobility);
                    if (m > 0) m = Mathf.Max(.01f, m - state[i].bruising * config.bruisedMobilityLoss); // bruises alone never drop it
                    if (kind == AnimalRegionKind.Mobility) shared = Mathf.Min(shared, m);
                    else { count++; limbs += m; if (m > 0) working++; }
                }
                if (count == 0) return shared;
                return working < Mathf.Min(count, config.minimumSupportingLimbs) ? 0 : Mathf.Min(shared, limbs / count);
            }
        }

        public MobilityStage Stage
        {
            get
            {
                float m = Mobility;
                return m <= 0 ? MobilityStage.Downed : m < movement.crippledBelow ? MobilityStage.Crippled : m < movement.canRunAbove ? MobilityStage.Limping
                    : m < movement.injuredBelow ? MobilityStage.Injured : MobilityStage.Healthy;
            }
        }

        public bool CanRun => Mobility >= movement.canRunAbove;

        /// <summary>Metres per second available for a walk or a run.</summary>
        public float Speed(bool run)
        {
            var stage = Stage;
            if (Dead || stage == MobilityStage.Downed) return 0;
            if (stage == MobilityStage.Crippled) return movement.crawlSpeed;
            float m = Mobility, healthy = Mathf.InverseLerp(0, movement.injuredBelow, m);
            return (run && CanRun ? movement.runSpeed : movement.walkSpeed) * Mathf.Lerp(movement.injuredSpeedFloor, 1, healthy);
        }

        /// <summary>Animation blend: 0 healthy gait, 1 injured gait, 2 crawling.</summary>
        public float InjuryBlend => Stage == MobilityStage.Crippled || Stage == MobilityStage.Downed ? 2
            : Mathf.InverseLerp(movement.injuredBelow, movement.canRunAbove, Mobility);
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    public enum BodyPart { Head, Torso, LeftArm, RightArm, LeftLeg, RightLeg }
    public enum LocomotionMode { Standing, Hopping, Crawling, Immobilized, Dead }

    public sealed class AnatomicalHealth : MonoBehaviour
    {
        [Serializable] public class Region { [Min(1)] public float maximum = 100; [HideInInspector] public float current = 100; }
        public Region head = new Region(), torso = new Region(), leftArm = new Region(), rightArm = new Region(), leftLeg = new Region(), rightLeg = new Region();
        [Range(0, .5f)] public float criticalThreshold = .15f;
        [Range(0, 1)] public float injuredTorsoCapacity = .4f, injuredLegSpeed = .35f, injuredArmEffectiveness = .25f;
        [Tooltip("Set by the session authority; clients must submit damage requests to the host.")]
        public bool hasStateAuthority = true;
        /// <summary>Creative mode: cannot be hurt, spends nothing, and its blows kill.</summary>
        [NonSerialized] public bool creative;
        [Header("Injury and recovery")]
        [Min(0)] public float minorRecoveryRate = .6f, recoveryRestTime = 12, exertionDissipation = .6f;
        [Min(.1f)] public float exertionThreshold = 10;
        [Min(0)] public float aggravationDamage = 2, maximumActionDelay = 1f;
        [Range(0, 1)] public float minimumHopSupport = .3f;
        [Range(.1f,1)] public float headImpairmentStart = .55f;
        [Range(1,4)] public float headSeverityExponent = 2, torsoSeverityExponent = 1.5f;
        [Min(1)] public float maximumStaminaCostMultiplier = 3.5f;
        [Range(0,1)] public float minimumStaminaRecovery = .12f;
        readonly float[] exertion = new float[6], restTime = new float[6];
        [Header("Wounds")]
        [Range(0,1)] public float stabBleed = .5f, cutBleed = .35f, severBleed = 1;
        public const int MaximumStabs = 12;
        readonly float[] bleed = new float[6], stain = new float[6], bruising = new float[6];
        public float Bruising(BodyPart part) => bruising[(int)part];
        public void ApplyImpactDamage(BodyPart part, float amount)
        {
            if (!CanWound(part, amount)) return;
            bruising[(int)part] = Mathf.Clamp01(bruising[(int)part] + amount * damageScale / 100);
            // only a heavy blow or a long fall breaks bone: fists never do, a club takes several, a maul one
            if (part != BodyPart.Head) Break(part, (amount * damageScale - fractureDamage) / fractureSpan);
            ApplyDamage(part, amount);
        }

        // ---------- lasting injuries: open wounds, broken bone, dirt and infection ----------
        [Header("Lasting injuries")]
        [Tooltip("Seconds a full-depth open wound takes to close in good health, once it has stopped bleeding.")]
        [Min(1)] public float woundRecovery = 1800;
        [Tooltip("Seconds a fully broken bone takes to knit in good health, resting it.")]
        [Min(1)] public float fractureRecovery = 3600;
        [Tooltip("Blunt damage one blow must pass to start breaking bone, and how much more breaks it fully.")]
        [Min(0)] public float fractureDamage = 28, fractureSpan = 35;
        [Tooltip("Dirt a bare open wound gathers per second; a clean bandage keeps most out, a filthy one lets more in.")]
        [Min(0)] public float contaminationRate = 1f / 1200;
        [Tooltip("Infection per second when a wound is fully contaminated; it starts above 40% contamination.")]
        [Min(0)] public float infectionRate = 1f / 900;
        [Tooltip("Infection the body throws off per second once the wound is kept clean (below 25%).")]
        [Min(0)] public float infectionRecovery = 1f / 2400;
        public const float Crushing = .7f, InfectionStart = .4f, InfectionClean = .25f;
        /// <summary>How well the body mends right now, from food, water, warmth and sleep (PlayerSurvival sets it each frame). 1 = well kept.</summary>
        [NonSerialized] public float recovery = 1;
        /// <summary>World difficulty: scales how fast lasting injuries mend.</summary>
        [NonSerialized] public float healingScale = 1;
        readonly float[] wound = new float[6], fracture = new float[6], contamination = new float[6], infection = new float[6];
        /// <summary>0..1 depth of the open wound: under .5 a cut, above a deep wound. Closes once it stops bleeding.</summary>
        public float Wound(BodyPart part) => wound[(int)part];
        /// <summary>0..1 broken bone; <see cref="Crushing"/> and above is a crushed limb.</summary>
        public float Fracture(BodyPart part) => fracture[(int)part];
        public bool Crushed(BodyPart part) => fracture[(int)part] >= Crushing;
        public float Contamination(BodyPart part) => contamination[(int)part];
        public float Infection(BodyPart part) => infection[(int)part];
        public float WorstInfection { get { float m = 0; foreach (var v in infection) m = Mathf.Max(m, v); return m; } }
        /// <summary>0..1: an infection past half way runs a fever.</summary>
        public float Fever => Mathf.Clamp01((WorstInfection - .5f) / .4f);
        /// <summary>Share of a part's use its lasting injuries take away, on top of lost health.</summary>
        public float Impairment(BodyPart part)
        {
            int i = (int)part;
            return Mathf.Min(.9f, Mathf.Max(bruising[i] * .2f, wound[i] * .35f, fracture[i] * (fracture[i] >= Crushing ? 1 : .8f) * (1 - SplintSupport(part))) + infection[i] * .15f);
        }

        // ---------- blood: lost by bleeding, made again on food, water and rest ----------
        [Header("Blood")]
        [Tooltip("Blood lost per second by one full-strength bleed (1 = all of it).")]
        [Min(0)] public float bloodLossRate = .0015f;
        [Tooltip("Blood made again per second in good health while nothing bleeds; food, water, warmth and sleep scale it (recovery).")]
        [Min(0)] public float bloodRecovery = 1f / 1800;
        [Tooltip("Weakness starts below the first, blurred sight below the second; the survivor faints below the third, comes round above the fourth and bleeds to death at the last.")]
        [Range(0, 1)] public float bloodWeakness = .85f, bloodVision = .72f, bloodFaint = .5f, bloodWake = .56f, bloodDeath = .3f;
        float blood = 1; bool unconscious;
        /// <summary>0..1 of the body's blood still in it.</summary>
        public float BloodLevel => blood;
        /// <summary>Out cold from blood loss: still here, still bleeding, treatable by others, and up again once the blood comes back.</summary>
        public bool Unconscious => (unconscious || poisoned) && !IsDead;

        // ---------- berry poison: dizzies, then drops the survivor until it wears off ----------
        float toxin; bool poisoned;
        public const float DizzyToxin = .3f, FaintToxin = .9f, WakeToxin = .5f, ToxinSeconds = 240;
        public float Toxin => toxin;
        /// <summary>0..1: how much the head swims; 1 when poisoned senseless.</summary>
        public float Dizziness => poisoned ? 1 : Mathf.Clamp01((Toxin - DizzyToxin) / (FaintToxin - DizzyToxin));
        public void Poison(float amount)
        {
            if (!hasStateAuthority || IsDead || creative || !(amount > 0)) return;
            toxin = Mathf.Min(1, toxin + amount);
            if (toxin >= FaintToxin) poisoned = true;
            StateChanged?.Invoke();
        }
        /// <summary>0..1: how much the blood loss weakens the body, from <see cref="bloodWeakness"/> down to fainting.</summary>
        public float Shock => Mathf.Clamp01((bloodWeakness - blood) / Mathf.Max(.01f, bloodWeakness - bloodFaint));
        /// <summary>0..1: blurred, fading sight, from a blow to the head or from blood loss.</summary>
        public float VisionImpairment => Mathf.Max(HeadImpairment, Mathf.Pow(Mathf.Clamp01((bloodVision - blood) / Mathf.Max(.01f, bloodVision - bloodFaint)), 1.5f), unconscious ? 1 : 0);
        /// <summary>Restores blood outright (console and full heals).</summary>
        public void Transfuse() { if (hasStateAuthority && !IsDead) { blood = 1; unconscious = false; StateChanged?.Invoke(); } }
        /// <summary>Sets the blood level (console and checks).</summary>
        public void SetBlood(float level) { if (hasStateAuthority && !IsDead && Finite(level)) { blood = Mathf.Clamp01(level); StateChanged?.Invoke(); } }

        // ---------- treatment: bandage kinds, splints, medicine ----------
        int splinted;
        readonly byte[] bandageKind = new byte[6], medicineKind = new byte[6]; readonly float[] medicine = new float[6];
        public bool Splinted(BodyPart part) => (splinted & 1 << (int)part) != 0;
        float SplintSupport(BodyPart part) { if (!Splinted(part)) return 0; var t = MedicalCare.Of(ItemId.Splint); float s = t != null ? t.support : .5f; return Crushed(part) ? s * .5f : s; }
        /// <summary>The bandage on a part (Bandage when none was recorded).</summary>
        public ItemId BandageItem(BodyPart part) => bandageKind[(int)part] != 0 ? (ItemId)bandageKind[(int)part] : ItemId.Bandage;
        /// <summary>0..1 strength left of the medicine dressing a part.</summary>
        public float Medicine(BodyPart part) => medicine[(int)part];
        public ItemId MedicineItem(BodyPart part) => (ItemId)medicineKind[(int)part];
        MedicalCare.Treatment BandageOf(int i) => MedicalCare.Of(bandageKind[i] != 0 ? (ItemId)bandageKind[i] : ItemId.Bandage);

        /// <summary>Applies a treatment item to a part on the body's own machine. False (nothing used) when it would do nothing.</summary>
        public bool Treat(BodyPart part, ItemId item)
        {
            if (!hasStateAuthority || MedicalCare.Refusal(this, part, item) != null) return false;
            var t = MedicalCare.Of(item); int i = (int)part;
            switch (t.Kind)
            {
                case TreatmentKind.Bandage: Bandage(part, item); return Bandaged(part);
                case TreatmentKind.Splint: splinted |= 1 << i; restTime[i] = 0; break;
                default: medicine[i] = 1; medicineKind[i] = (byte)item; break;
            }
            WoundVersion++; StateChanged?.Invoke(); return true;
        }
        public bool CanRemoveSplint(BodyPart part) => hasStateAuthority && !IsDead && Splinted(part);
        /// <summary>Unties a splint; it is spent.</summary>
        public void RemoveSplint(BodyPart part)
        {
            if (!CanRemoveSplint(part)) return;
            splinted &= ~(1 << (int)part); WoundVersion++; StateChanged?.Invoke();
        }
        float Function(BodyPart part) => GetNormalized(part) * (1 - Impairment(part));
        void Break(BodyPart part, float amount)
        {
            if (amount <= 0 || !Finite(amount)) return;
            int i = (int)part; fracture[i] = Mathf.Clamp01(fracture[i] + amount); restTime[i] = 0;
        }
        /// <summary>Rinses a bare wound by <paramref name="amount"/>: water of <paramref name="quality"/> 1 (running) washes it clean,
        /// still water only down to the dirt it carries itself, and dirties a cleaner wound up to that. Never touches the infection.</summary>
        public void Wash(BodyPart part, float quality, float amount)
        {
            int i = (int)part;
            if (!hasStateAuthority || IsDead || wound[i] <= 0 || Bandaged(part) || !Finite(quality) || !Finite(amount) || amount <= 0) return;
            float carried = (1 - Mathf.Clamp01(quality)) * .6f, before = contamination[i];
            contamination[i] = Mathf.MoveTowards(before, carried, before > carried ? amount : amount * .1f);
            if (Mathf.Abs(contamination[i] - before) > .002f) StateChanged?.Invoke();
        }
        public bool CanWash(BodyPart part) => hasStateAuthority && !IsDead && wound[(int)part] > 0 && !Bandaged(part);
        /// <summary>Seconds until the part's lasting injuries have mended at the current rate; infinity while it cannot.</summary>
        public float RecoveryEstimate(BodyPart part)
        {
            int i = (int)part; float rate = recovery * healingScale * (1 - .8f * infection[i]);
            if (Severed(part) || rate <= 0 || bleed[i] > 0 && wound[i] > 0) return float.PositiveInfinity;
            var s = Splinted(part) ? MedicalCare.Of(ItemId.Splint) : null;
            return Mathf.Max(wound[i] * woundRecovery, fracture[i] * fractureRecovery / (s != null ? Mathf.Max(.01f, s.knit) : 1)) / rate;
        }
        /// <summary>Heals a part's lasting injuries outright (console and full heals).</summary>
        public void Mend(BodyPart part)
        {
            if (!hasStateAuthority) return;
            int i = (int)part; wound[i] = fracture[i] = contamination[i] = infection[i] = bruising[i] = medicine[i] = 0; medicineKind[i] = 0;
            if (Splinted(part)) { splinted &= ~(1 << i); WoundVersion++; }
            StateChanged?.Invoke();
        }
        /// <summary>Breaks a part's bone (console and checks); 1 crushes it.</summary>
        public void BreakBone(BodyPart part, float amount) { if (CanWound(part, 1)) { Break(part, amount); StateChanged?.Invoke(); } }
        /// <summary>Sets a part's infection (console and checks).</summary>
        public void Infect(BodyPart part, float amount) { if (CanWound(part, 1) && Finite(amount)) { infection[(int)part] = Mathf.Clamp01(amount); StateChanged?.Invoke(); } }
        // Systemic damage is atomic: even a fatal tick reaches all six regions.
        public void ApplySystemicDamage(float amount)
        {
            if (!hasStateAuthority || creative || IsDead || !Finite(amount) || amount <= 0) return;
            for (int i = 0; i < 6; i++)
            {
                var region = GetRegion((BodyPart)i);
                float lost = Mathf.Min(region.current, amount * damageScale);
                region.current -= lost; restTime[i] = 0;
                if (lost > 0) Damaged?.Invoke((BodyPart)i, lost);
            }
            StateChanged?.Invoke();
        }
        readonly List<ushort> stabs = new List<ushort>();
        [Serializable] public struct ContactMark { public ushort triangle; public Vector3 barycentric; public byte kind, strength; }
        public const int MaximumMarks = 24;
        readonly List<ContactMark> marks = new List<ContactMark>();
        public IReadOnlyList<ContactMark> Marks => marks;
        public void RecordContact(int triangle, Vector3 barycentric, byte kind, float damage)
        {
            if (!hasStateAuthority || triangle < 0 || triangle > ushort.MaxValue) return;
            if (marks.Count == MaximumMarks) marks.RemoveAt(0);
            marks.Add(new ContactMark { triangle = (ushort)triangle, barycentric = barycentric, kind = kind, strength = (byte)Mathf.Clamp(damage * 3, 25, 255) });
            WoundVersion++; StateChanged?.Invoke();
        }
        int severed;
        /// <summary>Stab holes as triangle indices of the intact body mesh.</summary>
        public IReadOnlyList<ushort> Stabs => stabs;
        /// <summary>Changes whenever a limb comes off, a hole appears, or wounds are reset.</summary>
        public int WoundVersion { get; private set; }
        public static bool IsLimb(BodyPart part) => part >= BodyPart.LeftArm;
        public bool Severed(BodyPart part) => (severed & 1 << (int)part) != 0;
        /// <summary>Bleeding that is costing blood now: a bandage leaks more the wetter it gets, and holds nothing once soaked through.</summary>
        public float Bleeding(BodyPart part) { int i = (int)part; return (Bandaged(part) ? bleed[i] * bandageBlood[i] * bandageBlood[i] : bleed[i]) * (embedded[i] > 0 ? EmbeddedBleed : 1); }
        /// <summary>How hard the wound itself bleeds, bandaged or not.</summary>
        public float WoundBleeding(BodyPart part) => bleed[(int)part];
        [Header("Bandages")]
        [Tooltip("Wound bleeding that clots away per second under a bandage.")]
        [Min(0)] public float clotRate = .01f;
        [Tooltip("Bandage soaking per second per unit of wound bleeding; the wetter it is the more it leaks; a soaked one stops holding the wound.")]
        [Min(0)] public float soakRate = .02f;
        [Tooltip("Dirt a bandage gathers per second, bleeding or not.")]
        [Min(0)] public float dirtRate = 1f / 900;
        int bandaged;
        readonly float[] bandageBlood = new float[6], bandageDirt = new float[6];
        public bool Bandaged(BodyPart part) => (bandaged & 1 << (int)part) != 0;
        public bool AnyBandaged => bandaged != 0;
        public bool Soaked(BodyPart part) => Bandaged(part) && bandageBlood[(int)part] >= 1;
        public float BandageBlood(BodyPart part) => bandageBlood[(int)part];
        public float BandageDirt(BodyPart part) => bandageDirt[(int)part];
        /// <summary>How bloodied a part's skin is; a bandage covers it unchanged, and it shows again when the bandage comes off.</summary>
        public float Blood(BodyPart part) => stain[(int)part];
        /// <summary>World difficulty: scales all incoming damage.</summary>
        [NonSerialized] public float damageScale = 1;
        public event Action StateChanged;
        public event Action<BodyPart, float> Damaged;
        public bool IsDead => GetHealth(BodyPart.Head) <= 0 || GetHealth(BodyPart.Torso) <= 0;
        public bool IsIncapacitated => IsDead || Mode == LocomotionMode.Immobilized;
        // ---------- mushroom effects: MushroomEffects sets these every frame (the owner's, and dozing on remote bodies too) ----------
        /// <summary>Asleep on the spot from a Sleepy mushroom, or set rigid by Stonebody: down like the unconscious until it passes.</summary>
        [NonSerialized] public bool dozing;
        /// <summary>Medicinal mushroom strength now: styptic clots bleeding, antiseptic fights infection, restorative speeds mending.</summary>
        [NonSerialized] public float styptic, antiseptic, restorative;
        /// <summary>Walking speed from changed bodies (tiny, giant, stiffening).</summary>
        [NonSerialized] public float effectSpeed = 1;
        public LocomotionMode Mode
        {
            get
            {
                if (IsDead) return LocomotionMode.Dead;
                if (unconscious || poisoned || dozing) return LocomotionMode.Immobilized;
                float l = GetNormalized(BodyPart.LeftLeg), r = GetNormalized(BodyPart.RightLeg);
                if (l > 0 && r > 0) return LocomotionMode.Standing;
                if (Mathf.Max(l,r) >= minimumHopSupport+(1-PhysicalEffectiveness)*.1f) return LocomotionMode.Hopping;
                return Functional(BodyPart.LeftArm) || Functional(BodyPart.RightArm) ? LocomotionMode.Crawling : LocomotionMode.Immobilized;
            }
        }
        public bool Functional(BodyPart part) => GetHealth(part) > 0;
        public float Severity(BodyPart part) => 1 - GetNormalized(part);
        public float HeadImpairment => Mathf.Pow(Mathf.Clamp01((headImpairmentStart - GetNormalized(BodyPart.Head)) / Mathf.Max(.01f,headImpairmentStart)), headSeverityExponent);
        // square root so lag is felt at moderate damage, well before the blur's steeper curve gets strong
        public float ActionDelay => maximumActionDelay * Mathf.Sqrt(HeadImpairment);
        public float StaminaCostMultiplier => 1 + (maximumStaminaCostMultiplier-1) * Mathf.Pow(Severity(BodyPart.Torso), torsoSeverityExponent);
        // blood loss weakens everything: breath, legs and grip
        public float StaminaRecoveryMultiplier => Mathf.Lerp(1, minimumStaminaRecovery, Severity(BodyPart.Torso)) * (1 - .6f * Shock);
        public bool CanSprint => Mode == LocomotionMode.Standing && Mathf.Min(Function(BodyPart.LeftLeg),Function(BodyPart.RightLeg)) > .25f && Mathf.Max(fracture[4],fracture[5]) < .35f && Shock < .6f; // no running on a broken leg, or bled weak
        public float StaminaCapacity => Mathf.Lerp(injuredTorsoCapacity, 1, Function(BodyPart.Torso)) * (Pierced(Zone.Lung) ? .6f : 1) * (1 - .55f * Shock); // a punctured lung cannot fill
        public float MovementMultiplier => (Mode == LocomotionMode.Dead || Mode == LocomotionMode.Immobilized ? 0 : Mode == LocomotionMode.Crawling ? .10f * PhysicalEffectiveness : Mode == LocomotionMode.Hopping ? .28f * Mathf.Max(GetNormalized(BodyPart.LeftLeg),GetNormalized(BodyPart.RightLeg)) * Mathf.Lerp(.65f,1,PhysicalEffectiveness) : Mathf.Lerp(injuredLegSpeed, 1, Mathf.Min(Function(BodyPart.LeftLeg), Function(BodyPart.RightLeg)))) * (1 - .35f * Shock) * Mathf.Clamp(effectSpeed, 0, 2);
        public float ArmEffectiveness(BodyPart part) => Functional(part) ? Mathf.Lerp(injuredArmEffectiveness,1,Function(part)) * (1 - .3f * Shock) : 0;
        public float PhysicalEffectiveness => (ArmEffectiveness(BodyPart.LeftArm) + ArmEffectiveness(BodyPart.RightArm)) * .5f;
        public Region GetRegion(BodyPart part)
        {
            switch (part) { case BodyPart.Head: return head; case BodyPart.Torso: return torso; case BodyPart.LeftArm: return leftArm; case BodyPart.RightArm: return rightArm; case BodyPart.LeftLeg: return leftLeg; case BodyPart.RightLeg: return rightLeg; default: throw new ArgumentOutOfRangeException(nameof(part)); }
        }
        void Awake() => ResetHealth();
        public float GetHealth(BodyPart part) => GetRegion(part).current;
        public float GetNormalized(BodyPart part) { var r = GetRegion(part); return Mathf.Clamp01(r.current / Mathf.Max(1, r.maximum)); }
        public bool IsCritical(BodyPart part) => GetNormalized(part) <= criticalThreshold;
        public void ApplyDamage(BodyPart part, float amount)
        {
            if (!hasStateAuthority || creative || float.IsNaN(amount) || float.IsInfinity(amount) || amount <= 0 || IsDead) return;
            var r = GetRegion(part); float applied = Mathf.Min(amount * damageScale, r.current); r.current -= applied; restTime[(int)part] = 0; Damaged?.Invoke(part, applied); StateChanged?.Invoke();
        }
        // ---------- wounds: the entry points weapon hits will call ----------
        /// <summary>A stab through triangle <paramref name="triangle"/> of the intact body mesh (see
        /// CharacterPresentation.StabAt). The torso only bleeds; head and limbs are hurt but never finished by the hole
        /// itself: what the point reaches underneath decides that (<see cref="Vital"/>).</summary>
        public void Stab(BodyPart part, int triangle, float damage = 25)
        {
            if (!CanWound(part, damage)) return;
            if (triangle >= 0 && triangle <= ushort.MaxValue && stabs.Count < MaximumStabs && !stabs.Contains((ushort)triangle)) { stabs.Add((ushort)triangle); WoundVersion++; }
            Open(part, stabBleed);
            if (part != BodyPart.Torso) HurtLimb(part, damage);
            else StateChanged?.Invoke();
        }

        // ---------- what lies under the skin ----------
        int organs;
        /// <summary>Vital structures a point or edge has reached, until the body has healed whole.</summary>
        public bool Pierced(Zone zone) => (organs & 1 << (int)zone) != 0;
        /// <summary>A point or edge <paramref name="depth"/> metres into <paramref name="zone"/>: what it reaches there decides the wound.</summary>
        public void Vital(BodyPart part, Zone zone, float depth, float damage)
        {
            if (!CanWound(part, damage) || !Finite(depth) || depth < Anatomy.VitalDepth(zone)) return;
            organs |= 1 << (int)zone;
            switch (zone)
            {
                case Zone.Cranium: case Zone.Heart: Kill(part); return;
                case Zone.Face: if (depth >= Anatomy.FaceToBrain) { Kill(part); return; } HurtLimb(part, damage * .5f); break; // a broken jaw, not death
                case Zone.Throat: case Zone.Thigh: Open(part, 1); break;
                case Zone.UpperArm: Open(part, .8f); break;
                case Zone.Liver: Open(part, .9f); ApplyDamage(part, damage * .3f); break;
                case Zone.Lung: Open(part, .6f); ApplyDamage(part, damage * .25f); break;
                case Zone.Gut: Open(part, .45f); ApplyDamage(part, damage * .1f); break;
                case Zone.Pelvis: Open(part, .5f); ApplyDamage(part, damage * .2f); break;
                case Zone.Spine: ApplyDamage(part, damage * .5f); ApplyDamage(BodyPart.LeftLeg, 1000); ApplyDamage(BodyPart.RightLeg, 1000); break; // the legs give out
                default: HurtLimb(part, damage * .5f); Break(part, .5f); break; // forearm and shin bones
            }
            StateChanged?.Invoke();
        }
        void Kill(BodyPart part) { var r = GetRegion(part); float lost = r.current; r.current = 0; restTime[(int)part] = 0; if (lost > 0) Damaged?.Invoke(part, lost); StateChanged?.Invoke(); }

        // ---------- arrows left in the body ----------
        public const int MaximumEmbedded = 3;
        /// <summary>Share of a wound's bleeding that gets past an arrow still plugging it.</summary>
        public const float EmbeddedBleed = .25f;
        [Tooltip("Exertion of a part with an arrow in it that tears the wound a little further.")]
        [Min(.1f)] public float embeddedStrain = 6;
        readonly byte[] embedded = new byte[6], lodged = new byte[6]; readonly float[] strain = new float[6]; // lodged: the thrown weapon left in a part, 0 when it is only arrows
        public int Embedded(BodyPart part) => embedded[(int)part];
        /// <summary>What a drawn-out missile in the part is: a thrown weapon if one is in there, else an arrow.</summary>
        public ItemId LodgedItem(BodyPart part) => lodged[(int)part] != 0 ? (ItemId)lodged[(int)part] : ItemId.Arrow;
        public void Embed(BodyPart part, ItemId item = ItemId.Arrow)
        {
            if (!hasStateAuthority || IsDead || Severed(part) || embedded[(int)part] >= MaximumEmbedded) return;
            embedded[(int)part]++; if (item != ItemId.Arrow) lodged[(int)part] = (byte)item; StateChanged?.Invoke();
        }
        /// <summary>Movement or a blow working the shaft about: more damage, and the wound behind it opens.</summary>
        public void Aggravate(BodyPart part, float amount = 1)
        {
            if (embedded[(int)part] == 0 || !CanWound(part, amount)) return;
            int i = (int)part; bleed[i] = Mathf.Min(1, bleed[i] + .05f * amount); wound[i] = Mathf.Min(1, Mathf.Max(wound[i], bleed[i]));
            if (part == BodyPart.Torso) ApplyDamage(part, aggravationDamage * amount); else HurtLimb(part, aggravationDamage * amount);
        }
        public bool CanExtract(BodyPart part) => hasStateAuthority && !IsDead && embedded[(int)part] > 0;
        /// <summary>Draws one arrow out: the wound it was plugging bleeds freely again and the head tears on the way.</summary>
        public ItemId Extract(BodyPart part)
        {
            if (!CanExtract(part)) return ItemId.None;
            int i = (int)part; var item = LodgedItem(part); lodged[i] = 0; embedded[i]--; Open(part, stabBleed); // a thrown weapon comes out first
            if (part == BodyPart.Torso) ApplyDamage(part, 3); else HurtLimb(part, 3);
            StateChanged?.Invoke();
            return item;
        }
        /// <summary>A slash: bleeds. A limb is hurt but never disabled by it.</summary>
        public void Cut(BodyPart part, float damage = 15)
        {
            if (!CanWound(part, damage)) return;
            Open(part, cutBleed);
            if (IsLimb(part)) HurtLimb(part, damage); else ApplyDamage(part, damage);
            StateChanged?.Invoke();
        }
        /// <summary>Cuts an arm or leg off.</summary>
        public void Sever(BodyPart part)
        {
            if (!IsLimb(part) || !CanWound(part, 1)) return;
            severed |= 1 << (int)part; WoundVersion++; Open(part, severBleed);
            var r = GetRegion(part); float lost = r.current; r.current = 0; restTime[(int)part] = 0;
            if (lost > 0) Damaged?.Invoke(part, lost);
            StateChanged?.Invoke();
        }
        public bool CanBandage(BodyPart part) => hasStateAuthority && !IsDead && bleed[(int)part] > 0 && !Bandaged(part);
        public void Bandage(BodyPart part, ItemId item = ItemId.Bandage)
        {
            if (!CanBandage(part)) return;
            int i = (int)part; bandaged |= 1 << i; bandageBlood[i] = bandageDirt[i] = 0; bandageKind[i] = MedicalCare.IsKind(item, TreatmentKind.Bandage) ? (byte)item : (byte)ItemId.Bandage;
            WoundVersion++; StateChanged?.Invoke();
        }
        public bool CanRemoveBandage(BodyPart part) => hasStateAuthority && !IsDead && Bandaged(part);
        /// <summary>Takes the old bandage off and throws it away, baring the wound; one still open bleeds again.</summary>
        public void RemoveBandage(BodyPart part)
        {
            if (!CanRemoveBandage(part)) return;
            int i = (int)part; bandaged &= ~(1 << i); bandageBlood[i] = bandageDirt[i] = 0; bandageKind[i] = 0;
            WoundVersion++; StateChanged?.Invoke();
        }
        bool CanWound(BodyPart part, float damage) => hasStateAuthority && !creative && !IsDead && !Severed(part) && Finite(damage) && damage > 0;
        void Open(BodyPart part, float strength)
        {
            int i = (int)part; bleed[i] = Mathf.Max(bleed[i], strength); stain[i] = Mathf.Max(stain[i], Mathf.Clamp01(.45f + strength * .55f));
            wound[i] = Mathf.Min(1, Mathf.Max(strength, wound[i] + strength * .5f)); // a second cut in the same place makes it deep
        }
        // never takes the last point; a limb already disabled by blows stays disabled
        void HurtLimb(BodyPart part, float damage)
        {
            float room = (GetHealth(part) - 1) / Mathf.Max(.01f, damageScale);
            if (room > 0) ApplyDamage(part, Mathf.Min(damage, room)); else StateChanged?.Invoke();
        }
        public void Heal(BodyPart part, float amount)
        {
            if (!hasStateAuthority || IsDead || Severed(part) || float.IsNaN(amount) || float.IsInfinity(amount) || amount <= 0) return;
            var r = GetRegion(part); r.current = Mathf.Min(r.maximum, r.current + amount); StateChanged?.Invoke();
        }
        public void ResetHealth()
        {
            if (!hasStateAuthority) return;
            foreach (BodyPart part in Enum.GetValues(typeof(BodyPart))) { var r = GetRegion(part); r.current = r.maximum; exertion[(int)part] = restTime[(int)part] = bleed[(int)part] = stain[(int)part] = bruising[(int)part] = 0; }
            Array.Clear(wound, 0, 6); Array.Clear(fracture, 0, 6); Array.Clear(contamination, 0, 6); Array.Clear(infection, 0, 6);
            if (marks.Count > 0) { marks.Clear(); WoundVersion++; }
            lostEarlier = 0;
            if (severed != 0 || stabs.Count > 0 || bandaged != 0) { severed = 0; bandaged = 0; stabs.Clear(); WoundVersion++; }
            Array.Clear(bandageBlood, 0, 6); Array.Clear(bandageDirt, 0, 6); Array.Clear(bandageKind, 0, 6);
            if (splinted != 0) { splinted = 0; WoundVersion++; }
            Array.Clear(medicine, 0, 6); Array.Clear(medicineKind, 0, 6); blood = 1; unconscious = false; toxin = 0; poisoned = false; dozing = false;
            Array.Clear(embedded, 0, 6); Array.Clear(lodged, 0, 6); Array.Clear(strain, 0, 6); organs = 0;
            StateChanged?.Invoke();
        }
        public float Exertion(BodyPart part) => exertion[(int)part];
        public void Stress(BodyPart part, float intensity, float dt)
        {
            if (!hasStateAuthority || IsDead || !Functional(part) || !Finite(intensity) || !Finite(dt) || intensity <= 0 || dt <= 0) return;
            int i = (int)part;
            if(intensity >= 1) restTime[i] = 0;
            // an arrow left in a working part tears the wound further
            if (embedded[i] > 0 && (strain[i] += intensity * dt) >= embeddedStrain) { strain[i] -= embeddedStrain; Aggravate(part); if (IsDead) return; }
            float severity = Severity(part);
            if (severity <= 0) return;
            exertion[i] += intensity * dt * severity * (1 + severity * 3);
            float threshold = exertionThreshold * Mathf.Lerp(1,.35f,severity);
            if (exertion[i] >= threshold) { exertion[i] -= threshold; ApplyDamage(part,aggravationDamage); }
        }
        public void SimulateRecovery(float dt, bool resting = true)
        {
            if (!hasStateAuthority || IsDead || !Finite(dt) || dt <= 0) return;
            if (toxin > 0)
            {
                toxin = Mathf.Max(0, toxin - dt / ToxinSeconds);
                if (poisoned && toxin < WakeToxin) { poisoned = false; StateChanged?.Invoke(); }
            }
            float loss = 0; for (int i = 0; i < 6; i++) loss += Bleeding((BodyPart)i);
            // under a bandage the wound clots while the cloth drinks what it gives and gathers dirt
            for (int i = 0; i < 6; i++)
            {
                if ((bandaged & 1 << i) == 0) continue;
                bool wasSoaked = bandageBlood[i] >= 1;
                var kind = BandageOf(i); float clot = kind != null ? kind.clot : 1, soak = kind != null ? kind.soak : 1, dirt = kind != null ? kind.dirt : 1; // a better dressing holds more and stays cleaner
                bandageBlood[i] = Mathf.Min(1, bandageBlood[i] + bleed[i] * soakRate * soak * dt);
                bandageDirt[i] = Mathf.Min(1, bandageDirt[i] + dirtRate * dirt * dt);
                bleed[i] = Mathf.MoveTowards(bleed[i], 0, clotRate * clot * dt);
                if (wasSoaked != bandageBlood[i] >= 1) StateChanged?.Invoke();
            }
            if (styptic > 0) for (int i = 0; i < 6; i++) bleed[i] = Mathf.MoveTowards(bleed[i], 0, clotRate * styptic * dt);
            float well = Mathf.Max(0, Finite(recovery) ? recovery : 1) * (1 + Mathf.Clamp(restorative, 0, 2));
            // bleeding costs blood, not health; the body makes it again only once nothing bleeds
            if (loss > 0) { blood = Mathf.Max(0, blood - loss * bloodLossRate * damageScale * dt); restTime[(int)BodyPart.Torso] = 0; StateChanged?.Invoke(); }
            else if (blood < 1) blood = Mathf.Min(1, blood + bloodRecovery * well * healingScale * dt);
            if (blood <= bloodDeath) { Kill(BodyPart.Torso); return; } // bled to death
            if (unconscious != (unconscious ? blood < bloodWake : blood < bloodFaint)) { unconscious = !unconscious; StateChanged?.Invoke(); }
            for(int i=0;i<6;i++)
            {
                float rested = restTime[i];
                restTime[i] = resting ? restTime[i] + dt : 0; exertion[i] = Mathf.Max(0,exertion[i] - exertionDissipation * dt);
                // an infected part mends slowly
                float mend = well * (1 - .8f * infection[i]);
                if (restTime[i] >= recoveryRestTime) bruising[i] = Mathf.MoveTowards(bruising[i], 0, minorRecoveryRate * .01f * mend * dt);
                Mature(i, mend, restTime[i] >= recoveryRestTime, dt);
                var r = GetRegion((BodyPart)i);
                float recoveryTime = Mathf.Max(0, restTime[i] - Mathf.Max(rested, recoveryRestTime));
                if(loss <= 0 && !Severed((BodyPart)i) && r.current < r.maximum && recoveryTime > 0)
                    Heal((BodyPart)i, minorRecoveryRate * recoveryTime * mend);
            }
            // what was pierced inside counts as mended once the body is whole and dry again
            if (organs != 0 && loss <= 0) { bool whole = true; for (int i = 0; i < 6 && whole; i++) whole = Severed((BodyPart)i) || GetRegion((BodyPart)i).current >= GetRegion((BodyPart)i).maximum; if (whole) { organs = 0; StateChanged?.Invoke(); } }
        }
        // One part's lasting injuries over dt: a wound that no longer bleeds closes, bone knits (slowly unless rested), an open
        // wound gathers dirt (a clean bandage keeps most out, crawling grinds it in), and dirt past InfectionStart festers.
        void Mature(int i, float mend, bool rested, float dt)
        {
            float rate = mend * healingScale;
            bool wasInfected = infection[i] >= .5f, hadWound = wound[i] > 0, hadFracture = fracture[i] > 0;
            // a medicinal dressing fights the infection while it lasts and keeps some dirt out; it cures slowly, never at once
            float guard = 0;
            if (medicine[i] > 0)
            {
                var m = MedicalCare.Of((ItemId)medicineKind[i]);
                if (m != null) { infection[i] = Mathf.Max(0, infection[i] - m.cure * healingScale * dt); guard = m.guard; }
                medicine[i] = Mathf.Max(0, medicine[i] - dt / (m != null ? m.duration : 1));
                if (medicine[i] <= 0) { medicineKind[i] = 0; StateChanged?.Invoke(); }
            }
            if (antiseptic > 0) { infection[i] = Mathf.Max(0, infection[i] - .004f * antiseptic * healingScale * dt); guard = Mathf.Max(guard, Mathf.Clamp01(.5f * antiseptic)); }
            if (wound[i] > 0)
            {
                if (bleed[i] <= 0) wound[i] = Mathf.Max(0, wound[i] - rate * dt / woundRecovery);
                float cover = (bandaged & 1 << i) != 0 ? Mathf.Lerp(.15f, 1.5f, bandageDirt[i]) : Mode == LocomotionMode.Crawling && i != 0 ? 3 : 1;
                contamination[i] = Mathf.Min(1, contamination[i] + contaminationRate * cover * (1 - guard) * (.5f + wound[i]) * (1 + 2 * infection[i]) * dt);
            }
            else contamination[i] = Mathf.MoveTowards(contamination[i], 0, dt / 300); // a closed wound keeps no dirt
            if (contamination[i] > InfectionStart) infection[i] = Mathf.Min(1, infection[i] + infectionRate * (contamination[i] - InfectionStart) / (1 - InfectionStart) * dt);
            else if (contamination[i] < InfectionClean) infection[i] = Mathf.Max(0, infection[i] - infectionRecovery * mend * healingScale * dt);
            // a splint holds the bone still: it knits as if rested, a little faster, and the splint comes off once it has
            if (fracture[i] > 0)
            {
                bool held = (splinted & 1 << i) != 0; var s = held ? MedicalCare.Of(ItemId.Splint) : null;
                fracture[i] = Mathf.Max(0, fracture[i] - rate * (held ? (s != null ? s.knit : 1) : rested ? 1 : .3f) * dt / fractureRecovery);
                if (held && fracture[i] <= 0) { splinted &= ~(1 << i); WoundVersion++; }
            }
            if (wasInfected != infection[i] >= .5f || hadWound != wound[i] > 0 || hadFracture != fracture[i] > 0) StateChanged?.Invoke();
        }

        // Transport adapters send this authoritative state; restrictions are derived locally.
        [Serializable] public struct Snapshot { public float head, torso, leftArm, rightArm, leftLeg, rightLeg; public uint sequence; public byte severed, mesh; public byte[] bleed, stain, bruising; public ushort[] stabs; public ContactMark[] marks; public byte bandaged; public byte[] bandageBlood, bandageDirt, embedded, lodged; public ushort organs; public byte[] wound, fracture, contamination, infection;
            /// <summary>Blood lost, 0 = none (so older saves and peers load whole); fainted; splinted parts; the bandage and medicine item on each part, and the medicine's strength left.</summary>
            public byte bloodLost, toxin; public bool unconscious, poisoned; public byte splinted; public byte[] bandageKind, medicine, medicineKind; }
        /// <summary>Which body meshes the wound triangles of a save count on: 1 = the survivors of 12-16.</summary>
        const byte BodyMesh = 1;
        uint receivedSequence; bool receivedSnapshot;
        public Snapshot Capture(uint sequence) => new Snapshot { head=head.current,torso=torso.current,leftArm=leftArm.current,rightArm=rightArm.current,leftLeg=leftLeg.current,rightLeg=rightLeg.current,sequence=sequence,mesh=BodyMesh,severed=(byte)severed,bleed=Pack(bleed),stain=Pack(stain),bruising=Pack(bruising),stabs=stabs.ToArray(),marks=marks.ToArray(),bandaged=(byte)bandaged,bandageBlood=Pack(bandageBlood),bandageDirt=Pack(bandageDirt),embedded=(byte[])embedded.Clone(),lodged=(byte[])lodged.Clone(),organs=(ushort)organs,wound=Pack(wound),fracture=Pack(fracture),contamination=Pack(contamination),infection=Pack(infection),
            bloodLost=(byte)Mathf.CeilToInt((1-Mathf.Clamp01(blood))*255),unconscious=unconscious,toxin=(byte)Mathf.CeilToInt(toxin*255),poisoned=poisoned,splinted=(byte)splinted,bandageKind=(byte[])bandageKind.Clone(),medicine=Pack(medicine),medicineKind=(byte[])medicineKind.Clone() };
        static void Unpack(byte[] packed, float[] into) { for (int i = 0; i < 6; i++) into[i] = packed != null ? packed[i] / 255f : 0; }
        static byte[] Pack(float[] values) =>Array.ConvertAll(values, v => (byte)Mathf.CeilToInt(Mathf.Clamp01(v) * 255));
        public bool ApplySnapshot(Snapshot state)
        {
            if(hasStateAuthority || (receivedSnapshot && unchecked((int)(state.sequence-receivedSequence)) <= 0)) return false;
            bool first = !receivedSnapshot;
            if(!Load(state)) return false;
            lostEarlier = first ? severed : lostEarlier & severed; // limbs gone before this machine first saw the body leave no new piece
            receivedSnapshot=true; receivedSequence=state.sequence; StateChanged?.Invoke(); return true;
        }

        /// <summary>Puts a saved body back as it was left: wounds, arrows, bandages, lost limbs. False (and nothing changes) for a
        /// record from before wounds were saved, a dead body, or one that fails validation.</summary>
        public bool Restore(Snapshot saved)
        {
            if (saved.mesh != BodyMesh) { saved.stabs = null; saved.marks = null; } // the old bodies' triangles: the wounds stay, their spots are unknown
            if(!hasStateAuthority || saved.bleed == null || saved.head <= 0 || saved.torso <= 0 || !Load(saved)) return false;
            lostEarlier = severed; Array.Clear(restTime, 0, 6); StateChanged?.Invoke(); return true;
        }
        int lostEarlier;
        /// <summary>Already off when this body was loaded or first seen: its piece is in the world (or long gone), so none drops.</summary>
        public bool LostEarlier(BodyPart part) => (lostEarlier & 1 << (int)part) != 0;

        bool Load(Snapshot state)
        {
            float[] values={state.head,state.torso,state.leftArm,state.rightArm,state.leftLeg,state.rightLeg};
            foreach(float value in values) if(!Finite(value)||value<0||value>100) return false;
            const int limbs = 0b111100;
            if (state.marks != null)
            {
                if (state.marks.Length > MaximumMarks) return false;
                foreach (var mark in state.marks)
                {
                    var b = mark.barycentric;
                    if (mark.kind > 2 || !Finite(b.x) || !Finite(b.y) || !Finite(b.z) || b.x < 0 || b.y < 0 || b.z < 0 || Mathf.Abs(b.x+b.y+b.z-1) > .01f) return false;
                }
            }
            if((state.severed&~limbs)!=0||(state.bleed!=null&&state.bleed.Length!=6)||(state.stain!=null&&state.stain.Length!=6)||(state.bruising!=null&&state.bruising.Length!=6)||(state.stabs!=null&&state.stabs.Length>MaximumStabs)||(state.bandaged&~0b111111)!=0||(state.bandageBlood!=null&&state.bandageBlood.Length!=6)||(state.bandageDirt!=null&&state.bandageDirt.Length!=6)||(state.embedded!=null&&(state.embedded.Length!=6||Array.Exists(state.embedded,e=>e>MaximumEmbedded)))||state.organs>=1<<13) return false;
            foreach (var lasting in new[] { state.wound, state.fracture, state.contamination, state.infection }) if (lasting != null && lasting.Length != 6) return false;
            foreach (var care in new[] { state.bandageKind, state.medicine, state.medicineKind }) if (care != null && care.Length != 6) return false;
            if ((state.splinted & ~limbs) != 0) return false;
            Unpack(state.wound, wound); Unpack(state.fracture, fracture); Unpack(state.contamination, contamination); Unpack(state.infection, infection); // older saves and peers: none
            Unpack(state.medicine, medicine); blood = 1 - state.bloodLost / 255f; unconscious = state.unconscious; toxin = state.toxin / 255f; poisoned = state.poisoned;
            for (int i = 0; i < 6; i++)
            {
                byte b = state.bandageKind != null ? state.bandageKind[i] : (byte)0, m = state.medicineKind != null ? state.medicineKind[i] : (byte)0;
                bandageKind[i] = MedicalCare.IsKind((ItemId)b, TreatmentKind.Bandage) ? b : (byte)0;
                medicineKind[i] = MedicalCare.IsKind((ItemId)m, TreatmentKind.Medicine) ? m : (byte)0; if (medicineKind[i] == 0) medicine[i] = 0;
            }
            if (state.splinted != splinted) { splinted = state.splinted; WoundVersion++; }
            for(int i=0;i<6;i++) { GetRegion((BodyPart)i).current=values[i]; bleed[i]=state.bleed!=null?state.bleed[i]/255f:0; stain[i]=state.stain!=null?state.stain[i]/255f:0; bruising[i]=state.bruising!=null?state.bruising[i]/255f:0; bandageBlood[i]=state.bandageBlood!=null?state.bandageBlood[i]/255f:0; bandageDirt[i]=state.bandageDirt!=null?state.bandageDirt[i]/255f:0; }
            if(state.bandaged!=bandaged) { bandaged=state.bandaged; WoundVersion++; }
            for(int i=0;i<6;i++) { embedded[i]=state.embedded!=null?state.embedded[i]:(byte)0; lodged[i]=state.lodged!=null&&state.lodged.Length==6&&embedded[i]>0&&Throwables.Lodges((ItemId)state.lodged[i])?state.lodged[i]:(byte)0; } organs=state.organs;
            var holes = state.stabs ?? Array.Empty<ushort>(); bool changed = state.severed != severed || holes.Length != stabs.Count;
            for(int i=0;!changed&&i<holes.Length;i++) changed = holes[i]!=stabs[i];
            if(changed) { severed=state.severed; stabs.Clear(); stabs.AddRange(holes); WoundVersion++; }
            var incoming = state.marks ?? Array.Empty<ContactMark>();
            bool marksChanged = incoming.Length != marks.Count;
            for (int i = 0; !marksChanged && i < incoming.Length; i++) marksChanged = !incoming[i].Equals(marks[i]);
            if (marksChanged) { marks.Clear(); marks.AddRange(incoming); WoundVersion++; }
            return true;
        }
        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}

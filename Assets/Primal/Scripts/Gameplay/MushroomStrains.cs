using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    public enum MushroomClass : byte { Edible, Medicinal, MildlyDangerous, HighlyDangerous, Psychoactive, Anomalous }
    public enum MushroomColor : byte { Red, Blue, Purple, Green, Orange, Black, White, Brown }
    public enum MushroomPattern : byte { Plain, Speckled, Ringed, Striped, Spiral, Cracked, Glowing }
    public enum MushroomAccumulation : byte { None, AddWithinDuration }
    public enum MushroomCultivation : byte { Soil, Wood, Specialist, Unknown }

    // IDs are part of save data. Append new properties and keep the existing IDs stable.
    public enum MushroomProperty : byte
    {
        None, Nourishing, Restorative, Toxic, Balloonhead, Balding, Hothead, Transracial, Hairy,
        Schizophrenic, Longfaced, Bigfoot, NoodleArms, Dwarfism, Gigantism, Gassy, Hiccuping,
        Helium, Xenon, Radioactive, Vanishing, FungalGrowth, Twinning, Sleepy, Stoned,
        Styptic, Antiseptic, Deflated, Inflated, Roided
    }

    [Serializable] public struct MushroomDose
    {
        public MushroomProperty property;
        public float potency, duration, dangerousThreshold;
        public MushroomAccumulation accumulation;
    }

    [Serializable] public sealed class MushroomStrain
    {
        public int patch, version;
        public string id;
        public MushroomClass classification;
        public ItemId shape;
        public MushroomDose primary, secondary;
        public List<MushroomDose> extra; // third effect onward: only console-made mushrooms have any
        public MushroomColor color;
        public MushroomPattern pattern;
        public MushroomCultivation cultivation;

        // Class tiers are the rarity tiers, even when local habitat changes the chance of finding one.
        public int RarityTier => (int)classification;
        internal int Palette => (int)color * 7 + (int)pattern;
        internal bool Valid => version == 1 && patch > 0 && !string.IsNullOrEmpty(id)
            && (uint)color < 8 && (uint)pattern < 7 && (uint)classification < 6
            && MushroomStrains.IsShape(classification, shape);
        public IEnumerable<MushroomDose> Doses
        {
            get
            {
                if (MushroomProperties.IsActive(primary.property)) yield return primary;
                if (MushroomProperties.IsActive(secondary.property)) yield return secondary;
                if (extra != null) foreach (var dose in extra) if (MushroomProperties.IsActive(dose.property)) yield return dose;
            }
        }
    }

    public static class MushroomProperties
    {
        public enum Interaction : byte { Independent, Amplify, Counteract }
        /// <summary>One property: its look (colour category, pattern behaviour), default dose, and how it reads to the eater and to
        /// onlookers. <see cref="Threshold"/> gives the reference potency of danger-capable effects.
        /// <see cref="Seen"/> is null for effects nobody else can notice.</summary>
        public readonly struct Definition
        {
            public readonly MushroomProperty Id, Partner;
            public readonly MushroomColor Color;
            public readonly MushroomPattern Behavior;
            public readonly float Potency, Duration, Threshold;
            public readonly Interaction WithPartner;
            public readonly string Name, Region, Felt, Seen;

            internal Definition(MushroomProperty id, MushroomColor color, MushroomPattern behavior, float potency, float duration,
                string name, string region, string felt, string seen, float threshold = 0, MushroomProperty partner = default, Interaction interaction = default)
            {
                Id = id; Color = color; Behavior = behavior; Potency = potency; Duration = duration; Threshold = threshold;
                Partner = partner; WithPartner = interaction; Name = name; Region = region; Felt = felt; Seen = seen;
            }

            public MushroomAccumulation Accumulation => Duration > 0
                ? MushroomAccumulation.AddWithinDuration : MushroomAccumulation.None;
            public string GameId => Name ?? Id.ToString();
            public bool Visible => Seen != null;
        }

        const MushroomColor Red = MushroomColor.Red, Blue = MushroomColor.Blue, Purple = MushroomColor.Purple, Green = MushroomColor.Green,
            Orange = MushroomColor.Orange, Black = MushroomColor.Black, White = MushroomColor.White, Brown = MushroomColor.Brown;
        const MushroomPattern Plain = MushroomPattern.Plain, Ringed = MushroomPattern.Ringed, Striped = MushroomPattern.Striped,
            Spiral = MushroomPattern.Spiral, Cracked = MushroomPattern.Cracked, Glowing = MushroomPattern.Glowing;

        // Indexed by MushroomProperty. Potency is per dose; Duration in seconds; Threshold see Definition.
        static readonly Definition[] definitions =
        {
            default,
            new Definition(MushroomProperty.Nourishing, Brown, Plain, .08f, 0, "Nourishing", "stomach", "It sat well and eased your hunger.", null),
            new Definition(MushroomProperty.Restorative, Green, Ringed, .3f, 180, "Restorative", "wounds", "Your hurts felt less raw and mended quicker.", null),
            new Definition(MushroomProperty.Toxic, Black, Cracked, .23f, 90, "Toxic", "body", "A spreading ache weakened your whole body.", "grows weaker as the poison spreads", 1),
            new Definition(MushroomProperty.Balloonhead, Red, Ringed, .3f, 90, "Balloonhead", "head", "Your head swelled, tight as a bladder.", "head swells like a bladder", 1.2f),
            new Definition(MushroomProperty.Balding, Green, Plain, .4f, 120, "Balding", "hair", "Your hair came away in clumps.", "hair falls out",
                partner: MushroomProperty.Hairy, interaction: Interaction.Counteract),
            new Definition(MushroomProperty.Hothead, Orange, Striped, .4f, 120, "Hothead", "head", "Your scalp burned and flames rose from it.", "flames grow around the head", 1.2f,
                partner: MushroomProperty.Radioactive, interaction: Interaction.Amplify),
            new Definition(MushroomProperty.Transracial, Green, Plain, .4f, 90, "Transracial", "skin", "Your skin changed colour.", "skin shifts to another natural tone"),
            new Definition(MushroomProperty.Hairy, Green, Plain, .4f, 120, "Hairy", "skin", "Thick hair sprouted all over your body.", "sprouts hair all over"),
            new Definition(MushroomProperty.Schizophrenic, Purple, Spiral, .4f, 100, "Schizophrenic", "senses", "You saw creatures and figures that were not there.", "stares at nothing"),
            new Definition(MushroomProperty.Longfaced, Red, Ringed, .3f, 90, "Longfaced", "neck", "Your neck stretched further than it should.", "neck stretches out", 1.5f),
            new Definition(MushroomProperty.Bigfoot, Red, Plain, .4f, 100, "Bigfoot", "feet", "Your feet grew huge and clumsy.", "feet grow enormous"),
            new Definition(MushroomProperty.NoodleArms, Blue, Striped, .4f, 90, "Noodle Arms", "arms", "Your arms went long and limp as cords.", "arms dangle long and floppy"),
            new Definition(MushroomProperty.Dwarfism, Red, Ringed, .3f, 150, "Dwarfism", "body", "The world grew around you as you shrank.", "shrinks", 1.3f,
                MushroomProperty.Gigantism, Interaction.Counteract),
            new Definition(MushroomProperty.Gigantism, Red, Ringed, .3f, 150, "Gigantism", "body", "You grew until the trees seemed small.", "grows huge", 1.3f),
            new Definition(MushroomProperty.Gassy, Green, Plain, .4f, 60, "Gassy", "stomach", "Your gut rumbled and would not stop venting.", "breaks wind loudly"),
            new Definition(MushroomProperty.Hiccuping, Blue, Plain, .4f, 45, "Hiccuping", "breath", "You could not stop hiccuping.", "hiccups without stopping"),
            new Definition(MushroomProperty.Helium, Purple, Plain, .4f, 90, "Helium", "voice", "Your voice went thin and high.", "squeaks when making a sound",
                partner: MushroomProperty.Xenon, interaction: Interaction.Counteract),
            new Definition(MushroomProperty.Xenon, Purple, Plain, .4f, 90, "Xenon", "voice", "Your voice dropped to a rumble.", "booms when making a sound"),
            new Definition(MushroomProperty.Radioactive, Orange, Glowing, .6f, 140, "Radioactive", "skin", "Your skin gave off a light in the dark.", "glows"),
            new Definition(MushroomProperty.Vanishing, White, Glowing, .6f, 120, "Vanishing", "body", "You could see the ground through your own hands.", "fades see-through"),
            default, // Reserved for old saves.
            default, // Reserved for old saves.
            default, // Reserved for old saves.
            new Definition(MushroomProperty.Stoned, Red, Glowing, .4f, 120, "Stoned", "body", "Your limbs stiffened and greyed like stone.", "turns grey and stiff as stone", 1.2f),
            new Definition(MushroomProperty.Styptic, Green, Plain, .5f, 150, "Styptic", "wounds", "Your bleeding slowed and stopped.", null),
            new Definition(MushroomProperty.Antiseptic, Green, Ringed, .3f, 240, "Antiseptic", "wounds", "Festering wounds cooled and cleaned.", null),
            new Definition(MushroomProperty.Deflated, Red, Ringed, .4f, 120, "Deflated", "body", "Your body thinned around your bones.", "becomes excessively skinny",
                partner: MushroomProperty.Inflated, interaction: Interaction.Counteract),
            new Definition(MushroomProperty.Inflated, Red, Ringed, .4f, 120, "Inflated", "body", "Your body grew round and heavy.", "grows round and heavy"),
            new Definition(MushroomProperty.Roided, Red, Ringed, .4f, 120, "Roided", "muscles", "Your muscles swelled and you felt stronger.", "develops enormous muscles"),
        };

        public static int Count => definitions.Length;
        public static bool IsActive(MushroomProperty id) => Get(id).Id != MushroomProperty.None;

        public readonly struct Progression
        {
            public readonly float Onset, Development, Limit, Recovery, MaximumPeak;
            public Progression(float onset, float development, float limit, float recovery, float maximumPeak = 360)
            { Onset = onset; Development = development; Limit = limit; Recovery = recovery; MaximumPeak = maximumPeak; }
        }

        // Development and recovery are seconds per unit of intensity.
        public static Progression Timing(MushroomProperty id) => id switch
        {
            MushroomProperty.Toxic => new Progression(2, 8, 1.4f, 22),
            MushroomProperty.Balloonhead => new Progression(3, 26, 1.25f, 22),
            MushroomProperty.Balding => new Progression(4, 18, 1.6f, 30),
            MushroomProperty.Hothead => new Progression(2, 13, 2, 14),
            MushroomProperty.Schizophrenic => new Progression(5, 16, 2.2f, 24),
            MushroomProperty.Dwarfism or MushroomProperty.Gigantism => new Progression(3, 24, 1.8f, 26),
            MushroomProperty.Gassy or MushroomProperty.Hiccuping => new Progression(2, 5, 2.2f, 10),
            MushroomProperty.Helium or MushroomProperty.Xenon => new Progression(2, 10, 2, 16),
            MushroomProperty.Vanishing => new Progression(4, 20, 1.4f, 24),
            MushroomProperty.Stoned => new Progression(4, 30, 2.2f, 28),
            MushroomProperty.Styptic or MushroomProperty.Antiseptic or MushroomProperty.Restorative => new Progression(1, 8, 1, 14),
            _ => new Progression(3, 18, 2.2f, 22)
        };
        public static Definition Get(MushroomProperty id) =>
            (uint)id < definitions.Length ? definitions[(int)id] : default;

        public static Interaction Between(MushroomProperty a, MushroomProperty b)
        {
            var first = Get(a);
            return first.Partner == b && b != MushroomProperty.None ? first.WithPartner
                : a != MushroomProperty.None && Get(b).Partner == a ? Get(b).WithPartner : Interaction.Independent;
        }

        /// <summary>The level an effect shows at: 1 is the dangerous threshold for properties that build up, and about .67 for
        /// one ordinary dose of the rest.</summary>
        public static float Scale(MushroomProperty id)
        {
            var d = Get(id);
            return d.Threshold > 0 ? d.Threshold : Mathf.Max(.01f, d.Potency * 2.5f);
        }
    }

    internal static class MushroomStrains
    {
        static readonly int[] shapeStarts = { 0, 5, 10, 15, 19, 24, 29 };
        static readonly MushroomProperty[][] choices =
        {
            new[] { MushroomProperty.Nourishing },
            new[] { MushroomProperty.Restorative, MushroomProperty.Styptic, MushroomProperty.Antiseptic },
            new[] { MushroomProperty.Hiccuping, MushroomProperty.Gassy, MushroomProperty.Transracial, MushroomProperty.Balding, MushroomProperty.Hairy,
                MushroomProperty.Balloonhead, MushroomProperty.Longfaced, MushroomProperty.Bigfoot, MushroomProperty.Helium, MushroomProperty.Xenon, MushroomProperty.Deflated, MushroomProperty.Inflated, MushroomProperty.Roided },
            new[] { MushroomProperty.Toxic, MushroomProperty.NoodleArms, MushroomProperty.Hothead },
            new[] { MushroomProperty.Schizophrenic },
            new[] { MushroomProperty.Vanishing, MushroomProperty.Stoned, MushroomProperty.Radioactive,
                MushroomProperty.Dwarfism, MushroomProperty.Gigantism }
        };

        internal static bool IsShape(MushroomClass classification, ItemId shape)
        {
            int index = Array.IndexOf(ForageArt.Mushrooms, shape);
            return index >= shapeStarts[(int)classification] && index < shapeStarts[(int)classification + 1];
        }

        internal static MushroomClass ClassOf(ItemId shape)
        {
            int index = Array.IndexOf(ForageArt.Mushrooms, shape);
            for (int c = 0; c < 6; c++) if (index < shapeStarts[c + 1]) return (MushroomClass)c;
            return MushroomClass.Edible;
        }

        const string CustomPrefix = "cmd:";

        /// <summary>A console-made strain: the shape asked for, coloured and patterned by its effects. Its id spells it out, so
        /// any machine can rebuild it and copies of the same order stack.</summary>
        internal static MushroomStrain Custom(ItemId shape, MushroomProperty[] effects)
        {
            var doses = new List<MushroomDose>();
            var ids = new List<string>();
            var first = CustomDefinition(effects[0]);
            var color = first.Color;
            foreach (var effect in effects)
            {
                var d = CustomDefinition(effect);
                ids.Add(d.GameId);
                if (d.Color != first.Color) color = MushroomColor.White;
                doses.Add(new MushroomDose { property = effect, potency = d.Potency, duration = d.Duration, accumulation = d.Accumulation,
                    dangerousThreshold = effect == MushroomProperty.Toxic ? 1 : d.Threshold });
            }
            string id = CustomPrefix + shape + ":" + string.Join("+", ids);
            return new MushroomStrain
            {
                version = 1, id = id, patch = 500000000 + (int)(Seed(id) % 100000000), classification = ClassOf(shape), shape = shape,
                primary = doses[0], secondary = doses.Count > 1 ? doses[1] : default,
                extra = doses.Count > 2 ? doses.GetRange(2, doses.Count - 2) : null, color = color,
                pattern = first.Behavior == MushroomPattern.Plain && doses.Count > 1 ? MushroomPattern.Speckled : first.Behavior,
                cultivation = MushroomCultivation.Unknown
            };
        }

        // Keep the appearance derived from legacy console IDs when older stacks are canonicalized.
        static MushroomProperties.Definition CustomDefinition(MushroomProperty property) => property switch
        {
            MushroomProperty.FungalGrowth => new MushroomProperties.Definition(property, MushroomColor.Green, MushroomPattern.Cracked,
                .5f, 180, null, null, null, null, 1),
            MushroomProperty.Twinning => new MushroomProperties.Definition(property, MushroomColor.White, MushroomPattern.Glowing,
                .6f, 100, null, null, null, null),
            MushroomProperty.Sleepy => new MushroomProperties.Definition(property, MushroomColor.Blue, MushroomPattern.Spiral,
                .4f, 80, null, null, null, null),
            _ => MushroomProperties.Get(property)
        };

        /// <summary>The strain a console-made id spells out, or null.</summary>
        internal static MushroomStrain FromCustomId(string id, ItemId shape)
        {
            string start = CustomPrefix + shape + ":";
            if (id == null || !id.StartsWith(start, StringComparison.Ordinal) || Array.IndexOf(ForageArt.Mushrooms, shape) < 0) return null;
            var effects = new List<MushroomProperty>();
            foreach (var word in id.Substring(start.Length).Split('+'))
                if (CustomProperty(word, out var p) && !effects.Contains(p)) effects.Add(p);
                else return null;
            return Custom(shape, effects.ToArray());
        }

        static bool CustomProperty(string id, out MushroomProperty property)
        {
            for (int i = 1; i < MushroomProperties.Count; i++)
            {
                var candidate = (MushroomProperty)i;
                if (!string.Equals(CustomDefinition(candidate).GameId, id, StringComparison.Ordinal)) continue;
                property = candidate;
                return true;
            }
            property = MushroomProperty.None;
            return false;
        }

        internal static uint Seed(string seed)
        {
            uint hash = 2166136261;
            foreach (char letter in seed ?? "") hash = unchecked((hash ^ letter) * 16777619);
            return hash;
        }

        static uint Draw(ref uint state)
        {
            state = unchecked(state + 0x9e3779b9);
            uint hash = state;
            hash = unchecked((hash ^ (hash >> 16)) * 0x7feb352d);
            hash = unchecked((hash ^ (hash >> 15)) * 0x846ca68b);
            return hash ^ (hash >> 16);
        }

        internal static MushroomStrain Generate(uint seed, int patch, int biome)
        {
            uint state = seed ^ unchecked((uint)patch * 0x9e3779b9);
            int roll = (int)(Draw(ref state) % 10000);
            bool damp = biome == Biomes.Rainforest || biome == Biomes.Taiga;
            bool woodland = biome == Biomes.Woodland;
            // Cumulative odds starting with the rarest. Medicinal patches remain common in temperate woods.
            var classification = roll < (damp ? 12 : 2) ? MushroomClass.Anomalous
                : roll < (damp ? 500 : woodland ? 300 : 120) ? MushroomClass.Psychoactive
                : roll < (damp ? 950 : woodland ? 600 : 240) ? MushroomClass.HighlyDangerous
                : roll < (damp ? 2700 : woodland ? 2000 : 1200) ? MushroomClass.MildlyDangerous
                : roll < (damp ? 5200 : woodland ? 4500 : 2800) ? MushroomClass.Medicinal : MushroomClass.Edible;
            int tier = (int)classification;
            int start = shapeStarts[tier], end = shapeStarts[tier + 1];
            var shape = ForageArt.Mushrooms[start + (int)(Draw(ref state) % (uint)(end - start))];
            var pool = choices[tier];
            var primary = MushroomProperties.Get(pool[Draw(ref state) % pool.Length]);
            var secondary = default(MushroomProperties.Definition);
            if (classification == MushroomClass.HighlyDangerous && primary.Id != MushroomProperty.Toxic)
                secondary = MushroomProperties.Get(MushroomProperty.Toxic);
            else if (classification == MushroomClass.MildlyDangerous && Draw(ref state) % 4 == 0)
                secondary = MushroomProperties.Get(MushroomProperty.Toxic);

            MushroomDose Dose(MushroomProperties.Definition definition)
            {
                float variation = .8f + Draw(ref state) % 41 / 100f;
                float potency = definition.Potency * variation;
                if (definition.Id == MushroomProperty.Toxic)
                    potency = (classification == MushroomClass.HighlyDangerous ? .6f : .14f) * variation;
                return new MushroomDose { property = definition.Id, potency = potency, duration = definition.Duration * variation,
                    accumulation = definition.Accumulation, dangerousThreshold = definition.Id == MushroomProperty.Toxic ? 1 : definition.Threshold };
            }

            var pattern = primary.Behavior;
            if (pattern == MushroomPattern.Plain && secondary.Id != MushroomProperty.None)
                pattern = MushroomPattern.Speckled;
            return new MushroomStrain
            {
                version = 1, id = seed.ToString("x8") + "-" + patch.ToString("x8"), patch = patch, classification = classification,
                shape = shape, primary = Dose(primary), secondary = Dose(secondary),
                color = secondary.Id != MushroomProperty.None && primary.Color != secondary.Color ? MushroomColor.White : primary.Color,
                pattern = pattern, cultivation = classification == MushroomClass.Anomalous ? MushroomCultivation.Unknown
                    : classification == MushroomClass.Medicinal ? MushroomCultivation.Wood
                    : damp ? MushroomCultivation.Specialist : MushroomCultivation.Soil
            };
        }
    }

    public enum MushroomPhase : byte { Inactive, Onset, Development, Peak, Recovery }

    [Serializable] public struct MushroomDoseState
    {
        public MushroomDose dose;
        public string strain;
        public float left; // seconds until recovery (negative during recovery)
        public bool reaction;
        public float initial, onsetLeft, target, struggle;
    }

    public sealed class MushroomExposure
    {
        struct Reaction
        {
            public double starts, recovers;
            public float initial, target, struggle;
            public string strain;
        }

        readonly Reaction[] reactions = new Reaction[MushroomProperties.Count];
        public int Version { get; private set; }

        static float Intensity(Reaction reaction, MushroomProperties.Progression timing, double now)
        {
            if (now < reaction.starts) return reaction.initial;
            float elapsed = (float)(Math.Min(now, reaction.recovers) - reaction.starts);
            float developed = Mathf.MoveTowards(reaction.initial, reaction.target, Mathf.Max(0, elapsed) / timing.Development);
            return Mathf.Max(0, developed - Mathf.Max(0, (float)(now - reaction.recovers)) / timing.Recovery);
        }

        public void Record(MushroomDose dose, double now, string strain = null)
        {
            if (!MushroomProperties.IsActive(dose.property) || !(dose.duration > 0) || !(dose.potency > 0 && dose.potency < 10)) return;
            var timing = MushroomProperties.Timing(dose.property);
            ref var reaction = ref reactions[(int)dose.property];
            float current = Intensity(reaction, timing, now);
            bool building = reaction.target > 0 && now < reaction.recovers;
            double starts = building ? Math.Max(now, reaction.starts) : current > 0 ? now : now + timing.Onset;
            float target = Mathf.Min(timing.Limit, (building ? reaction.target : current) + dose.potency / MushroomProperties.Scale(dose.property));
            double reachesPeak = starts + Mathf.Max(0, target - current) * timing.Development;
            double recovers = (building ? Math.Max(reachesPeak, reaction.recovers) : reachesPeak)
                + Mathf.Min(dose.duration * (building ? .35f : 1), timing.MaximumPeak);
            reaction = new Reaction { starts = starts, recovers = Math.Min(recovers, reachesPeak + timing.MaximumPeak),
                target = target, initial = current, strain = strain, struggle = current >= 1 ? reaction.struggle : 0 };
            Version++;
        }

        float Raw(MushroomProperty property, double now) => MushroomProperties.IsActive(property)
            ? Intensity(reactions[(int)property], MushroomProperties.Timing(property), now) : 0;

        public float Potency(MushroomProperty property, double now) => Raw(property, now) * MushroomProperties.Scale(property);

        public float Level(MushroomProperty property, double now)
        {
            float level = Raw(property, now);
            if (level <= 0) return 0;
            for (int i = 1; i < reactions.Length; i++)
            {
                var partner = (MushroomProperty)i;
                if (partner == property || reactions[i].target <= 0) continue;
                var interaction = MushroomProperties.Between(property, partner);
                if (interaction == MushroomProperties.Interaction.Counteract) level = Mathf.Max(0, level - Raw(partner, now));
                if (interaction == MushroomProperties.Interaction.Amplify) level *= 1 + .5f * Raw(partner, now);
            }
            return Mathf.Min(level, MushroomProperties.Timing(property).Limit);
        }

        public MushroomPhase Phase(MushroomProperty property, double now)
        {
            if (!MushroomProperties.IsActive(property)) return MushroomPhase.Inactive;
            var reaction = reactions[(int)property];
            if (reaction.target <= 0) return MushroomPhase.Inactive;
            if (now < reaction.starts) return MushroomPhase.Onset;
            float level = Raw(property, now);
            if (now >= reaction.recovers) return level > 0 ? MushroomPhase.Recovery : MushroomPhase.Inactive;
            return level < reaction.target ? MushroomPhase.Development : MushroomPhase.Peak;
        }

        public bool IsDangerous(MushroomProperty property, double now)
        {
            float threshold = MushroomProperties.Get(property).Threshold;
            return threshold > 0 && Potency(property, now) >= threshold;
        }

        internal float Struggle => reactions[(int)MushroomProperty.Stoned].struggle;

        internal bool StruggleAgainstStone(float dt, double now)
        {
            ref var stone = ref reactions[(int)MushroomProperty.Stoned];
            stone.struggle += dt / (4 + 5 * stone.target);
            if (stone.struggle < 1) return false;
            stone = new Reaction { initial = .94f, target = .94f, starts = now, recovers = now, strain = stone.strain };
            Version++;
            return true;
        }

        public bool Any(double now)
        {
            for (int i = 1; i < reactions.Length; i++)
                if (Phase((MushroomProperty)i, now) != MushroomPhase.Inactive) return true;
            return false;
        }

        public void Clear()
        {
            Array.Clear(reactions, 0, reactions.Length);
            Version++;
        }

        public List<MushroomDoseState> Save(double now)
        {
            var saved = new List<MushroomDoseState>();
            for (int i = 1; i < reactions.Length; i++)
            {
                var property = (MushroomProperty)i;
                if (Phase(property, now) == MushroomPhase.Inactive) continue;
                var reaction = reactions[i];
                var timing = MushroomProperties.Timing(property);
                bool recovering = now >= reaction.recovers;
                saved.Add(new MushroomDoseState
                {
                    reaction = true, dose = new MushroomDose { property = property }, strain = reaction.strain,
                    left = (float)(reaction.recovers - now), onsetLeft = Mathf.Max(0, (float)(reaction.starts - now)),
                    initial = Intensity(reaction, timing, recovering ? reaction.recovers : now),
                    target = recovering ? Intensity(reaction, timing, reaction.recovers) : reaction.target, struggle = reaction.struggle
                });
            }
            return saved;
        }

        public void Load(List<MushroomDoseState> saved, double now)
        {
            Clear();
            if (saved == null) return;
            foreach (var state in saved)
            {
                var property = state.dose.property;
                if (!MushroomProperties.IsActive(property)) continue;
                var timing = MushroomProperties.Timing(property);
                ref var reaction = ref reactions[(int)property];
                if (!state.reaction)
                {
                    if (!(state.left > 0 && state.dose.duration > 0 && state.dose.potency > 0 && state.dose.potency < 10)) continue;
                    float legacyLevel = state.dose.potency / MushroomProperties.Scale(property);
                    float level = Mathf.Min(timing.Limit, state.dose.accumulation == MushroomAccumulation.AddWithinDuration
                        ? reaction.target + legacyLevel : Mathf.Max(reaction.target, legacyLevel));
                    reaction = new Reaction { starts = now, recovers = Math.Max(reaction.recovers, now + Mathf.Min(state.left, state.dose.duration)),
                        initial = level, target = level, strain = state.strain };
                    continue;
                }
                if (!(state.target > 0 && state.target <= timing.Limit && state.initial >= 0 && state.initial <= timing.Limit
                    && state.onsetLeft >= 0 && state.onsetLeft <= timing.Onset && state.left > -timing.Recovery * timing.Limit
                    && state.left <= timing.MaximumPeak + timing.Development * timing.Limit + timing.Onset)) continue;
                reaction = new Reaction { starts = now + (state.left < 0 ? state.left : state.onsetLeft),
                    recovers = now + state.left, initial = state.initial, target = state.target, strain = state.strain,
                    struggle = state.struggle >= 0 && state.struggle < 1 ? state.struggle : 0 };
            }
        }
    }
}

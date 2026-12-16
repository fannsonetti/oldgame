using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>How mushroom knowledge grows. Read from the knowledge catalog's <c>mushrooms</c> section (Resources/Knowledge).</summary>
    [Serializable] public sealed class MushroomLoreRules
    {
        /// <summary>Distinct strains compared before shapes, colours and patterns start to mean something.</summary>
        public int correlationStrains = 8;
        /// <summary>Compared strains of one family before its shapes are recognised.</summary>
        public int familyStrains = 2;
        /// <summary>How close another survivor must be to be watched while they eat and react.</summary>
        public float observeReach = 15;
        /// <summary>Experiences kept per strain.</summary>
        public int experiencesKept = 6;
        public int nameLength = 24;
    }

    /// <summary>One time a strain's effects were felt firsthand, or seen in another survivor. Only what was noticed is kept:
    /// how it reads is decided again each time, from what the survivor knows by then.</summary>
    [Serializable] public sealed class MushroomExperience
    {
        public int day;
        public bool witnessed;
        public string who;
        public List<MushroomProperty> noticed = new List<MushroomProperty>();
    }

    /// <summary>A survivor's evidence about one strain. The strain record is the survivor's own copy of what they handled;
    /// nothing in it is shown until the evidence earns it.</summary>
    [Serializable] public sealed class MushroomResearchEvidence
    {
        public string strainId, customName;
        public MushroomStrain strain;
        public bool examinedExterior, compared, consumedPersonally, observedAnotherSurvivor;
        /// <summary>What the survivor understood when they last examined it; -1 before the first look.</summary>
        public int examinedStage = -1;
        public int consumed;
        public List<MushroomExperience> experiences = new List<MushroomExperience>();
    }

    /// <summary>
    /// Mushroom research. Three tiers are kept apart: general knowledge (how many distinct strains have been compared, which
    /// colours and patterns are understood), family knowledge (which classifications' shapes are recognised) and strain
    /// knowledge (the evidence about one strain). Only strain evidence is stored; the general and family tiers follow from it,
    /// so they can never disagree with it. Identification needs comparison across strains and a firsthand dose.
    /// </summary>
    public static class MushroomResearch
    {
        public const string Examine = "examine", Compare = "compare";
        public static MushroomLoreRules Rules => KnowledgeCatalog.MushroomRules;

        static readonly string[] ClassWords = { "edible", "medicinal", "mildly dangerous", "highly dangerous", "psychoactive", "anomalous" };
        static readonly string[] RarityWords = { "common", "fairly common", "uncommon", "rare", "rare", "exceptionally rare" };
        static readonly string[] ColorMeanings =
        {
            "changes to the body's shape", "changes to movement and behaviour", "changes to the senses", "changes to hair, skin and the body's workings",
            "fire, light and heat", "harm and destruction", "unusual or mixed effects", "ordinary nourishment"
        };
        static readonly string[] PatternMeanings =
        {
            "a single, simple effect", "more than one effect", "effects that build up when eaten again", "effects that come on in stages",
            "changes to perception or behaviour", "unstable, possibly dangerous effects", "rare and potent effects"
        };
        static readonly string[] CultivationWords = { "grows in rich soil", "grows on dead wood", "needs specialist conditions", "conditions unknown" };

        public static string ClassWord(MushroomClass c) => ClassWords[(int)c];
        static string Lower(Enum e) => e.ToString().ToLowerInvariant();

        // ------------------------------------------------------------------ evidence
        public static MushroomResearchEvidence Evidence(KnowledgeState state, string strainId) =>
            string.IsNullOrEmpty(strainId) ? null : state?.mushroomEvidence?.Find(e => e.strainId == strainId);

        static MushroomResearchEvidence Record(KnowledgeState state, MushroomStrain strain)
        {
            state.mushroomEvidence ??= new List<MushroomResearchEvidence>();
            var e = Evidence(state, strain.id);
            if (e == null) state.mushroomEvidence.Add(e = new MushroomResearchEvidence { strainId = strain.id });
            e.strain = strain;
            e.experiences ??= new List<MushroomExperience>();
            return e;
        }

        // ------------------------------------------------------------------ derived knowledge
        public static int Compared(KnowledgeState s) => s?.mushroomEvidence?.Count(e => e.compared && e.strain != null) ?? 0;
        /// <summary>General knowledge: enough distinct strains compared for correlations to show.</summary>
        public static bool Insight(KnowledgeState s) => Compared(s) >= Rules.correlationStrains;
        /// <summary>Family knowledge: this classification's shapes are recognised.</summary>
        public static bool FamilyKnown(KnowledgeState s, MushroomClass c) =>
            Insight(s) && s.mushroomEvidence.Count(e => e.compared && e.strain != null && e.strain.classification == c) >= Rules.familyStrains;
        /// <summary>A colour's meaning is understood once compared strains of it have been eaten or seen eaten.</summary>
        public static bool ColorKnown(KnowledgeState s, MushroomColor c) =>
            Insight(s) && s.mushroomEvidence.Any(e => e.strain != null && e.strain.color == c && (e.consumedPersonally || e.observedAnotherSurvivor));
        /// <summary>A pattern's behaviour is only understood from a dose of one's own.</summary>
        public static bool PatternKnown(KnowledgeState s, MushroomPattern p) =>
            Insight(s) && s.mushroomEvidence.Any(e => e.strain != null && e.strain.pattern == p && e.consumedPersonally);

        /// <summary>How much the survivor understands about mushroom exteriors, for deciding whether a second look shows more.</summary>
        public static int Stage(KnowledgeState s)
        {
            if (!Insight(s)) return 0;
            int stage = 1;
            for (int c = 0; c < 6; c++) if (FamilyKnown(s, (MushroomClass)c)) stage++;
            for (int c = 0; c < 8; c++) if (ColorKnown(s, (MushroomColor)c)) stage++;
            for (int p = 0; p < 7; p++) if (PatternKnown(s, (MushroomPattern)p)) stage++;
            return stage;
        }

        public static bool Identified(KnowledgeState s, string strainId)
        {
            var e = Evidence(s, strainId);
            return e?.strain != null && e.examinedExterior && e.compared && e.consumedPersonally
                && FamilyKnown(s, e.strain.classification) && ColorKnown(s, e.strain.color) && PatternKnown(s, e.strain.pattern);
        }

        /// <summary>0..1: how far towards identification, for a short progress note.</summary>
        public static int Steps(KnowledgeState s, string strainId, out int total)
        {
            total = 6;
            var e = Evidence(s, strainId);
            if (e?.strain == null) return 0;
            return (e.examinedExterior ? 1 : 0) + (e.compared ? 1 : 0) + (e.consumedPersonally ? 1 : 0)
                + (FamilyKnown(s, e.strain.classification) ? 1 : 0) + (ColorKnown(s, e.strain.color) ? 1 : 0) + (PatternKnown(s, e.strain.pattern) ? 1 : 0);
        }

        // ------------------------------------------------------------------ actions
        /// <summary>Why a table action cannot run on this strain, or null.</summary>
        public static string Refusal(string lore, KnowledgeState s, MushroomStrain strain)
        {
            if (strain == null || !strain.Valid) return "This mushroom is too old to tell anything from";
            var e = Evidence(s, strain.id);
            if (lore == Examine)
                return e != null && e.examinedExterior && e.examinedStage >= Stage(s) ? "Nothing new to see until you know more" : null;
            if (lore == Compare)
            {
                if (e == null || !e.examinedExterior) return "Examine its exterior first";
                if (e.compared) return "Already compared with the others";
                return s.mushroomEvidence.Any(o => o != e && o.examinedExterior && o.strain != null) ? null : "Examine another kind of mushroom to compare it with";
            }
            return "Unknown mushroom study";
        }

        public static bool Done(string lore, KnowledgeState s, MushroomStrain strain)
        {
            var e = strain == null ? null : Evidence(s, strain.id);
            return lore == Compare ? e?.compared == true : e != null && e.examinedExterior && e.examinedStage >= Stage(s);
        }

        /// <summary>Applies a table action. Returns the line to show, or null if it taught nothing.</summary>
        public static string Study(KnowledgeState s, string lore, MushroomStrain strain)
        {
            if (Refusal(lore, s, strain) != null) return null;
            int before = Stage(s);
            var e = Record(s, strain);
            if (lore == Examine) { e.examinedExterior = true; e.examinedStage = before; return "Mushroom examined: " + Exterior(strain); }
            e.compared = true;
            int after = Stage(s);
            if (after > before && before == 0) return "You begin to see what shapes, colours and patterns have in common";
            if (after > before) return "Comparing specimens deepens your understanding of mushrooms";
            return $"Mushroom compared · {Compared(s)} kinds compared";
        }

        /// <summary>A firsthand dose and what was felt.</summary>
        public static void Consumed(KnowledgeState s, MushroomStrain strain, int day)
        {
            if (strain == null || !strain.Valid) return;
            var e = Record(s, strain);
            e.consumedPersonally = true; e.consumed++;
            Remember(e, new MushroomExperience { day = day, noticed = strain.Doses.Select(d => d.property).ToList() });
        }

        /// <summary>Another survivor seen eating it and reacting: only the visible effects are learned.</summary>
        public static void Observed(KnowledgeState s, MushroomStrain strain, string who, int day)
        {
            if (strain == null || !strain.Valid) return;
            var seen = strain.Doses.Select(d => d.property).Where(p => MushroomProperties.Get(p).Visible).ToList();
            var e = Record(s, strain);
            e.observedAnotherSurvivor = true;
            Remember(e, new MushroomExperience { day = day, witnessed = true, who = who, noticed = seen });
        }

        static void Remember(MushroomResearchEvidence e, MushroomExperience x)
        {
            e.experiences.Add(x);
            while (e.experiences.Count > Mathf.Max(1, Rules.experiencesKept)) e.experiences.RemoveAt(0);
        }

        /// <summary>Names an examined strain; an empty name clears it. False if the strain has not been examined.</summary>
        public static bool Name(KnowledgeState s, string strainId, string name)
        {
            var e = Evidence(s, strainId);
            if (e == null || !e.examinedExterior) return false;
            name = Clean(name);
            e.customName = string.IsNullOrEmpty(name) ? null : name;
            return true;
        }

        public static string Clean(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            var text = new string(name.Where(c => !char.IsControl(c) && c != '<' && c != '>').ToArray()).Trim();
            return text.Length > Rules.nameLength ? text.Substring(0, Rules.nameLength) : text;
        }

        // ------------------------------------------------------------------ what the survivor can say
        public static string Exterior(MushroomStrain strain) =>
            $"{ShapeWord(strain.shape)} shape, {Lower(strain.color)} with {PatternWord(strain.pattern)}";

        static string ShapeWord(ItemId shape)
        {
            var name = ForageArt.Get(shape)?.name ?? "Mushroom";
            foreach (var cut in new[] { " mushroom", " fungus" }) if (name.EndsWith(cut)) name = name.Substring(0, name.Length - cut.Length);
            return char.ToUpperInvariant(name[0]) + name.Substring(1).ToLowerInvariant();
        }

        static string PatternWord(MushroomPattern p) => p switch
        {
            MushroomPattern.Plain => "a plain cap",
            MushroomPattern.Glowing => "glowing marks",
            MushroomPattern.Spiral => "spiral markings",
            _ => Lower(p) + " markings",
        };

        /// <summary>The name a stack shows in tooltips for this survivor: their own name for it, its known kind, or just
        /// "Mushroom". Nothing the survivor has not learned shows.</summary>
        public static string DisplayName(KnowledgeState s, MushroomStrain strain)
        {
            if (strain == null) return "Mushroom";
            var e = Evidence(s, strain.id);
            if (!string.IsNullOrEmpty(e?.customName)) return e.customName;
            if (e == null || !e.examinedExterior) return "Mushroom";
            if (Identified(s, strain.id) && strain.Doses.Any()) return MushroomProperties.Get(strain.Doses.First().property).Name + " mushroom";
            return FamilyKnown(s, strain.classification) ? char.ToUpperInvariant(ClassWord(strain.classification)[0]) + ClassWord(strain.classification).Substring(1) + " mushroom" : "Mushroom";
        }

        /// <summary>Everything the survivor can tell about a strain, from all their evidence, read with what they know now.</summary>
        public static string Findings(KnowledgeState s, MushroomStrain strain)
        {
            var text = new StringBuilder();
            var e = Evidence(s, strain?.id);
            if (strain == null || e == null || !e.examinedExterior)
            {
                text.AppendLine("You have not looked closely at this one.");
                if (e != null) Experiences(text, s, e);
                return text.ToString().TrimEnd();
            }
            bool identified = Identified(s, strain.id);
            text.AppendLine(Exterior(strain) + ".");
            if (!Insight(s))
            {
                int compared = Compared(s);
                text.AppendLine(compared < 2 ? "On its own its look tells you little." : $"After {compared} kinds compared, no pattern stands out yet.");
            }
            else
            {
                text.AppendLine(FamilyKnown(s, strain.classification) ? $"Its shape marks it as {ClassWord(strain.classification)} ({RarityWords[(int)strain.classification]})."
                    : "You do not yet recognise this family of shapes.");
                text.AppendLine(ColorKnown(s, strain.color) ? $"{Cap(Lower(strain.color))} caps point to {ColorMeanings[(int)strain.color]}."
                    : $"You have not yet learned what {Lower(strain.color)} caps do.");
                text.AppendLine(PatternKnown(s, strain.pattern) ? $"Its markings mean {PatternMeanings[(int)strain.pattern]}."
                    : "You have not yet learned what these markings mean.");
            }
            if (identified)
            {
                text.AppendLine("<b>Identified</b>");
                foreach (var dose in strain.Doses)
                {
                    var d = MushroomProperties.Get(dose.property);
                    var timing = MushroomProperties.Timing(dose.property);
                    text.Append("· ").Append(d.Name).Append(": potency ").Append(dose.potency.ToString("0.00")).Append(", ")
                        .Append(Mathf.RoundToInt(dose.duration)).Append(" s");
                    if (dose.duration > 0) text.Append($" peak duration, onset {timing.Onset:0.#} s, builds up with each dose");
                    if (dose.dangerousThreshold > 0) text.Append(", dangerous at ").Append(dose.dangerousThreshold.ToString("0.0"))
                        .Append($" (about {Mathf.CeilToInt(dose.dangerousThreshold / Mathf.Max(.01f, dose.potency))} eaten close together)");
                    text.AppendLine();
                }
                text.AppendLine("Cultivation: " + CultivationWords[(int)strain.cultivation] + ".");
            }
            else
            {
                int steps = Steps(s, strain.id, out int total);
                text.AppendLine($"Identification {steps} of {total}: " + string.Join(", ", Missing(s, e)) + ".");
            }
            Experiences(text, s, e);
            return text.ToString().TrimEnd();
        }

        static IEnumerable<string> Missing(KnowledgeState s, MushroomResearchEvidence e)
        {
            if (!e.compared) yield return "compare it with other kinds";
            if (!e.consumedPersonally) yield return "eat one yourself";
            if (!Insight(s)) yield return $"compare {Rules.correlationStrains} kinds in all";
            else
            {
                if (!FamilyKnown(s, e.strain.classification)) yield return "compare more of its shape family";
                if (!ColorKnown(s, e.strain.color)) yield return "learn what its colour does";
                if (!PatternKnown(s, e.strain.pattern)) yield return "eat one with these markings";
            }
        }

        static void Experiences(StringBuilder text, KnowledgeState s, MushroomResearchEvidence e)
        {
            if (e.experiences == null || e.experiences.Count == 0) return;
            bool colour = e.strain != null && ColorKnown(s, e.strain.color), identified = Identified(s, e.strainId);
            text.AppendLine("<b>Experiences</b>");
            foreach (var x in e.experiences)
            {
                string when = "Day " + (x.day + 1) + ": ";
                var lines = (x.noticed ?? new List<MushroomProperty>()).Select(p => MushroomProperties.Get(p)).Where(d => d.Id != MushroomProperty.None).Select(d =>
                    identified ? d.Name + " — " + (x.witnessed ? d.Seen : d.Felt)
                    : colour || x.witnessed ? (x.witnessed ? d.Seen : d.Felt) : $"something affected your {d.Region}").Distinct().ToArray();
                string what = lines.Length == 0 ? (x.witnessed ? "nothing visible happened" : "you felt nothing you could name") : string.Join("; ", lines);
                text.AppendLine(when + (x.witnessed ? (string.IsNullOrEmpty(x.who) ? "Another survivor" : x.who) + " ate it: " : "") + what);
            }
        }

        static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        /// <summary>The local survivor's knowledge, for tooltips that have no survivor at hand.</summary>
        public static KnowledgeState Local => localKnowledge ? localKnowledge.State : null;
        static PlayerKnowledge localKnowledge;
        internal static void BindLocal(PlayerKnowledge knowledge) => localKnowledge = knowledge;

        public static string Name(ItemStack stack) =>
            ForageArt.IsMushroom(stack.item) ? DisplayName(Local, stack.mushroom) : Items.Get(stack.item).name;
    }
}

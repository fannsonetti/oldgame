using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Something a survivor can come to understand: a property (what one material can do), a technique (a way of working
    /// that carries over to other materials) or a concept (what a kind of equipment or structure is for).</summary>
    [Serializable] public sealed class Discovery
    {
        public string id, kind, item, name, about;
        /// <summary>Known to every survivor from the start.</summary>
        public bool known;
        /// <summary>Older ids (discoveries, engrams or technologies) whose owners knew this before it had a name of its own.</summary>
        public string[] legacy;
        public bool Property => kind == "property";
        public ItemId Material => !string.IsNullOrEmpty(item) && Enum.TryParse(item, out ItemId id) ? id : ItemId.None;
    }

    /// <summary>A kind of research instrument (percussion, cutting...), or a condition of the table's surroundings (fire).</summary>
    [Serializable] public sealed class Capability { public string id, name, about; }

    /// <summary>A made tool that fits one kind of instrument slot on a research table. Experiments name the tools that suit them. Durable tools wear when used.</summary>
    [Serializable] public sealed class Instrument
    {
        public string item, use;
        public int wear;
        public ItemId Item => (ItemId)Enum.Parse(typeof(ItemId), item);
    }

    /// <summary>A research station: a building with one sample slot and one slot per kind of instrument (a capability each).
    /// Later ages add stations of higher tiers with other instruments.</summary>
    [Serializable] public sealed class ResearchStation
    {
        public string id, building, name;
        public int tier = 1;
        public string[] instruments;
    }

    /// <summary>What is left to study when a strange structure is broken up.</summary>
    [Serializable] public sealed class Salvage
    {
        public string fragment;
        public string[] buildings;
        public ItemId Fragment => (ItemId)Enum.Parse(typeof(ItemId), fragment);
    }

    /// <summary>A tool that breaks up structures, and how much of their health one blow takes.</summary>
    [Serializable] public sealed class Wrecker
    {
        public string item;
        public int damage;
        public ItemId Item => (ItemId)Enum.Parse(typeof(ItemId), item);
    }

    public enum ExperimentOutcome { Preserve, Damage, Destroy, Transform }

    /// <summary>
    /// One test of one sample. It needs suitable instruments, sometimes a condition of the table's surroundings (<c>needs</c>: fire),
    /// a station tier and earlier discoveries; it can keep, damage, destroy or transform the sample, hands the researcher what is left over and reveals discoveries.
    /// </summary>
    [Serializable] public sealed class Experiment
    {
        public string id, name, about, sample, outcome, into;
        /// <summary>A mushroom study (<c>examine</c> or <c>compare</c>, see MushroomResearch): it reveals evidence about the strain on the table rather than discoveries.</summary>
        public string lore;
        public bool Lore => !string.IsNullOrEmpty(lore);
        public string[] needs, requires, reveals;
        /// <summary>Instruments that suit this test. Those of one kind are alternatives; every kind named must be installed.</summary>
        public string[] tools;
        public ItemId[] Tools;
        /// <summary>The kinds of instrument it takes, each with the tools that suit.</summary>
        public IEnumerable<IGrouping<string, ItemId>> Instruments => Tools.GroupBy(t => KnowledgeCatalog.InstrumentFor(t).use);
        public CraftAmount[] byproducts;
        public int tier = 1;
        public float seconds;
        public ItemId Sample => (ItemId)Enum.Parse(typeof(ItemId), sample);
        public ItemId Into => string.IsNullOrEmpty(into) ? ItemId.None : (ItemId)Enum.Parse(typeof(ItemId), into);
        public ExperimentOutcome Outcome => outcome == "damage" ? ExperimentOutcome.Damage : outcome == "destroy" ? ExperimentOutcome.Destroy
            : outcome == "transform" ? ExperimentOutcome.Transform : ExperimentOutcome.Preserve;
    }

    /// <summary>
    /// A practical application a survivor learns: recipes and buildings name it in their <c>research</c> field. It is learnable
    /// once every discovery in <c>requires</c> and every engram in <c>after</c> is known, in whatever order they came; nothing is
    /// spent. Each engram names exactly the knowledge it applies, so understanding carries over between materials without
    /// combining everything with everything. It shows itself once everything in <c>reveal</c> is known, or, with none listed, once
    /// any of its requirements that is not common knowledge is. (A cast copper axe would require hafting, the axe's own
    /// properties and the casting technique, and be revealed by casting: melting copper alone would show nothing.)
    /// </summary>
    [Serializable] public sealed class Engram
    {
        public string id, name, about, icon;
        public int age = 1;
        /// <summary>Survivor level it can be unlocked from, for one engram point. 0: free.</summary>
        public int level;
        public bool known;
        public string[] requires, after, reveal, legacy;
    }

    [Serializable] public sealed class TechnologyAge
    {
        public int number;
        public string name;
        /// <summary>Engrams that open this age. An age above I with none listed cannot be reached yet.</summary>
        public string[] requires;
    }

    public enum EngramStatus { Undiscovered, Locked, Available, Learned }

    /// <summary>Every age, discovery, instrument, experiment and engram, read from Resources/Knowledge (one file per age).</summary>
    public static class KnowledgeCatalog
    {
        [Serializable] sealed class Catalog
        {
            public TechnologyAge[] ages; public ResearchStation[] stations; public Capability[] capabilities; public Instrument[] instruments;
            public Discovery[] discoveries; public Experiment[] experiments; public Engram[] engrams;
            public Salvage[] salvage; public Wrecker[] wreckers;
            public MushroomLoreRules mushrooms;
        }

        public static readonly TechnologyAge[] Ages;
        public static readonly ResearchStation[] Stations;
        public static readonly Capability[] Capabilities;
        public static readonly Instrument[] Instruments;
        public static readonly Discovery[] Discoveries;
        public static readonly Experiment[] Experiments;
        public static readonly Engram[] Engrams;
        public static readonly Salvage[] Salvages;
        public static readonly Wrecker[] Wreckers;
        /// <summary>How mushroom knowledge grows; the first catalog with a <c>mushrooms</c> section sets it.</summary>
        public static readonly MushroomLoreRules MushroomRules;
        static readonly Dictionary<string, Discovery> discoveries = new Dictionary<string, Discovery>(StringComparer.Ordinal);
        static readonly Dictionary<string, Experiment> experiments = new Dictionary<string, Experiment>(StringComparer.Ordinal);
        static readonly Dictionary<string, Engram> engrams = new Dictionary<string, Engram>(StringComparer.Ordinal);
        static readonly string[] Roman = { "", "I", "II", "III", "IV", "V", "VI", "VII" };

        static KnowledgeCatalog()
        {
            var catalogs = Resources.LoadAll<TextAsset>("Knowledge").OrderBy(asset => asset.name, StringComparer.Ordinal)
                .Select(asset =>
                {
                    try { var c = JsonUtility.FromJson<Catalog>(asset.text); if (c != null && !asset.text.Contains("\"mushrooms\"")) c.mushrooms = null; return c; }
                    catch (ArgumentException error) { Debug.LogError($"[Primal] Cannot read knowledge catalog {asset.name}: {error.Message}"); return null; }
                })
                .Where(catalog => catalog != null).ToArray();
            T[] All<T>(Func<Catalog, T[]> pick) => catalogs.SelectMany(c => pick(c) ?? Array.Empty<T>()).Where(x => x != null).ToArray();

            Ages = All(c => c.ages).Where(a => a.number >= 1).GroupBy(a => a.number).Select(g => g.First()).OrderBy(a => a.number).ToArray();
            foreach (var age in Ages) age.requires ??= Array.Empty<string>();
            Capabilities = All(c => c.capabilities);
            var capability = new HashSet<string>(Capabilities.Select(c => c.id));
            Stations = All(c => c.stations).Where(s => Check(!string.IsNullOrEmpty(s.id) && s.tier >= 1 && s.instruments != null && s.instruments.All(capability.Contains)
                && s.instruments.Length < ResearchTable.Capacity, "research station " + s.id)).OrderBy(s => s.tier).ToArray();
            Instruments = All(c => c.instruments).Where(i => Check(ValidItem(i.item) && capability.Contains(i.use) && i.wear >= 0 && Items.Get(i.Item).kind != "Material",
                "instrument " + i.item)).GroupBy(i => i.item).Select(g => g.First()).ToArray();
            Salvages = All(c => c.salvage).Where(s => Check(ValidItem(s.fragment) && s.buildings != null, "salvage " + s.fragment)).ToArray();
            Wreckers = All(c => c.wreckers).Where(w => Check(ValidItem(w.item) && w.damage > 0, "wrecker " + w.item)).ToArray();
            MushroomRules = catalogs.Select(c => c.mushrooms).FirstOrDefault(m => m != null) ?? new MushroomLoreRules();

            foreach (var d in All(c => c.discoveries))
            {
                d.legacy ??= Array.Empty<string>();
                if (Check(!string.IsNullOrEmpty(d.id) && !string.IsNullOrEmpty(d.name) && (d.kind == "technique" || d.kind == "concept" || d.Property && ValidItem(d.item))
                    && !discoveries.ContainsKey(d.id), "discovery " + d.id)) discoveries.Add(d.id, d);
            }
            Discoveries = discoveries.Values.ToArray();

            foreach (var e in All(c => c.experiments))
            {
                e.needs ??= Array.Empty<string>(); e.tools ??= Array.Empty<string>(); e.requires ??= Array.Empty<string>(); e.reveals ??= Array.Empty<string>();
                e.byproducts ??= Array.Empty<CraftAmount>();
                bool lore = !string.IsNullOrEmpty(e.lore);
                bool ok = !string.IsNullOrEmpty(e.id) && !experiments.ContainsKey(e.id) && ValidItem(e.sample) && e.seconds > 0 && (e.reveals.Length > 0 || lore)
                    && (!lore || e.sample == nameof(ItemId.Mushroom) && (e.lore == MushroomResearch.Examine || e.lore == MushroomResearch.Compare) && e.outcome == "preserve")
                    && e.needs.All(capability.Contains) && e.tools.All(t => Instruments.Any(i => i.item == t)) && e.requires.Concat(e.reveals).All(discoveries.ContainsKey)
                    && e.byproducts.All(b => b != null && ValidItem(b.item) && b.count > 0)
                    && (e.Outcome == ExperimentOutcome.Transform ? ValidItem(e.into) : string.IsNullOrEmpty(e.into) || ValidItem(e.into))
                    && (e.outcome == "preserve" || e.outcome == "damage" || e.outcome == "destroy" || e.outcome == "transform");
                if (!Check(ok, "experiment " + e.id)) continue;
                e.Tools = e.tools.Select(t => (ItemId)Enum.Parse(typeof(ItemId), t)).ToArray();
                experiments.Add(e.id, e);
            }
            Experiments = experiments.Values.ToArray();

            foreach (var g in All(c => c.engrams))
            {
                g.requires ??= Array.Empty<string>(); g.after ??= Array.Empty<string>(); g.reveal ??= Array.Empty<string>(); g.legacy ??= Array.Empty<string>();
                bool ok = !string.IsNullOrEmpty(g.id) && !string.IsNullOrEmpty(g.name) && g.age >= 1 && !engrams.ContainsKey(g.id)
                    && g.requires.All(discoveries.ContainsKey) && g.reveal.All(g.requires.Contains);
                if (Check(ok, "engram " + g.id)) engrams.Add(g.id, g);
            }
            // earlier engrams must exist and be of the same or an earlier age
            foreach (var g in engrams.Values.ToArray())
                if (!Check(g.after.All(a => engrams.TryGetValue(a, out var p) && p != g && p.age <= g.age), "engram prerequisites of " + g.id)) engrams.Remove(g.id);
            Engrams = engrams.Values.ToArray();
        }

        static bool Check(bool ok, string what) { if (!ok) Debug.LogError("[Primal] Invalid " + what); return ok; }
        static bool ValidItem(string item) => Enum.TryParse(item, out ItemId id) && id.ToString() == item && id != ItemId.None && Items.Known(id);

        /// <summary>Logs every research key a recipe or building names that no engram defines.</summary>
        public static void Validate()
        {
            foreach (var r in Recipe.All) if (!string.IsNullOrEmpty(r.research) && Engram(r.research) == null) Debug.LogError($"[Primal] Recipe {r.id} needs unknown engram {r.research}");
            foreach (var d in BuildingDefinition.All) if (!string.IsNullOrEmpty(d.research) && Engram(d.research) == null) Debug.LogError($"[Primal] Building {d.id} needs unknown engram {d.research}");
            foreach (var b in Salvages.SelectMany(s => s.buildings)) if (!BuildingDefinition.Find(b)) Debug.LogError($"[Primal] Salvage names unknown building {b}");
        }

        /// <summary>The fragment a broken-up structure leaves, or None.</summary>
        public static ItemId FragmentOf(string building) => Salvages.FirstOrDefault(s => Array.IndexOf(s.buildings, building) >= 0)?.Fragment ?? ItemId.None;
        /// <summary>Damage one blow of a tool does to a structure; 0 for things that cannot break one up.</summary>
        public static int WreckingPower(ItemId tool) => Wreckers.FirstOrDefault(w => w.Item == tool)?.damage ?? 0;

        public static Discovery Discovery(string id) => id != null && discoveries.TryGetValue(id, out var d) ? d : null;
        public static Experiment Experiment(string id) => id != null && experiments.TryGetValue(id, out var e) ? e : null;
        public static Engram Engram(string id) => id != null && engrams.TryGetValue(id, out var g) ? g : null;
        public static string Name(string id) => Engram(id)?.name ?? Discovery(id)?.name ?? id;
        public static Instrument InstrumentFor(ItemId item) => Instruments.FirstOrDefault(i => i.Item == item);
        public static ResearchStation StationFor(string building) => Stations.FirstOrDefault(s => s.building == building);
        public static string CapabilityName(string id) => Capabilities.FirstOrDefault(c => c.id == id)?.name ?? id;
        /// <summary>Something an older people left, rather than a material.</summary>
        public static bool Artifact(ItemId item) => Items.Get(item).kind?.StartsWith("Artifact") == true;
        /// <summary>Every mushroom shape is studied as a mushroom.</summary>
        public static ItemId Sample(ItemId item) => ForageArt.IsMushroom(item) ? ItemId.Mushroom : item;
        public static bool Researchable(ItemId item) => Experiments.Any(e => e.Sample == Sample(item));
        public static IEnumerable<Experiment> On(ItemId item) => Experiments.Where(e => e.Sample == Sample(item));
        /// <summary>The experiments that can reveal a discovery.</summary>
        public static IEnumerable<Experiment> Revealing(string discovery) => Experiments.Where(e => Array.IndexOf(e.reveals, discovery) >= 0);

        public static string AgeName(int number)
        {
            var age = Ages.FirstOrDefault(a => a.number == number);
            string numeral = number > 0 && number < Roman.Length ? Roman[number] : number.ToString();
            return age == null ? "Age " + numeral : $"Age {numeral} · {age.name}";
        }

        public static IEnumerable<Recipe> Recipes(Engram engram) => Recipe.All.Where(r => r.research == engram.id);
        public static IEnumerable<BuildingDefinition> Buildings(Engram engram) => BuildingDefinition.All.Where(d => d.research == engram.id);

        /// <summary>What the engram lets a survivor make or build.</summary>
        public static string[] Unlocks(Engram engram) =>
            Recipes(engram).Select(r => r.Name).Concat(Buildings(engram).Select(d => d.displayName + " (build)")).Distinct().ToArray();

        /// <summary>Engrams that build on a discovery, for the research table's findings.</summary>
        public static IEnumerable<Engram> Using(string discovery) => Engrams.Where(g => Array.IndexOf(g.requires, discovery) >= 0);

        /// <summary>An item that pictures the engram (a building's engram pictures the hammer that builds it).</summary>
        public static ItemId Icon(Engram engram)
        {
            if (IconItem(engram.icon) is var item && item != ItemId.None) return item;
            var recipe = Recipes(engram).FirstOrDefault();
            return recipe != null ? recipe.outputs[0].Item : ItemId.WoodHammer;
        }

        /// <summary>The building an engram's icon shows, or null.</summary>
        public static BuildingDefinition IconBuilding(Engram engram) => IconBuilding(engram.icon);
        public static BuildingDefinition IconBuilding(string icon) =>
            icon != null && icon.StartsWith("building:") ? BuildingDefinition.Find(icon.Substring(9)) : null;
        public static ItemId IconItem(string icon) => !string.IsNullOrEmpty(icon) && Enum.TryParse(icon, out ItemId item) ? item : ItemId.None;
    }

    /// <summary>What one survivor understands and can make. Saved with the world: the file owner's in SaveData, guests' in their
    /// Survivor. In a shared world the host owns every copy; guests are sent theirs whenever it changes.</summary>
    [Serializable] public sealed class KnowledgeState
    {
        /// <summary>Discoveries made (properties, techniques and concepts). Ones known to everyone are not listed.</summary>
        public List<string> discovered = new List<string>();
        /// <summary>Engrams learned. Ones known to everyone are not listed.</summary>
        public List<string> learned = new List<string>();
        /// <summary>Artifacts (item names) this survivor has studied, for the findings.</summary>
        public List<string> studied = new List<string>();
        /// <summary>Personal exterior and experimental evidence, keyed by persistent strain ID.</summary>
        public List<MushroomResearchEvidence> mushroomEvidence = new List<MushroomResearchEvidence>();
        /// <summary>Before version 4: the abstract technologies. Read once on upgrade, then emptied.</summary>
        public List<string> known = new List<string>();
        /// <summary>Experience from gathering and crafting; levels and engram points follow from it.</summary>
        public double xp;
        /// <summary>Significant locations already rewarded (landmark ids; places from Progression.json are negative).</summary>
        public List<int> found = new List<int>();

        public static int MaxLevel => Progression.MaxLevel;
        public static double XpFor(int level) => Progression.XpFor(level);
        // the slack absorbs rounding in sums of fractional rewards
        public int Level { get { int level = 1; while (level < MaxLevel && xp + 1e-6 >= XpFor(level + 1)) level++; return level; } }
        public int Points => Math.Max(0, Level * Progression.Rules.pointsPerLevel - learned.Count(id => KnowledgeCatalog.Engram(id)?.level > 0));
        /// <summary>Adds experience; true when it reached a new level.</summary>
        public bool Gain(double amount) { int before = Level; xp = Math.Min(xp + amount, XpFor(MaxLevel)); return Level > before; }

        /// <summary>What still stands between this survivor and the engram; null if nothing does.</summary>
        public string LockReason(Engram engram)
        {
            if (engram.level > Level) return "Reach level " + engram.level;
            var first = engram.after.FirstOrDefault(g => !Knows(g));
            if (first != null) return "Unlock " + KnowledgeCatalog.Name(first) + " first";
            return engram.level > 0 && Points < 1 ? "No engram points: gain a level" : null;
        }

        /// <summary>Does this survivor know the engram (or research key) <paramref name="engram"/>?</summary>
        public bool Knows(string engram)
        {
            if (string.IsNullOrEmpty(engram)) return true;
            var g = KnowledgeCatalog.Engram(engram);
            return g != null && (g.known || learned.Contains(engram));
        }

        public bool Discovered(string id)
        {
            if (string.IsNullOrEmpty(id)) return true;
            var d = KnowledgeCatalog.Discovery(id);
            return d != null && (d.known || discovered.Contains(id));
        }

        /// <summary>The highest age whose opening engrams are all known.</summary>
        public int Age
        {
            get
            {
                int age = 1;
                foreach (var next in KnowledgeCatalog.Ages)
                    if (next.number > age)
                    {
                        if (next.number != age + 1 || next.requires.Length == 0 || !next.requires.All(Knows)) break;
                        age = next.number;
                    }
                return age;
            }
        }

        public EngramStatus Status(Engram engram) =>
            Knows(engram.id) ? EngramStatus.Learned : LockReason(engram) == null ? EngramStatus.Available : EngramStatus.Locked;

        /// <summary>Whether this survivor understands enough to imagine the engram at all.</summary>
        public bool Revealed(Engram engram)
        {
            if (engram.reveal.Length > 0) return engram.reveal.All(Discovered);
            var own = engram.requires.Where(d => KnowledgeCatalog.Discovery(d)?.known != true).ToArray();
            return own.Length == 0 || own.Any(Discovered);
        }

        /// <summary>The discoveries and earlier engrams this survivor still lacks for the engram.</summary>
        public List<string> Missing(Engram engram)
        {
            var missing = new List<string>();
            foreach (var d in engram.requires) if (!Discovered(d)) missing.Add(d);
            foreach (var g in engram.after) if (!Knows(g)) missing.Add(g);
            return missing;
        }

        internal CraftProgress Progress(bool creative) => creative ? CraftProgress.All : new CraftProgress(Age, Knows);

        /// <summary>Everything of the given age and below, with the discoveries it rests on.</summary>
        public static KnowledgeState Through(int age)
        {
            var state = new KnowledgeState();
            foreach (var g in KnowledgeCatalog.Engrams) if (g.age <= age) state.Grant(g);
            return state;
        }

        /// <summary>Learns an engram together with everything it requires, so the record stays consistent.</summary>
        public void Grant(Engram engram)
        {
            if (engram == null) return;
            foreach (var d in engram.requires) if (!Discovered(d)) discovered.Add(d);
            foreach (var g in engram.after) if (!Knows(g)) Grant(KnowledgeCatalog.Engram(g));
            if (!Knows(engram.id)) learned.Add(engram.id);
        }

        /// <summary>Carries an older record over: technologies, discoveries and engrams that were renamed or split give what took
        /// their place, and everything learned brings the knowledge it now rests on. Run once, when the save's version changes
        /// (<paramref name="from"/>). Since version 5 only ids that are gone are replaced: the rest mean what they say.</summary>
        public void Upgrade(int from)
        {
            bool Counts(string id) => from < 5 || KnowledgeCatalog.Discovery(id) == null && KnowledgeCatalog.Engram(id) == null;
            discovered ??= new List<string>(); learned ??= new List<string>(); known ??= new List<string>(); studied ??= new List<string>();
            var all = new HashSet<string>(discovered.Concat(learned).Concat(known));
            var old = new HashSet<string>(all.Where(Counts));
            foreach (var d in KnowledgeCatalog.Discoveries) if (!Discovered(d.id) && d.legacy.Any(old.Contains)) discovered.Add(d.id);
            foreach (var g in KnowledgeCatalog.Engrams) if (all.Contains(g.id) || g.legacy.Any(old.Contains)) Grant(g);
            known.Clear();
            var valid = Checked(); discovered = valid.discovered; learned = valid.learned;
        }

        /// <summary>Records everything an experiment shows.</summary>
        /// <summary>Records everything an experiment shows. A mushroom study needs the strain on the table; it returns the line it
        /// earns (null for an ordinary experiment, or a study that taught nothing).</summary>
        public string Study(Experiment e, MushroomStrain sample = null)
        {
            if (e.Lore) return MushroomResearch.Study(this, e.lore, sample);
            foreach (var d in e.reveals) if (!Discovered(d)) discovered.Add(d);
            if (KnowledgeCatalog.Artifact(e.Sample) && !studied.Contains(e.sample)) studied.Add(e.sample);
            return null;
        }

        /// <summary>Console: <c>all</c>, <c>reset</c>, or one engram (with what it builds on) or discovery by id or name.</summary>
        public string Command(string word)
        {
            string Bare(string s) => s.ToLowerInvariant().Replace(" ", "").Replace("_", "").Replace(".", "");
            if (Bare(word).StartsWith("level") && int.TryParse(Bare(word).Substring(5), out int level))
            {
                xp = XpFor(Math.Max(1, Math.Min(level, MaxLevel)));
                return $"Level {Level}, {Points} engram points.";
            }
            if (Bare(word) == "all")
            {
                xp = XpFor(MaxLevel);
                learned = Through(int.MaxValue).learned;
                discovered = KnowledgeCatalog.Discoveries.Where(d => !d.known).Select(d => d.id).ToList();
                studied = KnowledgeCatalog.Experiments.Select(e => e.Sample).Distinct().Where(KnowledgeCatalog.Artifact).Select(i => i.ToString()).ToList();
                return $"Learned {learned.Count} engrams and {discovered.Count} discoveries.";
            }
            if (Bare(word) == "reset") { xp = 0; found.Clear(); learned.Clear(); discovered.Clear(); studied.Clear(); mushroomEvidence?.Clear(); return "Forgot every engram, discovery and mushroom."; }
            var engram = KnowledgeCatalog.Engrams.FirstOrDefault(g => Bare(g.id) == Bare(word) || Bare(g.name) == Bare(word));
            if (engram != null)
            {
                if (Knows(engram.id)) return "Already known: " + engram.name + ".";
                Grant(engram);
                return "Learned " + engram.name + " and what it builds on.";
            }
            var match = KnowledgeCatalog.Discoveries.FirstOrDefault(d => Bare(d.id) == Bare(word) || Bare(d.name) == Bare(word));
            if (match == null) return "Unknown engram or discovery: " + word;
            if (!Discovered(match.id)) discovered.Add(match.id);
            return "Discovered " + match.name + ".";
        }

        /// <summary>A copy trimmed to real entries.</summary>
        public KnowledgeState Checked() => new KnowledgeState
        {
            xp = Math.Max(0, xp),
            found = found?.Distinct().ToList() ?? new List<int>(),
            discovered = (discovered ?? new List<string>()).Where(id => KnowledgeCatalog.Discovery(id) != null).Distinct().ToList(),
            learned = (learned ?? new List<string>()).Where(id => KnowledgeCatalog.Engram(id) != null).Distinct().ToList(),
            studied = (studied ?? new List<string>()).Distinct().ToList(),
            mushroomEvidence = mushroomEvidence?.Where(e => e != null && !string.IsNullOrEmpty(e.strainId)).ToList()
                ?? new List<MushroomResearchEvidence>(),
        };
    }
}

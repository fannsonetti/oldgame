using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// The local survivor's knowledge: discoveries made at research tables and the engrams learned from them. Alone or as host
    /// it changes here; a guest asks the host, which owns every survivor's record and sends it back whenever it changes.
    /// </summary>
    [RequireComponent(typeof(Inventory))]
    public sealed class PlayerKnowledge : MonoBehaviour
    {
        public const float TeachReach = 6;
        public KnowledgeState State { get; private set; } = new KnowledgeState();
        /// <summary>Bumped on every change, so pages can tell when to rebuild.</summary>
        public int Version { get; private set; }
        /// <summary>Other survivors close enough to be taught.</summary>
        public int Nearby { get; private set; }
        public event Action Changed;
        /// <summary>Something worth a line on screen: the text and what pictures it.</summary>
        public event Action<string, Texture> Noticed;
        /// <summary>Set in a shared world: tells survivors nearby about an engram.</summary>
        internal Action<string> Teach;
        /// <summary>Set on guests: ask the host to learn an engram.</summary>
        internal Action<string> RequestLearn;
        /// <summary>Set on guests: ask the host to record a mushroom eaten (strain) or named (strain id, name).</summary>
        internal Action<MushroomStrain> RequestEaten;
        internal Action<string, string> RequestName;
        /// <summary>Set by the host: shows a mushroom this survivor ate to everyone close enough to see it.</summary>
        internal Action<MushroomStrain> ShowEaten;

        AnatomicalHealth health;
        float nextLook;
        bool local;
        AnimalField animals;
        LandmarkWorld landmarks;
        BuildingWorld buildings;
        /// <summary>Set by the host: passes a share of this survivor's experience to those nearby.</summary>
        internal Action<double> Share;

        bool Creative => health && health.creative;
        public bool Allows(string engram) => Creative || State.Knows(engram);
        internal CraftProgress Unlocked => State.Progress(Creative);

        public void Bind(KnowledgeState saved)
        {
            State = saved ?? new KnowledgeState();
            State.found ??= new System.Collections.Generic.List<int>();
            local = true;
            BuildingDefinition.Researched = Allows;
            Touch();
        }

        void Awake() { health = GetComponent<AnatomicalHealth>(); MushroomResearch.BindLocal(this); }

        void OnDestroy()
        {
            if (animals) animals.Slain -= OnSlain;
            if (buildings) buildings.Built -= OnBuilt;
            if (BuildingDefinition.Researched == (Func<string, bool>)Allows) BuildingDefinition.Researched = null;
        }

        void Touch() { Version++; Changed?.Invoke(); }

        void Update()
        {
            if (Time.time < nextLook) return;
            nextLook = Time.time + .5f;
            if (local) Explore();
            int near = 0;
            if (Teach != null)
                foreach (var other in FindObjectsOfType<PlayerMotor>())
                    if (other.gameObject != gameObject && !other.GetComponent<BruiserBody>()
                        && (other.transform.position - transform.position).sqrMagnitude <= TeachReach * TeachReach) near++;
            if (near != Nearby) { Nearby = near; Touch(); }
        }

        /// <summary>A line from the host about this survivor's knowledge (a lesson, a refusal).</summary>
        internal void Say(string line) => Noticed?.Invoke(line, null);

        static string Key
        {
            get { foreach (var b in GameSettings.Data.bindings) if (b.action == "Knowledge") return b.key.ToString(); return "Knowledge"; }
        }

        // ------------------------------------------------------------------ discoveries
        /// <summary>Takes in what an experiment shows (alone, or the host's own survivor) and says what they open up.</summary>
        public void Study(Experiment e, MushroomStrain sample = null)
        {
            var before = Snapshot();
            string line = State.Study(e, sample);
            Announce(before);
            if (line != null) Noticed?.Invoke(line, FindingIcons.Category("property"));
        }

        internal void Discover(string id)
        {
            if (KnowledgeCatalog.Discovery(id) == null || State.Discovered(id)) return;
            var before = Snapshot();
            State.discovered.Add(id);
            Announce(before);
        }

        /// <summary>Experience for this survivor (alone or the host's own; the host counts guests' in their records).</summary>
        public void Gain(double amount, bool share = true)
        {
            if (RequestLearn != null || amount <= 0) return;
            if (State.Gain(amount)) LevelUp();
            Version++; // the pages show the experience; nothing else needs telling
            if (share) Share?.Invoke(amount);
        }

        // the lone player's (or host's) own kills and discoveries; a guest's are counted by the host
        void Explore()
        {
            if (RequestLearn != null) return;
            if (!animals && (animals = FindObjectOfType<AnimalField>())) animals.Slain += OnSlain;
            if (!buildings && (buildings = BuildingWorld.Instance)) buildings.Built += OnBuilt;
            if (!landmarks) landmarks = FindObjectOfType<LandmarkWorld>();
            double xp = Progression.Discover(State, transform.position, landmarks, out var name);
            if (xp <= 0) return;
            Noticed?.Invoke($"Discovered {name} · {xp:0.#} XP", FindingIcons.Category("concept"));
            Gain(xp, false);
        }

        void OnBuilt(BuildingPiece piece, string actor) { if (string.IsNullOrEmpty(actor)) Gain(Progression.Build(piece.def)); }
        void OnSlain(Animal animal) { if (animal.hunter == null) Gain(Progression.Kill(animal)); }

        void LevelUp()
        {
            Noticed?.Invoke($"Level {State.Level} · {State.Points} engram points  [{Key}]", FindingIcons.Category("concept"));
            Touch();
        }

        // ------------------------------------------------------------------ mushrooms
        static int Day => SaveSystem.Current?.daysSurvived ?? 0;

        /// <summary>A firsthand dose: its experience is recorded (by the host for a guest) and shown to survivors watching.</summary>
        public void Eaten(MushroomStrain strain)
        {
            if (strain == null || !strain.Valid) return;
            if (RequestEaten != null) { RequestEaten(strain); return; }
            MushroomResearch.Consumed(State, strain, Day);
            Noticed?.Invoke("Mushroom eaten · experience recorded", ItemIcons.Get(new ItemStack { item = strain.shape, count = 1, mushroom = strain }));
            Touch();
            ShowEaten?.Invoke(strain);
        }

        /// <summary>Host side: this survivor watched <paramref name="who"/> eat a mushroom and react.</summary>
        internal void Watched(MushroomStrain strain, string who)
        {
            MushroomResearch.Observed(State, strain, who, Day);
            Noticed?.Invoke($"You watched {who} eat a mushroom", ItemIcons.Get(new ItemStack { item = strain.shape, count = 1, mushroom = strain }));
            Touch();
        }

        public bool NameMushroom(string strainId, string name)
        {
            if (MushroomResearch.Evidence(State, strainId)?.examinedExterior != true) return false;
            if (RequestName != null) { RequestName(strainId, MushroomResearch.Clean(name) ?? ""); return true; }
            MushroomResearch.Name(State, strainId, name);
            Touch();
            return true;
        }


        /// <summary>A guest's record, as the host now holds it.</summary>
        internal void Replace(KnowledgeState state)
        {
            var before = Snapshot();
            int level = State.Level;
            State = state.Checked();
            Announce(before);
            if (State.Level > level) LevelUp();
        }

        (HashSet<string> found, HashSet<string> studied, HashSet<string> learned, HashSet<string> open) Snapshot() =>
            (new HashSet<string>(State.discovered), new HashSet<string>(State.studied), new HashSet<string>(State.learned),
             new HashSet<string>(KnowledgeCatalog.Engrams.Where(g => State.Status(g) == EngramStatus.Available).Select(g => g.id)));

        /// <summary>The engrams knowledge has just brought within reach, for one line however many there are.</summary>
        static string Within(List<Engram> open) => open.Count == 1 ? "Engram within reach: " + open[0].name
            : "Engrams within reach: " + string.Join(", ", open.Take(3).Select(g => g.name)) + (open.Count > 3 ? $" and {open.Count - 3} more" : "");

        void Announce((HashSet<string> found, HashSet<string> studied, HashSet<string> learned, HashSet<string> open) before)
        {
            var studied = State.studied.Where(s => !before.studied.Contains(s) && Enum.TryParse(s, out ItemId _)).ToArray();
            if (studied.Length == 1) Noticed?.Invoke("Artifact studied: " + Items.Get((ItemId)Enum.Parse(typeof(ItemId), studied[0])).name, FindingIcons.Category("artifact"));
            // one line for each kind of finding, under that kind's sign
            foreach (var kind in State.discovered.Where(d => !before.found.Contains(d)).Select(KnowledgeCatalog.Discovery).Where(d => d != null).GroupBy(d => d.kind))
                Noticed?.Invoke(ResearchRules.Describe(kind.ToArray()), FindingIcons.Category(kind.Key));
            foreach (var id in State.learned.Where(g => !before.learned.Contains(g)))
                Learned(KnowledgeCatalog.Engram(id), null);
            var open = KnowledgeCatalog.Engrams.Where(g => State.Status(g) == EngramStatus.Available && !before.open.Contains(g.id)).ToList();
            if (open.Count > 0) Noticed?.Invoke(Within(open) + "  [" + Key + "]", KnowledgePage.Icon(open[0]));
            Touch();
        }

        // ------------------------------------------------------------------ engrams
        /// <summary>Why a survivor with this knowledge cannot learn the engram; null if they can.</summary>
        internal static string LearnRefusal(KnowledgeState state, Engram engram, bool creative)
        {
            if (engram == null) return "Unknown engram";
            if (state.Knows(engram.id)) return "Already learned";
            if (creative) return null;
            return state.LockReason(engram);
        }

        public string CanLearn(Engram engram) => LearnRefusal(State, engram, Creative);

        public bool Learn(Engram engram)
        {
            if (CanLearn(engram) != null) return false;
            if (RequestLearn != null) { RequestLearn(engram.id); return true; }
            State.learned.Add(engram.id);
            Learned(engram, null);
            Touch();
            return true;
        }

        void Learned(Engram engram, string teacher)
        {
            if (engram == null) return;
            var unlocks = KnowledgeCatalog.Unlocks(engram).Where(u => u != engram.name).ToArray();
            string what = unlocks.Length == 0 ? "" : " · " + string.Join(", ", unlocks.Take(3)) + (unlocks.Length > 3 ? "…" : "");
            Noticed?.Invoke((teacher == null ? "Learned " : teacher + " taught you ") + engram.name + what, KnowledgePage.Icon(engram));
        }

        /// <summary>A lesson from another survivor (host side, or the host's own survivor). It only sticks when the student
        /// already knows what it builds on; a teacher stands in for the research table.</summary>
        public void Taught(string id, string teacher)
        {
            var engram = KnowledgeCatalog.Engram(id);
            if (engram == null || State.Knows(id)) return;
            if (State.LockReason(engram) != null)
            {
                Noticed?.Invoke($"{teacher} explained {engram.name}, but you cannot unlock it yet", KnowledgePage.Icon(engram));
                return;
            }
            State.learned.Add(id);
            Learned(engram, teacher);
            Touch();
        }

        public string CanTeach(Engram engram)
        {
            if (Teach == null) return "Teach other survivors in a shared world";
            if (!State.learned.Contains(engram.id)) return "You must have learned it to teach it";
            return Nearby == 0 ? "Stand near another survivor to teach" : null;
        }

        public bool TeachNearby(Engram engram)
        {
            if (engram == null || CanTeach(engram) != null) return false;
            Teach(engram.id);
            Noticed?.Invoke("You show those nearby how to make " + engram.name.ToLowerInvariant(), KnowledgePage.Icon(engram));
            return true;
        }

        public string CanTeachConcept(Discovery concept)
        {
            if (concept == null || concept.kind != "concept" || !State.Discovered(concept.id)) return "You must understand this concept first";
            if (Teach == null) return "Teach other survivors in a shared world";
            return Nearby == 0 ? "Stand near another survivor to teach" : null;
        }

        public bool TeachConceptNearby(Discovery concept)
        {
            if (CanTeachConcept(concept) != null) return false;
            Teach(concept.id);
            Noticed?.Invoke("You explain " + concept.name + " to those nearby", FindingIcons.Of(concept));
            return true;
        }

        /// <summary>The console's <c>research</c> command on this survivor (alone or the host's own; guests' go to their record).</summary>
        public string Command(string word)
        {
            if (RequestLearn != null) return "The host keeps every survivor's knowledge: run this on the host.";
            var before = Snapshot();
            string result = State.Command(word);
            Announce(before);
            return result;
        }
    }
}

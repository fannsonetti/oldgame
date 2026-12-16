using System.Collections.Generic;
using System.Linq;
using System.Text;
using Primal.UI;
using UnityEngine;
using UnityEngine.UI;
using static Primal.Gameplay.CraftingPanel;

namespace Primal.Gameplay
{
    /// <summary>
    /// The Engrams page: every practical application of the ages reached, as a grid of slots. Undiscovered ones are blank, locked
    /// ones faint, available ones marked; choosing one shows the knowledge it rests on and, once that is complete, unlocks it.
    /// </summary>
    internal sealed class EngramPanel : KnowledgePage
    {
        static readonly string[] Filters = { "All", "Tools", "Weapons", "Clothing", "Structures", "Materials" };
        const float FooterHeight = 62;
        readonly Text status, actionLabel;
        readonly MenuButton action;
        readonly List<GameObject> needs = new List<GameObject>();
        string listed;

        public EngramPanel(RectTransform root, PlayerKnowledge knowledge) : base(root, knowledge, "Search engrams", Filters, FooterHeight)
        {
            float y = root.sizeDelta.y - FooterHeight;
            Line(root, "Action rule", Pad, y + 2, width, 1);
            status = Label(root, "", 15, Muted, Pad, y + 6, width - 118, 36);
            status.horizontalOverflow = HorizontalWrapMode.Wrap;
            action = Button(root, "Unlock", Pad + width - 105, y + 8, 105, 32, Act, out actionLabel);
            actionLabel.alignment = TextAnchor.MiddleCenter; actionLabel.fontStyle = FontStyle.Bold;
        }

        void Act()
        {
            var g = KnowledgeCatalog.Engram(selected);
            if (g == null) return;
            if (State.Knows(g.id)) knowledge.TeachNearby(g);
            else if (knowledge.Learn(g)) UIAudio.Select();
        }

        static string Kind(Engram g)
        {
            if (KnowledgeCatalog.Buildings(g).Any()) return "Structures";
            var item = Items.Get(KnowledgeCatalog.Icon(g));
            return item.wear != Wear.None ? "Clothing" : item.kind == "Weapon" || item.kind == "Ammunition" ? "Weapons" : item.kind == "Tool" ? "Tools" : "Materials";
        }

        IEnumerable<Engram> Reachable => KnowledgeCatalog.Engrams.Where(g => g.age <= State.Age);

        protected override IEnumerable<Entry> Entries(bool searching)
        {
            var state = State;
            int Order(EngramStatus s) => s == EngramStatus.Available ? 0 : s == EngramStatus.Locked ? 1 : s == EngramStatus.Learned ? 2 : 3;
            foreach (var g in Reachable.Where(g => filter == 0 || Kind(g) == Filters[filter]).OrderBy(g => Order(state.Status(g))))
            {
                var s = state.Status(g);
                if (s == EngramStatus.Undiscovered)
                {
                    if (!searching) yield return new Entry { id = g.id, name = "Undiscovered", mark = "?" }; // a name would give it away
                    continue;
                }
                yield return new Entry
                {
                    id = g.id, name = g.name, icon = Icon(g), tint = s == EngramStatus.Locked ? new Color(.6f, .56f, .5f, .4f) : Color.white,
                    fresh = s == EngramStatus.Available, mark = s == EngramStatus.Learned ? "✓" : "",
                };
            }
        }

        protected override string Summary() => $"{Reachable.Count(g => State.Knows(g.id))} of {Reachable.Count()} learned";
        protected override string Empty() => "Nothing of this kind yet.";

        protected override (string, string) Describe(string id)
        {
            var g = KnowledgeCatalog.Engram(id); var state = State; var s = state.Status(g);
            if (s == EngramStatus.Undiscovered)
                return ("Undiscovered", "Nothing you understand points to this yet. Study materials, or what older peoples left behind.");
            var text = new StringBuilder(g.about).AppendLine();
            if (g.after.Length > 0) text.AppendLine(List("Engrams", g.after.Select(a => (state.Knows(a), state.Status(KnowledgeCatalog.Engram(a)) == EngramStatus.Undiscovered ? "unknown" : KnowledgeCatalog.Name(a)))));
            var unlocks = KnowledgeCatalog.Unlocks(g);
            if (unlocks.Length > 1 || unlocks.Length == 1 && unlocks[0] != g.name) text.Append("<b>Makes</b>  ").AppendLine(string.Join(", ", unlocks));
            string word = s == EngramStatus.Learned ? "Learned" : s == EngramStatus.Available ? "Available" : "Locked";
            return (g.name + "  <size=15>" + Tone(s == EngramStatus.Available ? Gold : Muted, word) + "</size>", text.ToString().TrimEnd());
        }

        static string List(string heading, IEnumerable<(bool have, string name)> entries) =>
            "<b>" + heading + "</b>  " + string.Join("   ", entries.Select(e => e.have ? "✓ " + e.name : Tone(Fault, "· " + e.name)));

        /// <summary>The knowledge it rests on, each kind beside its sign.</summary>
        protected override float Below(string id, float y)
        {
            var g = KnowledgeCatalog.Engram(id); var state = State;
            var lines = new List<(string kind, string text)>();
            if (g != null && state.Status(g) != EngramStatus.Undiscovered)
                foreach (var kind in g.requires.Select(KnowledgeCatalog.Discovery).GroupBy(d => d.kind).OrderBy(k => k.Key == "property" ? 0 : k.Key == "technique" ? 1 : 2))
                    lines.Add((kind.Key, List(kind.Key == "property" ? "Materials" : kind.Key == "technique" ? "Techniques" : "Concepts", kind.Select(d => (state.Discovered(d.id), d.Property
                        ? Items.Get(d.Material).name + ": " + (state.Discovered(d.id) ? d.name.ToLowerInvariant() : "unknown") : state.Discovered(d.id) ? d.name : "unknown")))));
            string key = id + y + string.Concat(lines.Select(l => l.text));
            if (key == listed) return bottom;
            listed = key; bottom = y;
            foreach (var n in needs) Remove(n);
            needs.Clear();
            foreach (var l in lines) bottom = Row(details, l.kind, l.text, bottom, width, needs);
            return bottom;
        }
        float bottom;

        protected override void Footer(string id)
        {
            var g = KnowledgeCatalog.Engram(id); string verb = null, reason = null;
            if (g == null) status.text = "";
            else if (State.Status(g) == EngramStatus.Undiscovered) status.text = "";
            else if (!State.Knows(g.id))
            {
                verb = "Unlock"; reason = knowledge.CanLearn(g);
                status.text = reason == null ? "You understand all it takes" : "There is more to understand first";
            }
            else
            {
                if (knowledge.Teach != null && State.learned.Contains(g.id)) { verb = "Teach"; reason = knowledge.CanTeach(g); }
                status.text = verb == null ? (g.known ? "Every survivor knows this" : "You know how to make this") : reason ?? "Teach survivors standing near you";
            }
            status.color = reason == null ? Ink : Muted;
            action.gameObject.SetActive(verb != null);
            action.interactable = verb != null && reason == null;
            action.targetGraphic.color = action.interactable ? Chosen : Well;
            actionLabel.color = action.interactable ? Ink : Muted;
            actionLabel.text = verb ?? "";
        }
    }
}
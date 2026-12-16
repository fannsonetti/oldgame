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
    /// The Engrams page: everything that can be unlocked, by level, as a grid of slots. Choosing one shows what it needs and
    /// makes, and unlocks it for an engram point.
    /// </summary>
    internal sealed class EngramPanel : KnowledgePage
    {
        static readonly string[] Filters = { "All", "Tools", "Weapons", "Clothing", "Structures", "Materials" };
        const float FooterHeight = 62;
        readonly Text status, actionLabel;
        readonly MenuButton action;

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
            if (item.kind == "Structure") return "Structures";
            return item.wear != Wear.None ? "Clothing" : item.kind == "Weapon" || item.kind == "Ammunition" ? "Weapons" : item.kind == "Tool" ? "Tools" : "Materials";
        }

        protected override IEnumerable<Entry> Entries(bool searching)
        {
            var state = State;
            foreach (var g in KnowledgeCatalog.Engrams.Where(g => filter == 0 || Kind(g) == Filters[filter]).OrderBy(g => g.level).ThenBy(g => g.name))
            {
                var s = state.Status(g);
                yield return new Entry
                {
                    id = g.id, name = g.name, icon = Icon(g), tint = s == EngramStatus.Locked ? new Color(.6f, .56f, .5f, .4f) : Color.white,
                    fresh = s == EngramStatus.Available, mark = s == EngramStatus.Learned ? "✓" : g.level > state.Level ? "Lv " + g.level : "",
                };
            }
        }

        protected override string Summary() => State.Level == KnowledgeState.MaxLevel ? $"Level {State.Level}  ·  {State.Points} points"
            : $"Level {State.Level}  ·  {State.Points} points  ·  {State.xp:0.#}/{KnowledgeState.XpFor(State.Level + 1):0} XP";
        protected override string Empty() => "Nothing of this kind yet.";

        protected override (string, string) Describe(string id)
        {
            var g = KnowledgeCatalog.Engram(id); var state = State; var s = state.Status(g);
            var text = new StringBuilder(g.about).AppendLine();
            if (g.level > 0) text.Append("<b>Needs</b>  level ").Append(g.level).AppendLine(", 1 engram point");
            if (g.after.Length > 0) text.Append("<b>After</b>  ").AppendLine(string.Join(", ", g.after.Select(KnowledgeCatalog.Name)));
            var unlocks = KnowledgeCatalog.Unlocks(g);
            if (unlocks.Length > 0) text.Append("<b>Makes</b>  ").AppendLine(string.Join(", ", unlocks));
            string word = s == EngramStatus.Learned ? "Learned" : s == EngramStatus.Available ? "Available" : "Locked";
            return (g.name + "  <size=15>" + Tone(s == EngramStatus.Available ? Gold : Muted, word) + "</size>", text.ToString().TrimEnd());
        }

        protected override void Footer(string id)
        {
            var g = KnowledgeCatalog.Engram(id); string verb = null, reason = null;
            if (g == null) status.text = "";
            else if (!State.Knows(g.id))
            {
                verb = "Unlock"; reason = knowledge.CanLearn(g);
                status.text = reason ?? "Ready to unlock";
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
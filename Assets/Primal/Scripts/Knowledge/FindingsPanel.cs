using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using Primal.UI;
using static Primal.Gameplay.CraftingPanel;

namespace Primal.Gameplay
{
    /// <summary>
    /// The Findings page: what this survivor has come to understand, as a catalogue of materials, artifacts, techniques and
    /// concepts. Choosing one shows what is known of it and the engrams that build on it, which open on the Engrams page.
    /// </summary>
    internal sealed class FindingsPanel : KnowledgePage
    {
        static readonly string[] Filters = { "All", "Materials", "Artifacts", "Techniques", "Concepts" };
        static readonly string[] Categories = { null, "material", "artifact", "technique", "concept" };
        const float Small = 48;
        readonly Action<Engram> open;
        readonly Func<bool> showEngrams;
        readonly List<GameObject> links = new List<GameObject>();
        readonly Text linksTitle;
        readonly Text status, actionLabel;
        readonly MenuButton action;
        string linked;

        public FindingsPanel(RectTransform root, PlayerKnowledge knowledge, Action<Engram> open, Func<bool> showEngrams) : base(root, knowledge, "Search findings", Filters, 62, Categories)
        {
            this.open = open;
            this.showEngrams = showEngrams;
            linksTitle = Label(details, "Engrams that build on this", 15, Ink, 0, 0, width, 20);
            linksTitle.fontStyle = FontStyle.Bold;
            float y = root.sizeDelta.y - 62;
            Line(root, "Action rule", Pad, y + 2, width, 1);
            status = Label(root, "", 15, Muted, Pad, y + 6, width - 118, 36);
            status.horizontalOverflow = HorizontalWrapMode.Wrap;
            action = Button(root, "Teach", Pad + width - 105, y + 8, 105, 32,
                () => knowledge.TeachConceptNearby(KnowledgeCatalog.Discovery(selected)), out actionLabel);
            actionLabel.alignment = TextAnchor.MiddleCenter; actionLabel.fontStyle = FontStyle.Bold;
        }

        protected override void Footer(string id)
        {
            var concept = id != null && Item(id) == ItemId.None ? KnowledgeCatalog.Discovery(id) : null;
            bool show = concept != null && concept.kind == "concept";
            string reason = show ? knowledge.CanTeachConcept(concept) : null;
            status.text = show ? reason ?? "Teach survivors standing near you" : "";
            status.color = reason == null ? Ink : Muted;
            action.gameObject.SetActive(show);
            action.interactable = show && reason == null;
            action.targetGraphic.color = action.interactable ? Chosen : Well;
            actionLabel.color = action.interactable ? Ink : Muted;
        }

        // entries: "item:Flint" for materials and artifacts, "technique.x" / "concept.x" for the rest
        static ItemId Item(string id) => id.StartsWith("item:") ? (ItemId)Enum.Parse(typeof(ItemId), id.Substring(5)) : ItemId.None;
        IEnumerable<Discovery> Known => KnowledgeCatalog.Discoveries.Where(d => State.Discovered(d.id));

        protected override IEnumerable<Entry> Entries(bool searching)
        {
            // all together they stand under a heading for each category; a tab of its own needs none
            string Section(int i) => filter == 0 ? Filters[i] : null;
            Entry Of(ItemId item, int i) => new Entry { section = Section(i), category = Categories[i], id = "item:" + item, name = Items.Get(item).name, icon = ItemIcons.Get(item), tint = Color.white };
            if (filter <= 1) foreach (var item in Known.Where(d => d.Property).Select(d => d.Material).Distinct()) yield return Of(item, 1);
            if (filter == 0 || filter == 2)
                foreach (var item in KnowledgeCatalog.Experiments.Select(e => e.Sample).Distinct())
                    if (KnowledgeCatalog.Artifact(item) && State.studied.Contains(item.ToString())) yield return Of(item, 2);
            for (int i = 3; i <= 4; i++)
                if (filter == 0 || filter == i)
                    foreach (var d in Known.Where(d => d.kind == Categories[i]))
                        yield return new Entry { section = Section(i), category = Categories[i], id = d.id, name = d.name, icon = FindingIcons.Of(d), tint = Color.white };
        }

        protected override string Category(string id) => Item(id) is var item && item == ItemId.None ? KnowledgeCatalog.Discovery(id).kind : KnowledgeCatalog.Artifact(item) ? "artifact" : "material";

        protected override string Summary() => $"{Known.Count()} of {KnowledgeCatalog.Discoveries.Length} understood";
        protected override string Empty() => filter == 2 ? "No artifacts studied yet. Bring what older peoples left behind to a research table." : "Nothing of this kind understood yet. Study samples at a research table.";

        protected override (string, string) Describe(string id)
        {
            var item = Item(id);
            if (item == ItemId.None)
            {
                var d = KnowledgeCatalog.Discovery(id);
                return (d.name + "  <size=15>" + Tone(Muted, d.kind == "technique" ? "Technique" : "Concept") + "</size>", d.about);
            }
            var info = Items.Get(item); var text = new StringBuilder();
            bool artifact = KnowledgeCatalog.Artifact(item);
            if (artifact) text.AppendLine(info.about);
            var about = About(item).ToArray();
            foreach (var d in about.Where(d => State.Discovered(d.id))) text.Append("<b>").Append(d.name).Append("</b>  ").AppendLine(artifact && !d.Property ? "" : d.about);
            int hidden = about.Count(d => !State.Discovered(d.id));
            if (hidden > 0) text.AppendLine(Tone(Muted, hidden == 1 ? "There is something more to learn from it." : "There is more to learn from it."));
            return (info.name + "  <size=15>" + Tone(Muted, artifact ? info.kind : "Material") + "</size>", text.ToString().TrimEnd());
        }

        /// <summary>A material's own properties; everything an artifact can teach.</summary>
        static IEnumerable<Discovery> About(ItemId item) => KnowledgeCatalog.Artifact(item)
            ? KnowledgeCatalog.On(item).SelectMany(e => e.reveals).Distinct().Select(KnowledgeCatalog.Discovery)
            : KnowledgeCatalog.Discoveries.Where(d => d.Property && d.Material == item);

        protected override float Below(string id, float y)
        {
            var engrams = id == null || !showEngrams() ? Array.Empty<Engram>() : (Item(id) == ItemId.None ? new[] { id } : About(Item(id)).Where(d => State.Discovered(d.id)).Select(d => d.id).ToArray())
                .SelectMany(KnowledgeCatalog.Using).Distinct().Where(g => State.Status(g) != EngramStatus.Undiscovered).ToArray();
            string key = id + y + string.Join(",", engrams.Select(g => g.id + State.Status(g)));
            linksTitle.gameObject.SetActive(engrams.Length > 0);
            const int across = 8; float bottom = engrams.Length == 0 ? y : y + 24 + (engrams.Length + across - 1) / across * (Small + 6);
            if (key == linked) return bottom;
            linked = key;
            foreach (var l in links) Remove(l);
            links.Clear();
            linksTitle.rectTransform.anchoredPosition = new Vector2(0, -y);
            for (int i = 0; i < engrams.Length; i++)
            {
                var g = engrams[i]; var status = State.Status(g);
                var button = Button(details, g.name, i % across * (Small + 6), y + 24 + i / across * (Small + 6), Small, Small, () => open(g), out var caption);
                caption.text = ""; ((Image)button.targetGraphic).color = new Color(0, 0, 0, .001f);
                var plate = Box(button.transform, "Plate", 0, 0, Small, Small).gameObject; plate.AddComponent<CanvasRenderer>();
                var slot = plate.AddComponent<SlotPlate>(); slot.raycastTarget = false; slot.State = status == EngramStatus.Available ? SlotPlate.Mark.Candidate : SlotPlate.Mark.None;
                var icon = Box(button.transform, "Icon", 5, 5, Small - 10, Small - 10).gameObject.AddComponent<RawImage>();
                icon.raycastTarget = false; icon.texture = Icon(g); icon.color = status == EngramStatus.Locked ? new Color(.6f, .56f, .5f, .4f) : Color.white;
                links.Add(button.gameObject);
            }
            return bottom;
        }
    }
}

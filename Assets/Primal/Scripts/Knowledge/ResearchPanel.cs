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
    /// A research table's Research page: the one sample and what it is, the experiments it allows, and the installed instruments
    /// along the bottom like a workbench's tools. The slots themselves are made by the inventory window, so items drag like
    /// anywhere else.
    /// </summary>
    internal sealed class ResearchPanel
    {
        const float Pad = 24, RowHeight = 33, ListTop = 112, ListHeight = 166, ActionTop = 284;
        public const float SampleTop = 14, InstrumentsTop = 328;
        static readonly Color Ink = HudStyle.Ink, Muted = HudStyle.InkFaint, Gold = HudStyle.Gold, Fault = HudStyle.InkHurt;
        static readonly Color Well = new Color(.16f, .085f, .035f, .08f), Chosen = new Color(.52f, .3f, .05f, .19f);
        readonly RectTransform table, list, details;
        readonly ScrollRect listScroll, detailScroll;
        readonly Text sampleName, sampleAbout, detail, status, actionLabel, empty, flame;
        readonly MenuButton action;
        readonly Image progress, progressTrack;
        readonly PlayerResearch research;
        readonly PlayerKnowledge knowledge;
        readonly float width, listWidth;
        readonly List<(Experiment experiment, Image backing, Text name, Text state)> rows = new List<(Experiment, Image, Text, Text)>();
        BuildingPiece piece; ResearchStation station; uint site;
        Experiment selected;
        readonly List<GameObject> taught = new List<GameObject>();
        string taughtKey; float taughtHeight;
        ItemId shown;
        int seenVersion = -1;
        float nextRefresh;

        public ResearchPanel(RectTransform table, PlayerResearch research, PlayerKnowledge knowledge)
        {
            this.table = table; this.research = research; this.knowledge = knowledge;
            width = table.sizeDelta.x - 2 * Pad;
            float beside = Pad + 80 + 16;
            sampleName = Label(table, "", 20, Ink, beside, SampleTop - 2, width - 96 - 214, 26, TextAnchor.MiddleLeft, Theme.Navigation);
            sampleName.supportRichText = true;
            sampleAbout = Label(table, "", 15, Muted, beside, SampleTop + 25, width - 96, 58, TextAnchor.UpperLeft);
            sampleAbout.horizontalOverflow = HorizontalWrapMode.Wrap;

            Line(table, "Experiments rule", Pad, ListTop - 8, width, 1);
            listWidth = Mathf.Round(width * .5f);
            list = Scroller(table, "Experiments", Pad, ListTop, listWidth, ListHeight, out listScroll);
            empty = Label(list, "Place a material or an artifact in the slot above to see what it can teach.", 15, Muted, 2, 2, listWidth - 14, 80, TextAnchor.UpperLeft);
            empty.horizontalOverflow = HorizontalWrapMode.Wrap;
            float right = width - listWidth - 12;
            details = Scroller(table, "Experiment details", Pad + listWidth + 12, ListTop, right + 14, ListHeight, out detailScroll);
            detail = Label(details, "", 15, Ink, 0, 0, right, 40, TextAnchor.UpperLeft);
            detail.horizontalOverflow = HorizontalWrapMode.Wrap; detail.supportRichText = true;

            status = Label(table, "", 15, Muted, Pad, ActionTop, width - 124, 34);
            status.horizontalOverflow = HorizontalWrapMode.Wrap;
            action = Button(table, "Research", Pad + width - 112, ActionTop + 1, 112, 32, Act, out actionLabel);
            actionLabel.alignment = TextAnchor.MiddleCenter; actionLabel.fontStyle = FontStyle.Bold;
            progressTrack = Line(table, "Progress track", Pad, InstrumentsTop - 5, width, 4);
            progress = UIFactory.Image(progressTrack.transform, "Progress", Gold);
            UIFactory.StretchLabel(progress.rectTransform);

            Line(table, "Instruments rule", Pad, InstrumentsTop, width, 1);
            Label(table, "Installed instruments", 20, Ink, Pad, InstrumentsTop + 7, 230, 26, TextAnchor.MiddleLeft, Theme.Navigation);
            flame = Label(table, "", 15, Muted, Pad + 230, InstrumentsTop + 7, width - 230, 26, TextAnchor.MiddleRight);
            naming = UIFactory.LargeField(table, "Mushroom name", "Name this strain", MushroomResearch.Rules.nameLength, new Vector2(Pad + width - 206, -(SampleTop - 1)), new Vector2(206, 28), Theme.Sans, 15);
            var nameBacking = naming.GetComponent<Image>(); nameBacking.sprite = UIFactory.White; nameBacking.color = Well;
            naming.textComponent.color = Ink; ((Text)naming.placeholder).color = Muted;
            naming.customCaretColor = true; naming.caretColor = Gold; naming.selectionColor = Chosen;
            if (naming.GetComponent<FieldVisual>() is var nameVisual && nameVisual) nameVisual.enabled = false;
            naming.onEndEdit.AddListener(text => { var s = Strain; if (s != null && knowledge.NameMushroom(s.id, text)) nextRefresh = 0; });
            naming.gameObject.SetActive(false);
            research.Changed += () => nextRefresh = 0;
        }

        public void Open(BuildingPiece piece, ResearchStation station, uint site)
        {
            this.piece = piece; this.station = station; this.site = site;
            seenVersion = -1;
        }

        public void Show() { table.gameObject.SetActive(true); nextRefresh = 0; }
        public void Hide() => table.gameObject.SetActive(false);
        bool Working => research.Busy && research.Site == site;
        readonly InputField naming;
        /// <summary>True while the player types a strain name, so typing does not move or act.</summary>
        public bool NameFocused => naming && naming.gameObject.activeInHierarchy && naming.isFocused;
        /// <summary>The mushroom on the table, when the sample is one.</summary>
        MushroomStrain Strain => piece && Workbench.Slots(piece)[ResearchTable.First] is var s && !s.Empty && ForageArt.IsMushroom(s.item) ? s.mushroom : null;
        string strainShown;
        bool Done(Experiment e) => ResearchRules.Done(e, knowledge.State, Strain);

        void Act()
        {
            if (Working) research.Cancel();
            else if (selected != null && research.Begin(selected, site, ResearchTable.First)) UIAudio.Select();
        }

        public void Tick()
        {
            if (!piece || !table.gameObject.activeInHierarchy) return;
            var sample = Workbench.Slots(piece)[ResearchTable.First];
            var item = sample.Empty ? ItemId.None : sample.item;
            if (item != shown || seenVersion != knowledge.Version || Strain?.id != strainShown) { shown = item; seenVersion = knowledge.Version; strainShown = Strain?.id; Populate(); }
            else if (Time.unscaledTime >= nextRefresh) Refresh();
            progressTrack.enabled = progress.enabled = Working;
            if (!Working) return;
            progress.rectTransform.anchorMax = new Vector2(research.Progress, 1);
            status.color = Ink;
            status.text = research.Cancelling ? "Stopping…" : $"{research.Active.name} · {research.Left:0.0} s";
        }

        void Populate()
        {
            foreach (var row in rows) Remove(row.backing.gameObject);
            rows.Clear();
            float y = 0;
            foreach (var e in KnowledgeCatalog.On(shown))
            {
                var experiment = e;
                var button = Button(list, e.name, 0, y, listWidth - 12, RowHeight - 3, () =>
                {
                    selected = experiment; research.Forget(); detailScroll.verticalNormalizedPosition = 1; Refresh();
                }, out var name);
                name.fontSize = 15; name.rectTransform.anchoredPosition = new Vector2(8, 0); name.rectTransform.sizeDelta = new Vector2(listWidth - 40, RowHeight - 3);
                var state = Label(button.transform, "", 15, Muted, 8, 0, listWidth - 28, RowHeight - 3, TextAnchor.MiddleRight);
                rows.Add((e, (Image)button.targetGraphic, name, state));
                y += RowHeight;
            }
            empty.gameObject.SetActive(rows.Count == 0);
            list.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(listScroll.viewport.rect.height, y));
            // the one just finished stays chosen while it shows what it taught; otherwise the next that can be done
            bool keep = selected != null && rows.Any(r => r.experiment == selected) && (research.Finished == selected || !Done(selected));
            if (!keep) selected = rows.Select(r => r.experiment).OrderBy(e => Refusal(e) == null ? 0 : Done(e) ? 2 : 1).FirstOrDefault();
            Refresh();
        }

        string Refusal(Experiment e) => ResearchRules.Prepare(e, piece, station, ResearchTable.First, knowledge.State, piece.CraftReservation, out _, out _);

        void Refresh()
        {
            nextRefresh = Time.unscaledTime + .4f;
            if (!piece) return;
            var state = knowledge.State; var have = ResearchRules.Surroundings(piece);
            flame.text = have.Contains("fire") ? "Lit campfire close by" : "No fire close by";

            var info = Items.Get(shown);
            int total = rows.Count, done = rows.Count(r => Done(r.experiment));
            sampleName.text = shown == ItemId.None ? "No sample" : (Strain != null ? MushroomResearch.DisplayName(state, Strain) : info.name) + "  <size=15>" + Tone(Muted, done == total ? "fully studied" : $"{done} of {total} studied") + "</size>";
            sampleAbout.text = shown == ItemId.None ? "Drag something here from your pack." : Strain != null ? MushroomResearch.Exterior(Strain) : info.about;
            bool nameable = Strain != null && MushroomResearch.Evidence(state, Strain.id)?.examinedExterior == true;
            naming.gameObject.SetActive(nameable);
            if (nameable && !naming.isFocused) naming.SetTextWithoutNotify(MushroomResearch.Evidence(state, Strain.id).customName ?? "");

            foreach (var row in rows)
            {
                bool studied = Done(row.experiment), ready = !studied && (Working ? row.experiment == research.Active : Refusal(row.experiment) == null);
                row.state.text = studied ? "✓" : ready ? "" : "–";
                row.name.color = ready ? Ink : new Color(Ink.r, Ink.g, Ink.b, studied ? .7f : .5f);
                row.name.fontStyle = ready ? FontStyle.Bold : FontStyle.Normal;
                row.backing.color = row.experiment == selected ? Chosen : Well;
            }

            bool told = research.Finished != null && !Working && (research.Finished == selected || rows.Count == 0) && !research.Finished.Lore;
            detail.text = told || selected == null ? "" : Describe(selected, have);
            ShowTaught(told ? research.Finished : null);
            float h = told ? taughtHeight : detail.preferredHeight + 4;
            detail.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, h);
            details.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(h, detailScroll.viewport.rect.height));

            bool finished = selected != null && Done(selected);
            string reason = selected == null ? null : research.Busy && !Working ? "Already experimenting" : finished ? null : Refusal(selected);
            if (!Working)
            {
                status.text = told ? "Experiment complete" : research.Notice ?? reason ?? (selected == null ? "" : finished ? "Already studied" : $"Takes {selected.seconds:0.#} seconds");
                status.color = told ? Gold : reason != null || research.Notice != null ? Fault : finished ? Muted : Ink;
                status.fontStyle = told ? FontStyle.Bold : FontStyle.Normal;
            }
            action.gameObject.SetActive(Working || selected != null && !finished);
            action.interactable = Working ? !research.Cancelling : selected != null && reason == null;
            action.targetGraphic.color = action.interactable ? Chosen : Well;
            actionLabel.color = action.interactable ? Ink : Muted;
            actionLabel.text = Working ? "Stop" : "Research";
        }

        static string Tone(Color c, string text) => "<color=#" + ColorUtility.ToHtmlStringRGBA(c) + ">" + text + "</color>";

        static string Outcome(Experiment e) => e.Outcome switch
        {
            ExperimentOutcome.Preserve => "Sample is preserved",
            ExperimentOutcome.Damage => "Sample is damaged",
            ExperimentOutcome.Destroy => "Sample is destroyed",
            _ => "Sample becomes " + Items.Get(e.Into).name.ToLowerInvariant(),
        };

        string Describe(Experiment e, HashSet<string> have)
        {
            var text = new StringBuilder(e.about).AppendLine();
            text.Append("<b>").Append(Outcome(e)).AppendLine("</b>");
            foreach (var kind in e.Instruments)
                text.AppendLine(ResearchRules.Installed(piece, station, kind) >= 0 ? "✓ " + Items.Get(Workbench.Slots(piece)[ResearchRules.Installed(piece, station, kind)].item).name
                    : Tone(Fault, "· " + KnowledgeCatalog.CapabilityName(kind.Key) + ": " + ResearchRules.Names(kind).ToLowerInvariant()));
            foreach (var n in e.needs) text.AppendLine(have.Contains(n) ? "✓ " + KnowledgeCatalog.CapabilityName(n) : Tone(Fault, "· Needs " + KnowledgeCatalog.CapabilityName(n).ToLowerInvariant()));
            foreach (var r in e.requires)
                if (!knowledge.State.Discovered(r))
                {
                    // where to look first, without giving away what is there
                    var first = KnowledgeCatalog.Revealing(r).OrderBy(x => KnowledgeCatalog.Artifact(x.Sample) ? 1 : 0).FirstOrDefault();
                    text.AppendLine(Tone(Fault, "· Study " + (first == null ? "something else" : first.Sample == e.Sample ? "\"" + first.name + "\"" : Items.Get(first.Sample).name.ToLowerInvariant()) + " first"));
                }
            if (e.byproducts.Length > 0) text.Append("Leaves ").AppendLine(string.Join(", ", e.byproducts.Select(b => b.count + " " + Items.Get(b.Item).name.ToLowerInvariant())));
            if (Strain != null) text.AppendLine().Append(MushroomResearch.Findings(knowledge.State, Strain));
            return text.ToString().TrimEnd();
        }

        /// <summary>What an experiment just taught, each finding beside its category's sign, and the engrams it brought into view.</summary>
        void ShowTaught(Experiment e)
        {
            string key = e == null ? null : e.id + knowledge.Version;
            if (key == taughtKey) return;
            taughtKey = key; taughtHeight = 0;
            foreach (var t in taught) Remove(t);
            taught.Clear();
            if (e == null) return;
            float w = detail.rectTransform.sizeDelta.x;
            foreach (var d in e.reveals.Select(KnowledgeCatalog.Discovery))
                taughtHeight = KnowledgePage.Row(details, d.kind, Tone(Gold, "<b>" + d.name + "</b>") + "\n" + d.about, taughtHeight, w, taught);
            var leads = e.reveals.SelectMany(KnowledgeCatalog.Using).Distinct().Where(g => knowledge.State.Status(g) == EngramStatus.Available || knowledge.State.Status(g) == EngramStatus.Locked).ToArray();
            if (leads.Length == 0) return;
            var engrams = Label(details, "<b>Engrams</b>  " + string.Join(", ", leads.Select(g => g.name)), 15, Ink, 0, taughtHeight, w, 20, TextAnchor.UpperLeft);
            engrams.horizontalOverflow = HorizontalWrapMode.Wrap; engrams.supportRichText = true;
            engrams.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, engrams.preferredHeight + 2);
            taughtHeight += engrams.preferredHeight + 4; taught.Add(engrams.gameObject);
        }
    }
}

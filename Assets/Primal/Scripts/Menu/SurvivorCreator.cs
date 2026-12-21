using System;
using System.Collections.Generic;
using Primal.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal
{
    /// <summary>
    /// The survivor editor: an icon bar at the far left and one flat page beside it. Pages, their order and their sections come from
    /// Resources/Survivor/Pages.json and every choice from <see cref="SurvivorParts"/>, so new parts need no code here.
    /// It only edits a draft; <see cref="SoulLobbyPage"/> decides when a draft is saved.
    /// </summary>
    public sealed class SurvivorCreator : MonoBehaviour
    {
        [Serializable] public class Layout { public Preset[] presets; public Proportion[] proportions; public Page[] pages; }
        [Serializable] public class Preset { public string name; public int height, weight, muscle, masc, fem; }
        [Serializable] public class Proportion { public string id, label; public int min, max, normal; }
        [Serializable] public class Page { public string id, title, icon; public Tab[] tabs; }
        /// <summary>One view of a page; untitled when it is the only one. <see cref="focus"/> is the body region the camera goes to, <see cref="eyes"/> opens the survivor's eyes.</summary>
        [Serializable] public class Tab { public string title, focus; public bool eyes; public Section[] sections; }
        [Serializable] public class Section { public string kind, title, category, palette, slot, none, follow; public int columns; public bool many; }

        static Layout layout;
        public static Layout Pages => layout ??= JsonUtility.FromJson<Layout>(Resources.Load<TextAsset>("Survivor/Pages").text);

        public const float Left = 116, Width = Left + Column + 24;
        const float Column = 510, Gap = 8, IconCell = 60;
        const int IconScale = 2, NameLength = 20, SwatchColumns = 12;
        const float TileHeight = 132, CaptionHeight = 52, TabHeight = 38;

        public CharacterKind Kind { get; private set; }
        public CharacterAppearance Look { get; private set; }
        /// <summary>The draft as it is saved: always with its complexion, so an otherwise untouched survivor keeps the skin the creator showed.</summary>
        public CharacterAppearance Finished => string.IsNullOrEmpty(Look.parts) ? Look.With("skins", SurvivorParts.Original(Female, "skins")) : Look;
        public string Name { get; private set; } = "";
        public SurvivorIdentity Identity { get; private set; } = new SurvivorIdentity();
        public Page Current { get; private set; }
        public Tab CurrentTab { get; private set; }
        /// <summary>The draft changed.</summary>
        public event Action Changed;
        /// <summary>Another page or tab opened.</summary>
        public event Action Turned;

        CharacterAppearance opened;      // the look editing began with: its own colours stay offered as "Current"
        Text title, tip, problem;
        RectTransform tipBox, content;
        ScrollRect scroll;
        InputField nameField, biography;
        GameObject kept;                 // the control last brought into view
        readonly List<CreatorTile> icons = new List<CreatorTile>();
        readonly List<CreatorTile> tiles = new List<CreatorTile>();
        readonly List<Action> marks = new List<Action>(), redraws = new List<Action>();
        readonly List<MenuTextAction> tabs = new List<MenuTextAction>();
        SurvivorPreviews previews;
        AudioSource voice;               // previews of the non-verbal voice; voice chat has nothing to do with it
        bool typed;
        readonly List<(Text label, List<CreatorTile> tiles)> captions = new List<(Text, List<CreatorTile>)>();
        float y;

        bool Female => Kind == CharacterKind.Cavewoman;
        /// <summary>A text field has the keyboard, or had it when this frame began: Escape leaves the field before it reaches the page.</summary>
        public bool Typing => typed || Writing;
        static bool Writing
        {
            get
            {
                var on = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
                var field = on ? on.GetComponent<InputField>() : null;
                return field && field.isFocused;
            }
        }
        void LateUpdate() => typed = Writing;
        public Selectable First => icons.Find(i => i.chosen);

        public static SurvivorCreator Create(Transform parent)
        {
            var r = UIFactory.Rect(parent, "Survivor Creator", Vector2.zero, new Vector2(0, .5f), Vector2.zero, Vector2.zero);
            r.anchorMax = new Vector2(0, 1); r.sizeDelta = new Vector2(Width, 0);
            var creator = r.gameObject.AddComponent<SurvivorCreator>();
            creator.Build();
            return creator;
        }

        void Build()
        {
            // keeps the page readable where a close-up of the survivor reaches under it
            var shade = UIFactory.Image(transform, "Shade", Color.black);
            shade.sprite = UIFactory.Gradient(true, new AnimationCurve(new Keyframe(0, 1, 0, 0), new Keyframe(.6f, .96f, 0, 0), new Keyframe(1, 0, 0, 0))); shade.raycastTarget = false;
            shade.rectTransform.anchorMin = shade.rectTransform.pivot = Vector2.zero; shade.rectTransform.anchorMax = new Vector2(0, 1);
            shade.rectTransform.anchoredPosition = Vector2.zero; shade.rectTransform.sizeDelta = new Vector2(1000, 0);
            // and the key hints where it reaches the foot of the screen
            var foot = UIFactory.Image(transform, "Foot shade", Color.black);
            foot.sprite = UIFactory.Gradient(false, new AnimationCurve(new Keyframe(0, .45f, 0, 0), new Keyframe(.55f, .55f, 0, 0), new Keyframe(1, 0, 0, 0))); foot.raycastTarget = false;
            foot.rectTransform.anchorMin = foot.rectTransform.anchorMax = foot.rectTransform.pivot = Vector2.zero;
            foot.rectTransform.anchoredPosition = Vector2.zero; foot.rectTransform.sizeDelta = new Vector2(6000, 190);
            title = UIFactory.Label(transform, "", Theme.Navigation, 44, Theme.Text, TextAnchor.UpperLeft, 2);
            Place(title.rectTransform, Left, -58, Column, 60);

            var view = UIFactory.Rect(transform, "Page", Vector2.zero, new Vector2(0, 1), Vector2.zero, Vector2.zero);
            view.anchorMax = new Vector2(0, 1); view.offsetMin = new Vector2(Left, 132); view.offsetMax = new Vector2(Left + Column + 16, -138);
            view.gameObject.AddComponent<Image>().color = Color.clear; // a raycast target so the wheel reaches the page
            view.gameObject.AddComponent<RectMask2D>();
            content = UIFactory.Rect(view, "Content", new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(Column, 0));
            scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = view; scroll.content = content; scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 30;

            var bar = UIFactory.Rect(transform, "Pages", new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(26, 0), new Vector2(IconCell, IconCell * Pages.pages.Length));
            for (int i = 0; i < Pages.pages.Length; i++)
            {
                var page = Pages.pages[i];
                var icon = CreatorTile.Create(bar, page.title, new Rect(0, -i * IconCell, IconCell, IconCell), () => Open(page));
                icon.bare = true;
                icon.Picture(Resources.Load<Texture2D>("Findings/Creator/" + page.icon), IconScale);
                icons.Add(icon);
            }
            tipBox = UIFactory.Image(transform, "Tooltip", new Color(0, 0, 0, .9f)).rectTransform;
            tipBox.anchorMin = tipBox.anchorMax = new Vector2(0, .5f); tipBox.pivot = new Vector2(0, .5f);
            tip = UIFactory.Label(tipBox, "", Theme.Sans, 17, Theme.Text, TextAnchor.MiddleCenter, .6f);
            UIFactory.StretchLabel(tip.rectTransform);
            tipBox.gameObject.SetActive(false);
            previews = gameObject.AddComponent<SurvivorPreviews>();
            voice = gameObject.AddComponent<AudioSource>(); voice.playOnAwake = false; voice.spatialBlend = 0;
        }

        static void Place(RectTransform r, float x, float top, float w, float h)
        { r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1); r.anchoredPosition = new Vector2(x, top); r.sizeDelta = new Vector2(w, h); }

        /// <summary>Starts a draft on the first page.</summary>
        public void Begin(string name, CharacterKind kind, CharacterAppearance look, SurvivorIdentity identity = null)
        {
            Name = name ?? ""; Kind = kind; Look = opened = look.Valid; Identity = (identity ?? new SurvivorIdentity()).Copy();
            Open(Pages.pages[0]);
        }

        public void Open(Page page)
        {
            Current = page;
            for (int i = 0; i < icons.Count; i++) icons[i].chosen = Pages.pages[i] == page;
            title.text = page.title;
            BuildTabs(page);
            Show(page.tabs[0]);
        }

        /// <summary>The page's tabs under its title, on as many lines as their names need.</summary>
        void BuildTabs(Page page)
        {
            foreach (var t in tabs) { t.gameObject.SetActive(false); Destroy(t.gameObject); }
            tabs.Clear();
            float x = 0, top = 0;
            if (page.tabs.Length > 1)
            {
                foreach (var tab in page.tabs)
                {
                    var a = MenuTextAction.Create(transform, tab.title, Theme.Navigation, 17, 1, new Vector2(10, TabHeight - 6), () => Show(tab));
                    float w = a.GetComponentInChildren<Text>().preferredWidth + tab.title.Length + 4;
                    if (x + w > Column) { x = 0; top += TabHeight; }
                    Place((RectTransform)a.transform, Left + x, -122 - top, w, TabHeight - 6);
                    a.navigation = new Navigation { mode = Navigation.Mode.Automatic };
                    x += w + 26; tabs.Add(a);
                }
                top += TabHeight + 4;
            }
            scroll.viewport.offsetMax = new Vector2(Left + Column + 16, -138 - top);
        }

        public void Show(Tab tab)
        {
            CurrentTab = tab;
            for (int i = 0; i < tabs.Count; i++) tabs[i].chosen = Current.tabs[i] == tab;
            Clear();
            foreach (var s in tab.sections)
                switch (s.kind)
                {
                    case "sex": Sex(s); break;
                    case "presets": Presets(s); break;
                    case "proportions": Proportions(s); break;
                    case "tiles": Tiles(s); break;
                    case "swatches": Swatches(s); break;
                    case "name": NameSection(s); break;
                    case "temperament": Temperament(s); break;
                    case "biography": Biography(s); break;
                    case "traits": Traits(); break;
                    case "voice": Voice(); break;
                    default: Debug.LogError("[Primal] Unknown survivor page section: " + s.kind); break;
                }
            content.sizeDelta = new Vector2(Column, y + 12);
            content.anchoredPosition = Vector2.zero; scroll.StopMovement();
            Redraw();
            Turned?.Invoke();
        }

        void Clear()
        {
            for (int i = content.childCount - 1; i >= 0; i--) { var c = content.GetChild(i).gameObject; c.SetActive(false); Destroy(c); }
            tiles.Clear(); marks.Clear(); redraws.Clear(); captions.Clear(); previews.Clear(); voice.Stop();
            nameField = biography = null; problem = null; y = 0;
        }

        void Edit(CharacterAppearance look) { Look = look.Valid; Mark(); Changed?.Invoke(); }
        /// <summary>A change that also alters the thumbnails: the sex or a pigment.</summary>
        void Recolour(CharacterAppearance look) { Look = look.Valid; Redraw(); Changed?.Invoke(); }

        void Redraw() { foreach (var r in redraws) r(); Mark(); }
        void Mark() { foreach (var t in tiles) t.chosen = t.isChosen(); foreach (var m in marks) m(); }

        // ------------------------------------------------------------------ sections
        /// <summary>A quiet heading; at its right, the name of the choice under the pointer, or of the current one.</summary>
        List<CreatorTile> Heading(string text)
        {
            if (y > 0) y += 26;
            var head = UIFactory.Label(content, text.ToUpperInvariant(), Theme.Sans, 16, Theme.Muted, TextAnchor.UpperLeft, .8f);
            Place(head.rectTransform, 0, -y, Column, 24);
            var name = UIFactory.Label(content, "", Theme.Sans, 16, Theme.Text, TextAnchor.UpperRight);
            Place(name.rectTransform, 0, -y, Column, 24);
            var group = new List<CreatorTile>();
            captions.Add((name, group));
            y += 34;
            return group;
        }

        static float Cell(int columns) => Mathf.Floor((Column - Gap * (columns - 1)) / columns);

        CreatorTile Tile(List<CreatorTile> group, string name, int columns, float height, Func<bool> chosen, Action click)
        {
            int i = group.Count;
            float w = Cell(columns);
            var t = CreatorTile.Create(content, name, new Rect(i % columns * (w + Gap), -y - i / columns * (height + Gap), w, height), click);
            t.isChosen = chosen;
            tiles.Add(t); group.Add(t);
            return t;
        }
        void EndGrid(List<CreatorTile> group, int columns, float height) => y += Mathf.CeilToInt(group.Count / (float)columns) * (height + Gap) - Gap;

        void Sex(Section s)
        {
            const float height = 72;
            var group = Heading(s.title);
            void Add(CharacterKind kind, string name, MenuGlyph.Kind glyph)
            {
                var tile = Tile(group, name, s.columns, height, () => Kind == kind, () => { if (Kind == kind) return; Kind = kind; Recolour(Look); });
                var icon = UIFactory.Icon(tile.transform, name + " symbol", glyph, Theme.Text).rectTransform;
                icon.anchorMin = icon.anchorMax = new Vector2(.5f, .5f); icon.anchoredPosition = Vector2.zero; icon.sizeDelta = new Vector2(38, 38);
            }
            Add(CharacterKind.Caveman, "Male", MenuGlyph.Kind.Male);
            Add(CharacterKind.Cavewoman, "Female", MenuGlyph.Kind.Female);
            EndGrid(group, s.columns, height);
        }

        void Presets(Section s)
        {
            const float height = CaptionHeight;
            var group = Heading(s.title);
            foreach (var p in Pages.presets)
                Tile(group, p.name, s.columns, height,
                    () => Look.Height == p.height && Look.Weight == p.weight && Look.Muscle == p.muscle && Look.masc == p.masc && Look.fem == p.fem && Look.fine == null,
                    () => { var a = Look; a.dHeight = p.height - 50; a.dWeight = p.weight - 50; a.dMuscle = p.muscle - 50; a.masc = p.masc; a.fem = p.fem; a.fine = null; Edit(a); })
                    .Caption(p.name);
            EndGrid(group, s.columns, height);
        }

        static int Get(CharacterAppearance a, string id) => id switch
        { "height" => a.Height, "weight" => a.Weight, "muscle" => a.Muscle, "masc" => a.masc, "fem" => a.fem, "age" => a.Age, _ => throw new ArgumentException("Unknown proportion " + id) };
        static CharacterAppearance Set(CharacterAppearance a, string id, int v)
        {
            switch (id)
            {
                case "height": a.dHeight = v - 50; break;
                case "weight": a.dWeight = v - 50; break;
                case "muscle": a.dMuscle = v - 50; break;
                case "masc": a.masc = v; break;
                case "fem": a.fem = v; break;
                case "age": a.dAge = v - 34; break;
                default: throw new ArgumentException("Unknown proportion " + id);
            }
            return a;
        }

        void Proportions(Section s)
        {
            Heading(s.title);
            foreach (var p in Pages.proportions)
                SliderRow(p.label, p.normal, p.min, p.max, () => Get(Look, p.id), v => Edit(Set(Look, p.id, v)));
        }

        void SliderRow(string label, int normal, int min, int max, Func<int> get, Action<int> set)
        {
            var slider = UIFactory.Slider(content, label, normal, min, max, 1, null, v => Mathf.RoundToInt(v).ToString());
            slider.EnableNumericEntry(normal, 1);
            Place((RectTransform)slider.transform, -UIFactory.Inset, -y, UIFactory.ColumnWidth, UIFactory.RowHeight);
            slider.valueText.rectTransform.anchoredPosition -= new Vector2(20, 0); // the shared row is wider than this column
            y += UIFactory.RowHeight;
            var visual = slider.GetComponent<RowVisual>();
            visual.bar.gameObject.SetActive(false);
            MenuTextAction.AnimateLabel(slider, visual.label);
            slider.track.GetComponent<Image>().color = new Color(Theme.Muted.r, Theme.Muted.g, Theme.Muted.b, .3f);
            slider.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            slider.Changed += v => set(Mathf.RoundToInt(v));
            marks.Add(() => slider.SetValue(get(), false)); // presets move the sliders too
        }

        /// <summary>A palette in the order it is offered: skin from the lightest to the darkest, the others as the library lists them.</summary>
        public static SurvivorParts.Swatch[] SwatchesOf(string palette)
        {
            var colours = (SurvivorParts.Swatch[])SurvivorParts.PaletteOf(palette).colours.Clone();
            float Light(SurvivorParts.Swatch c) => .2126f * c.rgb[0] + .7152f * c.rgb[1] + .0722f * c.rgb[2];
            if (palette == "skin") Array.Sort(colours, (a, b) => Light(b).CompareTo(Light(a)));
            return colours;
        }

        void Swatches(Section s)
        {
            var group = Heading(s.title);
            float size = Cell(SwatchColumns);
            bool Unset() => SurvivorParts.SwatchOf(s.palette, Look.Part(s.slot)) == null;
            bool follows = !string.IsNullOrEmpty(s.follow);
            // A colour from before the palettes stays offered as "Current", unless a swatch already has exactly that colour.
            var colours = SwatchesOf(s.palette);
            Color Of(SurvivorParts.Swatch c) => new Color(c.rgb[0] / 255f, c.rgb[1] / 255f, c.rgb[2] / 255f);
            Color32 plain = SurvivorParts.Pigment(Look.With(s.slot, null), s.slot);
            var same = follows ? null : Array.Find(colours, c => ((Color32)Of(c)).Equals(plain));
            if (follows || same == null && SurvivorParts.SwatchOf(s.palette, opened.Part(s.slot)) == null)
            {
                var own = Tile(group, follows ? s.follow : "Current", SwatchColumns, size, Unset, () => Recolour(Look.With(s.slot, null)));
                redraws.Add(() => own.Swatch(SurvivorParts.Pigment(Look.With(s.slot, null), s.slot)));
            }
            foreach (var c in colours)
                Tile(group, c.name, SwatchColumns, size, () => Look.Part(s.slot) == c.id || c == same && Unset(), () => Recolour(Look.With(s.slot, c.id)))
                    .Swatch(Of(c));
            EndGrid(group, SwatchColumns, size);
        }

        void Tiles(Section s)
        {
            var items = SurvivorParts.CategoryOf(s.category).items;
            const float height = TileHeight;

            // Each of the library's groups under its own heading, in its order.
            var groups = new List<string>();
            foreach (var item in items) if (!groups.Contains(item.group)) groups.Add(item.group);
            var drawn = new List<(CreatorTile tile, SurvivorParts.Item item)>();
            foreach (var name in groups)
            {
                var group = Heading(name == "" ? s.title : name);
                if (!string.IsNullOrEmpty(s.none) && name == groups[0])
                    Tile(group, s.none, s.columns, height, () => SurvivorParts.Resolve(Look, Female, s.category) == null, () => Edit(Look.With(s.category, SurvivorParts.None))).Caption(s.none);
                foreach (var item in items)
                {
                    if (item.group != name) continue;
                    string id = item.id;
                    drawn.Add((s.many
                        ? Tile(group, item.name, s.columns, height, () => Array.IndexOf(SurvivorParts.Marks(Look), id) >= 0, () => Toggle(s.category, id))
                        : Tile(group, item.name, s.columns, height, () => SurvivorParts.Resolve(Look, Female, s.category) == id, () => Edit(Look.With(s.category, id))), item));
                }
                EndGrid(group, s.columns, height);
            }
            redraws.Add(() =>
            {
                foreach (var (tile, item) in drawn)
                {
                    tile.interactable = SurvivorParts.Offered(item, Female);
                    previews.Draw(tile, s.category, item.id, Look, Kind);
                }
            });
        }

        void Toggle(string category, string id)
        {
            var on = new List<string>(SurvivorParts.Marks(Look));
            if (!on.Remove(id)) on.Add(id);
            var ordered = new List<string>(); // the library's order, so equal looks stay equal
            foreach (var i in SurvivorParts.CategoryOf(category).items) if (on.Contains(i.id)) ordered.Add(i.id);
            Edit(Look.With(category, string.Join(",", ordered)));
        }

        // ------------------------------------------------------------------ identity
        /// <summary>A quiet line of running text.</summary>
        void Note(string text)
        {
            var label = UIFactory.Label(content, text, Theme.Sans, 17, Theme.Muted, TextAnchor.UpperLeft);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            Place(label.rectTransform, 0, -y, Column, 24);
            label.rectTransform.sizeDelta = new Vector2(Column, label.preferredHeight);
            y += label.preferredHeight + 14;
        }

        void Temperament(Section s)
        {
            var known = SurvivorIdentity.Choices.temperaments;
            bool Is(string id) => Identity.temperament == id || id == known[0].id && !Array.Exists(known, t => t.id == Identity.temperament);
            var group = Heading(s.title);
            foreach (var t in known) Tile(group, t.name, 3, CaptionHeight, () => Is(t.id), () => { Identity.temperament = t.id; Mark(); }).Caption(t.name);
            EndGrid(group, 3, CaptionHeight);
            y += 22;
            Note("Will shape idle movement, posture, expressions and gestures. It is saved now but not shown in the game yet, and never changes abilities.");
        }

        void Biography(Section s)
        {
            Heading(s.title);
            biography = UIFactory.LargeField(content, "Biography", "Who were they? Optional.", SurvivorIdentity.BiographyLength, new Vector2(0, -y), new Vector2(Column, 380), Theme.Sans, 19);
            biography.lineType = InputField.LineType.MultiLineNewline;
            biography.textComponent.alignment = ((Text)biography.placeholder).alignment = TextAnchor.UpperLeft;
            biography.textComponent.verticalOverflow = VerticalWrapMode.Truncate;
            foreach (var t in new[] { biography.textComponent, (Text)biography.placeholder }) { t.rectTransform.offsetMin = new Vector2(2, 12); t.rectTransform.offsetMax = new Vector2(-10, -4); }
            Plain(biography);
            y += 392;
            var count = UIFactory.Label(content, "", Theme.Sans, 16, Theme.Muted, TextAnchor.UpperRight);
            Place(count.rectTransform, 0, -y, Column, 24);
            y += 28;
            void Count() => count.text = Identity.biography.Length + " / " + SurvivorIdentity.BiographyLength;
            var field = biography;
            field.SetTextWithoutNotify(Identity.biography); Count();
            field.onValueChanged.AddListener(v => { if (field.wasCanceled) return; Identity.biography = v; Count(); });
            // Escape leaves the field; Unity would also throw away everything written since it was entered
            field.onEndEdit.AddListener(_ => { if (field.wasCanceled) field.SetTextWithoutNotify(Identity.biography); });
        }

        void Traits()
        {
            var all = SurvivorIdentity.Choices.traits;
            foreach (var kind in SurvivorIdentity.Choices.traitKinds)
            {
                var group = Heading(kind.title);
                var some = Array.FindAll(all, t => t.kind == kind.id);
                if (some.Length == 0) { Note("None available yet."); continue; }
                foreach (var t in some)
                    Tile(group, t.name, 1, 64, () => Identity.traits.Contains(t.id), () => { SurvivorIdentity.Toggle(Identity.traits, t.id, all); Mark(); })
                        .Caption(t.name + "\n<size=15>" + t.description + "</size>");
                EndGrid(group, 1, 64);
            }
            y += 8;
            Note("Traits and conditions will be chosen here once they are part of the game.");
        }

        void Voice()
        {
            var group = Heading("Voice");
            var voices = SurvivorIdentity.Choices.voices;
            if (voices.Length == 0) Note("No voices available yet.");
            else
            {
                foreach (var v in voices) Tile(group, v.name, 3, CaptionHeight, () => Identity.voice == v.id, () => { Identity.voice = v.id; Mark(); }).Caption(v.name);
                EndGrid(group, 3, CaptionHeight);
            }
            y += 14;
            SliderRow("Pitch", 100, SurvivorIdentity.LowestPitch, SurvivorIdentity.HighestPitch, () => Identity.pitch, v => { Identity.pitch = v; voice.pitch = v / 100f; });
            var sounds = Heading("Preview");
            foreach (var sound in SurvivorIdentity.Choices.sounds)
            {
                var tile = Tile(sounds, sound.name, 3, CaptionHeight, () => false, () => Play(sound.id));
                tile.Caption(sound.name);
                marks.Add(() => tile.interactable = SurvivorIdentity.Clip(Identity.voice, sound.id));
            }
            EndGrid(sounds, 3, CaptionHeight);
            y += 22;
            Note("For grunts, breathing, coughs, pain and exertion. Pitch is saved now; previews need a recorded voice. Voice chat is not affected.");
        }

        void Play(string sound)
        {
            voice.Stop();
            voice.clip = SurvivorIdentity.Clip(Identity.voice, sound); voice.pitch = Identity.pitch / 100f; voice.volume = ChannelVolume.Get(AudioChannel.Effects);
            if (voice.clip) voice.Play();
        }

        /// <summary>The creator's fields are off-white, without the menu's amber.</summary>
        static void Plain(InputField field)
        {
            field.caretColor = Theme.Text; field.selectionColor = new Color(Theme.Text.r, Theme.Text.g, Theme.Text.b, .3f);
            field.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            field.targetGraphic.color = Color.clear;
            var visual = field.GetComponent<FieldVisual>(); visual.enabled = false; visual.line.color = new Color(Theme.Text.r, Theme.Text.g, Theme.Text.b, .4f);
            foreach (var t in new[] { field.textComponent, (Text)field.placeholder }) t.rectTransform.offsetMin = new Vector2(2, t.rectTransform.offsetMin.y);
        }

        void NameSection(Section s)
        {
            Heading(s.title);
            nameField = UIFactory.LargeField(content, "Name", "Name your survivor", NameLength, new Vector2(0, -y), new Vector2(Column, 58), Theme.Navigation, 28);
            Plain(nameField);
            nameField.onValidateInput = (text, at, c) => char.IsControl(c) || c == '<' || c == '>' ? '\0' : c; // names are drawn as rich text elsewhere
            nameField.SetTextWithoutNotify(Name);
            nameField.onValueChanged.AddListener(v => { Name = v; problem.text = ""; });
            y += 70;
            problem = UIFactory.Label(content, "", Theme.Sans, 17, Theme.Text, TextAnchor.UpperLeft);
            Place(problem.rectTransform, 2, -y, Column, 24);
            y += 30;
        }

        /// <summary>Why <paramref name="name"/> cannot be used, or null. A survivor may always keep the name it already has.</summary>
        public static string NameProblem(string name, string id, IReadOnlyList<SurvivorProfile> survivors)
        {
            name = (name ?? "").Trim();
            foreach (var s in survivors) if (s.id == id && s.name == name) return null;
            if (name.Length == 0) return "Give your survivor a name.";
            foreach (var s in survivors)
                if (s.id != id && string.Equals(s.name, name, StringComparison.OrdinalIgnoreCase)) return "Another survivor already has this name.";
            return null;
        }

        /// <summary>True when the draft's name can be saved; otherwise says why on the page that holds the name.</summary>
        public bool CheckName(string id)
        {
            string why = NameProblem(Name, id, SurvivorStore.All);
            if (why == null) return true;
            if (!nameField)
            {
                bool Named(Tab t) => Array.Exists(t.sections, s => s.kind == "name");
                var page = Array.Find(Pages.pages, p => Array.Exists(p.tabs, Named));
                if (Current != page) Open(page);
                Show(Array.Find(page.tabs, Named));
            }
            problem.text = why;
            Nav.Select(nameField.gameObject);
            return false;
        }

        // ------------------------------------------------------------------ hover and focus
        void Update()
        {
            var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            var over = icons.Find(i => i.gameObject == selected && !i.chosen && !i.PointerLeft); // the open page already has its title
            if (tipBox.gameObject.activeSelf != (bool)over) tipBox.gameObject.SetActive(over);
            if (over)
            {
                tip.text = over.name;
                tipBox.sizeDelta = new Vector2(tip.preferredWidth + 34, 36);
                var at = transform.InverseTransformPoint(over.transform.TransformPoint(((RectTransform)over.transform).rect.center));
                tipBox.anchoredPosition = new Vector2(94, at.y - ((RectTransform)transform).rect.center.y);
            }
            foreach (var (label, group) in captions)
            {
                var hovered = group.Find(t => t.gameObject == selected);
                var on = hovered ? hovered : group.Find(t => t.chosen);
                label.text = on ? on.name : "";
            }
            if (selected && selected != kept && selected.transform.IsChildOf(content)) KeepVisible((RectTransform)selected.transform);
            kept = selected;
        }

        /// <summary>Brings a newly selected control into the viewport as the keyboard or a controller moves through the page.</summary>
        void KeepVisible(RectTransform r)
        {
            var view = scroll.viewport;
            var b = RectTransformUtility.CalculateRelativeRectTransformBounds(view, r);
            float dy = b.max.y > view.rect.yMax ? view.rect.yMax - b.max.y : b.min.y < view.rect.yMin ? view.rect.yMin - b.min.y : 0;
            if (dy != 0) content.anchoredPosition = new Vector2(0, Mathf.Clamp(content.anchoredPosition.y + dy, 0, Mathf.Max(0, content.rect.height - view.rect.height)));
        }
    }

    /// <summary>The empty space around the survivor: dragging turns it all the way round, the wheel zooms, a double click resets both. Q and E turn too.</summary>
    public sealed class SurvivorViewer : MonoBehaviour, IDragHandler, IScrollHandler, IPointerClickHandler
    {
        public event Action<float> Turned, Zoomed;
        public event Action Reset;

        public static SurvivorViewer Create(Transform parent)
        {
            var r = UIFactory.Stretch(parent, "Survivor Viewer");
            r.offsetMin = new Vector2(-2000, -2000); r.offsetMax = new Vector2(2000, 2000); // pages may be scaled down to fit
            r.gameObject.AddComponent<Image>().color = Color.clear;
            return r.gameObject.AddComponent<SurvivorViewer>();
        }

        public void OnDrag(PointerEventData e) { if (e.button != PointerEventData.InputButton.Middle) Turned?.Invoke(-e.delta.x / Screen.height * 270); }
        public void OnScroll(PointerEventData e) => Zoomed?.Invoke(Mathf.Clamp(e.scrollDelta.y, -3, 3));
        public void OnPointerClick(PointerEventData e) { if (e.clickCount == 2 && !e.dragging) Reset?.Invoke(); }

        void Update()
        {
            var on = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            if (on && on.GetComponent<InputField>()) return;
            float keys = (Input.GetKey(KeyCode.Q) ? 1 : 0) - (Input.GetKey(KeyCode.E) ? 1 : 0);
            if (keys != 0) Turned?.Invoke(keys * 120 * Time.unscaledDeltaTime);
        }
    }
}

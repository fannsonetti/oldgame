using System;
using System.Collections;
using System.Collections.Generic;
using Primal.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal
{
    /// <summary>
    /// The soul lobby shows one soul per connected player against the GamePlanet backdrop.
    /// The local player browses their own survivors (a carousel ending while space remains in a New Survivor entry shown as the unformed
    /// soul), creates new ones, and edits or deletes existing ones with the character customization. The selected planet stays open during customization.
    /// Every control here changes what the original survivor model really shows; a control the assets cannot support is left out.
    /// </summary>
    public sealed class SoulLobbyPage : MenuPage
    {
        SoulStage stage;
        MenuTextAction launch, back, prev, next, create, edit, delete, confirm, cancel, deleteYes, deleteNo;
        Text nameLabel, launchLabel, planetLabel;
        SaveData displayedWorld;
        GameObject editor;
        CanvasGroup partyControls;
        ScrollRect scroll;
        RectTransform body;
        InputField nameField;
        AppearanceSelector gender, hair;
        MenuSlider height, weight, muscle, masc, fem, age;
        CharacterAppearance draftBase;
        MenuButton resetShape;
        int index;               // 0..count-1 are survivors; count is New Survivor
        bool creating;           // a new survivor has been manifested and is being customized
        string editingId;        // set while an existing survivor is being edited
        string draftId;
        bool confirmingDelete;
        // what to restore when a draft or an edit is cancelled
        CharacterKind beforeKind; CharacterAppearance beforeLook; int keepFace;

        bool Editing => creating || editingId != null;
        public override bool CanGoBack => !Editing && !confirmingDelete;
        static int Count => SurvivorStore.All.Count;

        protected override void Build()
        {
            back = Link("Back", new Vector2(0, 0), new Vector2(0, .5f), new Vector2(MenuController.Margin, 110), menu.Back);
            back.backSound = true; Stagger(back);
            launch = Link("Enter planet",new Vector2(.5f,0),new Vector2(.5f,.5f),new Vector2(0,92),Launch);
            launchLabel = launch.GetComponentInChildren<Text>();
            planetLabel = UIFactory.Label(root, "", Theme.Navigation, 26, Theme.Text, TextAnchor.MiddleLeft, 3);
            planetLabel.supportRichText = false;
            planetLabel.resizeTextForBestFit = true;
            Place(planetLabel.rectTransform, new Vector2(MenuController.Margin,-60), new Vector2(540,48));

            nameLabel = UIFactory.Label(root, "", Theme.Navigation, 28, Theme.Text, TextAnchor.MiddleCenter, 3);
            var nr = nameLabel.rectTransform; nr.anchorMin = nr.anchorMax = new Vector2(.5f, 0); nr.pivot = new Vector2(.5f, .5f);
            nr.anchoredPosition = new Vector2(0, 215); nr.sizeDelta = new Vector2(640, 40);
            prev = Arrow("<", () => ShowEntry(index - 1));
            next = Arrow(">", () => ShowEntry(index + 1));
            create = Link("Create Survivor", new Vector2(.5f, 0), new Vector2(.5f, .5f), new Vector2(0, 160), BeginCreate);
            create.GetComponent<RectTransform>().sizeDelta = new Vector2(320, 40);
            edit = Link("Edit Survivor", new Vector2(.5f, 0), new Vector2(.5f, .5f), new Vector2(-130, 160), BeginEdit);
            delete = Link("Delete Survivor", new Vector2(.5f, 0), new Vector2(.5f, .5f), new Vector2(130, 160), AskDelete);
            deleteYes = Link("Delete", new Vector2(.5f, 0), new Vector2(.5f, .5f), new Vector2(-100, 160), DeleteConfirmed);
            deleteNo = Link("Keep", new Vector2(.5f, 0), new Vector2(.5f, .5f), new Vector2(100, 160), () => { confirmingDelete = false; ShowEntry(index); });

            var panel = new GameObject("Lobby Interface", typeof(RectTransform), typeof(CanvasGroup), typeof(LobbyPanel));
            panel.transform.SetParent(root, false);
            UIFactory.StretchLabel((RectTransform)panel.transform);
            partyControls = panel.GetComponent<CanvasGroup>();
            panel.GetComponent<LobbyPanel>().Init(menu, menu.lobby);

            BuildEditor();
            confirm = Link("Save Survivor", new Vector2(0, 0), new Vector2(0, .5f), new Vector2(MenuController.Margin, 170), Confirm);
            cancel = Link("Cancel", new Vector2(0, 0), new Vector2(0, .5f), new Vector2(MenuController.Margin, 110), Cancel);
            editor.SetActive(false); confirm.gameObject.SetActive(false); cancel.gameObject.SetActive(false);

            navOrder.Add(nameField); navOrder.Add(gender); navOrder.Add(hair);
            foreach (var s in new[] { height, weight, muscle, masc, fem, age }) navOrder.Add(s);
            navOrder.Add(resetShape);
            foreach (var s in new Selectable[] { confirm, cancel, launch, create, edit, delete, deleteYes, deleteNo, prev, next, back }) navOrder.Add(s);
        }

        /// <summary>The customization column: name, gender, hair swatches, and the six primary sliders.</summary>
        void BuildEditor()
        {
            var view = UIFactory.Rect(root, "Customization", new Vector2(0, 0), new Vector2(0, .5f), new Vector2(MenuController.Margin - 30, 72), new Vector2(620, 0));
            view.anchorMax = new Vector2(0, 1); view.sizeDelta = new Vector2(620, -285);
            editor = view.gameObject;
            view.gameObject.AddComponent<Image>().color = Color.clear; // a raycast target so the wheel reaches the list
            view.gameObject.AddComponent<RectMask2D>();
            scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = view; scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 30;
            body = UIFactory.Rect(view, "Body", new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(600, 10));
            var v = body.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = 2; v.childControlHeight = true; v.childControlWidth = false; v.childForceExpandHeight = false; v.childForceExpandWidth = false;
            body.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = body;

            nameField = Style(UIFactory.Field(body, "Name", "", 20, null, 600));
            ((Text)nameField.placeholder).text = "Survivor";
            gender = AppearanceSelector.Create(body, "Gender", new[] { "Male", "Female" }, gender: true);
            hair = AppearanceSelector.Create(body, "Hair color", SurvivorPalette.HairNames, SurvivorPalette.Hair);
            foreach (var s in new[] { gender, hair }) s.Changed += _ => PushDraft();
            foreach (var s in new[] { gender, hair }) MenuTextAction.AnimateLabel(s, s.GetComponentInChildren<Text>());

            height = Slider(body, "Height", 50, 0, 100); weight = Slider(body, "Weight", 50, 0, 100); muscle = Slider(body, "Muscularity", 50, 0, 100);
            masc = Slider(body, "Masculinity", 0, 0, 100); fem = Slider(body, "Femininity", 0, 0, 100); age = Slider(body, "Adult age", 34, 20, 59);

            void ResetControls()
            {
                foreach (var s in new[] {height, weight, muscle, masc, fem, age}) s.ResetValue();
                draftBase.fine = null;
                PushDraft();
            }
            resetShape = Style(UIFactory.Button(body, "Reset all proportions", ResetControls, 600, 18, 46));
            UIFactory.Spacer(body, 24);
        }

        MenuSlider Slider(Transform parent, string label, float value, float min, float max, Func<float, string> format = null)
        {
            var s = Style(UIFactory.Slider(parent, label, value, min, max, 1, null, format ?? (x => Mathf.RoundToInt(x).ToString())));
            s.EnableNumericEntry(value, min < 0 ? 100 : 1);
            s.Changed += _ => PushDraft();
            return s;
        }

        /// <summary>The ivory look: no ochre wash, marker or frame; off-white on hover.</summary>
        static T Style<T>(T s) where T : Selectable
        {
            var visual = s.GetComponent<RowVisual>();
            if (visual)
            {
                visual.cinematic = true; visual.shift = 0; visual.restColor = Theme.Muted;
                if (visual.bar)
                {
                    var br = visual.bar.rectTransform;
                    br.anchorMin = br.anchorMax = br.pivot = Vector2.zero;
                    br.anchoredPosition = new Vector2(UIFactory.Inset, ((RectTransform)s.transform).sizeDelta.y / 2 - 13);
                }
                if (visual.bar) visual.bar.gameObject.SetActive(false);
                MenuTextAction.AnimateLabel(s, visual.label);
            }
            if (s is MenuSlider slider && slider.track) slider.track.GetComponent<Image>().color = new Color(Theme.Muted.r, Theme.Muted.g, Theme.Muted.b, .3f);
            if (s is InputField field)
            {
                field.caretColor = Theme.Text; field.selectionColor = new Color(Theme.Text.r, Theme.Text.g, Theme.Text.b, .3f);
                foreach (var g in s.GetComponentsInChildren<Image>(true)) if (g.name == "Underline") g.color = new Color(Theme.Muted.r, Theme.Muted.g, Theme.Muted.b, .45f);
            }
            return s;
        }

        MenuTextAction Link(string text, Vector2 anchor, Vector2 pivot, Vector2 at, Action onClick)
        {
            var a = MenuTextAction.Create(root, text, Theme.Sans, 18, 3f, new Vector2(220, 40), onClick);
            var r = (RectTransform)a.transform; r.anchorMin = r.anchorMax = anchor; r.pivot = pivot; r.anchoredPosition = at;
            return a;
        }

        MenuTextAction Arrow(string glyph, Action onClick)
        {
            var a = Link(glyph, new Vector2(.5f, 0), new Vector2(.5f, .5f), new Vector2(0, 215), onClick);
            ((RectTransform)a.transform).sizeDelta = new Vector2(60, 50);
            return a;
        }

        /// <summary>The arrows sit a short gap either side of the survivor's name, however long it is.</summary>
        void PlaceArrows()
        {
            float half = Mathf.Max(70f, nameLabel.preferredWidth / 2 + 40f);
            ((RectTransform)prev.transform).anchoredPosition = new Vector2(-half, 215);
            ((RectTransform)next.transform).anchoredPosition = new Vector2(half, 215);
        }

        // A local assignment is independent of the world's network player IDs.
        static string Assignment(SaveData world) => "Vestige.Planet." + world.id + ".Survivor";
        public SurvivorProfile Assigned(SaveData world)
        {
            if (world == null) return null;
            string id = PlayerPrefs.GetString(Assignment(world),"");
            foreach (var profile in SurvivorStore.All) if (profile.id == id) return profile;
            return null;
        }

        public void Receive(SoulStage prepared) => stage = prepared;

        protected override void OnShown()
        {
            menu.lobby.OpenParty();
            if (!stage) stage = SoulStage.Enter(menu);
            stage.SetCustomizationBounds((RectTransform)editor.transform, partyControls);
            EndEdit(); confirmingDelete = false;
            var last = Assigned(menu.lobby.World);
            ShowEntry(last != null ? SurvivorStore.IndexOf(last) : Count, true);
        }

        protected override void OnHidden()
        {
            StopAllCoroutines();
            EndEdit(); confirmingDelete = false;
            displayedWorld = null;
            planetLabel.text = "";
            if (stage && menu.Current is SolarMenuPage && stage.InOrbit) stage.Depart();
            else if (stage) stage.Exit();
            stage = null;
            menu.lobby.World = null;
            menu.lobby.Leave();
            menu.ShowLocalCharacter();
        }

        protected override Selectable FirstSelection() => Editing ? nameField : confirmingDelete ? deleteNo : create.gameObject.activeSelf ? create : launch.gameObject.activeSelf ? launch : edit.gameObject.activeSelf ? edit : next.gameObject.activeSelf ? next : (Selectable)back;

        /// <summary>Shows a survivor, or (the last entry) the unformed soul, to the party. Browsing only chooses; nothing is made.</summary>
        // An unassigned planet has a one-time unformed entry even at capacity.
        static int CarouselIndex(int requested, int count, bool arrival)
        {
            if (arrival && requested == count) return count;
            if (count >= SurvivorStore.Capacity && requested == count+1) return 0;
            int entries = count < SurvivorStore.Capacity ? count+1 : count;
            return (requested%entries + entries)%entries;
        }

        void ShowEntry(int i, bool arrival = false)
        {
            index = CarouselIndex(i,Count,arrival);
            var me = menu.lobby.Local;
            if (!menu.lobby.IsLeader && me != null && me.ready) menu.lobby.SetReady(false);
            var kind = me != null ? me.character : CharacterKind.Caveman; var look = me != null ? me.appearance : default;
            if (index < Count)
            {
                var s = SurvivorStore.All[index];
                SurvivorStore.Select(s.id);
                menu.lobby.SetSurvivor(s.id, s.character, s.appearance); // restores the saved look, whatever a cancelled edit had shown
                nameLabel.text = confirmingDelete ? "DELETE " + s.name.ToUpperInvariant() + "?" : s.name.ToUpperInvariant();
            }
            else { menu.lobby.SetSurvivor(null, kind, look); nameLabel.text = Count < SurvivorStore.Capacity ? "NEW SURVIVOR" : "CHOOSE SURVIVOR"; }
            Mode(false);
        }

        /// <summary>Carousel or customization: switches what is on screen and where the selection goes.</summary>
        void Mode(bool customizing)
        {
            if (stage) stage.FocusLocal(customizing);
            bool onNew = index >= Count;
            nameLabel.gameObject.SetActive(!customizing);
            bool browse = !customizing && !confirmingDelete;
            planetLabel.gameObject.SetActive(browse);
            UpdateLaunch();
            prev.gameObject.SetActive(browse && Count > 0); next.gameObject.SetActive(browse && Count > 0);
            create.gameObject.SetActive(browse && onNew && Count < SurvivorStore.Capacity);
            edit.gameObject.SetActive(browse && !onNew); delete.gameObject.SetActive(browse && !onNew);
            deleteYes.gameObject.SetActive(!customizing && confirmingDelete); deleteNo.gameObject.SetActive(!customizing && confirmingDelete);
            back.gameObject.SetActive(browse);
            editor.SetActive(customizing); confirm.gameObject.SetActive(customizing); cancel.gameObject.SetActive(customizing);
            PlaceArrows();
            RefreshNav();
            if (IsOpen) SelectDefault();
        }

        // ------------------------------------------------------------------ the draft
        /// <summary>Fills every control from a look (the controls are the draft; nothing is written until Save).</summary>
        void Populate(string name, CharacterKind kind, CharacterAppearance look)
        {
            look = look.Valid; draftBase = look; keepFace = look.face;
            nameField.text = name;
            gender.SetIndex((int)kind, false); hair.SetIndex(look.hair, false);
            height.SetValue(look.Height, false); weight.SetValue(look.Weight, false); muscle.SetValue(look.Muscle, false);
            masc.SetValue(look.masc, false); fem.SetValue(look.fem, false); age.SetValue(look.Age, false);
            body.anchoredPosition = Vector2.zero; scroll.StopMovement();
        }

        CharacterAppearance Draft
        {
            get
            {
                var look = new CharacterAppearance(draftBase.skin, keepFace, hair.index, 0)
                {
                    dHeight = Mathf.RoundToInt(height.value) - 50, dWeight = Mathf.RoundToInt(weight.value) - 50, dMuscle = Mathf.RoundToInt(muscle.value) - 50,
                    masc = Mathf.RoundToInt(masc.value), fem = Mathf.RoundToInt(fem.value), dAge = Mathf.RoundToInt(age.value) - 34
                };
                look.fine = draftBase.fine;
                look.body = draftBase.body;
                return look;
            }
        }
        string ShownId => creating ? draftId : editingId;
        void PushDraft() { if (Editing) menu.lobby.SetSurvivor(ShownId, (CharacterKind)gender.index, Draft); }

        // ------------------------------------------------------------------ creating
        void BeginCreate()
        {
            if (Editing || Count >= SurvivorStore.Capacity) return;
            var me = menu.lobby.Local; beforeKind = me != null ? me.character : CharacterKind.Caveman; beforeLook = me != null ? me.appearance : default;
            if (stage) stage.FocusLocal(true);
            creating = true; draftId = Guid.NewGuid().ToString("N");
            Populate("", CharacterKind.Caveman, new CharacterAppearance(2,0,0));
            launch.gameObject.SetActive(false);
            planetLabel.gameObject.SetActive(false);
            PushDraft();                                          // the default survivor manifests...
            nameLabel.gameObject.SetActive(false); create.gameObject.SetActive(false); prev.gameObject.SetActive(false); next.gameObject.SetActive(false); back.gameObject.SetActive(false);
            StartCoroutine(OpenEditor());
        }

        IEnumerator OpenEditor()
        {
            yield return new WaitForSecondsRealtime(1.5f);        // ...and the customization opens once it has formed
            Mode(true);
        }

        // ------------------------------------------------------------------ editing and deleting
        void BeginEdit()
        {
            if (Editing || index >= Count) return;
            var s = SurvivorStore.All[index];
            editingId = s.id; beforeKind = s.character; beforeLook = s.appearance;
            Populate(s.name, s.character, s.appearance);
            Mode(true);
        }

        void AskDelete() { if (Editing || index >= Count) return; confirmingDelete = true; ShowEntry(index); }

        void DeleteConfirmed()
        {
            if (!confirmingDelete || index >= Count) return;
            confirmingDelete = false;
            SurvivorStore.Delete(SurvivorStore.All[index].id);
            ShowEntry(Mathf.Min(index, Count)); // the next survivor, or the unformed soul when none are left
        }

        // ------------------------------------------------------------------ saving and cancelling
        void Confirm()
        {
            if (!Editing) return;
            if (creating)
            {
                var saved = SurvivorStore.Add((CharacterKind)gender.index, Draft, draftId, nameField.text); // same id as shown, so the body is not re-formed
                if (saved == null) { menu.ShowStatus("All eight survivor slots are in use."); return; }
                EndEdit(); ShowEntry(SurvivorStore.IndexOf(saved));
            }
            else
            {
                var saved = SurvivorStore.Update(editingId, nameField.text, (CharacterKind)gender.index, Draft);
                EndEdit(); ShowEntry(saved != null ? SurvivorStore.IndexOf(saved) : index);
            }
        }

        void Cancel()
        {
            if (!Editing) return;
            bool wasCreating = creating;
            EndEdit();
            if (wasCreating) { menu.lobby.SetSurvivor(null, beforeKind, beforeLook); ShowEntry(Count); } // the draft is gone; nothing was saved
            else ShowEntry(index);                                                                           // re-shows the saved look
        }

        void EndEdit() { StopAllCoroutines(); creating = false; editingId = null; }

        void UpdateLaunch()
        {
            var lobby = menu.lobby;
            bool show = !Editing && !confirmingDelete && index < Count && lobby.World != null;
            if (show != launch.gameObject.activeSelf) { launch.gameObject.SetActive(show); RefreshNav(); }
            if (displayedWorld != lobby.World)
            {
                displayedWorld = lobby.World;
                planetLabel.text = (displayedWorld?.worldName ?? "").ToUpperInvariant();
            }
            if (!show) return;
            launchLabel.text = lobby.IsLeader ? "ENTER PLANET"
                : lobby.Local != null && lobby.Local.ready ? "NOT READY" : "READY";
        }

        void Launch()
        {
            var lobby = menu.lobby;
            if (Editing || confirmingDelete || index >= Count || lobby.World == null || lobby.Local == null) return;
            if (!lobby.IsLeader)
            {
                lobby.SetReady(!lobby.Local.ready);
                return;
            }
            if (!SurvivorStore.Bind(SurvivorStore.All[index], lobby.World, lobby.LocalId))
            {
                menu.ShowStatus("Could not preserve previous knowledge. Check your save folder.");
                return;
            }
            menu.StartGame(lobby.World);
        }

        void LateUpdate()
        {
            if (!IsOpen || Editing || index >= Count) return;
            var world = menu.lobby.World;
            if (world == null || world.remote || SaveSystem.Current != world) return;
            string key = Assignment(world);
            string id = SurvivorStore.All[index].id;
            if (PlayerPrefs.GetString(key,"") == id) return;
            PlayerPrefs.SetString(key,id);
            PlayerPrefs.Save();
        }

        void Update()
        {
            if (!IsOpen) return;
            // a party that ended (host left, kicked) is replaced by a fresh private one
            if (menu.lobby && !menu.lobby.InParty) menu.lobby.OpenParty();
            UpdateLaunch();
            bool typing = nameField && nameField.isFocused;
            if (Editing && !typing && Input.GetButtonDown("Cancel")) Cancel();
            else if (confirmingDelete && Input.GetButtonDown("Cancel")) { confirmingDelete = false; ShowEntry(index); }
            else if (!Editing && !confirmingDelete && Count > 0)
            {
                if (Input.GetKeyDown(KeyCode.LeftArrow)) ShowEntry(index - 1);
                else if (Input.GetKeyDown(KeyCode.RightArrow)) ShowEntry(index + 1);
            }
            if (editor && editor.activeInHierarchy) KeepSelectedVisible();
        }

        /// <summary>Keeps the selected row inside the viewport while the keyboard or a controller moves through the list.</summary>
        void KeepSelectedVisible()
        {
            var sel = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            if (!sel || !sel.transform.IsChildOf(body)) return;
            var view = scroll.viewport;
            var b = RectTransformUtility.CalculateRelativeRectTransformBounds(view, (RectTransform)sel.transform);
            float dy = 0;
            if (b.max.y > view.rect.yMax) dy = view.rect.yMax - b.max.y;
            else if (b.min.y < view.rect.yMin) dy = view.rect.yMin - b.min.y;
            if (Mathf.Approximately(dy, 0)) return;
            float max = Mathf.Max(0, body.rect.height - view.rect.height);
            body.anchoredPosition = new Vector2(body.anchoredPosition.x, Mathf.Clamp(body.anchoredPosition.y + dy, 0, max));
        }
    }
}

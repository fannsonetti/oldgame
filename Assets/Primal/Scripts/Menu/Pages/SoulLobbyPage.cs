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
    /// soul), creates new ones, and edits or deletes existing ones with the <see cref="SurvivorCreator"/>. The selected planet stays open during customization.
    /// </summary>
    public sealed class SoulLobbyPage : MenuPage
    {
        SoulStage stage;
        MenuTextAction launch, back, prev, next, create, edit, delete, confirm, cancel, deleteYes, deleteNo;
        Text nameLabel, launchLabel, planetLabel, confirmLabel;
        SaveData displayedWorld;
        SurvivorCreator creator;
        SurvivorViewer viewer;
        RectTransform viewHints;
        CanvasGroup partyControls;
        int index;               // 0..count-1 are survivors; count is New Survivor
        bool creating;           // a new survivor has been manifested and is being customized
        string editingId;        // set while an existing survivor is being edited
        string draftId;
        bool confirmingDelete;
        // what to restore when a draft or an edit is cancelled
        CharacterKind beforeKind; CharacterAppearance beforeLook;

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

            viewer = SurvivorViewer.Create(root); // behind the creator, which keeps its own pointer and wheel
            viewer.Turned += degrees => { if (stage) stage.Turn(degrees); };
            viewer.Zoomed += steps => { if (stage) stage.Zoom(steps); };
            viewer.Reset += () => { if (stage) stage.Recentre(); };
            creator = SurvivorCreator.Create(root);
            viewHints = UIFactory.KeyHints(root, ("DRAG", "Turn"), ("WHEEL", "Zoom"), ("DOUBLE CLICK", "Reset"));
            viewHints.anchorMin = viewHints.anchorMax = viewHints.pivot = new Vector2(1, 0); viewHints.anchoredPosition = new Vector2(-72, 84);
            creator.Changed += PushDraft;
            creator.Turned += PageTurned;
            confirm = Link("Create Survivor", new Vector2(0, 0), new Vector2(0, .5f), new Vector2(SurvivorCreator.Left + 200, 78), Confirm);
            confirmLabel = confirm.GetComponentInChildren<Text>();
            cancel = Link("Cancel", new Vector2(0, 0), new Vector2(0, .5f), new Vector2(SurvivorCreator.Left - 33, 78), Cancel);
            ((RectTransform)cancel.transform).sizeDelta = new Vector2(150, 40);
            viewer.gameObject.SetActive(false); viewHints.gameObject.SetActive(false);
            creator.gameObject.SetActive(false); confirm.gameObject.SetActive(false); cancel.gameObject.SetActive(false);

            foreach (var s in new Selectable[] { launch, create, edit, delete, deleteYes, deleteNo, prev, next, back }) navOrder.Add(s);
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
            stage.SetCustomizationBounds((RectTransform)creator.transform, partyControls);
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

        protected override Selectable FirstSelection() => Editing ? creator.First : confirmingDelete ? deleteNo : create.gameObject.activeSelf ? create : launch.gameObject.activeSelf ? launch : edit.gameObject.activeSelf ? edit : next.gameObject.activeSelf ? next : (Selectable)back;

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
            viewer.gameObject.SetActive(customizing); viewHints.gameObject.SetActive(customizing);
            creator.gameObject.SetActive(customizing); cancel.gameObject.SetActive(customizing);
            ShowConfirm(customizing);
            PlaceArrows();
            RefreshNav();
            if (IsOpen) SelectDefault();
        }

        // ------------------------------------------------------------------ the draft
        string ShownId => creating ? draftId : editingId;
        void PushDraft() { if (Editing) menu.lobby.SetSurvivor(ShownId, creator.Kind, creator.Finished); }

        SurvivorCreator.Page framed;
        void PageTurned()
        {
            if (stage)
            {
                if (framed != creator.Current) stage.Recentre(); // turn and zoom belong to a page; its tabs share them
                stage.Frame(creator.CurrentTab.focus, creator.CurrentTab.eyes);
            }
            framed = creator.Current;
            ShowConfirm(creator.gameObject.activeSelf);
        }

        /// <summary>An existing survivor can be saved from every page; a new one is created from the last, where it is named.</summary>
        void ShowConfirm(bool customizing)
        {
            confirm.gameObject.SetActive(customizing && (!creating || Array.IndexOf(SurvivorCreator.Pages.pages, creator.Current) == SurvivorCreator.Pages.pages.Length - 1));
            confirmLabel.text = creating ? "CREATE SURVIVOR" : "SAVE";
            confirm.navigation = cancel.navigation = new Navigation { mode = Navigation.Mode.Automatic }; // the creator's grid is not one column
        }

        // ------------------------------------------------------------------ creating
        void BeginCreate()
        {
            if (Editing || Count >= SurvivorStore.Capacity) return;
            var me = menu.lobby.Local; beforeKind = me != null ? me.character : CharacterKind.Caveman; beforeLook = me != null ? me.appearance : default;
            if (stage) stage.FocusLocal(true);
            creating = true; draftId = Guid.NewGuid().ToString("N");
            creator.Begin("", CharacterKind.Caveman, new CharacterAppearance(2,0,0));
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
            creator.Begin(s.name, s.character, s.appearance, s.identity);
            PushDraft();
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
            if (!Editing || !creator.CheckName(ShownId)) return;
            if (creating)
            {
                var saved = SurvivorStore.Add(creator.Kind, creator.Finished, draftId, creator.Name, creator.Identity); // same id as shown, so the body is not re-formed
                if (saved == null) { menu.ShowStatus("All eight survivor slots are in use."); return; }
                EndEdit(); ShowEntry(SurvivorStore.IndexOf(saved));
            }
            else
            {
                var saved = SurvivorStore.Update(editingId, creator.Name, creator.Kind, creator.Finished, creator.Identity);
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
            bool typing = creator.Typing;
            if (Editing && !typing && Input.GetButtonDown("Cancel")) Cancel();
            else if (confirmingDelete && Input.GetButtonDown("Cancel")) { confirmingDelete = false; ShowEntry(index); }
            else if (!Editing && !confirmingDelete && Count > 0)
            {
                if (Input.GetKeyDown(KeyCode.LeftArrow)) ShowEntry(index - 1);
                else if (Input.GetKeyDown(KeyCode.RightArrow)) ShowEntry(index + 1);
            }
        }

    }
}

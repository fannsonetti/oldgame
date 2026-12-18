using System.Collections.Generic;
using Primal.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal
{
    /// <summary>
    /// The world's campfire: world name, day and difficulty, a character choice for newcomers, and Enter World.
    /// Party membership and invitations live in <see cref="LobbyPanel"/> (profile pictures and the plus tile).
    /// </summary>
    public sealed class LobbyPage : MenuPage
    {
        Text title, meta;
        GameObject survivor;
        AppearanceSelector picker, skin, face, hair, body;
        MenuButton ready, back;
        bool isReturning;

        public override CameraShot Shot => CameraShot.Lobby;

        protected override void Build()
        {
            title = Header("");
            title.supportRichText = false;
            meta = UIFactory.Label(root, "", Theme.Sans, 21, Theme.Muted, TextAnchor.UpperLeft);
            Place(meta.rectTransform, new Vector2(MenuController.Margin, -184), new Vector2(600, 30));

            var col = UIFactory.Column(root, "Actions", new Vector2(MenuController.Margin - UIFactory.Inset, -250), 600, 0).transform;
            survivor = UIFactory.Rect(col, "Survivor", Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero).gameObject;
            var group = survivor.AddComponent<VerticalLayoutGroup>(); group.childControlHeight = true; group.childControlWidth = false; group.childForceExpandHeight = false;
            picker = AppearanceSelector.Create(survivor.transform, "Gender", new[] { "Male", "Female" }, gender: true);
            body = AppearanceSelector.Create(survivor.transform, "Body type", new[] { "Lean", "Average", "Broad" });
            skin = AppearanceSelector.Create(survivor.transform, "Skin color", new[] { "Light", "Sand", "Warm", "Brown", "Deep" },
                new[] { new Color32(205,166,133,255), new Color32(181,137,99,255), new Color32(157,108,74,255), new Color32(118,77,53,255), new Color32(80,52,40,255) });
            face = AppearanceSelector.Create(survivor.transform, "Face", new[] { "I", "II", "III" });
            hair = AppearanceSelector.Create(survivor.transform, "Hair color", new[] { "Brown", "Black", "Chestnut", "Fair" },
                new[] { new Color32(74,49,32,255), new Color32(32,25,23,255), new Color32(127,66,35,255), new Color32(172,140,78,255) });
            picker.Changed += _ => ChooseAppearance(); skin.Changed += _ => ChooseAppearance();
            body.Changed += _ => ChooseAppearance(); face.Changed += _ => ChooseAppearance(); hair.Changed += _ => ChooseAppearance();
            UIFactory.Spacer(survivor.transform, 28);

            ready = UIFactory.PrimaryButton(col, "Enter World", Confirm);
            UIFactory.Spacer(col, 6);
            back = UIFactory.BackButton(col, menu.Back);
            navOrder.Add(picker); navOrder.Add(body); navOrder.Add(skin); navOrder.Add(face); navOrder.Add(hair); navOrder.Add(ready); navOrder.Add(back);

            var panel = new GameObject("Lobby Interface", typeof(RectTransform), typeof(LobbyPanel));
            panel.transform.SetParent(root, false);
            UIFactory.StretchLabel((RectTransform)panel.transform);
            panel.GetComponent<LobbyPanel>().Init(menu, menu.lobby);
            menu.lobby.Changed += Refresh;
        }

        void OnDestroy() { if (menu && menu.lobby) menu.lobby.Changed -= Refresh; }

        protected override void OnShown()
        {
            keyboardPreview = false; lastPointer = Input.mousePosition;
            var world = menu.lobby.World; if (world == null) return;
            title.text = world.worldName.ToUpperInvariant();
            meta.text = $"Day {world.daysSurvived + 1}  ·  {(world.IsPlanet && !world.IsProcedural ? "Looping planet" : Difficulty.Of(world.difficulty).name)}{(world.IsProcedural ? $"  ·  Procedural, {world.world.sizeKm2} km²  ·  Seed {world.seed}" : "")}";
            var saved = world.Find(menu.lobby.LocalId);
            isReturning = saved != null;
            if (isReturning) menu.lobby.SetAppearance(saved.character, saved.appearance);
            picker.SetIndex((int)menu.lobby.Local.character, false);
            var look = menu.lobby.Local.appearance.Valid;
            body.SetIndex(look.body == 0 ? 1 : look.body == 1 ? 0 : 2, false); skin.SetIndex(look.skin, false); face.SetIndex(look.face, false); hair.SetIndex(look.hair, false);
            survivor.SetActive(!isReturning); // returning survivors keep their saved character
            Refresh();
        }

        protected override void OnHidden()
        {
            menu.lobby.World = null;
            menu.lobby.Leave();
            menu.ShowLocalCharacter();
        }

        protected override Selectable FirstSelection() => isReturning ? ready : (Selectable)picker;

        void Update()
        {
            if (!IsOpen || !EventSystem.current) return;
            // choosing an appearance pulls the camera in on the local survivor
            var selected = EventSystem.current.currentSelectedGameObject;
            var hovered = picker.Hovered ? picker : body.Hovered ? body : skin.Hovered ? skin : face.Hovered ? face : hair.Hovered ? hair : null;
            bool keyboard = Input.GetAxisRaw("Vertical") != 0 || Input.GetAxisRaw("Horizontal") != 0 || Input.GetButtonDown("Submit");
            if (keyboard) keyboardPreview = true;
            if ((Input.mousePosition - lastPointer).sqrMagnitude > 1 || hovered) keyboardPreview = false;
            lastPointer = Input.mousePosition;
            var target = hovered ? hovered.gameObject : keyboardPreview ? selected : null;
            menu.SetShot(!isReturning && target && target.transform.IsChildOf(survivor.transform) ? (target == face.gameObject || target == hair.gameObject ? CameraShot.Face : CameraShot.Character) : CameraShot.Lobby);
        }
        bool keyboardPreview;
        Vector3 lastPointer;

        void ChooseAppearance()
        {
            if (isReturning) return;
            menu.lobby.SetAppearance((CharacterKind)picker.index, new CharacterAppearance(skin.index, face.index, hair.index, body.index == 0 ? 1 : body.index == 1 ? 0 : 2));
        }

        void Confirm()
        {
            var lobby = menu.lobby; if (lobby.World == null) return;
            if (!lobby.IsLeader) { lobby.SetReady(!lobby.Local.ready); return; }
            if (lobby.PartyReady) menu.StartGame(lobby.World);
        }

        void Refresh()
        {
            if (!this) return; // an online lobby outlives the menu scene
            var lobby = menu.lobby; var world = lobby.World; if (world == null) return;
            var roster = new List<CharacterShowcase.Sitter>();
            roster.Add(Sitter(lobby.Local, world));
            foreach (var m in lobby.Members) if (m.id != lobby.LocalId) roster.Add(Sitter(m, world));
            foreach (var s in world.survivors)
                if (lobby.Find(s.id) == null) roster.Add(new CharacterShowcase.Sitter { id = s.id, name = s.name, character = s.character, appearance = s.appearance, present = false, worn = world.WornBy(s.id, s.id == lobby.LeaderId, s.character) });
            if (menu.showcase) menu.showcase.Show(roster);

            var label = ready.GetComponent<RowVisual>().label;
            bool solo = lobby.Members.Count == 1;
            if (!lobby.IsLeader) { label.text = lobby.Local.ready ? "NOT READY" : "READY"; ready.interactable = true; }
            else
            {
                ready.interactable = lobby.PartyReady;
                label.text = solo ? "ENTER WORLD" : lobby.PartyReady ? "START SESSION" : $"WAITING  {lobby.ReadyGuests} / {lobby.Members.Count - 1}";
            }
            RefreshNav();
        }

        CharacterShowcase.Sitter Sitter(LobbyMember m, SaveData world) => new CharacterShowcase.Sitter { id = m.id, name = m.username, character = m.character, appearance = m.appearance, present = true, worn = world.WornBy(m.id, m.id == menu.lobby.LeaderId, m.character) };
    }
}

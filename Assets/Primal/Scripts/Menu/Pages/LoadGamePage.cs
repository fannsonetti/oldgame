using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Primal.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal
{
    /// <summary>Load World: a card per world (picture, day, difficulty, survivors) with quiet rename and delete.</summary>
    public class LoadGamePage : MenuPage
    {
        const float Width = 560, CardHeight = 128, Gap = 8, ViewHeight = CardHeight * 3 + Gap * 2, TextX = UIFactory.Inset + 156;
        RectTransform content;
        Text empty;
        InputField rename;
        MenuButton launch, renameButton, deleteButton, back;
        SaveData selected;
        bool confirmDelete;
        GameObject lastSelected;
        readonly List<MenuButton> worldRows = new List<MenuButton>();
        readonly Dictionary<MenuButton, string> worldIds = new Dictionary<MenuButton, string>();
        readonly List<Texture2D> pictures = new List<Texture2D>();

        protected override void Build()
        {
            Header("Load World", 700);
            var scrollRoot = UIFactory.Rect(root, "World list", new Vector2(0, 1), new Vector2(0, 1), new Vector2(X, -200), new Vector2(Width, ViewHeight));
            var scroll = scrollRoot.gameObject.AddComponent<ScrollRect>(); scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 40;
            var hit = scrollRoot.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            var viewport = UIFactory.Stretch(scrollRoot, "Viewport"); viewport.gameObject.AddComponent<RectMask2D>();
            content = (RectTransform)UIFactory.Column(viewport, "Saved worlds", Vector2.zero, Width, Gap).transform;
            scroll.viewport = viewport; scroll.content = content;
            empty = UIFactory.Label(viewport, "No worlds yet.\nCreate one from the main menu.", Theme.Navigation, 24, Theme.Muted, TextAnchor.UpperLeft);
            UIFactory.StretchLabel(empty.rectTransform); empty.rectTransform.offsetMin = new Vector2(UIFactory.Inset, 0);

            renameButton = Quiet("Rename", Rename, 0);
            deleteButton = Quiet("Delete", Delete, 160);
            rename = UIFactory.LargeField(root, "New name", "World name", 28, new Vector2(X + 300, -620), new Vector2(Width - 300, 40), Theme.Sans, 18);

            launch = Place(UIFactory.PrimaryButton(root, "Load World", () => { if (selected != null) menu.OpenLobby(selected); }, Width), -684);
            back = Place(UIFactory.BackButton(root, menu.Back), -760);
            menu.lobby.Changed += RefreshPermissions;
        }

        const float X = MenuController.Margin - UIFactory.Inset;
        static MenuButton Place(MenuButton b, float y, float x = 0)
        {
            var r = (RectTransform)b.transform; Place(r, new Vector2(X + x, y), r.sizeDelta); return b;
        }

        void OnDestroy() { if (menu && menu.lobby) menu.lobby.Changed -= RefreshPermissions; DropPictures(); }
        void DropPictures() { foreach (var p in pictures) if (p) Destroy(p); pictures.Clear(); }

        /// <summary>Text-only action: no wash, an underline when focused.</summary>
        MenuButton Quiet(string text, Action action, float x)
        {
            var b = Place(UIFactory.Button(root, text, action, 150, 17, 40), -620, x);
            var visual = b.GetComponent<RowVisual>(); visual.restColor = Theme.Dim; visual.underline = true; visual.border.enabled = false;
            var bar = visual.bar.rectTransform; bar.anchorMin = bar.anchorMax = bar.pivot = Vector2.zero; bar.anchoredPosition = new Vector2(UIFactory.Inset, 4);
            return b;
        }

        protected override void OnShown() => Rebuild();

        void Rebuild()
        {
            foreach (var row in worldRows) { row.gameObject.SetActive(false); Destroy(row.gameObject); }
            worldRows.Clear(); worldIds.Clear(); stagger.Clear(); DropPictures();
            var saves = SaveSystem.ListSaves();
            var previous = selected?.id;
            selected = saves.Find(s => s.id == previous) ?? (saves.Count > 0 ? saves[0] : null);
            foreach (var save in saves)
            {
                var card = Card(save);
                worldRows.Add(card); worldIds[card] = save.id;
            }
            empty.gameObject.SetActive(saves.Count == 0);
            Select(selected); content.anchoredPosition = Vector2.zero;
        }

        MenuButton Card(SaveData save)
        {
            var b = UIFactory.Button(content, save.worldName, () => Select(save), Width, 26, CardHeight);
            var visual = b.GetComponent<RowVisual>(); visual.shift = 0; visual.restColor = Theme.Muted;
            var label = visual.label; label.font = Theme.Navigation; label.supportRichText = false; label.alignment = TextAnchor.UpperLeft;
            label.rectTransform.offsetMin = new Vector2(TextX, 0); label.rectTransform.offsetMax = new Vector2(-16, -12);

            var frame = UIFactory.Image(b.transform, "Thumbnail", new Color(.05f, .06f, .06f, 1)).rectTransform;
            Left(frame, UIFactory.Inset, 24, new Vector2(136, 77));
            var picture = LoadPicture(save);
            if (picture)
            {
                var image = new GameObject("World picture", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                image.transform.SetParent(frame, false); image.texture = picture; image.raycastTarget = false; UIFactory.StretchLabel(image.rectTransform);
            }
            else
            {
                var none = UIFactory.Label(frame, "NOT YET EXPLORED", Theme.Display, 12, Theme.Dim, TextAnchor.MiddleCenter, .6f);
                UIFactory.StretchLabel(none.rectTransform);
            }

            Line(b.transform, $"Day {save.daysSurvived + 1}  ·  {(save.IsPlanet && !save.IsProcedural ? "Looping planet" : Difficulty.Of(save.difficulty).name)}{(save.IsProcedural ? $"  ·  Procedural, {save.world.sizeKm2} km²" : "")}", Theme.Sans, 19, Theme.Text, 56);
            string survivors = save.survivors.Count == 0 ? "No survivors yet"
                : string.Join(",  ", save.survivors.Select(s => $"{s.name} ({(menu.showcase ? menu.showcase.NameOf((int)s.character) : s.character.ToString())})"));
            Line(b.transform, survivors, Theme.Sans, 15, Theme.Muted, 88).horizontalOverflow = HorizontalWrapMode.Wrap;
            var date = UIFactory.Label(b.transform, save.LastPlayed.ToString("dd MMM yyyy"), Theme.Sans, 13, Theme.Dim, TextAnchor.UpperRight);
            var d = date.rectTransform; d.anchorMin = d.anchorMax = d.pivot = Vector2.one; d.anchoredPosition = new Vector2(-16, -108); d.sizeDelta = new Vector2(140, 18);
            return b;
        }

        static void Left(RectTransform r, float x, float top, Vector2 size)
        { r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1); r.anchoredPosition = new Vector2(x, -top); r.sizeDelta = size; }

        static Text Line(Transform card, string text, Font font, float size, Color color, float top)
        {
            var line = UIFactory.Label(card, text, font, size, color, TextAnchor.UpperLeft);
            line.supportRichText = false; line.verticalOverflow = VerticalWrapMode.Truncate;
            Left(line.rectTransform, TextX, top, new Vector2(Width - TextX - 16, size + 10));
            return line;
        }

        Texture2D LoadPicture(SaveData save)
        {
            try
            {
                var path = SaveSystem.ThumbnailPath(save);
                if (!File.Exists(path)) return null;
                var texture = new Texture2D(2, 2, TextureFormat.RGB24, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                if (!texture.LoadImage(File.ReadAllBytes(path))) { Destroy(texture); return null; }
                pictures.Add(texture); return texture;
            }
            catch (Exception e) { Debug.LogWarning("[Primal] Unreadable world picture: " + e.Message); return null; }
        }

        void Select(SaveData save)
        {
            selected = save; confirmDelete = false;
            foreach (var row in worldRows) row.GetComponent<RowVisual>().active = save != null && worldIds[row] == save.id;
            deleteButton.GetComponent<RowVisual>().label.text = "Delete";
            CloseRename();
            RefreshPermissions();
        }

        void CloseRename()
        {
            rename.gameObject.SetActive(false);
            renameButton.GetComponent<RowVisual>().label.text = "Rename";
        }

        void RefreshPermissions()
        {
            bool allowed = menu.CanManageWorlds;
            launch.interactable = renameButton.interactable = deleteButton.interactable = rename.interactable = allowed && selected != null;
            foreach (var row in worldRows) row.interactable = allowed;
            navOrder.Clear();
            navOrder.AddRange(worldRows);
            navOrder.Add(launch); navOrder.Add(renameButton); navOrder.Add(deleteButton); navOrder.Add(rename); navOrder.Add(back);
            RefreshNav();
        }

        void Rename()
        {
            if (!menu.CanManageWorlds || selected == null) return;
            if (!rename.gameObject.activeSelf)
            {
                rename.gameObject.SetActive(true); rename.text = selected.worldName;
                renameButton.GetComponent<RowVisual>().label.text = "Save name";
                RefreshPermissions(); Nav.Select(rename.gameObject);
                return;
            }
            if (string.IsNullOrWhiteSpace(rename.text)) return;
            var old = selected.worldName;
            try { selected.worldName = rename.text.Trim(); SaveSystem.Write(selected); Rebuild(); Nav.Select(renameButton.gameObject); }
            catch (Exception e) { selected.worldName = old; menu.ShowStatus("Could not rename world: " + e.Message); }
        }

        void Delete()
        {
            if (!menu.CanManageWorlds || selected == null) return;
            if (!confirmDelete) { confirmDelete = true; deleteButton.GetComponent<RowVisual>().label.text = "Confirm delete"; return; }
            try { SaveSystem.Delete(selected); selected = null; Rebuild(); SelectDefault(); }
            catch (Exception e) { menu.ShowStatus("Could not delete world: " + e.Message); }
        }

        void Update()
        {
            if (!EventSystem.current) return;
            var current = EventSystem.current.currentSelectedGameObject;
            if (current == lastSelected) return;
            lastSelected = current;
            for (int i = 0; i < worldRows.Count; i++)
            {
                if (worldRows[i].gameObject != current) continue;
                float y = i * (CardHeight + Gap), scroll = content.anchoredPosition.y;
                if (y < scroll) scroll = y;
                if (y + CardHeight > scroll + ViewHeight) scroll = y + CardHeight - ViewHeight;
                content.anchoredPosition = new Vector2(0, scroll);
            }
        }
    }
}

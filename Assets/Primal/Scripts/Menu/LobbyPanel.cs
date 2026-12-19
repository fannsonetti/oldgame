using System.Collections.Generic;
using Primal.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal
{
    public sealed class LobbyPanel : MonoBehaviour
    {
        sealed class Tile { public RectTransform rect; public CanvasGroup group; public float x; public string signature; }
        readonly Dictionary<string, Tile> tiles = new Dictionary<string, Tile>();
        MenuController menu;
        LobbyService lobby;
        RectTransform root, context, testPanel;
        Text heading, tooltip;
        const float Size = 60, Gap = 10;
        public int AvatarCount => lobby.Members.Count;
        public int InvitationCount => lobby.Members.Count < lobby.capacity ? 1 : 0;

        public void Init(MenuController controller, LobbyService service)
        {
            menu = controller; lobby = service;
            root = UIFactory.Rect(transform, "Lobby", Vector2.one, Vector2.one, new Vector2(-48, -38), new Vector2(380, 140));
            heading = UIFactory.Label(root, "", Theme.Sans, 13, new Color(Theme.Text.r, Theme.Text.g, Theme.Text.b, .6f), TextAnchor.MiddleRight, 2);
            At(heading.rectTransform, 0, 0, 380, 32);
            tooltip = UIFactory.Label(root, "", Theme.Sans, 17, Theme.Text, TextAnchor.UpperRight);
            At(tooltip.rectTransform, 0, -110, 430, 60); tooltip.supportRichText = false;
            tooltip.horizontalOverflow = HorizontalWrapMode.Wrap;
            lobby.Changed += Refresh;
            lobby.FriendPicker += ShowFriends;
            Refresh();
        }

        void OnDestroy() { if (lobby) { lobby.Changed -= Refresh; lobby.FriendPicker -= ShowFriends; } }
        void OnDisable() { if (testPanel) Destroy(testPanel.gameObject); if (context) Destroy(context.gameObject); }

        void Refresh()
        {
            if (!this) return; // an online lobby outlives the menu scene
            heading.text = ""; // no counters on screen
            tooltip.text = "";
            if (context) Destroy(context.gameObject);
            var order = new List<LobbyMember>();
            foreach (var m in lobby.Members) if (m.id == lobby.LocalId) order.Add(m);
            foreach (var m in lobby.Members) if (m.id != lobby.LocalId) order.Add(m);
            var live = new HashSet<string>();
            for (int i = 0; i < order.Count; i++) { live.Add(order[i].id); Upsert(order[i].id, order[i], -i * (Size + Gap)); }
            if (order.Count < lobby.capacity) { live.Add("+"); Upsert("+", null, -order.Count * (Size + Gap)); }
            var gone = new List<string>();
            foreach (var kv in tiles) if (!live.Contains(kv.Key)) { kv.Value.rect.gameObject.SetActive(false); Destroy(kv.Value.rect.gameObject); gone.Add(kv.Key); }
            foreach (var id in gone) tiles.Remove(id);
        }

        void Upsert(string id, LobbyMember member, float x)
        {
            string signature = member == null ? "+" : member.username + "/" + (member.avatar ? member.avatar.GetInstanceID() : 0) + "/" + lobby.LeaderId;
            if (tiles.TryGetValue(id, out var existing))
            {
                if (existing.signature == signature) { existing.x = x; return; }
                Destroy(existing.rect.gameObject); tiles.Remove(id);
            }
            var r = UIFactory.Rect(root, id == "+" ? "Invite" : "Avatar " + id, Vector2.one, Vector2.one, new Vector2(x - 12, -44), new Vector2(Size, Size));
            var bg = r.gameObject.AddComponent<Image>(); bg.color = member == null ? new Color(0, 0, 0, .001f) : Theme.Charcoal; // invisible but still a pointer target
            if (member?.avatar)
            {
                var image = new GameObject("Steam profile picture", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                image.transform.SetParent(r, false); image.texture = member.avatar; image.raycastTarget = false;
                UIFactory.StretchLabel(image.rectTransform);
            }
            else if (member == null)
            {
                var icon = UIFactory.Icon(r, "Invite", MenuGlyph.Kind.Plus, new Color(Theme.Text.r, Theme.Text.g, Theme.Text.b, .7f));
                UIFactory.StretchLabel(icon.rectTransform); icon.rectTransform.offsetMin = Vector2.one * 16; icon.rectTransform.offsetMax = Vector2.one * -16;
            }
            else
            {
                // Steam avatar still loading (or local test): the name's initial stands in for the profile picture
                string name = string.IsNullOrEmpty(member.username) ? "?" : member.username.Substring(0, 1).ToUpperInvariant();
                var label = UIFactory.Label(r, name, Theme.Navigation, 24, Theme.Text, TextAnchor.MiddleCenter);
                UIFactory.StretchLabel(label.rectTransform);
            }
            var frame = UIFactory.Stretch(r, "Frame").gameObject.AddComponent<ButtonFrame>(); frame.raycastTarget = false;
            var rest = new Color(Theme.Text.r, Theme.Text.g, Theme.Text.b, member == null ? .28f : .22f);
            frame.color = rest;
            var button = r.gameObject.AddComponent<MenuButton>(); button.targetGraphic = bg;
            var hover = r.gameObject.AddComponent<LobbyHover>();
            hover.show = () => { frame.color = Theme.Ember; frame.thickness = 2; frame.SetVerticesDirty(); tooltip.text = member == null ? (lobby.IsLocalTest ? "Local test only. Online invitations unavailable." : "Invite friends") : member.username + (member.id == lobby.LeaderId ? " · Party leader" : ""); };
            hover.hide = () => { frame.color = rest; frame.thickness = 1; frame.SetVerticesDirty(); tooltip.text = ""; };
            if (member != null && member.id == lobby.LeaderId)
            {
                var crown = UIFactory.Rect(r, "Party leader crown", new Vector2(1, 0), new Vector2(1, 0), new Vector2(-4, 4), new Vector2(16, 11));
                var ink = crown.gameObject.AddComponent<LobbyCrown>(); ink.color = Theme.Text; ink.raycastTarget = false;
            }
            button.Clicked += () => { if (member == null) lobby.Invite(); else ShowContext(member); };
            var group = r.gameObject.AddComponent<CanvasGroup>(); group.alpha = 0;
            tiles[id] = new Tile { rect = r, group = group, x = x, signature = signature };
        }

        void ShowContext(LobbyMember member)
        {
            if (context) Destroy(context.gameObject);
            context = UIFactory.Rect(root, "Player actions", Vector2.one, Vector2.one, new Vector2(0, -166), new Vector2(320, 128));
            UIFactory.StretchLabel(UIFactory.Image(context, "Backing", new Color(.025f, .02f, .018f, .97f)).rectTransform);
            var col = UIFactory.Column(context, "Actions", new Vector2(20, -8), 290, 2).transform;
            if (member.id == lobby.LocalId)
            {
                if (lobby.Members.Count > 1) TextButton(col, "Leave lobby", lobby.Leave, 290);
            }
            else if (lobby.IsLeader) TextButton(col, "Remove player", () => lobby.Remove(member.id), 290);
            TextButton(col, "Close", () => Destroy(context.gameObject), 290);
        }

        void ShowFriends(List<(string id, string name)> friends) => ShowFriends(friends, 0);

        void ShowFriends(List<(string id, string name)> friends, int first)
        {
            if (!this || !isActiveAndEnabled) return;
            if (context) Destroy(context.gameObject);
            const int PageSize = 8;
            int shown = Mathf.Min(PageSize, friends.Count - first), rows = shown + (friends.Count > PageSize ? 2 : 1) + (friends.Count == 0 ? 1 : 0);
            context = UIFactory.Rect(root, "Invite friends", Vector2.one, Vector2.one, new Vector2(0, -166), new Vector2(380, rows * 38 + 16));
            UIFactory.StretchLabel(UIFactory.Image(context, "Backing", new Color(.025f, .02f, .018f, .97f)).rectTransform);
            var col = UIFactory.Column(context, "Friends", new Vector2(16, -8), 350, 2).transform;
            if (friends.Count == 0) UIFactory.Label(col, "No friends are online.", Theme.Sans, 15, Theme.Muted).gameObject.AddComponent<LayoutElement>().preferredHeight = 36;
            for (int i = first; i < first + shown; i++)
            {
                var friend = friends[i];
                var row = TextButton(col, "Invite " + friend.id, () => lobby.InviteFriend(friend.id), 350);
                var label = row.GetComponent<RowVisual>().label; label.supportRichText = false; label.text = friend.name;
            }
            if (friends.Count > PageSize) TextButton(col, "More friends", () => ShowFriends(friends, first + PageSize < friends.Count ? first + PageSize : 0), 350);
            TextButton(col, "Close", () => Destroy(context.gameObject), 350);
        }

        static MenuButton TextButton(Transform parent, string text, System.Action action, float width)
        {
            var button = UIFactory.Button(parent, text, action, width, 16, 36);
            var visual = button.GetComponent<RowVisual>();
            if (visual.bar) visual.bar.gameObject.SetActive(false);
            MenuTextAction.AnimateLabel(button, visual.label);
            return button;
        }

        void Update()
        {
            foreach (var tile in tiles.Values)
            {
                tile.rect.anchoredPosition = Vector2.Lerp(tile.rect.anchoredPosition, new Vector2(tile.x, -44), 1 - Mathf.Exp(-Time.unscaledDeltaTime * 12));
                tile.group.alpha = Mathf.MoveTowards(tile.group.alpha, 1, Time.unscaledDeltaTime * 6);
            }
            if (!GetComponentInParent<SoulLobbyPage>() && lobby.IsLocalTest && Input.GetKeyDown(KeyCode.F8)) ToggleTests();
        }

        void ToggleTests()
        {
            if (testPanel) { Destroy(testPanel.gameObject); return; }
            testPanel = UIFactory.Rect(root, "Local lobby testing", Vector2.one, Vector2.one, new Vector2(0, -310), new Vector2(380, 280));
            UIFactory.StretchLabel(UIFactory.Image(testPanel, "Backing", new Color(.025f, .02f, .018f, .97f)).rectTransform);
            var col = UIFactory.Column(testPanel, "Test actions", new Vector2(16, -12), 350, 4).transform;
            UIFactory.Label(col, "LOCAL TEST · NO NETWORK", Theme.Sans, 14, Theme.Amber).gameObject.AddComponent<LayoutElement>().preferredHeight = 28;
            UIFactory.Button(col, "Add test player", () => ((LocalLobbyService)lobby).AddTestPlayer(), 350, 17, 36);
            UIFactory.Button(col, "Remove test player", () => { if (lobby.Members.Count > 1) lobby.Remove(lobby.Members[lobby.Members.Count - 1].id); }, 350, 17, 36);
            UIFactory.Button(col, "Change newest test character", () => ((LocalLobbyService)lobby).CycleTestCharacter(), 350, 17, 36);
            UIFactory.Button(col, "Toggle test players ready", () => ((LocalLobbyService)lobby).ToggleTestReady(), 350, 17, 36);
            UIFactory.Button(col, "Reset lobby", lobby.Leave, 350, 17, 36);
        }

        static void At(RectTransform r, float x, float y, float w, float h)
        { r.anchorMin = r.anchorMax = r.pivot = Vector2.one; r.anchoredPosition = new Vector2(x, y); r.sizeDelta = new Vector2(w, h); }
    }

    public sealed class LobbyHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        public System.Action show, hide;
        public void OnPointerEnter(PointerEventData e) { show?.Invoke(); UIAudio.Hover(); }
        public void OnPointerExit(PointerEventData e) => hide?.Invoke();
        public void OnSelect(BaseEventData e) => show?.Invoke();
        public void OnDeselect(BaseEventData e) => hide?.Invoke();
    }

    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LobbyCrown : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); var r = rectTransform.rect;
            var points = new[] { new Vector2(0, 1), new Vector2(.27f, .55f), new Vector2(.5f, 1), new Vector2(.73f, .55f), new Vector2(1, 1), new Vector2(.85f, 0), new Vector2(.15f, 0) };
            foreach (var p in points) vh.AddVert(new Vector3(r.xMin + p.x * r.width, r.yMin + p.y * r.height), color, Vector2.zero);
            vh.AddTriangle(0, 1, 6); vh.AddTriangle(1, 2, 6); vh.AddTriangle(2, 5, 6); vh.AddTriangle(2, 3, 5); vh.AddTriangle(3, 4, 5);
        }
    }
}

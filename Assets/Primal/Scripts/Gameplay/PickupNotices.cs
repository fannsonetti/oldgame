using System.Collections.Generic;
using Primal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Primal.Gameplay
{
    /// <summary>A bounded, coalescing feed of items actually added to the local pack, and of what the survivor learns.</summary>
    public sealed class PickupNotices : MonoBehaviour
    {
        sealed class Notice
        {
            public ItemId item; public int count; public float until; public bool said;
            public RectTransform root; public CanvasGroup fade; public Text label;
        }
        readonly List<Notice> notices = new List<Notice>();
        Inventory inventory; PlayerKnowledge knowledge;
        public void Bind(Inventory owner)
        {
            inventory = owner; inventory.Added += Show; inventory.Broke += item => Say(Items.Get(item).name + " wore through and broke", ItemIcons.Get(item));
            if (owner.TryGetComponent(out knowledge)) knowledge.Noticed += Say;
        }

        void Show(ItemId item, int amount) // food shows its generic name here
        {
            var notice = notices.Find(n => !n.said && n.item == item && n.until > Time.unscaledTime) ?? Make(ItemIcons.Get(item), 290);
            notice.item = item;
            notice.count += amount; notice.until = Time.unscaledTime + 3.5f;
            notice.label.text = "+" + notice.count + "  " + Items.Get(item).name;
            notice.fade.alpha = 1;
            Layout();
        }

        /// <summary>A line of news (a discovery, a lesson): wider than an item line and never merged.</summary>
        void Say(string text, Texture icon)
        {
            var notice = Make(icon, 440);
            notice.said = true; notice.until = Time.unscaledTime + 5;
            notice.label.fontSize = 17; notice.label.text = text;
            Layout();
        }

        Notice Make(Texture picture, float width)
        {
            if (notices.Count == 4) { Destroy(notices[0].root.gameObject); notices.RemoveAt(0); }
            var root = UIFactory.Rect(transform, "Notice", new Vector2(1,0), new Vector2(1,0), Vector2.zero, new Vector2(width,48));
            root.pivot = new Vector2(1,0);
            var backing = root.gameObject.AddComponent<Image>(); backing.color = Theme.Panel; backing.raycastTarget = false;
            var frame = UIFactory.Stretch(root, "Frame").gameObject.AddComponent<ButtonFrame>();
            frame.color = Theme.Line; frame.thickness = 1; frame.fadeRight = false; frame.raycastTarget = false;
            var icon = UIFactory.Rect(root,"Item",Vector2.zero,Vector2.zero,new Vector2(8,4),new Vector2(40,40)).gameObject.AddComponent<RawImage>();
            icon.raycastTarget = false;
            icon.texture = picture; icon.enabled = picture;
            var label = UIFactory.Label(root,"",Theme.Sans,20,Theme.Text,TextAnchor.MiddleLeft);
            UIFactory.StretchLabel(label.rectTransform); label.rectTransform.offsetMin = new Vector2(picture ? 56 : 14,0); label.rectTransform.offsetMax = new Vector2(-12,0); label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            var notice = new Notice { root = root, label = label, fade = root.gameObject.AddComponent<CanvasGroup>() };
            notice.fade.blocksRaycasts = notice.fade.interactable = false;
            notices.Add(notice);
            return notice;
        }

        void Layout()
        {
            for (int i = 0; i < notices.Count; i++) notices[i].root.anchoredPosition = new Vector2(-36,36 + (notices.Count - 1 - i) * 56);
        }
        void Update()
        {
            for (int i = notices.Count - 1; i >= 0; i--)
            {
                var n = notices[i]; float left = n.until - Time.unscaledTime;
                if (left <= 0) { Destroy(n.root.gameObject); notices.RemoveAt(i); Layout(); }
                else n.fade.alpha = Mathf.Clamp01(left / .5f);
            }
        }
        void OnDestroy() { if (inventory) inventory.Added -= Show; if (knowledge) knowledge.Noticed -= Say; }
    }
}

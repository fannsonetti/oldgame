using System.Text;
using Primal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Primal.Gameplay
{
    /// <summary>
    /// The small panel in the HUD's upper right corner: where the player faces and stands, the hour, the weather and how it feels, what
    /// is in hand and its condition, and any wound that bleeds or festers. Health, food, water, warmth and wetness stay on the dials.
    /// </summary>
    public sealed class StatusPanel : MonoBehaviour
    {
        const float Width = 296, Pad = 14, Span = 150; // degrees of heading the strip shows
        static readonly string[] Points = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        static readonly string[] Parts = { "head", "torso", "left arm", "right arm", "left leg", "right leg" }; // in BodyPart's order
        static readonly Color Blood = new Color(.93f, .42f, .33f), Sick = new Color(.80f, .78f, .36f);

        GameplayHud hud; Inventory inventory; AnatomicalHealth health; PlayerTemperature climate; PlayerRest rest; LocalPlayerInput input;
        GameplaySession session; CanvasGroup group; RectTransform panel, strip, gauge; Image gaugeFill;
        readonly Text[] marks = new Text[8]; Text place, hour, sky, held, wounds; readonly StringBuilder text = new StringBuilder(); float next;

        /// <summary>Hidden while the inventory shows the survivor instead.</summary>
        public bool Visible { set { if (group) group.alpha = value ? 1 : 0; } }

        public void Bind(GameplayHud owner, Inventory pack, LocalPlayerInput controls)
        {
            hud = owner; inventory = pack; input = controls; session = FindObjectOfType<GameplaySession>();
            health = pack.GetComponent<AnatomicalHealth>(); climate = pack.GetComponent<PlayerTemperature>(); rest = pack.GetComponent<PlayerRest>();
            panel = UIFactory.Rect(transform, "Status panel", Vector2.one, Vector2.one, new Vector2(-36, -36), new Vector2(Width, 150));
            var back = panel.gameObject.AddComponent<Image>(); back.color = new Color(.06f, .06f, .05f, .72f); back.raycastTarget = false;
            group = panel.gameObject.AddComponent<CanvasGroup>(); group.blocksRaycasts = group.interactable = false;
            strip = UIFactory.Rect(panel, "Compass", new Vector2(0, 1), new Vector2(0, 1), new Vector2(Pad, -8), new Vector2(Width - 2 * Pad, 26)); strip.gameObject.AddComponent<RectMask2D>();
            for (int i = 0; i < 8; i++)
            {
                marks[i] = UIFactory.Label(strip, Points[i], Theme.Navigation, i % 2 == 0 ? 19 : 14, i % 2 == 0 ? Theme.Text : Theme.Dim, TextAnchor.MiddleCenter);
                var r = marks[i].rectTransform; r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f); r.sizeDelta = new Vector2(40, 26);
            }
            var tick = UIFactory.Image(panel, "Heading", Theme.Amber).rectTransform; tick.anchorMin = tick.anchorMax = new Vector2(.5f, 1); tick.pivot = new Vector2(.5f, 1); tick.anchoredPosition = new Vector2(0, -34); tick.sizeDelta = new Vector2(2, 6);
            place = Line(44, Theme.Text, 15, TextAnchor.UpperCenter); hour = Line(66, Theme.Text, 17); sky = Line(88, Theme.Text, 17); held = Line(114, Theme.Text, 17);
            gauge = UIFactory.Image(panel, "Condition", new Color(1, 1, 1, .12f)).rectTransform; gauge.anchorMin = gauge.anchorMax = gauge.pivot = new Vector2(0, 1); gauge.sizeDelta = new Vector2(Width - 2 * Pad, 3);
            gaugeFill = UIFactory.Image(gauge, "Left", Theme.Amber); var f = gaugeFill.rectTransform; f.anchorMin = Vector2.zero; f.anchorMax = Vector2.one; f.offsetMin = f.offsetMax = Vector2.zero;
            wounds = Line(144, Blood, 16); wounds.supportRichText = true; wounds.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

        Text Line(float top, Color colour, int size, TextAnchor align = TextAnchor.UpperLeft)
        {
            var label = UIFactory.Label(panel, "", Theme.Sans, size, colour, align); label.raycastTarget = false; var r = label.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1); r.anchoredPosition = new Vector2(Pad, -top); r.sizeDelta = new Vector2(Width - 2 * Pad, 24); return label;
        }

        void LateUpdate()
        {
            if (!panel || !inventory || group.alpha <= 0) return;
            float yaw = input && input.view ? input.view.Yaw : inventory.transform.eulerAngles.y, wide = strip.rect.width;
            for (int i = 0; i < 8; i++)
            {
                float off = Mathf.DeltaAngle(yaw, i * 45); marks[i].enabled = Mathf.Abs(off) < Span / 2 + 12;
                marks[i].rectTransform.anchoredPosition = new Vector2(off / Span * wide, 0);
            }
            if (Time.unscaledTime < next) return; next = Time.unscaledTime + .2f;
            Describe(yaw);
        }

        void Describe(float yaw)
        {
            var at = inventory.transform.position; int east = Mathf.RoundToInt(at.x), north = Mathf.RoundToInt(at.z);
            place.text = $"{Mathf.RoundToInt(Mathf.Repeat(yaw, 360)) % 360}°     {Mathf.Abs(north)} m {(north < 0 ? "S" : "N")}   {Mathf.Abs(east)} m {(east < 0 ? "W" : "E")}";
            var clock = session ? session.clock : null;
            if (clock != null)
            {
                int minutes = (int)(clock.LocalPhase * 1440 + 360.001) % 1440; string part = clock.LocalPhase < .04 ? "dawn" : clock.LocalPhase < .2 ? "morning" : clock.LocalPhase < .32 ? "midday" : clock.LocalPhase < .46 ? "afternoon" : clock.LocalPhase < .54 ? "dusk" : "night";
                hour.text = $"Day {clock.Day + 1},  {minutes / 60:00}:{minutes % 60:00}  {part}" + (rest && rest.Restedness > .005f ? $"  ·  rested {rest.Restedness * 100:0} %" : "");
            }
            var weather = session ? session.Weather : null;
            sky.text = (weather ? WeatherSystem.Name(weather.Sample(at).kind) : "") + (climate ? $"  ·  feels {climate.Felt:0} °C" : "");

            var item = inventory.CarryingLog ? new ItemStack { item = ItemId.Log, count = 1 } : inventory.CarryingCarcass ? inventory.Carcass.Stack() : hud.HandsStowed ? default : inventory.slots[hud.SelectedSlot];
            int life = item.Empty ? 0 : Items.CraftDurability(item.item); bool edged = life > 0 && Anatomy.EdgeLife(item.item) > 0; float left = life > 0 ? 1 - Mathf.Clamp01(item.craftWear / (float)life) : 0;
            held.text = item.Empty ? "Empty hands" : Items.Name(item) + (life > 0 ? $"  {left * 100:0} %" + (edged ? $"  ·  edge {Anatomy.Sharpness(item) * 100:0} %" : "") : item.count > 1 ? "  ×" + item.count : "");
            gauge.gameObject.SetActive(life > 0); gauge.anchoredPosition = new Vector2(Pad, -138); gaugeFill.rectTransform.anchorMax = new Vector2(left, 1); gaugeFill.color = left > .25f ? Theme.Amber : Blood;

            text.Clear(); Wounds("Bleeding", Blood, p => health.Bleeding(p) > 0); Wounds("Infected", Sick, p => health.Infection(p) > 0); Wounds("Soaked bandage", Theme.Muted, health.Soaked);
            wounds.text = text.ToString(); wounds.enabled = text.Length > 0; float top = life > 0 ? 148 : 140, lines = wounds.enabled ? wounds.preferredHeight : 0;
            wounds.rectTransform.anchoredPosition = new Vector2(Pad, -top); wounds.rectTransform.sizeDelta = new Vector2(Width - 2 * Pad, lines + 4); panel.sizeDelta = new Vector2(Width, top + (lines > 0 ? lines + 12 : 4));
        }

        void Wounds(string what, Color colour, System.Func<BodyPart, bool> has)
        {
            bool any = false;
            for (int i = 0; i < Parts.Length; i++)
            {
                if (!has((BodyPart)i)) continue;
                if (!any) { if (text.Length > 0) text.Append('\n'); text.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(colour)).Append('>').Append(what).Append(": "); } else text.Append(", ");
                text.Append(Parts[i]); any = true;
            }
            if (any) text.Append("</color>");
        }
    }
}

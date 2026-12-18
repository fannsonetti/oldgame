using System.Collections.Generic;
using Primal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Primal.Gameplay
{
    /// <summary>
    /// The HUD marks pinned to places in the world: a damage number floating up from where the player's blow landed, and a
    /// keycap prompt where they are looking at something they can collect. Each has its own switch in Settings › Gameplay.
    /// </summary>
    // after the camera has moved this frame
    [DefaultExecutionOrder(1000)]
    public sealed class WorldMarkers : MonoBehaviour, IOriginShift
    {
        /// <summary>The origin moved (see <see cref="IOriginShift"/>): positions kept from earlier frames move with the world.</summary>
        public void OriginMoved(Vector3 by) { foreach (var n in numbers) n.point += by; hintAt += by; }

        const float Life = .9f, Rise = .35f, FadeFrom = .6f, Cap = 26, Gap = 8;
        LocalPlayerInput input; PlayerInteraction hands; Camera view;
        RectTransform tip, cap; Text key, action, reason; CanvasGroup tipFade;
        LineRenderer cutLine; Material cutMaterial; TimberPiece markedPiece; float markedCut = float.NaN;
        readonly List<DamageNumber> numbers = new List<DamageNumber>();

        sealed class DamageNumber { public Text text; public Vector3 point; public float age; }

        const float NameRange = 60;
        readonly List<(Transform head, Text text)> names = new List<(Transform, Text)>();

        /// <summary>Another player's name, kept over their head for as long as they are in the world.</summary>
        public void Name(Transform head, string name)
        {
            var text = UIFactory.Label(transform, name, Theme.Sans, 17, Theme.Text, TextAnchor.MiddleCenter);
            text.supportRichText = false; text.raycastTarget = false; text.horizontalOverflow = HorizontalWrapMode.Overflow;
            var r = text.rectTransform; r.pivot = new Vector2(.5f, 0); r.anchoredPosition = Vector2.zero; r.sizeDelta = new Vector2(240, 24);
            text.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, .9f);
            text.transform.SetSiblingIndex(tip.GetSiblingIndex()); // below the windows, like the damage numbers
            names.Add((head, text));
        }

        public void Bind(PlayerInteraction gatherer, LocalPlayerInput localInput)
        {
            hands = gatherer; input = localInput; hands.Landed += Mark;
            var middle = new Vector2(.5f, .5f);
            tip = UIFactory.Rect(transform, "Interaction tooltip", middle, middle, Vector2.zero, Vector2.zero);
            tipFade = tip.gameObject.AddComponent<CanvasGroup>(); tipFade.blocksRaycasts = false;
            var square = UIFactory.Image(tip, "Keycap", Color.white); cap = square.rectTransform;
            cap.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, .6f);
            key = UIFactory.Label(cap, "", Theme.Sans, 18, Color.black, TextAnchor.MiddleCenter); key.fontStyle = FontStyle.Bold; UIFactory.StretchLabel(key.rectTransform);
            action = UIFactory.Label(tip, "", Theme.Sans, 20, Theme.Text, TextAnchor.MiddleLeft);
            reason = UIFactory.Label(tip, "", Theme.Sans, 15, Theme.Text, TextAnchor.MiddleCenter);
            foreach (var text in new[] { action, reason }) text.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, .9f);
            tip.gameObject.SetActive(false);
        }

        int hintFrame = -1; Vector3 hintAt; string hintAction, hintReason; bool hintActionable;

        /// <summary>A pickup another system found this frame (a carcass on the ground), labelled like every other pickup.</summary>
        public void Hint(Vector3 at, string action, string reason, bool actionable)
        {
            hintFrame = Time.frameCount; hintAt = at; hintAction = action; hintReason = reason; hintActionable = actionable;
        }

        void OnDestroy() { if (hands) hands.Landed -= Mark; if (cutLine) Destroy(cutLine.gameObject); if (cutMaterial) Destroy(cutMaterial); }

        Camera View => view ? view : view = input && input.view ? input.view.GetComponent<Camera>() : null;

        /// <summary>Pins a UI element over a point in the world. False when the point is behind the camera.</summary>
        bool Pin(RectTransform mark, Vector3 point)
        {
            if (!View) return false;
            var at = View.WorldToViewportPoint(point);
            mark.anchorMin = mark.anchorMax = new Vector2(at.x, at.y);
            return at.z > 0;
        }

        void Mark(Vector3 point, float damage)
        {
            if (!GameSettings.Data.damageIndicators) return;
            var text = UIFactory.Label(transform, Mathf.Max(damage > 0 ? 1 : 0, Mathf.RoundToInt(damage)).ToString(), Theme.Sans, 22, Theme.Text, TextAnchor.MiddleCenter);
            text.fontStyle = FontStyle.Bold; text.raycastTarget = false;
            var r = text.rectTransform; r.pivot = new Vector2(.5f, .5f); r.anchoredPosition = Vector2.zero; r.sizeDelta = new Vector2(64, 32);
            text.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, .8f);
            text.transform.SetSiblingIndex(tip.GetSiblingIndex()); // directly under the tooltip, below the windows
            numbers.Add(new DamageNumber { text = text, point = point });
        }

        void LateUpdate()
        {
            if (!hands) return;
            for (int i = numbers.Count - 1; i >= 0; i--)
            {
                var n = numbers[i];
                n.age += Time.deltaTime;
                float t = n.age / Life;
                // rises quickly, then settles; holds full opacity, then fades out
                float lift = 1 - (1 - t) * (1 - t);
                bool shown = t < 1 && Pin(n.text.rectTransform, n.point + Vector3.up * (Rise * lift));
                if (!shown) { Destroy(n.text.gameObject); numbers.RemoveAt(i); continue; }
                var colour = n.text.color; colour.a = t < FadeFrom ? 1 : (1 - t) / (1 - FadeFrom); n.text.color = colour;
            }
            for (int i = names.Count - 1; i >= 0; i--)
            {
                var (head, text) = names[i];
                if (!head) { Destroy(text.gameObject); names.RemoveAt(i); continue; } // they left
                var above = head.position + Vector3.up * .35f;
                text.enabled = Pin(text.rectTransform, above) && Vector3.Distance(View.transform.position, above) < NameRange;
            }
            Tooltip();
        }

        void Tooltip()
        {
            if (cutLine) cutLine.enabled = false;
            bool hinted = hintFrame == Time.frameCount;
            var source = hinted ? null : hands.Looked; var arrow = source == null && !hinted ? hands.LookedArrow : null;
            var timber = hinted ? null : hands.LookedTimber;
            bool measuring = hands.HoldingMeasure && timber;
            // a hammer working on a structure has the Interact key
            bool detailed = Difficulty.Of(SaveSystem.Current?.difficulty ?? GameSettings.Data.difficulty).interactionHints;
            bool show = (GameSettings.Data.interactionTooltips || measuring || hinted) && input.Active && !hands.PickingUp && !hands.IsTreating && !hands.buildBusy && (hinted || !hands.interactClaimed) && (hinted || source != null || arrow || timber);
            Vector3 centre = !show ? default : hinted ? hintAt : timber ? hands.TimberPoint : source != null ? ResourceField.Centre(source, out _) : arrow.transform.position;
            show = show && Pin(tip, centre);
            tip.gameObject.SetActive(show);
            if (!show) return;

            var bound = KeyCode.E; foreach (var b in GameSettings.Data.bindings) if (b.action == "Interact") bound = b.key;
            key.text = SettingsPage.KeyName(bound);
            action.text = source != null ? Describe(source) : "Pick up Arrow";
            reason.text = ""; bool actionable = true, blocked = false; tipFade.alpha = 1;
            if (hinted)
            {
                action.text = hintAction; reason.text = hintReason; actionable = hintActionable; blocked = !hintActionable;
            }
            else if (timber)
            {
                float y = timber.transform.InverseTransformPoint(hands.TimberPoint).y;
                if (!timber.Settled) { action.text = "Trunk"; reason.text = "Still moving"; actionable = false; }
                else if (measuring)
                {
                    action.text = hands.Measurement == null ? "Measure timber" : "Timber measurements";
                    reason.text = hands.Measurement ?? "Length and midpoint diameter";
                }
                else if (hands.HoldingAxe && timber.Upright && timber.CanSplit(out var into, out _))
                {
                    string kind = timber.Resource(timber.y0, timber.y1, false, out _) == ItemId.Wood ? "wood" : "log";
                    if (!hands.HoldingStoneAxe) { action.text = char.ToUpper(kind[0]) + kind.Substring(1); reason.text = "Needs a stone axe"; actionable = false; }
                    else
                    {
                        key.text = "LMB"; action.text = "Split " + kind;
                        reason.text = "2 × " + Items.Get(into).name;
                    }
                }
                else if (hands.HoldingAxe && !timber.Upright)
                {
                    key.text = "LMB"; action.text = timber.StripsCrown(y) ? "Cut branches" : "Cut";
                    if (timber.StripsCrown(y)) reason.text = "Sticks";
                    else if (timber.PreviewCut(y, out float at, out string result)) { reason.text = result; if (detailed) ShowCut(timber, at); }
                    else if (timber.CanShave) { action.text = "shave"; reason.text = "Too close to the end"; }
                    else { reason.text = "Too close to the end"; actionable = false; }
                }
                else if (timber.Collectable(out var item, out _, out var why))
                    PickupAction(new ItemStack { item = item, count = 1 });
                else { action.text = "Trunk"; reason.text = why; actionable = false; }
            }
            else if (source != null && source.IsBush)
            {
                var state = source.bush;
                action.text = Describe(source);
                if (source.berryBush && state.berries <= 0) tipFade.alpha = .6f; // nothing to pick yet
            }
            else if (source == null || source.IsPickup)
            {
                PickupAction(source?.PickupStack ?? new ItemStack { item = ItemId.Arrow, count = 1 });
                if (source != null) action.text = Describe(source);
            }
            cap.gameObject.SetActive(actionable);
            // why a pickup is refused is not a hint: it shows on every difficulty
            if (!detailed && !measuring && !blocked) reason.text = "";
            else if (!blocked && timber && timber.Collectable(out var resource, out _, out _) && resource == ItemId.Log && reason.text.Length == 0)
                reason.text = $"{timber.Length:F1} m · Ø {timber.Data.EffectiveDiameter * 100:F0} cm · {timber.Data.Mass:F0} kg";

            float capWidth = actionable ? Mathf.Max(Cap, key.preferredWidth + 12) : 0, words = action.preferredWidth, keyGap = actionable ? Gap : 0;
            float left = -(capWidth + keyGap + words) / 2; // the whole row (keycap and words) is centred on the point, not just the keycap
            Place(cap, left, 0, capWidth, Cap);
            Place(action.rectTransform, left + capWidth + keyGap, 0, words, Cap);
            float detailsWidth = Mathf.Max(300, reason.preferredWidth);
            Place(reason.rectTransform, -detailsWidth / 2, -Cap, detailsWidth, 20); // under the whole row

            void PickupAction(ItemStack stack)
            {
                var refused = hands.Refusal(stack);
                action.text = "Pick up " + MushroomResearch.Name(stack);
                reason.text = refused ?? ""; blocked = refused != null;
                tipFade.alpha = refused == null ? 1 : .6f;
            }
        }

        void ShowCut(TimberPiece piece, float at)
        {
            if (!cutLine)
            {
                cutLine = new GameObject("Timber cut preview").AddComponent<LineRenderer>();
                cutMaterial = new Material(Shader.Find("Primal/PS1 Unlit")); cutMaterial.SetFloat("_Cull", 0); cutLine.sharedMaterial = cutMaterial;
                cutLine.useWorldSpace = false; cutLine.loop = true; cutLine.positionCount = 32;
                cutLine.widthMultiplier = .012f; cutLine.startColor = cutLine.endColor = Theme.Amber;
                cutLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; cutLine.receiveShadows = false;
            }
            cutLine.enabled = true;
            cutLine.transform.SetPositionAndRotation(piece.transform.position, piece.transform.rotation);
            cutLine.transform.localScale = piece.transform.lossyScale;
            if (piece == markedPiece && Mathf.Approximately(at, markedCut)) return;
            markedPiece = piece; markedCut = at;
            float radius = piece.Radius(at) + .012f / piece.Scale;
            for (int i = 0; i < 32; i++)
            {
                float angle = i * Mathf.PI * 2 / 32;
                cutLine.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, at, Mathf.Sin(angle) * radius));
            }
        }

        public static string Describe(ResourceField.Source source)
        {
            if (source.harvestPlant) return "Harvest " + source.label;
            if (source.IsPickup) return "Pick up " + (source.IsStone ? "Rock" : source.label);
            if (source.IsBush) return source.bush.berries > 0 ? "Harvest Berries" : "Harvest Bush";
            return source.verb + " " + source.label; // a dead rabbit: "Butcher Rabbit"
        }

        static void Place(RectTransform r, float x, float y, float width, float height)
        {
            r.anchorMin = r.anchorMax = new Vector2(.5f, .5f); r.pivot = new Vector2(0, .5f);
            r.anchoredPosition = new Vector2(x, y); r.sizeDelta = new Vector2(width, height);
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    public enum TreatmentKind { Bandage, Splint, Medicine }

    /// <summary>What each treatment item does to a body part. Data: Resources/Medical/Treatments.json, so which items treat
    /// (and how well) is set there; what they are made from is set by their recipes. The body applies them
    /// (<see cref="AnatomicalHealth.Treat"/>); this decides whether one is any use on a part.</summary>
    public static class MedicalCare
    {
        [Serializable] public class Treatment
        {
            public string item, kind; public float seconds = 2.5f;
            [Tooltip("Bandage: clotting, soaking and dirt gathered, relative to the plain fibre bandage.")]
            public float clot = 1, soak = 1, dirt = 1;
            [Tooltip("Splint: share of a broken bone's lost use it gives back, and how much faster the bone knits (always as if rested).")]
            public float support, knit = 1;
            [Tooltip("Medicine: infection cleared per second at full strength, seconds it lasts, share of new dirt it keeps out of the wound.")]
            public float cure, duration = 1, guard;
            [NonSerialized] public ItemId id;
            [NonSerialized] public TreatmentKind Kind;
        }
        [Serializable] class Table { public Treatment[] treatments; }

        static Dictionary<ItemId, Treatment> byItem;
        static Dictionary<ItemId, Treatment> All
        {
            get
            {
                if (byItem != null) return byItem;
                byItem = new Dictionary<ItemId, Treatment>();
                var text = Resources.Load<TextAsset>("Medical/Treatments");
                var table = text ? JsonUtility.FromJson<Table>(text.text) : null;
                foreach (var t in table?.treatments ?? Array.Empty<Treatment>())
                {
                    if (!Enum.TryParse(t.item, out t.id) || t.id == ItemId.None) { Debug.LogWarning($"[Primal] Unknown treatment item '{t.item}'"); continue; }
                    if (!Enum.TryParse(t.kind, out t.Kind) || t.Kind.ToString() != t.kind)
                    { Debug.LogWarning($"[Primal] Unknown treatment kind '{t.kind}' for {t.item}"); continue; }
                    t.seconds = Mathf.Max(.5f, t.seconds); t.duration = Mathf.Max(1, t.duration);
                    t.clot = Mathf.Max(0, t.clot); t.soak = Mathf.Max(0, t.soak); t.dirt = Mathf.Max(0, t.dirt);
                    t.support = Mathf.Clamp01(t.support); t.knit = Mathf.Max(0, t.knit); t.cure = Mathf.Max(0, t.cure); t.guard = Mathf.Clamp01(t.guard);
                    byItem[t.id] = t;
                }
                return byItem;
            }
        }

        public static bool Is(ItemId item) => All.ContainsKey(item);
        public static Treatment Of(ItemId item) => All.TryGetValue(item, out var t) ? t : null;
        public static bool IsKind(ItemId item, TreatmentKind kind) => All.TryGetValue(item, out var t) && t.Kind == kind;

        /// <summary>Null when <paramref name="item"/> would do something for <paramref name="part"/> now, otherwise why not.
        /// Reads only what every machine sees, so a teammate's mirrored body answers the same as the owner's.</summary>
        public static string Refusal(AnatomicalHealth h, BodyPart part, ItemId item)
        {
            var t = Of(item);
            if (t == null) return "Not a treatment";
            if (!h || h.IsDead) return "Beyond help";
            if (h.Severed(part) && t.Kind != TreatmentKind.Bandage) return "Severed";
            switch (t.Kind)
            {
                case TreatmentKind.Bandage:
                    if (h.Bandaged(part)) return "Already bandaged · right-click it to take the old one off";
                    return h.WoundBleeding(part) > 0 ? null : "Not bleeding";
                case TreatmentKind.Splint:
                    if (!AnatomicalHealth.IsLimb(part)) return "Only an arm or a leg can be splinted";
                    if (h.Splinted(part)) return "Already splinted";
                    return h.Fracture(part) > .02f ? null : "No broken bone";
                default:
                    if (h.Medicine(part) > .5f) return "Still treated";
                    return h.Infection(part) > .02f || h.Wound(part) > 0 && h.Contamination(part) > .1f ? null : "No dirty or infected wound";
            }
        }

        /// <summary>What it will do, for the drag tooltip.</summary>
        public static string Promise(ItemId item)
        {
            var t = Of(item);
            return t == null ? "" : t.Kind == TreatmentKind.Bandage ? "Release to bind the wound and slow the bleeding"
                : t.Kind == TreatmentKind.Splint ? "Release to splint the broken bone"
                : "Release to dress the wound: it fights infection while it lasts";
        }
    }
}

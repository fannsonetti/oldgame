using Primal.Gameplay;
using System.Collections.Generic;
using UnityEngine;

namespace Primal
{
    /// <summary>
    /// Plays the game's own baked combat/sleep clips on a menu survivor, as a looping routine: sleeping (lie down once, then
    /// breathe), chopping (relaxed, raise, strikes with pauses, lower) and working at the bench (the same, with the gather swing).
    /// Clips are sampled exactly as in gameplay (Resources/Animations/Combat/&lt;body&gt;); the held tool sits in the right fist
    /// where CharacterPresentation puts it.
    /// </summary>
    public sealed class CampActivityPose : MonoBehaviour
    {
        struct Step { public AnimationClip clip; public float duration; }

        readonly List<Step> routine = new List<Step>();
        float total, time;
        Transform rig, hips, hand;
        AnimationClip stand;
        CampActivity activity;
        float sleepSurface, restHeight = .87f;
        GameObject held;
        bool female;

        static readonly Quaternion RightGrip = new Quaternion(.0922f, -.0582f, .6678f, .7363f); // CharacterCombatAnimation.HoldCombatWeapon

        public void Initialize(string body, bool female, CampActivity what, ItemId tool, float bedTop, float startAt)
        {
            activity = what; sleepSurface = bedTop; this.female = female;
            foreach (var a in GetComponentsInChildren<Animator>()) a.enabled = false;
            foreach (var a in GetComponentsInChildren<Animation>()) a.enabled = false;
            foreach (var t in GetComponentsInChildren<Transform>())
            {
                if (t.name == body + "_Rig") rig = t;
                else if (t.name == "Hips") hips = t;
                else if (t.name == "Hand.R") hand = t;
            }
            var clips = new Dictionary<string, AnimationClip>();
            foreach (var c in Resources.LoadAll<AnimationClip>("Animations/Combat/" + body)) clips[c.name] = c;
            if (!rig || !hips || clips.Count == 0) { Debug.LogWarning($"[Primal] Camp survivor {body}: rig, hips or clips missing."); enabled = false; return; }
            AnimationClip C(string n) => clips.TryGetValue(n, out var c) ? c : null;
            void Play(string n, float seconds = 0) { var c = C(n); if (c) { routine.Add(new Step { clip = c, duration = seconds > 0 ? seconds : c.length }); total += routine[routine.Count - 1].duration; } }

            stand = C("Unarmed_Idle_Relaxed");
            if (stand) { stand.SampleAnimation(rig.gameObject, 0); restHeight = Mathf.Max(.3f, hips.position.y - transform.position.y); }

            if (what == CampActivity.Sleep)
            {
                // lies down once on arrival; the lie-down ends on the idle's first frame, so the loop below never pops
                Play("Sleep_Bed_LieDown"); Play("Sleep_Bed_Idle", 6);
            }
            else
            {
                bool chop = what == CampActivity.Chop;
                string strike = chop ? "Chop1H_Attack_Chop" : "Chop1H_Harvest";
                Play("Chop1H_Idle_Relaxed", chop ? 2.2f : 1.6f);
                Play("Chop1H_Relaxed_To_Ready");
                for (int i = 0; i < 3; i++) { Play("Chop1H_Idle_Ready", chop ? .55f : .35f); Play(strike); }
                Play("Chop1H_Idle_Ready", .7f);
                Play("Chop1H_Ready_To_Relaxed");
                if (tool != ItemId.None) Hold(tool);
            }
            time = routine.Count > 0 && what != CampActivity.Sleep ? Mathf.Repeat(startAt, total) : 0;
            if (what == CampActivity.Sleep) loopTotal = total - routine[0].duration;
            Apply();
        }

        float loopTotal;

        void Hold(ItemId item)
        {
            var mesh = ItemModels.Build(item, new System.Random(7 + (int)item));
            if (!mesh) return;
            held = new GameObject("Held " + item, typeof(MeshFilter), typeof(MeshRenderer));
            held.GetComponent<MeshFilter>().sharedMesh = mesh;
            held.GetComponent<MeshRenderer>().sharedMaterial = ItemModels.HeldMaterial(item);
            held.transform.SetParent(transform, true);
        }

        void LateUpdate() { time += Time.unscaledDeltaTime; Apply(); }

        void Apply()
        {
            if (routine.Count == 0 || !rig) return;
            float t = time;
            if (activity == CampActivity.Sleep && t >= routine[0].duration) t = routine[0].duration + Mathf.Repeat(t - routine[0].duration, loopTotal);
            else if (activity != CampActivity.Sleep) t = Mathf.Repeat(t, total);
            int index = 0; float local = t;
            while (index < routine.Count - 1 && local >= routine[index].duration) { local -= routine[index].duration; index++; }
            var step = routine[index];
            float length = Mathf.Max(.01f, step.clip.length);
            step.clip.SampleAnimation(rig.gameObject, step.duration > length + .01f ? Mathf.Repeat(local, length) : Mathf.Min(local, length));

            if (activity == CampActivity.Sleep)
            {
                // CharacterSleepAnimation: lay the body on the real surface, the lower the hips the more of the difference applies
                float scale = restHeight / .87f;
                float lowered = Mathf.Clamp01((restHeight - (hips.position.y - transform.position.y)) / (.3f * Mathf.Max(.1f, restHeight)));
                hips.position += Vector3.up * ((sleepSurface - transform.position.y - (.37f + .12f) * scale) * lowered);
            }
            if (held && hand)
            {
                Vector3 at = female ? new Vector3(.00007f, .00093f, .00043f) : new Vector3(.00008f, .00113f, .00048f);
                at.x = -at.x; // side 1 (right hand), as CombatGripPoint
                held.transform.SetPositionAndRotation(hand.TransformPoint(at), hand.rotation * RightGrip);
            }
        }
    }
}

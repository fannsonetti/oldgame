using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// The fire on a lit torch: the campfire's own flame, embers, smoke and flickering light at torch size. It belongs to the
    /// held model, so everyone who sees <see cref="ItemId.LitTorch"/> in a hand sees it burn, and it warms whoever is close.
    /// </summary>
    [DefaultExecutionOrder(1000)] // after the hand has been posed
    public sealed class TorchFire : MonoBehaviour
    {
        /// <summary>Fire warmth at the flame (a full campfire is 1) and the metres over which it fades.</summary>
        public const float Heat = .35f, Reach = 1.8f;
        static readonly List<TorchFire> burning = new List<TorchFire>();

        void OnEnable() => burning.Add(this);
        void OnDisable() => burning.Remove(this);
        void LateUpdate() => transform.rotation = Quaternion.identity; // flames stand up however the stick leans

        /// <summary>The warmth of the nearest torch felt at a point, 0..<see cref="Heat"/>.</summary>
        public static float Warmth(Vector3 at)
        {
            float best = 0;
            foreach (var t in burning) best = Mathf.Max(best, Heat * Mathf.SmoothStep(0, 1, 1 - Mathf.Clamp01((Vector3.Distance(t.transform.position, at) - .5f) / Reach)));
            return best;
        }

        /// <param name="top">The height of the head's crown on the torch model.</param>
        public static void Attach(Transform torch, float top)
        {
            var go = new GameObject("Torch fire"); go.SetActive(false);
            go.transform.SetParent(torch, false); go.transform.localPosition = Vector3.up * (top - .13f); go.transform.localScale = Vector3.one * .3f;
            var light = new GameObject("Torch light", typeof(Light)).GetComponent<Light>();
            light.transform.SetParent(go.transform, false); light.transform.localPosition = Vector3.up;
            light.type = LightType.Point; light.range = 7.5f; light.color = new Color(1f, .58f, .26f); light.shadows = LightShadows.None;
            var env = FindObjectOfType<CampsiteEnvironment>();
            var fire = go.AddComponent<Campfire>();
            fire.fireLight = light; fire.baseIntensity = 1.8f; fire.carried = true;
            fire.particleShader = env ? env.unlitShader : Shader.Find("Primal/PS1 Unlit"); fire.smokeTex = Resources.Load<Texture2D>("Camp/smoke");
            go.AddComponent<TorchFire>();
            go.SetActive(true);
        }
    }
}

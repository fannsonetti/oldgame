using System;
using UnityEngine;

namespace Primal
{
    /// <summary>Where the camera looks during customization, and the player's own turn and zoom on top of it. Nothing here follows the
    /// survivor's proportions: the sizes are a reference body's, so a taller or broader survivor simply looks it.</summary>
    public sealed partial class SoulStage
    {
        // A region is framed about the head (offset upwards in head heights, share of the screen height a reference head takes) or, with
        // share 0, as the one fixed view of the whole body. Face regions follow the head and turn the face to the viewer.
        readonly struct Region
        {
            public readonly string id; public readonly bool face; public readonly float up, share;
            public Region(string id, bool face, float up, float share) { this.id = id; this.face = face; this.up = up; this.share = share; }
        }
        static readonly Region[] Regions = {
            new Region("body", false, 0, 0),
            new Region("hair", true, -.05f, .42f),
            new Region("jaw", true, -.25f, .5f),
            new Region("eyes", true, -.17f, .8f),
            new Region("mouth", true, -.36f, .8f),
            new Region("face", true, 0, .6f),
            new Region("bust", true, -.75f, .24f),
        };
        public static bool Frames(string id) => Array.Exists(Regions, r => r.id == id);

        const float Droop = 13, Loll = 4;             // degrees the limp head keeps when its face is turned to the viewer
        const float NearestZoom = 2, FurthestZoom = .6f;
        Region region = Regions[0];
        bool eyes;
        // Every region holds a share of the view and the shares glide, so switching again halfway never jumps.
        readonly float[] weight = { 1, 0, 0, 0, 0, 0, 0 }, glide = new float[Regions.Length];
        float closeness, approach, spin, spinGoal, zoom = 1, zoomGoal = 1;
        Vector3 towardsViewer = Vector3.back;

        /// <summary>Moves to a body region.</summary>
        public void Frame(string id, bool openEyes) { region = Array.Find(Regions, r => r.id == id); eyes = openEyes; }
        public void Turn(float degrees) => spinGoal += degrees;
        public void Zoom(float steps) => zoomGoal = Mathf.Clamp(zoomGoal * Mathf.Exp(steps * .12f), FurthestZoom, NearestZoom);
        /// <summary>Back to the region's own view, by the shorter way round.</summary>
        public void Recentre() { spinGoal -= Mathf.DeltaAngle(0, spinGoal); zoomGoal = 1; }

        void UpdateView(float dt)
        {
            float follow = 1 - Mathf.Exp(-dt * 12);
            spin = Mathf.Lerp(spin, spinGoal, follow); zoom = Mathf.Lerp(zoom, zoomGoal, follow);
            float sum = 0;
            for (int i = 0; i < weight.Length; i++)
            {
                weight[i] = Mathf.SmoothDamp(weight[i], Regions[i].id == region.id ? 1 : 0, ref glide[i], .32f, Mathf.Infinity, dt);
                sum += weight[i];
            }
            for (int i = 0; i < weight.Length; i++) weight[i] /= sum;
        }

        // The reference body the camera is set for: its head height, and the fixed full view's middle above the hips, half height and
        // radius, with room for the tallest survivor.
        const float ReferenceHead = .31f, ViewMiddle = 0, ViewHalf = 1.15f, ViewRadius = .55f;

        /// <summary>The point a body's view is centred on, and the distance from it.</summary>
        void Measure(Soul body, float left, float slope, out Vector3 anchor, out float distance)
        {
            float wide = ViewRadius / (.86f * Mathf.Max(.05f, 1 - left) * slope * cam.aspect), tall = ViewHalf / (.82f * slope);
            float full = Mathf.Max(wide, tall) + ViewRadius * .3f;
            var hips = body.pivot.position;
            if (!body.look.Head(out var crown, out _, out _, out _)) crown = hips;
            // as if the body had finished growing out of the soul, so the camera holds still meanwhile
            crown = hips + (crown - hips) / Mathf.Max(.05f, body.pivot.localScale.x);
            anchor = Vector3.zero; float log = 0;
            for (int i = 0; i < weight.Length; i++)
            {
                var r = Regions[i];
                bool whole = r.share == 0;
                anchor += weight[i] * (whole ? hips + Vector3.up * ViewMiddle : crown + Vector3.up * (r.up * ReferenceHead));
                log += weight[i] * Mathf.Log(whole ? full : ReferenceHead / (2 * slope * r.share));
            }
            distance = Mathf.Exp(log);
        }

        Vector3 FocusPosition(Soul local)
        {
            float left = 0;
            if (customization)
            {
                customization.GetWorldCorners(customizationCorners);
                var canvas = customization.GetComponentInParent<Canvas>();
                var uiCamera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
                float right = RectTransformUtility.WorldToScreenPoint(uiCamera, customizationCorners[2]).x;
                left = Mathf.Clamp01((right - cam.pixelRect.xMin) / Mathf.Max(1, cam.pixelWidth));
            }
            float slope = Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad);
            var anchor = local.root.position; float distance = 6;
            if (local.pivot)
            {
                Measure(local, left, slope, out anchor, out distance);
                if (local.next != null && local.next.pivot)
                {
                    Measure(local.next, left, slope, out var other, out float further);
                    float t = Mathf.SmoothStep(0, 1, local.reshape);
                    anchor = Vector3.Lerp(anchor, other, t); distance = Mathf.Lerp(distance, further, t);
                }
            }
            distance = Mathf.Max(.3f, distance / zoom);
            // The subject stands in the middle of what the column leaves free: [left, 1] of the width, the full height.
            var toSubject = cam.transform.rotation * new Vector3(left * slope * distance * cam.aspect, 0, distance);
            towardsViewer = -toSubject.normalized;
            return transform.InverseTransformPoint(anchor - toSubject);
        }
    }
}

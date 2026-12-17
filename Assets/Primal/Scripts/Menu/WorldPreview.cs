using System;
using System.Threading;
using System.Threading.Tasks;
using Primal.UI;
using Primal.WorldGen;
using UnityEngine;
using UnityEngine.UI;

namespace Primal
{
    /// <summary>A picture of the world that a seed and settings would make. It is worked out in the background, and the newest request always wins.</summary>
    public sealed class WorldPreview : MonoBehaviour
    {
        const float Settle = .25f;
        RawImage image; Text note; Texture2D picture; PreviewMode mode;
        Task<WorldPlan> work; CancellationTokenSource stop; int wantedSeed; WorldSettings wanted; float due;

        /// <summary>The last finished world; null until there is one.</summary>
        public WorldPlan Plan { get; private set; }
        public bool Busy => wanted != null || work != null;
        public event Action<WorldPlan> Ready;

        public static WorldPreview Create(Transform parent, Vector2 topLeft, float size)
        {
            var frame = UIFactory.Rect(parent, "World preview", new Vector2(0, 1), new Vector2(0, 1), topLeft, Vector2.one * size);
            var backing = frame.gameObject.AddComponent<Image>(); backing.color = Theme.Panel; backing.raycastTarget = false;
            var edge = UIFactory.Stretch(frame, "Edge").gameObject.AddComponent<ButtonFrame>(); edge.color = Theme.Line; edge.raycastTarget = false;
            var preview = frame.gameObject.AddComponent<WorldPreview>();
            preview.image = new GameObject("Picture", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>(); preview.image.transform.SetParent(frame, false);
            preview.image.raycastTarget = false; preview.image.enabled = false; UIFactory.StretchLabel(preview.image.rectTransform);
            preview.image.rectTransform.offsetMin = Vector2.one * 4; preview.image.rectTransform.offsetMax = Vector2.one * -4;
            preview.note = UIFactory.Label(frame, "", Theme.Display, 15, Theme.Text, TextAnchor.LowerLeft, .6f);
            UIFactory.StretchLabel(preview.note.rectTransform); preview.note.rectTransform.offsetMin = new Vector2(16, 12);
            return preview;
        }

        /// <summary>Asks for a world. Waits a moment for the slider to settle unless <paramref name="now"/>.</summary>
        public void Request(int seed, WorldSettings settings, bool now = false)
        {
            Cancel(); wantedSeed = seed; wanted = settings.Copy(); due = now ? 0 : Time.unscaledTime + Settle; note.text = "SURVEYING…";
        }

        public void Show(PreviewMode view) { mode = view; Draw(); }

        public void Cancel() { stop?.Cancel(); stop = null; work = null; wanted = null; note.text = ""; }

        void Update()
        {
            if (wanted != null && Time.unscaledTime >= due)
            {
                int seed = wantedSeed; var settings = wanted; wanted = null; stop = new CancellationTokenSource(); var token = stop.Token;
                work = Task.Run(() => WorldGenerator.Make(seed, settings, token), token);
            }
            if (work == null || !work.IsCompleted) return;
            var done = work; work = null; stop = null; note.text = "";
            if (done.IsCanceled) return;
            if (done.IsFaulted) { note.text = "COULD NOT DRAW THIS WORLD"; Debug.LogException(done.Exception); return; }
            Plan = done.Result; Draw(); Ready?.Invoke(Plan);
        }

        void Draw()
        {
            if (Plan == null) return;
            if (!picture || picture.width != Plan.N)
            {
                if (picture) Destroy(picture);
                picture = new Texture2D(Plan.N, Plan.Rows, TextureFormat.RGBA32, false) { name = "World preview", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            }
            picture.SetPixels32(PlanPainter.Paint(Plan, mode)); picture.Apply(false); image.texture = picture; image.enabled = true;
        }

        void OnDisable() => Cancel();
        void OnDestroy() { if (picture) Destroy(picture); }
    }
}

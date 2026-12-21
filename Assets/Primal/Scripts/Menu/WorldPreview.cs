using System;
using System.Threading;
using System.Threading.Tasks;
using Primal.UI;
using Primal.WorldGen;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal
{
    /// <summary>A picture of the world that a seed and settings would make. It is worked out in the background, and the newest request always wins.</summary>
    public sealed class WorldPreview : MonoBehaviour, IBeginDragHandler, IDragHandler
    {
        /// <summary>How a planet is drawn. A world with edges is always flat.</summary>
        public enum Projection { Globe, Mercator }

        const float Settle = .25f, Turn = .4f; const int GlobeSize = 384, MapWidth = 512;
        RawImage image; Text note; Texture2D picture; PreviewMode mode; Projection projection;
        // the globe's centre, in degrees; a drag turns it. Task: a round world is drawn in the background, and the newest request wins.
        double latitude = 15, longitude; bool centred; Task<(Color32[], int, int)> drawing; bool again;
        Task<WorldPlan> work; CancellationTokenSource stop; int wantedSeed; WorldSettings wanted; float due;

        /// <summary>The last finished world; null until there is one.</summary>
        public WorldPlan Plan { get; private set; }
        public bool Busy => wanted != null || work != null;
        public event Action<WorldPlan> Ready;
        public event Action<Vector2> GlobeDragged;
        bool externalGlobe;
        string surveyStats;
        public bool VisibleReady => projection == Projection.Globe || (drawing == null && image.enabled);

        public static WorldPreview Create(Transform parent, Vector2 topLeft, float size)
        {
            var frame = UIFactory.Rect(parent, "World preview", new Vector2(0, 1), new Vector2(0, 1), topLeft, Vector2.one * size);
            var backing = frame.gameObject.AddComponent<Image>(); backing.color = Theme.Panel; backing.raycastTarget = false;
            var edge = UIFactory.Stretch(frame, "Edge").gameObject.AddComponent<ButtonFrame>(); edge.color = Theme.Line; edge.raycastTarget = false;
            var preview = frame.gameObject.AddComponent<WorldPreview>();
            preview.image = new GameObject("Picture", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>(); preview.image.transform.SetParent(frame, false);
            backing.raycastTarget = true; // the frame takes the drag that turns a globe
            preview.image.raycastTarget = false; preview.image.enabled = false; UIFactory.StretchLabel(preview.image.rectTransform);
            preview.image.rectTransform.offsetMin = Vector2.one * 4; preview.image.rectTransform.offsetMax = Vector2.one * -4;
            preview.note = UIFactory.Label(frame, "", Theme.Display, 15, Theme.Text, TextAnchor.LowerLeft, .6f);
            UIFactory.StretchLabel(preview.note.rectTransform); preview.note.rectTransform.offsetMin = new Vector2(16, 12);
            return preview;
        }

        internal void UseSolarGlobe()
        {
            externalGlobe = true;
            GetComponent<Image>().color = Color.clear;
            transform.Find("Edge").gameObject.SetActive(false);
            note.alignment = TextAnchor.LowerCenter;
        }

        /// <summary>Asks for a world. Waits a moment for the slider to settle unless <paramref name="now"/>.</summary>
        public void Request(int seed, WorldSettings settings, bool now = false)
        {
            Cancel(); wantedSeed = seed; wanted = settings.Copy(); due = now ? 0 : Time.unscaledTime + (externalGlobe ? .065f : Settle); note.text = "SURVEYING…";
            if (externalGlobe) image.enabled = false;
        }

        public void Show(PreviewMode view) { mode = view; if (externalGlobe) image.enabled = false; if (!Busy) Draw(); }

        /// <summary>Globe or Mercator map for a planet.</summary>
        public void Show(Projection view)
        {
            projection = view;
            if (externalGlobe)
            {
                image.enabled = false;
                GetComponent<Image>().color = view == Projection.Mercator ? Theme.Panel : Color.clear;
            }
            if (!Busy) Draw();
        }

        public void OnBeginDrag(PointerEventData e) { }
        public void OnDrag(PointerEventData e)
        {
            if (externalGlobe && projection == Projection.Globe) { GlobeDragged?.Invoke(e.delta); return; }
            if (Plan == null || !Plan.Settings.Round || projection != Projection.Globe) return;
            longitude = (longitude - e.delta.x * Turn + 540) % 360 - 180; latitude = Mathf.Clamp((float)(latitude - e.delta.y * Turn), -90, 90); Draw();
        }

        public void Cancel() { stop?.Cancel(); stop?.Dispose(); stop = null; work = null; wanted = null; drawing = null; again = false; note.text = ""; }

        void Update()
        {
            if (wanted != null && Time.unscaledTime >= due)
            {
                int seed = wantedSeed; var settings = wanted; wanted = null; stop = new CancellationTokenSource(); var token = stop.Token;
                work = Task.Run(() => WorldGenerator.Make(seed, settings, token), token);
            }
            if (drawing != null && drawing.IsCompleted) Finish();
            if (work == null || !work.IsCompleted) return;
            var done = work; work = null; stop.Dispose(); stop = null; note.text = "";
            if (done.IsCanceled) return;
            if (done.IsFaulted) { note.text = "COULD NOT DRAW THIS WORLD"; Debug.LogException(done.Exception); return; }
            Plan = done.Result;
            if (externalGlobe) surveyStats = SurveyStats(Plan);
            centred = false; Draw(); Ready?.Invoke(Plan);
        }

        static string SurveyStats(WorldPlan plan)
        {
            int sea = 0, lakes = 0;
            for (int i=0; i<plan.Cells; i++)
            {
                if (plan.IsSea(i)) sea++;
                else if (plan.IsLake(i)) lakes++;
            }
            int oceanPercent = Mathf.RoundToInt(100f*sea/plan.Cells);
            int lakePercent = Mathf.RoundToInt(100f*lakes/plan.Cells);
            int landPercent = 100-oceanPercent-lakePercent;
            double area = plan.Surface.Period*plan.Surface.Period/2e6;
            return $"{area:0.0} km²   ·   {landPercent}% land   ·   {oceanPercent}% ocean   ·   {lakePercent}% lakes";
        }

        void Draw()
        {
            if (Plan == null) return;
            if (externalGlobe)
            {
                note.text = surveyStats;
                if (projection == Projection.Globe) { image.enabled = false; return; }
            }
            if (Plan.Settings.Round) { DrawRound(); return; }
            if (!picture || picture.width != Plan.N || picture.height != Plan.Rows || picture.filterMode != FilterMode.Point)
            {
                if (picture) Destroy(picture);
                picture = new Texture2D(Plan.N, Plan.Rows, TextureFormat.RGBA32, false) { name = "World preview", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            }
            picture.SetPixels32(PlanPainter.Paint(Plan, mode)); picture.Apply(false); image.texture = picture; image.enabled = true; Fit(1, 1);
        }

        /// <summary>A planet, as a globe or a Mercator map; the first view is the globe turned to where the player will arrive.</summary>
        void DrawRound()
        {
            if (drawing != null) { again = true; return; } // finish this one first, then draw what is wanted now
            var plan = Plan; var view = mode; bool globe = projection == Projection.Globe;
            if (!centred)
            {
                centred = true; var at = plan.Centre(plan.start); var d = plan.Surface.Direction(at.x, at.z);
                latitude = Math.Asin(Math.Max(-1, Math.Min(1, d.z))) * 180 / Math.PI; longitude = Math.Atan2(d.y, d.x) * 180 / Math.PI;
            }
            double lat = latitude, lon = longitude; int width = globe ? GlobeSize : MapWidth, height = globe ? GlobeSize : PlanetMap.HeightFor(MapWidth);
            drawing = Task.Run(() => (globe ? PlanetMap.GlobeTurning(plan, view, width, lat, lon) : PlanetMap.Mercator(plan, view, width, height), width, height));
            if (!externalGlobe && picture == null) note.text = "DRAWING…";
        }

        void Finish()
        {
            var done = drawing; drawing = null; if (!externalGlobe) note.text = "";
            if (done.IsFaulted) { Debug.LogException(done.Exception); note.text = "COULD NOT DRAW THIS WORLD"; return; }
            if (externalGlobe && again) { again = false; Draw(); return; }
            if (externalGlobe && projection == Projection.Globe) return;
            var (pixels, width, height) = done.Result;
            if (!picture || picture.width != width || picture.height != height)
            {
                if (picture) Destroy(picture);
                picture = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = "World preview", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            }
            picture.SetPixels32(pixels); picture.Apply(false); image.texture = picture; image.enabled = true;
            Fit(width, height);
            if (again) { again = false; DrawRound(); } // what was asked for while this drew
        }

        /// <summary>Keeps a picture's proportions inside the frame.</summary>
        void Fit(int width, int height)
        {
            var frame = (RectTransform)image.transform.parent; float inner = externalGlobe ? Mathf.Min(frame.rect.width - 24, (frame.rect.height - 82) * width / height) : frame.rect.width - 8; var r = image.rectTransform;
            if (width == height || height == 0) { UIFactory.StretchLabel(r); r.offsetMin = Vector2.one * 4; r.offsetMax = Vector2.one * -4; return; }
            r.anchorMin = r.anchorMax = new Vector2(.5f, .5f); r.pivot = new Vector2(.5f, .5f); r.anchoredPosition = Vector2.zero; r.sizeDelta = new Vector2(inner, inner * height / width);
        }

        void OnDisable() => Cancel();
        void OnDestroy() { if (picture) Destroy(picture); }
    }
}

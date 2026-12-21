using System.Collections.Generic;
using UnityEngine;

namespace Primal
{
    /// <summary>
    /// Draws the creator's tiles: the survivor's own head wearing one choice, on a transparent background. One bare survivor per sex
    /// is dressed and photographed again and again, a few pictures each frame; a tile keeps its old picture until the new one is ready.
    /// </summary>
    public sealed class SurvivorPreviews : MonoBehaviour
    {
        const int Layer = 26, Width = 326, Height = 244; // twice a tile at the reference resolution
        const float FrameBudget = .008f, FieldOfView = 16;
        static readonly Vector3 Studio = new Vector3(0, -6000, 0);

        /// <summary>How a category is photographed: degrees turned from the front, middle in head heights above the head's own, picture height in head heights.</summary>
        static (float turn, float up, float height) Shot(string category) => category switch
        {
            "hair" => (58, -.08f, 1.6f),
            "beards" => (24, -.22f, 1.25f),
            "noses" => (24, 0, 1.02f),
            "skins" => (20, -.55f, 2.1f),
            _ => (0, 0, 1.02f),
        };

        sealed class Model { public GameObject body; public OriginalSurvivorLook look; public Material material; }
        readonly Dictionary<CharacterKind, Model> models = new Dictionary<CharacterKind, Model>();
        readonly Dictionary<CreatorTile, RenderTexture> pictures = new Dictionary<CreatorTile, RenderTexture>();
        readonly List<(CreatorTile tile, string category, string id, CharacterAppearance look, CharacterKind kind)> waiting = new List<(CreatorTile, string, string, CharacterAppearance, CharacterKind)>();
        GameObject studio;
        Camera cam;

        public bool Busy => waiting.Count > 0;

        /// <summary>Asks for a picture; a newer request for the same tile replaces the older one.</summary>
        public void Draw(CreatorTile tile, string category, string id, CharacterAppearance look, CharacterKind kind)
        {
            waiting.RemoveAll(w => w.tile == tile);
            waiting.Add((tile, category, id, look, kind));
        }

        /// <summary>Forgets the open page's tiles and their pictures.</summary>
        public void Clear()
        {
            waiting.Clear();
            foreach (var p in pictures.Values) Drop(p);
            pictures.Clear();
        }

        void Update()
        {
            float start = Time.realtimeSinceStartup;
            while (waiting.Count > 0)
            {
                var next = waiting[0]; waiting.RemoveAt(0);
                if (!next.tile) continue;
                if (!pictures.TryGetValue(next.tile, out var picture)) pictures[next.tile] = picture = Picture();
                Render(picture, next.category, next.id, next.look, next.kind);
                next.tile.Rendered(picture);
                if (Time.realtimeSinceStartup - start > FrameBudget) break;
            }
        }

        public static RenderTexture Picture() => new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "Survivor preview", antiAliasing = 4 };

        public void Render(RenderTexture into, string category, string id, CharacterAppearance look, CharacterKind kind)
        {
            if (!studio) Build();
            if (!models.TryGetValue(kind, out var model)) models[kind] = model = Pose(kind);
            // the reference body with the survivor's colours and features, without what would cover the choice
            var worn = new CharacterAppearance(look.skin, look.face, look.hair) { parts = look.parts };
            foreach (var cover in new[] { "hair", "beards" }) worn = worn.With(cover, SurvivorParts.None);
            worn = worn.With("details", null);
            worn = worn.With(category, id);

            studio.SetActive(true); model.body.SetActive(true);
            model.look.SetOpen(category == "eyes");
            model.look.Dress(worn);
            model.look.Settle();
            if (category != "skins") model.look.ShowHeadOnly(true);
            model.look.Head(out var centre, out var facing, out var up, out float head);
            up.Normalize();
            var (turn, above, height) = Shot(category);
            var from = Quaternion.AngleAxis(turn, up) * facing;
            float distance = head * height / (2 * Mathf.Tan(FieldOfView * .5f * Mathf.Deg2Rad));
            cam.transform.SetPositionAndRotation(centre + up * (above * head) + from * distance, Quaternion.LookRotation(-from, up));
            cam.targetTexture = into;
            cam.Render();
            cam.targetTexture = null;
            model.body.SetActive(false); studio.SetActive(false);
        }

        void Build()
        {
            studio = new GameObject("Survivor preview studio");
            studio.transform.position = Studio;
            cam = new GameObject("Camera").AddComponent<Camera>();
            cam.transform.SetParent(studio.transform, false);
            cam.enabled = false; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.clear; cam.cullingMask = 1 << Layer;
            cam.fieldOfView = FieldOfView; cam.nearClipPlane = .05f; cam.farClipPlane = 20; cam.aspect = Width / (float)Height; cam.allowHDR = false;
            // soft and nearly frontal, so the small features read
            Lamp(new Color(1, .95f, .87f), 1.45f, new Vector3(.45f, -.4f, -1));
            Lamp(new Color(.72f, .82f, 1), .55f, new Vector3(-.8f, .1f, -.6f));
            studio.SetActive(false);
        }

        void Lamp(Color colour, float strength, Vector3 direction)
        {
            var l = new GameObject("Lamp").AddComponent<Light>();
            l.transform.SetParent(cam.transform, false);
            l.transform.localRotation = Quaternion.LookRotation(new Vector3(direction.x, direction.y, -direction.z));
            l.type = LightType.Directional; l.color = colour; l.intensity = strength; l.shadows = LightShadows.None; l.cullingMask = 1 << Layer;
        }

        Model Pose(CharacterKind kind)
        {
            var body = Instantiate(OriginalSurvivorLook.Model(kind), studio.transform);
            foreach (var t in body.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            foreach (var a in body.GetComponentsInChildren<Animator>()) a.enabled = false;
            foreach (var a in body.GetComponentsInChildren<Animation>()) a.enabled = false; // photographed in the rest pose
            var skin = body.GetComponentInChildren<SkinnedMeshRenderer>();
            skin.updateWhenOffscreen = true; skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var material = new Material(skin.sharedMaterial);
            foreach (var flat in new[] { "_Smoothness", "_Glossiness", "_Metallic", "_SpecularHighlights", "_EnvironmentReflections" }) if (material.HasProperty(flat)) material.SetFloat(flat, 0);
            var closed = Resources.Load<Texture2D>("Characters/Original/Original_" + (kind == CharacterKind.Cavewoman ? "Female" : "Male") + "_ClosedEyes");
            if (closed) material.mainTexture = closed;
            skin.sharedMaterial = material;
            var look = body.AddComponent<OriginalSurvivorLook>();
            look.Init(skin, material, (Texture2D)material.mainTexture, kind);
            return new Model { body = body, look = look, material = material };
        }

        static void Drop(Object o) { if (o is RenderTexture r) r.Release(); if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        void OnDestroy()
        {
            Clear();
            foreach (var m in models.Values) if (m.material) Drop(m.material);
            if (studio) Drop(studio);
        }
    }
}

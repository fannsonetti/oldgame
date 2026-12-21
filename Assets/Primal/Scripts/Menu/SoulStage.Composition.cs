using System.Reflection;
using System.Threading.Tasks;
using Primal.Planet;
using Primal.WorldGen;
using UnityEngine;

namespace Primal
{
    public sealed partial class SoulStage
    {
        // Separate cameras preserve the original opaque body and orbital shaders while fading the background as a whole.
        const int RemoteLayer = 29, GlobeLayer = 28;
        const float GlobeDistance = 4f, GlobeFieldOfView = 34f;
        static readonly float GlobeImageRadius = .5f / (Mathf.Sqrt(GlobeDistance * GlobeDistance - 1) * Mathf.Tan(GlobeFieldOfView * .5f * Mathf.Deg2Rad));
        static readonly Vector3 GlobeSun = new Vector3(-.67f, .58f, -.65f).normalized;
        Camera backgroundCamera, globeCamera;
        RenderTexture backgroundImage, globeImage;
        Material backgroundMaterial, globeCardMaterial, worldMaterial, invitationStars;
        Transform backgroundCard, globeCard;
        PlanetWorld globeWorld;
        PlanetGlobe globe;
        Task<WorldPlan> planetBuild;
        float isolation;
        CanvasGroup partyControls;
        RectTransform customization;
        readonly Vector3[] customizationCorners = new Vector3[4];
        const float HeadShare = .44f; // of the screen height, on the face pages
        static readonly Vector3 GlobeCentre = new Vector3(0, -12000, 0);

        public void SetCustomizationBounds(RectTransform bounds, CanvasGroup controls)
        {
            customization = bounds;
            partyControls = controls;
        }

        static void SetSoulLayer(Soul s, int layer)
        {
            foreach (var t in s.root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            if (s.pivot) foreach (var t in s.pivot.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            if (s.next != null && s.next.pivot)
                foreach (var t in s.next.pivot.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        Transform Card(string name, int layer, Texture texture, out Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name; go.layer = layer;
            Destroy(go.GetComponent<Collider>());
            material = new Material(Resources.Load<Shader>("SoulLobbyComposite"));
            material.mainTexture = texture;
            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        void BeginComposition()
        {
            backgroundImage = new RenderTexture(Mathf.Max(1, Screen.width), Mathf.Max(1, Screen.height), 24, RenderTextureFormat.ARGB32) { name = "Soul background" };
            int globeResolution = Mathf.Clamp(Screen.width, 1024, 2048);
            backgroundImage.Create();

            var bg = new GameObject("Soul background camera"); bg.transform.SetParent(transform, false);
            backgroundCamera = bg.AddComponent<Camera>();
            backgroundCamera.CopyFrom(cam); backgroundCamera.cullingMask = 1 << RemoteLayer;
            // Vestige is additive and deliberately writes RGB only. An opaque black backing
            // keeps those pixels visible when this image is composited with the local soul.
            backgroundCamera.clearFlags = CameraClearFlags.SolidColor; backgroundCamera.backgroundColor = Color.black;
            backgroundCamera.targetTexture = backgroundImage; backgroundCamera.depth = 40;
            backgroundCard = Card("Background composition", Layer, backgroundImage, out backgroundMaterial);
            backgroundCard.SetParent(cam.transform, false);

            if (solar != null)
            {
                solar.Connect(menu.Canvas,cam);
                globeCard = Card("Live orbital view",RemoteLayer,solar.View,out globeCardMaterial);
                globeCard.SetParent(backgroundCamera.transform,false);
                return;
            }

            // Direct invitations have no solar feed. Put the same sky behind their globe.
            invitationStars = SolarOrbits.Starfield(backgroundCamera, RemoteLayer);
            globeImage = new RenderTexture(globeResolution,globeResolution,24,RenderTextureFormat.ARGB32) { name="GamePlanet globe" };
            globeImage.Create();
            var globeGo = new GameObject("GamePlanet camera"); globeGo.transform.SetParent(transform, false);
            globeCamera = globeGo.AddComponent<Camera>();
            globeCamera.clearFlags = CameraClearFlags.SolidColor; globeCamera.backgroundColor = Color.clear;
            globeCamera.cullingMask = 1 << GlobeLayer; globeCamera.fieldOfView = GlobeFieldOfView; globeCamera.nearClipPlane = 1;
            globeCamera.farClipPlane = 10000; globeCamera.targetTexture = globeImage; globeCamera.depth = 30;
            globeCamera.aspect = 1; globeCamera.allowHDR = false; globeCamera.allowMSAA = false; globeCamera.enabled = false;
            globeCard = Card("Planet in the lobby", RemoteLayer, globeImage, out globeCardMaterial);
            globeCard.SetParent(backgroundCamera.transform, false);
            globeCardMaterial.EnableKeyword("SOUL_LOBBY_GLOBE");
            globeCardMaterial.SetFloat("_DiskRadius", GlobeImageRadius);
            globeCardMaterial.SetVector("_SunDirection", GlobeSun);
            globeCard.gameObject.SetActive(false);

            // Render the selected planet without opening a gameplay world.
            var save = lobby.World;
            var settings = WorldSettings.ProceduralPlanet();
            settings.sizeKm2 = 16;
            int seed = 1;
            if (save != null && save.IsPlanet && save.Unplayable == null)
            {
                settings = save.world.Copy();
                seed = SaveSystem.SeedToInt(save.seed);
            }
            planetBuild ??= Task.Run(() => WorldGenerator.Build(seed, settings));
        }

        void OpenGlobe(WorldPlan plan)
        {
            var go = new GameObject("Lobby planet data"); go.transform.SetParent(transform, false);
            globeWorld = go.AddComponent<PlanetWorld>(); globeWorld.enabled = false;
            worldMaterial = new Material(Shader.Find("Standard"));
            globeWorld.objectMaterial = worldMaterial;
            globeWorld.Open(plan);
            globe = new PlanetGlobe(globeWorld, transform, Resources.Load<Shader>("SoulLobbyGlobe"));
            // PlanetGlobe owns its generated chunks, all under its own root.
            var root = transform.Find("Orbital Globe");
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = GlobeLayer;
            float radius = (float)plan.Surface.Radius;
            globeCamera.transform.position = GlobeCentre + Vector3.back * (radius * GlobeDistance);
            globeCamera.transform.rotation = Quaternion.identity;
            var m = globe.Material;
            m.SetVector("_Centre", GlobeCentre);
            m.SetVector("_SunDirection", GlobeSun);
        }

        void UpdateComposition(float dt)
        {
            int width = Mathf.Max(1, Screen.width), height = Mathf.Max(1, Screen.height);
            if (backgroundImage.width != width || backgroundImage.height != height)
            {
                backgroundCamera.targetTexture = null;
                backgroundImage.Release();
                backgroundImage.width = width; backgroundImage.height = height;
                backgroundImage.Create();
                backgroundCamera.targetTexture = backgroundImage;
            }
            if (planetBuild != null && planetBuild.IsCompleted)
            {
                if (planetBuild.IsFaulted) Debug.LogException(planetBuild.Exception);
                else if (!planetBuild.IsCanceled) OpenGlobe(planetBuild.Result);
                planetBuild = null;
            }
            if (globe != null)
                globe.Update(globeCamera.transform.position, GlobeCentre, (float)globeWorld.Surface.Radius, p => p, detailScale: 2.5f);

            isolation = Mathf.MoveTowards(isolation, focused ? 1 : 0, dt / .65f);
            float opacity = 1 - Mathf.SmoothStep(0, 1, isolation);
            bool backgroundVisible = opacity > 0;
            backgroundMaterial.SetFloat("_Opacity", opacity);
            backgroundCamera.enabled = backgroundVisible;
            backgroundCard.gameObject.SetActive(backgroundVisible);
            bool showGlobe = backgroundVisible && globe != null && globe.Ready;
            if (globeCamera) globeCamera.enabled = showGlobe;
            globeCard.gameObject.SetActive(solar != null || showGlobe);
            if (partyControls)
            {
                partyControls.alpha = opacity;
                partyControls.blocksRaycasts = partyControls.interactable = !focused;
            }

            backgroundCamera.transform.SetPositionAndRotation(cam.transform.position, cam.transform.rotation);
            backgroundCamera.fieldOfView = cam.fieldOfView; backgroundCamera.aspect = cam.aspect;
            float cardDepth = solar == null ? 30 : 30 + Mathf.Max(0,-Vector3.Dot(cam.transform.localPosition,cam.transform.forward));
            backgroundCamera.farClipPlane = cam.farClipPlane = cardDepth + 10;
            float h = 2 * cardDepth * Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad);
            float w = h * cam.aspect;
            backgroundCard.localPosition = Vector3.forward * cardDepth;
            backgroundCard.localScale = new Vector3(w, h, 1);

            if (solar != null)
            {
                globeCard.localPosition = Vector3.forward*cardDepth;
                globeCard.localScale = new Vector3(w,h,1);
                var center = cam.WorldToViewportPoint(transform.TransformPoint(Positions[0]));
                Color tint = Color.white;
                if (lobby && lobby.LocalId != null && souls.TryGetValue(lobby.LocalId,out var occupant))
                {
                    center = cam.WorldToViewportPoint(Chest(occupant));
                    tint = occupant.tint;
                }
                solar.OrbitFrame(center,tint,Arriving ? Contact-arrival : 2);
                return;
            }

            // Anchor the sea-level disk in viewport space. The frame crops its right and bottom edges.
            float radius = Mathf.Min(.46f * w, 1.1f * h);
            globeCard.localPosition = new Vector3(radius, .41f * h - radius, cardDepth);
            globeCard.localScale = new Vector3(radius / GlobeImageRadius, radius / GlobeImageRadius, 1);
        }

        Vector3 FocusPosition(Soul local)
        {
            // Centre the visible body, when available, instead of centring its hip pivot.
            var bounds = new Bounds(local.root.position, Vector3.zero);
            if (local.skin && local.manifest > .5f)
            {
                var body = local.skin.bounds;
                if (local.next != null && local.next.skin) body.Encapsulate(local.next.skin.bounds);
                if ((body.center - local.root.position).sqrMagnitude < 4) bounds = body;
            }
            Vector3 crown = Vector3.zero;
            float head = 0;
            bool portrait = face && local.look && local.look.Head(out crown, out _, out _, out head);
            float left = 0;
            if (customization)
            {
                customization.GetWorldCorners(customizationCorners);
                var canvas = customization.GetComponentInParent<Canvas>();
                var uiCamera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
                float right = RectTransformUtility.WorldToScreenPoint(uiCamera, customizationCorners[2]).x;
                left = Mathf.Clamp01((right - cam.pixelRect.xMin) / Mathf.Max(1, cam.pixelWidth));
            }
            // The right-hand free rectangle spans [left, 1] horizontally and the full height.
            float verticalSlope = Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad);
            float horizontalSlope = verticalSlope * cam.aspect;
            // An off-axis subject also grows toward the column with perspective.
            float width = bounds.extents.x + left * horizontalSlope * bounds.extents.z;
            float fittingDistance = Mathf.Max(width / (.82f * Mathf.Max(.05f, 1 - left) * horizontalSlope),
                bounds.extents.y / (.82f * verticalSlope)) + bounds.extents.z;
            float distance = Mathf.Clamp(fittingDistance, 4.35f, 24f);
            if (portrait) { bounds.center = crown; distance = head / (2 * verticalSlope * HeadShare); }
            float halfHeight = verticalSlope * distance;
            float horizontal = left * halfHeight * cam.aspect;
            Vector3 worldCamera = bounds.center - cam.transform.rotation * new Vector3(horizontal, 0, distance);
            return transform.InverseTransformPoint(worldCamera);
        }

        void CloseComposition()
        {
            globe?.Close();
            if (globeWorld)
            {
                // PlanetWorld owns these runtime materials, including four not attached to its inactive tree model.
                var field = typeof(PlanetWorld).GetField("looks", BindingFlags.NonPublic | BindingFlags.Instance);
                if (field?.GetValue(globeWorld) is Material[] looks) foreach (var material in looks) if (material) Destroy(material);
            }
            if (worldMaterial) Destroy(worldMaterial);
            if (invitationStars) Destroy(invitationStars);
            if (backgroundMaterial) Destroy(backgroundMaterial);
            if (globeCardMaterial) Destroy(globeCardMaterial);
            if (backgroundImage) { backgroundImage.Release(); Destroy(backgroundImage); }
            if (globeImage) { globeImage.Release(); Destroy(globeImage); }
        }
    }
}

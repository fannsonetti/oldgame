using UnityEngine;
using UnityEngine.UI;

namespace Primal
{
    /// <summary>
    /// Renders this camera into a low-resolution, point-filtered target and shows it full-screen behind the UI,
    /// so the PS1 look applies to the world only while the interface stays crisp. Also drives the PS1 shader globals.
    /// </summary>
    [ExecuteAlways, RequireComponent(typeof(Camera))]
    public class PS1Renderer : MonoBehaviour
    {
        public static readonly int[] Heights = { 240, 360, 480, 0 };
        static readonly float[] FogByDistance = { 0.048f, 0.036f, 0.027f };

        public Color fogColor = new Color(0.035f, 0.029f, 0.055f);
        [Range(2, 256)] public int colorDepth = 32;
        [Range(0, 1)] public float ditherStrength = .28f;
        [Header("Depth pixelation (full-resolution source)")]
        public bool depthDependent;
        [Tooltip("Optional world pixelation. Disabled for clear faces and readable close-range action.")]
        public bool pixelationEnabled;
        public Shader depthPixelationShader;
        [Range(1,12)] public float minimumPixelation = 1, maximumPixelation = 5;
        [Min(0)] public float nearDistance = 1, farDistance = 40;
        [Range(.1f,4)] public float falloff = 1;
        [Range(.001f,.5f)] public float silhouetteTolerance = .035f;
        [Tooltip("Blur radius at total head impairment, in pixels at 360 lines.")]
        [Min(0)] public float injuryBlurRadius = 8;
        [Header("World grade (these defaults leave the picture unchanged)")]
        [Min(0)] public float fogStart;
        [Range(.1f, 2)] public float fogDensityScale = 1;
        [Tooltip("Share of surface colour distant geography keeps, so mountains stay readable.")]
        [Range(0, 1)] public float fogFloor;
        public Color sunFog = Color.clear;
        public Color ambientGround = Color.clear;
        [Range(-.5f, .5f)] public float contrast, saturation;
        public Color shadowTint = Color.clear;
        /// <summary>Runtime multiplier on fog density, driven by the weather mood (WorldSky). Not serialized.</summary>
        [System.NonSerialized] public float weatherFog = 1;
        /// <summary>Runtime multiplier on the fog floor: fog and rain close in on distant geography too. Not serialized.</summary>
        [System.NonSerialized] public float weatherFogFloor = 1;
        Material depthMaterial, underwaterMaterial;
        float submerged; // metres of water over the camera
        /// <summary>Metres of water over the camera, negative above the surface.</summary>
        public float Submerged => submerged;
        /// <summary>Metres before the eye at which the surface cuts the picture. Nearer than this above the water part of the picture is already under it.</summary>
        const float Lens = .3f;
        float Reach => Lens * 1.2f;
        Primal.Gameplay.AnatomicalHealth localHealth;
        bool initiallyRequestedDepth;

        Camera cam;
        RenderTexture rt;
        RawImage output;
        Camera clearCam;
        int lastW, lastH, lastHeightSetting = -1;

        static readonly int SnapRes = Shader.PropertyToID("_PS1_SnapRes"), Affine = Shader.PropertyToID("_PS1_Affine"),
            Dither = Shader.PropertyToID("_PS1_Dither"), Depth = Shader.PropertyToID("_PS1_ColorDepth"),
            FogDensity = Shader.PropertyToID("_PS1_FogDensity"), FogColor = Shader.PropertyToID("_PS1_FogColor"),
            Brightness = Shader.PropertyToID("_PS1_Brightness"), WindTime = Shader.PropertyToID("_PS1_WindTime");

        void OnEnable()
        {
            cam = GetComponent<Camera>();
            if (Application.isPlaying && !GetComponent<SolarOptics>()) gameObject.AddComponent<SolarOptics>();
            cam.allowHDR = true;
            initiallyRequestedDepth=(cam.depthTextureMode&DepthTextureMode.Depth)!=0;
            cam.backgroundColor = fogColor;
            cam.clearFlags = CameraClearFlags.SolidColor;
            if (Application.isPlaying) BuildOutput();
            ApplyGlobals();
            GameSettings.Changed += OnSettingsChanged;
        }

        void OnDisable()
        {
            GameSettings.Changed -= OnSettingsChanged;
            if (cam) cam.targetTexture = null;
            if(cam&&!initiallyRequestedDepth)cam.depthTextureMode&=~DepthTextureMode.Depth;
            if (rt) { rt.Release(); DestroyImmediate(rt); }
            rt = null;
            if (output) DestroyImmediate(output.transform.parent.gameObject);
            if (clearCam) DestroyImmediate(clearCam.gameObject);
            output = null; clearCam = null;
            if(depthMaterial) DestroyImmediate(depthMaterial); depthMaterial=null;
            if(underwaterMaterial) DestroyImmediate(underwaterMaterial); underwaterMaterial=null; submerged=0;
            lastW = lastH = 0; lastHeightSetting = -1;
        }
        void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if(submerged<=-Reach || !underwaterMaterial) { Present(source,destination); return; }
            var murky=RenderTexture.GetTemporary(source.descriptor); murky.filterMode=FilterMode.Point;
            var light=RenderSettings.ambientLight;
            underwaterMaterial.SetVector("_Submerged",new Vector4(submerged,Mathf.Clamp(light.grayscale*1.6f,.12f,1),Application.isPlaying?Time.time:0,0));
            // where the surface crosses the picture: metres under water at its middle, and how that changes across and up it
            var t=cam.transform; float up=Mathf.Tan(cam.fieldOfView*.5f*Mathf.Deg2Rad)*Lens;
            underwaterMaterial.SetVector("_Waterline",new Vector4(submerged-t.forward.y*Lens,-t.right.y*up*cam.aspect*2,-t.up.y*up*2,0));
            Graphics.Blit(source,murky,underwaterMaterial);
            Present(murky,destination);
            RenderTexture.ReleaseTemporary(murky);
        }

        /// <summary>The underwater filter: on whenever the camera is below a fresh-water surface or the sea.</summary>
        void CheckSubmerged()
        {
            var p=cam.transform.position;
            submerged=World.Current.DepthAt(p);
            if(submerged<=-Reach) return;
            if(!underwaterMaterial)
            {
                var shader=Resources.Load<Shader>("Underwater");
                if(shader) underwaterMaterial=new Material(shader) {hideFlags=HideFlags.HideAndDontSave};
            }
        }

        void Present(RenderTexture source, RenderTexture destination)
        {
            if(!depthDependent) { Graphics.Blit(source,destination);return; }
            var view=GetComponent<Primal.Gameplay.ThirdPersonCamera>();
            if(view&&view.target)localHealth=view.target.GetComponent<Primal.Gameplay.AnatomicalHealth>();
            // radius in pixels at 360 lines, so every Internal Resolution blurs the same amount of screen
            float blur=localHealth?Mathf.Max(localHealth.HeadImpairment,localHealth.Dizziness)*injuryBlurRadius*source.height/360f:0;
            if(!pixelationEnabled&&blur<.001f){Graphics.Blit(source,destination);return;}
            if(!depthMaterial)
            {
                if(!depthPixelationShader) depthPixelationShader=Shader.Find("Hidden/Primal/Depth Pixelation");
                if(depthPixelationShader) depthMaterial=new Material(depthPixelationShader) {hideFlags=HideFlags.HideAndDontSave};
            }
            if(!depthMaterial) { Graphics.Blit(source,destination);return; }
            depthMaterial.SetVector("_PixelSettings",new Vector4(minimumPixelation,Mathf.Max(minimumPixelation,maximumPixelation),nearDistance,Mathf.Max(nearDistance+.01f,farDistance)));
            depthMaterial.SetFloat("_Falloff",falloff);depthMaterial.SetFloat("_DepthTolerance",silhouetteTolerance);
            depthMaterial.SetFloat("_PixelationBlend",pixelationEnabled?1:0);
            depthMaterial.SetFloat("_InjuryBlur",blur);
            Graphics.Blit(source,destination,depthMaterial);
        }

        void OnSettingsChanged() { lastHeightSetting = -1; ApplyGlobals(); }

        public void ApplyWorldLook()
        {
            Shader.SetGlobalColor(FogColor, fogColor);
            Shader.SetGlobalColor("_PS1_SunFog", sunFog);
            Shader.SetGlobalColor("_PS1_AmbientGround", ambientGround);
            Shader.SetGlobalVector("_PS1_Grade", new Vector4(contrast, saturation, 0, 0));
            int detail = Mathf.Clamp(GameSettings.Data.drawDistance, 0, 2);
            Shader.SetGlobalFloat(FogDensity, FogByDistance[detail] * fogDensityScale * weatherFog);
            Shader.SetGlobalFloat("_PS1_FogFloor", fogFloor * weatherFogFloor);
            Shader.SetGlobalFloat("_PS1_Detail", detail); // scales sky and atmosphere cost (WorldSky.shader)
            if (cam) cam.backgroundColor = fogColor;
        }

        void Update()
        {
            Shader.SetGlobalFloat(WindTime, Application.isPlaying ? Time.time : (float)(Time.realtimeSinceStartupAsDouble % 1000));
            WaterMap.BindGround();
            if (!Application.isPlaying) { ApplyGlobals(); CheckSubmerged(); if(submerged>-Reach)cam.depthTextureMode|=DepthTextureMode.Depth; return; }
            CheckSubmerged();
            bool needDepth=submerged>-Reach;
            if(depthDependent)
            {
                var view=GetComponent<Primal.Gameplay.ThirdPersonCamera>();
                if(view&&view.target)localHealth=view.target.GetComponent<Primal.Gameplay.AnatomicalHealth>();
                needDepth|=pixelationEnabled||(localHealth&&Mathf.Max(localHealth.HeadImpairment,localHealth.Dizziness)>.0005f);
            }
            if(needDepth)cam.depthTextureMode|=DepthTextureMode.Depth;
            else if(!initiallyRequestedDepth)cam.depthTextureMode&=~DepthTextureMode.Depth;
            var setting = GameSettings.Data.internalResolution;
            if (Screen.width != lastW || Screen.height != lastH || setting != lastHeightSetting) Resize(setting);
        }

        void BuildOutput()
        {
            // Copies saved into the prefab from Play mode have no texture and cover the world in white.
            foreach (Transform child in transform)
                if (child.name == "PS1 Output" || child.name == "Backbuffer Clear") Destroy(child.gameObject);
            var canvasGo = new GameObject("PS1 Output", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -100;
            var img = new GameObject("World", typeof(RectTransform), typeof(RawImage));
            img.transform.SetParent(canvasGo.transform, false);
            output = img.GetComponent<RawImage>();
            output.raycastTarget = false;
            var r = output.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;

            // Overlay canvases don't clear the backbuffer; a cull-nothing camera does it for almost free.
            var clear = new GameObject("Backbuffer Clear", typeof(Camera));
            clear.transform.SetParent(transform, false);
            clearCam = clear.GetComponent<Camera>();
            clearCam.cullingMask = 0; clearCam.depth = cam.depth - 10;
            clearCam.clearFlags = CameraClearFlags.SolidColor; clearCam.backgroundColor = Color.black;
        }

        void Resize(int setting)
        {
            lastW = Screen.width; lastH = Screen.height; lastHeightSetting = setting;
            int target = Heights[Mathf.Clamp(setting, 0, Heights.Length - 1)];
            int h = target <= 0 ? Screen.height : Mathf.Min(target, Screen.height);
            int w = Mathf.Max(1, Mathf.RoundToInt(h * (Screen.width / (float)Mathf.Max(1, Screen.height))));
            h = Mathf.Max(1, h);

            cam.targetTexture = null;
            if (rt) { rt.Release(); Destroy(rt); }
            rt = new RenderTexture(w, h, 24, SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf) ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point, name = "PS1 World" };
            rt.Create();
            cam.targetTexture = rt;
            output.texture = rt;
            ApplyGlobals();
        }

        void ApplyGlobals()
        {
            var s = GameSettings.Data;
            float w = rt ? rt.width : (cam && cam.pixelWidth > 0 ? cam.pixelWidth : 640);
            float h = rt ? rt.height : (cam && cam.pixelHeight > 0 ? cam.pixelHeight : 480);
            // ndc spans 2 units, so w/2 snaps to whole pixels; w/4 to two-pixel steps.
            float div = s.vertexJitter == 0 ? 0 : s.vertexJitter == 1 ? 2f : 4f;
            Shader.SetGlobalVector(SnapRes, div == 0 ? Vector4.zero : new Vector4(w / div, h / div, 0, 0));
            Shader.SetGlobalFloat(Affine, s.affineWarp == 0 ? 0 : s.affineWarp == 1 ? 0.55f : 1f);
            Shader.SetGlobalFloat(Dither, s.dithering ? ditherStrength : 0);
            Shader.SetGlobalFloat(Depth, colorDepth);
            Shader.SetGlobalFloat("_PS1_FogStart", fogStart);
            Shader.SetGlobalVector("_PS1_ShadowTint", shadowTint);
            ApplyWorldLook();
            Shader.SetGlobalFloat(Brightness, s.brightness);
        }
    }
}

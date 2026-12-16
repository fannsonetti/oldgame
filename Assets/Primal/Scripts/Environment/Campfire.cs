using UnityEngine;

namespace Primal
{
    /// <summary>
    /// Flickering fire light plus flame, ember and smoke particles, all built at runtime. <see cref="strength"/> sizes the
    /// whole fire (1 = the menu fire, 0 = out); smoke lags behind it, so a fire that dies keeps smoking for a while.
    /// </summary>
    public class Campfire : MonoBehaviour
    {
        public Light fireLight;
        public Shader particleShader;
        public Texture2D smokeTex;
        public float baseIntensity = 2.3f;
        [Range(0, 1)] public float flicker = 0.19f;
        [Range(0, 1)] public float strength = 1;
        /// <summary>Carried about (a torch): the flames go with it instead of being left behind.</summary>
        public bool carried;

        ParticleSystem flames, core, embers, smoke; float smokeLevel = -1;

        Vector3 lightRest;
        float seed, baseRange = 9.5f;

        void Start()
        {
            seed = Random.value * 100f;
            if (fireLight)
            {
                lightRest = fireLight.transform.localPosition; baseRange = fireLight.range;
                fireLight.renderMode = LightRenderMode.ForceVertex; // PS1 shader lights per vertex
            }
            if (!particleShader) return;
            var src = UnityEngine.Rendering.BlendMode.SrcAlpha; var inv = UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha;
            var flames = MakeMat(FlameSheet(), src, inv);
            var embers = MakeMat(Texture2D.whiteTexture, UnityEngine.Rendering.BlendMode.One, UnityEngine.Rendering.BlendMode.One); // square pixels
            var alpha = MakeMat(smokeTex, src, inv);

            this.flames = Emitter("Flames", flames); Flames(this.flames, 0.85f, 1.2f, 18);
            core = Emitter("Flame Core", flames); core.transform.localPosition = Vector3.up * 0.02f;
            Flames(core, 0.45f, 0.65f, 12);
            if (carried) { var m = this.flames.main; m.simulationSpace = ParticleSystemSimulationSpace.Local; m = core.main; m.simulationSpace = ParticleSystemSimulationSpace.Local; }
            Embers(this.embers = Emitter("Embers", embers));
            Smoke(smoke = Emitter("Smoke", alpha));
        }

        void Update()
        {
            float s = Mathf.Clamp01(strength);
            if (flames)
            {
                // flames shrink and thin out as the fire burns down; embers follow, and smoke lags so a dying fire keeps smoking
                if (smokeLevel < 0) smokeLevel = s;
                smokeLevel = Mathf.MoveTowards(smokeLevel, s, Time.deltaTime * (s > smokeLevel ? .5f : .08f));
                float size = Mathf.Lerp(.35f, 1, s);
                flames.transform.localScale = core.transform.localScale = new Vector3(size, size, size);
                var e = flames.emission; e.rateOverTime = 18 * Mathf.Sqrt(s);
                e = core.emission; e.rateOverTime = 12 * Mathf.Sqrt(s);
                e = embers.emission; e.rateOverTime = 7 * s;
                e = smoke.emission; e.rateOverTime = 5 * smokeLevel;
            }
            if (!fireLight) return;
            fireLight.enabled = s > .01f;
            float t = Time.time * 7f;
            float n = Mathf.PerlinNoise(seed, t) * 0.7f + Mathf.PerlinNoise(seed + 9, t * 2.7f) * 0.3f;
            fireLight.intensity = baseIntensity * s * (1 - flicker + flicker * 2 * n);
            fireLight.range = baseRange * Mathf.Lerp(.35f, 1, s);
            fireLight.transform.localPosition = lightRest + new Vector3(Mathf.PerlinNoise(t * 0.5f, seed) - 0.5f, 0, Mathf.PerlinNoise(seed, t * 0.5f) - 0.5f) * 0.12f;
        }

        void OnDestroy() { foreach (var r in GetComponentsInChildren<ParticleSystemRenderer>(true)) Destroy(r.sharedMaterial); }

        Material MakeMat(Texture2D tex, UnityEngine.Rendering.BlendMode src, UnityEngine.Rendering.BlendMode dst)
        {
            var m = new Material(particleShader) { mainTexture = tex, renderQueue = 3000 };
            m.SetFloat("_SrcBlend", (float)src); m.SetFloat("_DstBlend", (float)dst);
            m.SetFloat("_ZWrite", 0); m.SetFloat("_Cull", 0); m.SetFloat("_FogScale", 1);
            m.SetFloat("_AlphaToColor", dst == UnityEngine.Rendering.BlendMode.One ? 1 : 0);
            return m;
        }

        ParticleSystem Emitter(string name, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localRotation = Quaternion.Euler(-90, 0, 0);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var main = ps.main;
            main.loop = true; main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            return ps;
        }

        static ParticleSystem.MinMaxGradient Fade(Color a, Color b, Color c)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(a, 0), new GradientColorKey(b, 0.45f), new GradientColorKey(c, 1) },
                      new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.12f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0, 1) });
            return g;
        }

        static Texture2D flameSheet;
        const int FlameFrames = 6, FlameW = 12, FlameH = 20;

        /// <summary>Low-res, hard-edged flame tongues (yellow core, orange body, red rim), one per frame.</summary>
        static Texture2D FlameSheet()
        {
            if (flameSheet) return flameSheet;
            var tex = new Texture2D(FlameW * FlameFrames, FlameH, TextureFormat.RGBA32, false)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Pixel Flames" };
            var core = new Color(1f, .93f, .55f); var body = new Color(1f, .6f, .16f); var rim = new Color(.86f, .26f, .06f);
            for (int f = 0; f < FlameFrames; f++)
            for (int y = 0; y < FlameH; y++)
            for (int x = 0; x < FlameW; x++)
            {
                float v = (y + .5f) / FlameH;                                   // 0 base .. 1 tip
                float lean = Mathf.Sin(v * 3.1f + f * 1.05f) * .16f * v;         // tongue bends differently per frame
                float half = .46f * Mathf.Pow(1 - v, .75f) * (1 + .18f * Mathf.Sin(v * 9 + f * 2.3f));
                float d = Mathf.Abs((x + .5f) / FlameW - .5f - lean) / Mathf.Max(half, .001f); // 0 centre .. 1 edge
                Color c = d > 1 ? Color.clear : d < .42f && v < .7f ? core : d < .78f ? body : rim;
                tex.SetPixel(f * FlameW + x, y, c);
            }
            tex.Apply(false, true);
            return flameSheet = tex;
        }

        void Flames(ParticleSystem ps, float minSize, float maxSize, float rate)
        {
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.VerticalBillboard; // flames stay upright with the camera
            r.sortingFudge = -1;
            r.pivot = new Vector3(0, .5f, 0); // the sprite stands on its emitter: a centred billboard dipped half its height below the firepit
            var m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            m.startSize3D = true;
            m.startSizeX = new ParticleSystem.MinMaxCurve(minSize * .65f, maxSize * .65f);
            m.startSizeY = new ParticleSystem.MinMaxCurve(minSize * 1.1f, maxSize * 1.1f);
            m.startSizeZ = 1;
            m.maxParticles = 40;
            var e = ps.emission; e.rateOverTime = rate;
            var s = ps.shape; s.shapeType = ParticleSystemShapeType.Cone; s.angle = 4; s.radius = 0.16f;
            var sheet = ps.textureSheetAnimation; sheet.enabled = true;
            sheet.numTilesX = FlameFrames; sheet.numTilesY = 1;
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0, FlameFrames - 1);
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0, 1, 1));
            sheet.cycleCount = 2; // tongues change shape as they rise
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(new Color(1f, .82f, .7f), .6f), new GradientColorKey(new Color(.85f, .45f, .3f), 1) },
                      new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, .7f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var size = ps.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, 0.7f), new Keyframe(0.25f, 1), new Keyframe(1, 0.25f)));
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.12f; noise.frequency = 1.8f; noise.scrollSpeed = 1f;
            ps.Play();
        }

        void Embers(ParticleSystem ps)
        {
            var m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 3.2f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.8f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.032f);
            m.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI / 2); // tilted squares read as sparks
            m.startColor = new Color(1f, 0.6f, 0.25f);
            m.maxParticles = 40;
            var e = ps.emission; e.rateOverTime = 7;
            var s = ps.shape; s.shapeType = ParticleSystemShapeType.Cone; s.angle = 18; s.radius = 0.25f;
            var col = ps.colorOverLifetime; col.enabled = true;
            col.color = Fade(new Color(1f, 0.8f, 0.4f), new Color(1f, 0.4f, 0.1f), new Color(0.4f, 0.05f, 0));
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.8f; noise.frequency = 0.8f;
            ps.Play();
        }

        void Smoke(ParticleSystem ps)
        {
            var m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 5.5f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 0.7f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            m.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            m.startColor = new Color(0.26f, 0.26f, 0.3f, 0.12f);
            m.maxParticles = 40;
            var e = ps.emission; e.rateOverTime = 5;
            var s = ps.shape; s.shapeType = ParticleSystemShapeType.Cone; s.angle = 6; s.radius = 0.15f;
            ps.transform.localPosition = Vector3.up * 0.45f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.2f), new GradientAlphaKey(0, 1) });
            col.color = g;
            var size = ps.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.6f, 1, 2.6f));
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.15f, 0.35f); vel.y = new ParticleSystem.MinMaxCurve(0, 0); vel.z = new ParticleSystem.MinMaxCurve(0.05f, 0.1f);
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
            ps.Play();
        }
    }
}

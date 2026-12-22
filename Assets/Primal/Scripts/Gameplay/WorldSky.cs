using UnityEngine;
using UnityEngine.SceneManagement;

namespace Primal.Gameplay
{
    [DefaultExecutionOrder(200)]
    public sealed class WorldSky : MonoBehaviour
    {
        WorldClock clock;
        Light sun;
        Material material, original, deckMaterial;
        Transform deck;
        MeshRenderer dome;
        PS1Renderer cameraLook;
        Color daylightAmbient, daylightSun, daylightFog, daylightSunFog, daylightGround;
        float daylightIntensity, daylightShadows, afternoonAngle, daylightSaturation, daylightContrast;
        static readonly float[] CloudSteps = { 64, 112, 176 }, CloudRange = { 5000, 8000, 12000 };
        /// <summary>The weather's cloud cover and the local haze, 0..1 each (see WeatherSystem; the console's weather command sets them).</summary>
        public float Overcast { get; private set; }
        public float Haze { get; private set; }
        Quaternion sunRotation;
        Vector3 setting;
        /// <summary>
        /// Set by a planet's orbital view (client-local): 0 on the ground, 1 in space. Space has no fog, no clouds and no moonlight swap; the sun
        /// keeps lighting the globe from where it stands, even from below the player's horizon.
        /// </summary>
        public static float Space;
        public static float SolarVisibility = 1;
        /// <summary>Set by a planet's orbital view: turns the clock's sun direction into the one to draw with, here and now. Null: the clock's own.</summary>
        public static System.Func<WorldClock, Vector3> LocalSun;

        public void Begin(GameplaySession session, CampsiteEnvironment env, Shader shader)
        {
            clock = session.clock;
            dome = env.SkyRenderer;
            if (!dome) return;
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                foreach (var light in root.GetComponentsInChildren<Light>())
                    if (light.type == LightType.Directional && (!sun || light.intensity > sun.intensity)) sun = light;
            }
            if (!sun) return;

            daylightAmbient = RenderSettings.ambientLight;
            daylightSun = sun.color; daylightIntensity = sun.intensity; daylightShadows = sun.shadowStrength;
            sunRotation = sun.transform.rotation;
            Vector3 afternoon = -sun.transform.forward;
            setting = Vector3.ProjectOnPlane(afternoon, Vector3.up).normalized;
            if (setting == Vector3.zero) setting = Vector3.forward;
            afternoonAngle = Mathf.Atan2(afternoon.y, -Vector3.Dot(afternoon, setting));

            original = dome.sharedMaterial;
            material = new Material(shader) { name = "Gameplay Sky" };
            material.SetColor("_Zenith", env.skyZenith);
            material.SetColor("_Horizon", env.skyHorizon);
            dome.sharedMaterial = material;
            var deckShader = WeatherSettings.Load().cloudDeck ? WeatherSettings.Load().cloudDeck : Shader.Find("Hidden/Primal/Cloud Deck");
            if (deckShader)
            {
                // the clouds seen from above, drawn over the world (see CloudDeck.shader); off unless the camera is above them
                var surface = GameObject.CreatePrimitive(PrimitiveType.Quad);
                surface.name = "Cloud Deck"; Destroy(surface.GetComponent<Collider>());
                surface.transform.SetParent(transform, false);
                deckMaterial = new Material(deckShader) { name = "Cloud Deck" };
                var r = surface.GetComponent<MeshRenderer>();
                r.sharedMaterial = deckMaterial; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                deck = surface.transform; deck.gameObject.SetActive(false);
            }
        }

        public void Bind(PS1Renderer look)
        {
            if (!look) return;
            cameraLook = look;
            daylightFog = look.fogColor; daylightSunFog = look.sunFog; daylightGround = look.ambientGround;
            daylightSaturation = look.saturation; daylightContrast = look.contrast;
        }

        /// <summary>Set by the session once the weather exists.</summary>
        public WeatherEffects effects;

        void LateUpdate()
        {
            if (!material || !sun) return;
            float phase = (float)clock.Phase;
            float angle = 2 * Mathf.PI * phase;
            // Pass through the authored afternoon lighting while retaining a continuous orbit.
            angle += (afternoonAngle - 2 * Mathf.PI * WorldClock.Afternoon) * Mathf.Pow(Mathf.Max(0, -Mathf.Sin(2 * angle)), 2)
                / Mathf.Pow(Mathf.Max(.01f, -Mathf.Sin(4 * Mathf.PI * WorldClock.Afternoon)), 2) * (phase < .5f ? 1 : 0);
            Vector3 direction = Vector3.up * Mathf.Sin(angle) - setting * Mathf.Cos(angle);
            bool planetary = LocalSun != null;
            if (planetary) direction = LocalSun(clock);
            if (Camera.main)
            {
                var optics = Camera.main.GetComponent<Primal.SolarOptics>();
                if (optics) optics.SetSun(Camera.main.WorldToViewportPoint(Camera.main.transform.position + direction * 1000),
                    Mathf.Lerp(Mathf.Clamp01(1 - Overcast * .75f - Haze * .45f), 1, Space), SolarOptics.SolarProximity);
            }
            material.SetFloat("_Solar",planetary ? 1 : 0);
            float space = Mathf.Clamp01(Space);
            float height = direction.y;
            float day = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.16f, .36f, height));
            float twilight = 1 - Mathf.SmoothStep(0, 1, Mathf.Abs(height) / .3f);
            float moonlit = planetary ? 0 : Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.02f, .4f, -height));
            float shadows = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.02f, .52f, height));
            var lightDirection = planetary || height >= 0 || space > .5f ? direction : -direction;
            sun.transform.rotation = Quaternion.FromToRotation(-(sunRotation * Vector3.forward), lightDirection) * sunRotation;
            var weather = WeatherSystem.Instance;
            // the weather where the camera is: a local cell overhead darkens the light and sky like the real thing
            var w = weather ? (Camera.main ? weather.CurrentAt(Camera.main.transform.position) : weather.Current) : new WeatherParams { coverage = .2f, density = .8f, altitude = 1200, ambient = 1, sunlight = 1, tint = Color.white };
            var here = effects ? effects.Local : default;
            float flash = effects ? effects.Flash : 0;
            float cover = Overcast = Mathf.Clamp01(w.coverage * Mathf.Lerp(.6f, 1, w.density));
            float wet = Mathf.Clamp01(here.rain + here.snow);
            Haze = Mathf.Clamp01(here.humidity * .55f + here.fog * .5f);
            float dawn = planetary ? height / (2*Mathf.PI) : phase > .5f ? phase - 1 : phase; // 0 = sunrise
            float mist = Mathf.Exp(-Mathf.Pow((dawn - .02f) / .05f, 2)) * (1 - cover * .5f); // ground mist around sunrise
            // inside a cloud the air turns to bright grey mist (flying, or standing on a peak in a low deck)
            float inCloud = 0;
            if (weather && Camera.main)
            {
                var at = Camera.main.transform.position;
                var column = weather.ColumnAt(at, out float bottom, out float top);
                inCloud = at.y > bottom && at.y < top ? column.opacity : 0;
            }
            // cloudy weather: a dim sun (the clouds' own shadows dim it further where they pass) and a greyer, flatter sky light
            sun.intensity = daylightIntensity * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, .52f, height)) * w.sunlight + moonlit * .22f * (1 - cover * .7f);
            sun.color = height >= 0 ? Color.Lerp(new Color(1, .46f, .22f), daylightSun, shadows) : new Color(.49f, .63f, 1);
            sun.shadowStrength = daylightShadows * shadows * Mathf.Lerp(.3f, 1, w.sunlight) + moonlit * .25f * (1 - cover);
            if (space > 0) { sun.intensity = Mathf.Lerp(sun.intensity, daylightIntensity * SolarVisibility * (planetary ? Mathf.SmoothStep(0,1,height*30) : 1), space); sun.color = Color.Lerp(sun.color, daylightSun, space); } // above the air the sun is plain white light
            sun.shadowStrength = Mathf.Lerp(sun.shadowStrength, daylightShadows, space);
            var ambient = Color.Lerp(new Color(.16f, .20f, .28f), daylightAmbient, day);
            float grey = ambient.grayscale;
            ambient = Color.Lerp(ambient, new Color(grey, grey * 1.02f, grey * 1.07f) * 1.15f, cover * .75f) * w.ambient * w.tint; if (planetary) ambient *= 1 + .45f * day;
            RenderSettings.ambientLight = Color.Lerp(ambient + new Color(.55f, .6f, .75f) * flash * .45f, new Color(.07f, .075f, .09f), space);
            if (cameraLook)
            {
                var fog = Color.Lerp(new Color(.045f, .067f, .105f), daylightFog, day);
                fog = Color.Lerp(fog, new Color(.55f, .47f, .46f), twilight * day * .45f); // dusky rose haze at either end of the day
                float fogGrey = fog.grayscale;
                fog = Color.Lerp(fog, new Color(fogGrey, fogGrey * 1.03f, fogGrey * 1.06f) * 1.08f, Mathf.Clamp01(cover * .65f + mist * .3f + wet * .3f + here.fog * .3f));
                fog *= w.tint * Mathf.Lerp(1, .78f, wet * cover); // rain darkens the air
                fog = Color.Lerp(fog, Color.Lerp(new Color(.06f, .07f, .1f), new Color(.82f, .84f, .86f), day), inCloud * .9f);
                fog += new Color(.4f, .44f, .55f) * flash * .25f;
                fog = Color.Lerp(fog, Color.black, space); // the air thins out into black
                cameraLook.fogColor = fog;
                var sunFog = Color.Lerp(new Color(.07f, .10f, .17f, .05f), daylightSunFog, day);
                sunFog.a *= 1 - cover * .75f;
                cameraLook.sunFog = sunFog;
                cameraLook.ambientGround = Color.Lerp(new Color(.082f, .098f, .145f, daylightGround.a), daylightGround, day);
                cameraLook.weatherFog = ((planetary ? .55f : 1) + .3f * Haze + .45f * cover + 1.6f * mist + 2.6f * here.fog + 1.8f * wet + 30 * inCloud) * (1 - space);
                cameraLook.weatherFogFloor = 1 - Mathf.Clamp01(here.fog * .9f + wet * .4f + inCloud);
                cameraLook.saturation = daylightSaturation - .1f * cover - .06f * mist - .08f * wet;
                cameraLook.contrast = daylightContrast - .06f * cover - (planetary ? .07f * day : 0); // planets have deep woods and gorges, whose shade must not drown in black
                cameraLook.ApplyWorldLook();
            }
            material.SetFloat("_Cover", cover);
            material.SetFloat("_Haze", Mathf.Max(Haze, mist));
            material.SetVector("_SunDirection", direction);
            material.SetFloat("_Phase", phase);
            int quality = weather ? weather.Quality : 1;
            float rays = 0;
            if (weather && Camera.main && quality > 0 && direction.y > 0)
            {
                // rays only when the sun is partly hidden: clouds close to it with gaps between them
                var at = Camera.main.transform.position; var side = Vector3.Cross(direction, Vector3.up).normalized * 350;
                float open = (weather.CloudLight(at, direction) + weather.CloudLight(at + side, direction) + weather.CloudLight(at - side, direction)
                    + weather.CloudLight(at + Vector3.forward * 350, direction) + weather.CloudLight(at - Vector3.forward * 350, direction)) / 5;
                float partly = Mathf.Clamp01(4 * open * (1 - open));
                rays = partly * Mathf.Lerp(.5f, 1, Haze) * day * (1 - wet);
            }
            var look = new Vector4(CloudSteps[quality], CloudRange[quality], quality > 0 ? rays : -1, flash);
            material.SetVector("_CloudLook", look);
            var deckState = Vector4.zero;
            if (deck && weather && Camera.main)
            {
                var view = Camera.main; var at = view.transform.position;
                float top = w.altitude + weather.Settings.tallestColumn + 16, above = at.y - top;
                float reach = view.farClipPlane * .95f, radius = above > 2 && above < reach && space < .02f ? Mathf.Sqrt(reach * reach - above * above) : 0;
                deck.gameObject.SetActive(radius > 0);
                if (radius > 0)
                {
                    deck.SetPositionAndRotation(new Vector3(at.x, top, at.z), Quaternion.Euler(90, 0, 0));
                    deck.localScale = new Vector3(radius * 2, radius * 2, 1);
                    deckState = new Vector4(0, top, radius, 1);
                    deckMaterial.SetVector("_CloudLook", look); deckMaterial.SetVector("_SunDirection", direction);
                    deckMaterial.SetFloat("_Daylight", day); deckMaterial.SetFloat("_Twilight", twilight); deckMaterial.SetFloat("_Cover", cover);
                }
            }
            material.SetVector("_CloudDeck", deckState);
            if (deckMaterial) deckMaterial.SetVector("_CloudDeck", deckState);
            material.SetFloat("_Daylight", day);
            material.SetFloat("_Twilight", twilight);
            material.SetFloat("_Afternoon", planetary ? 0 : 1 - Mathf.SmoothStep(0, 1, Mathf.Abs(phase - WorldClock.Afternoon) / .14f));
        }

        void OnDestroy()
        {
            if (dome && material) dome.sharedMaterial = original;
            if (material) Destroy(material);
            if (deckMaterial) Destroy(deckMaterial);
            if (!sun || SceneManager.GetActiveScene() != gameObject.scene) return;
            sun.transform.rotation = sunRotation; sun.color = daylightSun;
            sun.intensity = daylightIntensity; sun.shadowStrength = daylightShadows;
            RenderSettings.ambientLight = daylightAmbient;
            if (cameraLook) { cameraLook.saturation = daylightSaturation; cameraLook.contrast = daylightContrast; cameraLook.weatherFog = 1; cameraLook.weatherFogFloor = 1; }
        }
    }
}

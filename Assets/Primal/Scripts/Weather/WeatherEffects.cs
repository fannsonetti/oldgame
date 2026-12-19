using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// What one screen sees and hears of the weather around its camera: rain and snow (particles that die on roofs and ground, so
    /// none falls inside a shelter), splashes, lightning, thunder arriving at the speed of sound, and the rain's sound. Nothing here
    /// is networked: it all follows the shared <see cref="WeatherSystem"/>. Density scales with atmosphere quality only.
    /// </summary>
    [DefaultExecutionOrder(160)]
    public sealed class WeatherEffects : MonoBehaviour
    {
        static readonly float[] DensityByQuality = { .35f, .65f, 1 };
        const float SpeedOfSound = 343;

        /// <summary>The weather at the local camera, refreshed a few times a second (WorldSky reads it).</summary>
        public WeatherSample Local { get; private set; }
        /// <summary>Lightning lighting up the world, 0..1.</summary>
        public float Flash { get; private set; }

        WeatherSystem weather;
        ParticleSystem rain, snow, splash;
        readonly List<Material> owned = new List<Material>();
        readonly List<Texture> ownedTextures = new List<Texture>();
        LineRenderer bolt;
        float boltStart = -10, boltStrength, nextLocal, exposure = 1;
        ChannelVolume lightVolume, heavyVolume;
        AudioLowPassFilter lightFilter, heavyFilter;
        AudioSource thunderSource;
        AudioClip[] nearThunder, farThunder;
        int quality = -1;
        readonly List<(float at, AudioClip clip, float volume, float pan)> thunder = new List<(float, AudioClip, float, float)>();
        readonly List<(float at, float strength)> flashes = new List<(float, float)>();

        public void Begin(WeatherSystem system)
        {
            weather = system;
            weather.Strike += OnStrike;
            var shader = weather.Settings.precipitation ? weather.Settings.precipitation : Shader.Find("Primal/Precipitation");
            if (!shader) { Debug.LogWarning("[Primal] Precipitation shader missing; no rain or snow will show."); return; }
            var rainMaterial = Own(new Material(shader) { mainTexture = Streak(), color = new Color(.72f, .78f, .86f, .42f) });
            var snowMaterial = Own(new Material(shader) { mainTexture = Flake(), color = new Color(.95f, .97f, 1, .9f) });
            var splashMaterial = Own(new Material(shader) { mainTexture = Flake(), color = new Color(.8f, .85f, .92f, .45f) });
            rain = Particles("Rain", rainMaterial, false);
            snow = Particles("Snow", snowMaterial, true);
            splash = Splashes(splashMaterial);
            var sub = rain.subEmitters; sub.enabled = true; sub.AddSubEmitter(splash, ParticleSystemSubEmitterType.Collision, ParticleSystemSubEmitterProperties.InheritNothing);

            var boltObject = new GameObject("Lightning", typeof(LineRenderer));
            boltObject.transform.SetParent(transform, false);
            bolt = boltObject.GetComponent<LineRenderer>();
            bolt.material = Own(new Material(shader) { mainTexture = Texture2D.whiteTexture, color = new Color(.92f, .94f, 1, 1) });
            bolt.material.SetFloat("_Unfogged", 1);
            bolt.positionCount = 0; bolt.useWorldSpace = true; bolt.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; bolt.receiveShadows = false;
            bolt.enabled = false;

            var random = new System.Random(7);
            lightVolume = Loop("Light Rain", RainClip(random, .25f, 900), out lightFilter);
            heavyVolume = Loop("Heavy Rain", RainClip(random, 1, 260), out heavyFilter);
            nearThunder = new[] { ThunderClip(random, true), ThunderClip(random, true) };
            farThunder = new[] { ThunderClip(random, false), ThunderClip(random, false), ThunderClip(random, false) };
            var thunderObject = new GameObject("Thunder", typeof(AudioSource));
            thunderObject.transform.SetParent(transform, false);
            thunderSource = thunderObject.GetComponent<AudioSource>();
            thunderSource.playOnAwake = false; thunderSource.spatialBlend = 0; thunderSource.dopplerLevel = 0;
        }

        Material Own(Material m) { m.hideFlags = HideFlags.DontSave; owned.Add(m); return m; }

        // ---------------------------------------------------------------- particles

        ParticleSystem Particles(string name, Material material, bool flakes)
        {
            var go = new GameObject(name, typeof(ParticleSystem));
            go.transform.SetParent(transform, false);
            var ps = go.GetComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = false; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0; main.gravityModifier = 0; main.startRotation = 0;
            main.startLifetime = flakes ? 7f : 1.9f;
            main.startSize = flakes ? new ParticleSystem.MinMaxCurve(.03f, .065f) : new ParticleSystem.MinMaxCurve(.014f, .022f);
            main.maxParticles = flakes ? 5000 : 9000;
            var shape = ps.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(46, 1, 46);
            var velocity = ps.velocityOverLifetime; velocity.enabled = true; velocity.space = ParticleSystemSimulationSpace.World;
            if (flakes)
            {
                var noise = ps.noise; noise.enabled = true; noise.strength = .55f; noise.frequency = .35f; noise.scrollSpeed = .25f; noise.quality = ParticleSystemNoiseQuality.Low;
            }
            var collision = ps.collision;
            collision.enabled = true; collision.type = ParticleSystemCollisionType.World; collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.lifetimeLoss = 1; collision.bounce = 0; collision.dampen = 1; collision.radiusScale = .5f;
            collision.enableDynamicColliders = false; collision.collidesWith = Physics.DefaultRaycastLayers;
            var emission = ps.emission; emission.rateOverTime = 0;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.material = material; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            if (!flakes) { r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = .05f; r.lengthScale = 1; }
            ps.Play();
            return ps;
        }

        ParticleSystem Splashes(Material material)
        {
            var go = new GameObject("Rain Splashes", typeof(ParticleSystem));
            go.transform.SetParent(transform, false);
            var ps = go.GetComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false; main.playOnAwake = false; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.12f, .22f); main.startSpeed = new ParticleSystem.MinMaxCurve(.6f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(.02f, .035f); main.gravityModifier = 1; main.maxParticles = 900;
            var emission = ps.emission; emission.rateOverTime = 0; emission.SetBursts(new[] { new ParticleSystem.Burst(0, 1, 2) });
            var shape = ps.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Hemisphere; shape.radius = .03f;
            var r = go.GetComponent<ParticleSystemRenderer>(); r.material = material; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return ps;
        }

        void ApplyQuality(int q)
        {
            quality = q;
            foreach (var ps in new[] { rain, snow })
            {
                if (!ps) continue;
                var collision = ps.collision;
                collision.quality = q >= 2 ? ParticleSystemCollisionQuality.Medium : ParticleSystemCollisionQuality.Low;
                collision.maxCollisionShapes = q >= 2 ? 96 : 32;
            }
            if (rain) { var sub = rain.subEmitters; sub.enabled = q >= 1; }
        }

        // ---------------------------------------------------------------- per frame

        void LateUpdate()
        {
            if (!weather || weather.State == null) return;
            var cam = Camera.main;
            if (!cam) return;
            var at = cam.transform.position;
            if (Time.time >= nextLocal)
            {
                nextLocal = Time.time + .25f;
                var sample = weather.Sample(at, true);
                exposure = sample.exposure;
                Local = sample;
            }
            var local = WorldSky.Space >= .999f ? default : Local;
            if (weather.Quality != quality) ApplyQuality(weather.Quality);
            float density = DensityByQuality[Mathf.Clamp(weather.Quality, 0, 2)];
            var wind = local.wind;
            if (rain)
            {
                // the emitter sits upwind so drops cross the view rather than arriving from one side
                rain.transform.position = at + Vector3.up * 14 - wind * 1.2f;
                var e = rain.emission; e.rateOverTime = local.rain * 6500 * density;
                var v = rain.velocityOverLifetime; v.x = wind.x * .9f; v.y = -11; v.z = wind.z * .9f;
            }
            if (snow)
            {
                snow.transform.position = at + Vector3.up * 9 - wind * 5;
                var e = snow.emission; e.rateOverTime = local.snow * 1700 * density;
                var v = snow.velocityOverLifetime; v.x = wind.x * .8f; v.y = -1.3f; v.z = wind.z * .8f;
            }
            Sound(local);
            if (WorldSky.Space < .999f) Lightning(cam);
            else { Flash=0; if (bolt) bolt.enabled=false; }
        }

        void Sound(in WeatherSample local)
        {
            float heavy = Mathf.InverseLerp(.35f, .85f, local.rain), light = Mathf.Clamp01(local.rain * 3) * (1 - heavy * .6f);
            float cut = Mathf.Lerp(900, 22000, exposure); // under a roof the rain is a muffled drumming overhead
            if (lightVolume) { lightVolume.fade = light * Mathf.Lerp(.7f, 1, exposure); lightFilter.cutoffFrequency = cut; }
            if (heavyVolume) { heavyVolume.fade = heavy * Mathf.Lerp(.75f, 1, exposure); heavyFilter.cutoffFrequency = cut; }
            for (int i = thunder.Count - 1; i >= 0; i--)
            {
                if (Time.time < thunder[i].at) continue;
                thunderSource.panStereo = thunder[i].pan;
                thunderSource.PlayOneShot(thunder[i].clip, thunder[i].volume * ChannelVolume.Get(AudioChannel.Ambience));
                thunder.RemoveAt(i);
            }
        }

        void OnStrike(Vector3 ground)
        {
            var cam = Camera.main;
            if (!cam) return;
            float distance = Vector3.Distance(new Vector3(cam.transform.position.x, 0, cam.transform.position.z), new Vector3(ground.x, 0, ground.z));
            float strength = 1 / (1 + distance / 2200);
            flashes.Add((Time.time, strength));
            bool near = distance < 1800;
            var clips = near ? nearThunder : farThunder;
            var clip = clips[Random.Range(0, clips.Length)];
            float pan = Vector3.Dot((ground - cam.transform.position).normalized, cam.transform.right) * .8f;
            thunder.Add((Time.time + distance / SpeedOfSound, clip, Mathf.Clamp01(1.3f / (1 + distance / 1500)), pan));
            // a visible bolt only for strikes in front: drawn closer and scaled down when beyond the far plane, so it keeps its size
            if (!bolt || Vector3.Dot(ground - cam.transform.position, cam.transform.forward) < 0) return;
            float cloudBase = weather.Current.altitude;
            var from = cam.transform.position;
            float limit = cam.farClipPlane * .85f, along = Vector3.Distance(from, ground);
            float k = along > limit ? limit / along : 1;
            var random = new System.Random(Mathf.RoundToInt(ground.x * 13 + ground.z * 7));
            const int points = 16;
            bolt.positionCount = points;
            var top = new Vector3(ground.x, cloudBase, ground.z);
            for (int i = 0; i < points; i++)
            {
                float t = i / (points - 1f);
                var p = Vector3.Lerp(top, ground, t);
                if (i > 0 && i < points - 1) p += new Vector3((float)random.NextDouble() - .5f, 0, (float)random.NextDouble() - .5f) * 60 * Mathf.Sin(t * Mathf.PI);
                bolt.SetPosition(i, from + (p - from) * k);
            }
            float width = Mathf.Max(2.5f, along * .0035f) * k;
            bolt.startWidth = width; bolt.endWidth = width * .6f;
            boltStart = Time.time; boltStrength = strength;
        }

        void Lightning(Camera cam)
        {
            float flash = 0;
            for (int i = flashes.Count - 1; i >= 0; i--)
            {
                float age = Time.time - flashes[i].at;
                if (age > .7f) { flashes.RemoveAt(i); continue; }
                // a bright first stroke, a dimmer return stroke, then fading
                float pulse = age < .08f ? 1 : age < .16f ? .25f : age < .26f ? .75f : Mathf.Exp(-(age - .26f) * 9) * .5f;
                flash = Mathf.Max(flash, pulse * flashes[i].strength);
            }
            Flash = flash;
            if (!bolt) return;
            float boltAge = Time.time - boltStart;
            bolt.enabled = boltAge < .32f && (boltAge < .1f || boltAge > .17f);
            if (bolt.enabled) bolt.material.color = new Color(.92f, .94f, 1, Mathf.Clamp01(.5f + boltStrength));
        }

        // ---------------------------------------------------------------- generated art and sound

        Texture2D Streak()
        {
            var t = new Texture2D(2, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Rain Streak" };
            for (int y = 0; y < 16; y++) for (int x = 0; x < 2; x++) t.SetPixel(x, y, new Color(1, 1, 1, Mathf.Sin(y / 15f * Mathf.PI) * (x == 0 ? 1 : .6f)));
            t.Apply(); ownedTextures.Add(t); return t;
        }

        Texture2D Flake()
        {
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Snow Flake" };
            for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++)
            {
                bool core = (x == 1 || x == 2) && (y == 1 || y == 2), arm = (x == 1 || x == 2) ^ (y == 1 || y == 2);
                t.SetPixel(x, y, new Color(1, 1, 1, core ? 1 : arm ? .45f : 0));
            }
            t.Apply(); ownedTextures.Add(t); return t;
        }

        ChannelVolume Loop(string name, AudioClip clip, out AudioLowPassFilter filter)
        {
            var go = new GameObject(name, typeof(AudioSource), typeof(AudioLowPassFilter), typeof(ChannelVolume));
            go.transform.SetParent(transform, false);
            var source = go.GetComponent<AudioSource>();
            source.clip = clip; source.loop = true; source.playOnAwake = false; source.spatialBlend = 0; source.dopplerLevel = 0;
            filter = go.GetComponent<AudioLowPassFilter>(); filter.cutoffFrequency = 22000;
            var volume = go.GetComponent<ChannelVolume>(); volume.channel = AudioChannel.Ambience; volume.baseVolume = .55f; volume.fade = 0;
            source.Play();
            return volume;
        }

        /// <summary>Rain on leaves and ground: filtered hiss with individual drops; looped by crossfading its ends.</summary>
        static AudioClip RainClip(System.Random random, float body, float dropsPerSecond)
        {
            const int rate = 22050; int length = rate * 4, fade = rate / 4;
            var data = new float[length + fade];
            float low = 0, high = 0;
            for (int i = 0; i < data.Length; i++)
            {
                float white = (float)random.NextDouble() * 2 - 1;
                low += (white - low) * .18f; high = white - low;
                data[i] = (low * .6f + high * .08f) * body;
            }
            int drops = (int)(dropsPerSecond * data.Length / rate);
            for (int d = 0; d < drops; d++)
            {
                int at = random.Next(data.Length - 400); float amp = (float)random.NextDouble() * .35f, pitch = .2f + (float)random.NextDouble() * .5f;
                for (int i = 0; i < 400; i++) data[at + i] += amp * Mathf.Exp(-i / 60f) * Mathf.Sin(i * pitch);
            }
            var loop = new float[length];
            for (int i = 0; i < length; i++) loop[i] = i < fade ? Mathf.Lerp(data[length + i], data[i], i / (float)fade) : data[i];
            Normalize(loop, .5f);
            var clip = AudioClip.Create("Rain", length, 1, rate, false); clip.SetData(loop, 0);
            return clip;
        }

        /// <summary>Thunder: near ones open with a sharp crack; every one rolls on as low rumbling swells.</summary>
        static AudioClip ThunderClip(System.Random random, bool near)
        {
            const int rate = 22050; int length = rate * (near ? 6 : 8);
            var data = new float[length];
            float brown = 0, smooth = 0;
            float swellA = (float)random.NextDouble() * 6, swellB = (float)random.NextDouble() * 6;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)rate, white = (float)random.NextDouble() * 2 - 1;
                brown = Mathf.Clamp(brown * .997f + white * .06f, -1, 1);
                smooth += (brown - smooth) * (near ? .2f : .06f);
                float envelope = Mathf.Min(1, t / (near ? .05f : .6f)) * Mathf.Exp(-t / (near ? 1.8f : 2.6f));
                float swells = .55f + .45f * Mathf.Sin(t * 2.1f + swellA) * Mathf.Sin(t * .9f + swellB);
                data[i] = smooth * envelope * swells;
                if (near && t < .25f) data[i] += white * Mathf.Exp(-t / .05f) * .8f; // the crack
            }
            Normalize(data, near ? .95f : .7f);
            var clip = AudioClip.Create(near ? "Thunder Near" : "Thunder Far", length, 1, rate, false); clip.SetData(data, 0);
            return clip;
        }

        static void Normalize(float[] data, float peak)
        {
            float max = 1e-5f; foreach (var v in data) max = Mathf.Max(max, Mathf.Abs(v));
            for (int i = 0; i < data.Length; i++) data[i] *= peak / max;
        }

        void OnDestroy()
        {
            if (weather) weather.Strike -= OnStrike;
            foreach (var m in owned) if (m) Destroy(m);
            foreach (var t in ownedTextures) if (t) Destroy(t);
        }
    }
}

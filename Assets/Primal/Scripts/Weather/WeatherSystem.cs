using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>The island's weather at one moment: what the clouds, wind, rain and light are doing everywhere.</summary>
    [Serializable]
    public struct WeatherParams
    {
        public float coverage, thickness, density, altitude, windDirection, windSpeed, precipitation, fog, ambient, sunlight, temperature, lightning;
        public Color tint;

        public void Write(BinaryWriter w)
        {
            w.Write(coverage); w.Write(thickness); w.Write(density); w.Write(altitude); w.Write(windDirection); w.Write(windSpeed);
            w.Write(precipitation); w.Write(fog); w.Write(ambient); w.Write(sunlight); w.Write(temperature); w.Write(lightning);
            w.Write(tint.r); w.Write(tint.g); w.Write(tint.b);
        }

        public static WeatherParams Read(BinaryReader r) => new WeatherParams
        {
            coverage = r.ReadSingle(), thickness = r.ReadSingle(), density = r.ReadSingle(), altitude = r.ReadSingle(), windDirection = r.ReadSingle(),
            windSpeed = r.ReadSingle(), precipitation = r.ReadSingle(), fog = r.ReadSingle(), ambient = r.ReadSingle(), sunlight = r.ReadSingle(),
            temperature = r.ReadSingle(), lightning = r.ReadSingle(), tint = new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()),
        };
    }

    /// <summary>The weather at one place, for survival, farming, fire, vehicles and the like.</summary>
    public struct WeatherSample
    {
        public WeatherKind kind;
        /// <summary>Degrees C.</summary>
        public float temperature;
        /// <summary>0 dry .. 1 saturated.</summary>
        public float humidity;
        /// <summary>Wind blowing toward, m/s, on the ground (reduced under trees, stronger on exposed heights).</summary>
        public Vector3 wind;
        public float windSpeed;
        /// <summary>0..1, before shelter.</summary>
        public float rain, snow;
        public float fog;
        /// <summary>Direct sunlight reaching this place, 0..1 of a clear midday sun, after the clouds above it.</summary>
        public float sunlight;
        public float cloudCover;
        /// <summary>1 out in the open .. 0 under a roof. Only when asked for (it casts rays).</summary>
        public float exposure;
        public int region;
    }

    /// <summary>Saved with the world and sent to guests with the clock.</summary>
    [Serializable]
    public sealed class WeatherState
    {
        public bool valid;
        public int step;
        public WeatherKind from, to;
        public WeatherParams a, b;
        public float progress = 1, transitionSeconds = 60, holdSeconds;
        /// <summary>World seconds of weather so far, and how far the clouds have drifted (m); the drift at this and the last change.</summary>
        public double time, driftX, driftZ, stepDriftX, stepDriftZ, lastDriftX, lastDriftZ;
        /// <summary>
        /// A local cell placed with "setweather kind local": centred in cloud space (world minus drift) so the wind carries it like
        /// any cloud. It builds over localRise seconds, holds, and fades over the last minute of localLife.
        /// </summary>
        public bool localOn;
        public WeatherKind localKind;
        public double localX, localZ;
        public float localRadius = 1200, localAge, localLife, localRise = 20;
    }

    /// <summary>
    /// The island's weather. One global condition (clear, partly cloudy, overcast, rain, storm, fog, snow) drifts from one to the
    /// next along weighted, natural paths; drifting rain and storm cells make it local, and biome climate, elevation and the sea bend
    /// it further wherever it is sampled (<see cref="Sample"/>). The world authority decides changes; guests receive the state with
    /// the clock and run the same deterministic clouds, so everyone sees the same sky. World time drives it, so sleep hurries it.
    /// </summary>
    [DefaultExecutionOrder(150)]
    public sealed class WeatherSystem : MonoBehaviour
    {
        public static WeatherSystem Instance { get; private set; }
        public const int MapColumns = 512;
        public WeatherSettings Settings { get; private set; }
        public WeatherState State { get; private set; }
        /// <summary>Lightning: where, in world space. Fires on every client at the same weather time.</summary>
        public event Action<Vector3> Strike;
        /// <summary>Atmosphere quality 0..2 (Settings, or the weather quality command).</summary>
        public int Quality => qualityOverride >= 0 ? qualityOverride : Mathf.Clamp(GameSettings.Data.atmosphere, 0, 2);
        public bool Paused { get; private set; }

        GameplaySession session;
        WorldClock clock;
        Terrain terrain;
        Light sun;
        int seed;
        Vector2 seedOffset, centre;
        // debug overrides, -1 = the weather's own: coverage, thickness, precipitation, wind direction, wind speed
        readonly float[] overrides = { -1, -1, -1, -1, -1 };
        int qualityOverride = -1;
        readonly List<Vector4> cells = new List<Vector4>(); // world x, z, radius, strength
        readonly Vector4[] shaderCells = new Vector4[4];
        RenderTexture map;
        Material mapMaterial;
        bool Authority => !session || session.HasWorldAuthority;

        static readonly int MapId = Shader.PropertyToID("_PrimalCloudMap"), FrameId = Shader.PropertyToID("_PrimalCloudFrame"),
            LayerId = Shader.PropertyToID("_PrimalCloudLayer"), CameraId = Shader.PropertyToID("_PrimalCloudCamera"),
            AnchorId = Shader.PropertyToID("_PrimalCloudAnchor");

        public void Begin(GameplaySession owner)
        {
            Instance = this;
            session = owner; clock = owner.clock;
            Settings = WeatherSettings.Load();
            terrain = Terrain.activeTerrain;
            foreach (var light in FindObjectsOfType<Light>())
                if (light.type == LightType.Directional && (!sun || light.intensity > sun.intensity)) sun = light;
            if (terrain) { var b = terrain.terrainData.bounds; centre = new Vector2(terrain.transform.position.x + b.center.x, terrain.transform.position.z + b.center.z); }
            var save = SaveSystem.Current;
            seed = Fnv(save != null && !string.IsNullOrEmpty(save.seed) ? save.seed : "primal");
            var r = new System.Random(seed);
            seedOffset = new Vector2(r.Next(0, 4096) + .5f, r.Next(0, 4096) + .5f);
            State = save?.weather != null && save.weather.valid ? save.weather : Initial();
            if (save != null) save.weather = State;
            RefreshCells();
        }

        // The first day is fair: a few scattered clouds, nothing more.
        WeatherState Initial()
        {
            var s = new WeatherState { valid = true, from = WeatherKind.PartlyCloudy, to = WeatherKind.PartlyCloudy, progress = 1 };
            s.b = Roll(WeatherKind.PartlyCloudy, 0, null);
            s.b.coverage = .28f; s.b.precipitation = 0;
            s.a = s.b;
            s.holdSeconds = Settings.Profile(s.to).holdMinutes.Pick(Random(0, 1)) * 60;
            return s;
        }

        static int Fnv(string text) { unchecked { uint h = 2166136261; foreach (char c in text) h = (h ^ c) * 16777619; return (int)h; } }
        System.Random Random(int step, int salt) => new System.Random(unchecked(seed * 31 + step * 104729 + salt * 7919));

        WeatherParams Roll(WeatherKind kind, int step, WeatherParams? before)
        {
            var p = Settings.Profile(kind); var r = Random(step, 2);
            float prevailing = Settings.prevailingWind;
            var w = new WeatherParams
            {
                coverage = p.coverage.Pick(r), thickness = p.thickness.Pick(r), density = p.density.Pick(r), altitude = p.altitude.Pick(r),
                windSpeed = p.windSpeed.Pick(r), windDirection = Mathf.Repeat(prevailing + p.windVeer.Pick(r), 360),
                precipitation = p.precipitation.Pick(r), fog = p.fog.Pick(r), ambient = p.ambient.Pick(r), sunlight = p.sunlight.Pick(r),
                temperature = p.temperature.Pick(r), lightning = p.lightning.Pick(r), tint = p.tint,
            };
            // the wind turns gradually rather than jumping to a new quarter
            if (before.HasValue) w.windDirection = Mathf.Repeat(Mathf.LerpAngle(before.Value.windDirection, w.windDirection, .5f), 360);
            return w;
        }

        WeatherKind PickNext()
        {
            var options = Settings.Profile(State.to).next;
            if (options == null || options.Length == 0) return WeatherKind.Clear;
            float total = options.Sum(o => o.weight), roll = (float)Random(State.step + 1, 3).NextDouble() * total;
            foreach (var o in options) { roll -= o.weight; if (roll <= 0) return o.to; }
            return options[options.Length - 1].to;
        }

        static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }
        static float SmoothStep(float a, float b, float x) => Smooth((x - a) / (b - a)); // HLSL smoothstep, edges may be reversed

        /// <summary>The weather as everyone sees it now, debug overrides included.</summary>
        public WeatherParams Current
        {
            get
            {
                var s = State; float p = s.progress;
                // clouds gather before the rain begins; when it clears the rain stops first and the clouds break up after
                bool wetter = s.b.precipitation >= s.a.precipitation;
                float early = Smooth(p * 1.4f), late = Smooth(p * 1.4f - .4f), even = Smooth(p);
                float clouds = wetter ? early : late, rain = wetter ? late : early;
                var a = s.a; var b = s.b;
                var w = new WeatherParams
                {
                    coverage = Mathf.Lerp(a.coverage, b.coverage, clouds), thickness = Mathf.Lerp(a.thickness, b.thickness, clouds),
                    density = Mathf.Lerp(a.density, b.density, clouds), altitude = Mathf.Lerp(a.altitude, b.altitude, clouds),
                    windDirection = Mathf.Repeat(Mathf.LerpAngle(a.windDirection, b.windDirection, even), 360), windSpeed = Mathf.Lerp(a.windSpeed, b.windSpeed, even),
                    precipitation = Mathf.Lerp(a.precipitation, b.precipitation, rain), lightning = Mathf.Lerp(a.lightning, b.lightning, rain),
                    fog = Mathf.Lerp(a.fog, b.fog, even), ambient = Mathf.Lerp(a.ambient, b.ambient, even), sunlight = Mathf.Lerp(a.sunlight, b.sunlight, clouds),
                    temperature = Mathf.Lerp(a.temperature, b.temperature, even), tint = Color.Lerp(a.tint, b.tint, even),
                };
                if (overrides[0] >= 0) w.coverage = overrides[0];
                if (overrides[1] >= 0) w.thickness = overrides[1];
                if (overrides[2] >= 0) w.precipitation = overrides[2];
                if (overrides[3] >= 0) w.windDirection = overrides[3];
                if (overrides[4] >= 0) w.windSpeed = overrides[4];
                return w;
            }
        }

        /// <summary>The condition the sky is turning into (or holding).</summary>
        public WeatherKind Kind => State.progress < .5f ? State.from : State.to;

        float Spread => Mathf.Lerp(Settings.Profile(State.from).spread, Settings.Profile(State.to).spread, State.progress);

        /// <summary>Where the clouds move: toward, metres per second, at cloud height.</summary>
        public Vector2 WindAloft(in WeatherParams w)
        {
            float rad = w.windDirection * Mathf.Deg2Rad;
            return -new Vector2(Mathf.Sin(rad), Mathf.Cos(rad)) * (w.windSpeed * Settings.windAloft + 1.5f);
        }

        // ---------------------------------------------------------------- time

        /// <summary>Advances the weather by world seconds. Every machine runs it; only the authority starts a new condition.</summary>
        public void Tick(float seconds)
        {
            if (State == null || seconds <= 0) return;
            var w = Current;
            var drift = WindAloft(w);
            double before = State.time;
            State.time += seconds;
            State.driftX += drift.x * seconds; State.driftZ += drift.y * seconds;
            Lightning(before, State.time, w.lightning, 11, null);
            if (State.localOn)
            {
                Lightning(before, State.time, LocalParams.lightning * LocalStrength, 14, new Vector4(LocalCentre.x, LocalCentre.y, State.localRadius, 1));
                State.localAge += seconds;
                if (State.localAge >= State.localLife) State.localOn = false;
            }
            // paused (or held by setweather): a change under way still finishes, but the condition then stays
            if (State.progress < 1) State.progress = Mathf.Min(1, State.progress + seconds / Mathf.Max(1, State.transitionSeconds));
            else if (!Paused)
            {
                State.holdSeconds -= seconds;
                if (State.holdSeconds <= 0 && Authority) Change(PickNext(), -1);
            }
        }

        /// <summary>Begins turning toward <paramref name="kind"/> from the weather as it is now; negative seconds use the profile's.</summary>
        public void Change(WeatherKind kind, float seconds)
        {
            var s = State; var now = Current;
            // the overrides stay overrides: the new transition starts from the weather's own values
            var own = now;
            if (overrides.Any(o => o >= 0)) { var keep = (float[])overrides.Clone(); for (int i = 0; i < overrides.Length; i++) overrides[i] = -1; own = Current; keep.CopyTo(overrides, 0); }
            s.from = Kind; s.a = own;
            s.lastDriftX = s.stepDriftX; s.lastDriftZ = s.stepDriftZ; s.stepDriftX = s.driftX; s.stepDriftZ = s.driftZ;
            s.step++;
            s.to = kind; s.b = Roll(kind, s.step, own);
            var profile = Settings.Profile(kind); var r = Random(s.step, 4);
            s.transitionSeconds = seconds >= 0 ? seconds : profile.transitionMinutes.Pick(r) * 60;
            s.holdSeconds = profile.holdMinutes.Pick(r) * 60;
            s.progress = s.transitionSeconds <= 0 ? 1 : 0;
            RefreshCells();
        }

        /// <summary>Strikes in the cells (or in <paramref name="area"/> when given); salts keep each source's rolls apart.</summary>
        void Lightning(double from, double to, float perMinute, uint salt, Vector4? area)
        {
            if (perMinute <= 0 || to - from > 5) return; // skipped while sleep races the clock
            for (long slot = (long)Math.Floor(from * 2) + 1; slot <= (long)Math.Floor(to * 2); slot++)
            {
                float roll = MeadowField.Hash(slot % (1 << 22), State.step, salt);
                if (roll >= perMinute / 120) continue;
                float u = MeadowField.Hash(slot % (1 << 22), State.step, salt + 1), v = MeadowField.Hash(slot % (1 << 22), State.step, salt + 2);
                Vector2 at;
                if (area.HasValue || cells.Count > 0)
                {
                    var c = area ?? cells[(int)(u * 997) % cells.Count];
                    at = new Vector2(c.x, c.y) + new Vector2(Mathf.Cos(v * 6.2832f), Mathf.Sin(v * 6.2832f)) * c.z * .7f * Mathf.Sqrt(u);
                }
                else at = centre + new Vector2(u - .5f, v - .5f) * 9000;
                float ground = terrain ? terrain.SampleHeight(new Vector3(at.x, 0, at.y)) + terrain.transform.position.y : 0;
                Strike?.Invoke(new Vector3(at.x, Mathf.Max(ground, MapPanel.SeaLevel), at.y));
            }
        }

        // ---------------------------------------------------------------- local weather

        /// <summary>The drifting rain and storm cells of the condition leaving and the one arriving, faded by the change.</summary>
        void RefreshCells()
        {
            cells.Clear();
            if (State == null) return;
            AddCells(State.from, State.step - 1, State.lastDriftX, State.lastDriftZ, 1 - State.progress);
            AddCells(State.to, State.step, State.stepDriftX, State.stepDriftZ, State.progress);
        }

        void AddCells(WeatherKind kind, int step, double originX, double originZ, float weight)
        {
            var p = Settings.Profile(kind);
            if (p.cells <= 0 || weight <= .001f) return;
            var r = Random(step, 5);
            var w = step == State.step ? State.b : State.a;
            var toward = WindAloft(w).normalized; var side = new Vector2(-toward.y, toward.x);
            var moved = new Vector2((float)(State.driftX - originX), (float)(State.driftZ - originZ));
            for (int k = 0; k < p.cells; k++)
            {
                // cells start upwind of the island and are carried across it by the wind aloft
                var start = centre - toward * Mathf.Lerp(500, 3500, (float)r.NextDouble()) + side * Mathf.Lerp(-2600, 2600, (float)r.NextDouble());
                var at = start + moved;
                float radius = Mathf.Lerp(900, 2300, (float)r.NextDouble()), strength = Mathf.Lerp(.6f, 1, (float)r.NextDouble()) * weight;
                cells.Add(new Vector4(at.x, at.y, radius, strength));
            }
        }

        /// <summary>0..1: how far into a rain or storm cell a place lies.</summary>
        public float Front(Vector3 world)
        {
            float f = 0;
            foreach (var c in cells) f = Mathf.Max(f, c.w * SmoothStep(1, .25f, Vector2.Distance(new Vector2(world.x, world.z), new Vector2(c.x, c.y)) / Mathf.Max(c.z, 1)));
            return f;
        }

        // ---------------------------------------------------------------- the local test cell (setweather kind local)

        static float Mid(Span s) => (s.min + s.max) * .5f;

        /// <summary>The local cell's condition: the middle of its profile's ranges, so a test is the same every time.</summary>
        WeatherParams LocalParams
        {
            get
            {
                var p = Settings.Profile(State.localKind);
                return new WeatherParams
                {
                    coverage = Mid(p.coverage), thickness = Mid(p.thickness), density = Mid(p.density), precipitation = Mid(p.precipitation), fog = Mid(p.fog),
                    ambient = Mid(p.ambient), sunlight = Mid(p.sunlight), temperature = Mid(p.temperature), lightning = Mid(p.lightning), tint = p.tint,
                };
            }
        }

        float LocalStrength => State == null || !State.localOn ? 0
            : Smooth(State.localAge / Mathf.Max(.01f, State.localRise)) * Smooth((State.localLife - State.localAge) / 60);

        /// <summary>Where the local cell is now, world x/z: it rides the wind with the clouds.</summary>
        Vector2 LocalCentre => new Vector2((float)(State.localX + State.driftX), (float)(State.localZ + State.driftZ));

        /// <summary>0..1: how far into the local cell a place lies.</summary>
        public float LocalFront(Vector3 world) => State == null || !State.localOn ? 0
            : LocalStrength * SmoothStep(1, .25f, Vector2.Distance(new Vector2(world.x, world.z), LocalCentre) / Mathf.Max(State.localRadius, 1));

        /// <summary>Starts a local cell of <paramref name="kind"/> centred on <paramref name="world"/>, building over the given seconds.</summary>
        public void PlaceLocal(WeatherKind kind, Vector3 world, float seconds)
        {
            var s = State;
            s.localOn = true; s.localKind = kind; s.localAge = 0; s.localRise = Mathf.Max(1, seconds); s.localRadius = 1200;
            s.localX = world.x - s.driftX; s.localZ = world.z - s.driftZ;
            s.localLife = s.localRise + Mathf.Max(60, Mid(Settings.Profile(kind).holdMinutes) * 60) + 60;
        }

        /// <summary>The weather as felt at a place: <see cref="Current"/>, bent toward the local cell where it lies. Altitude and wind stay the island's.</summary>
        public WeatherParams CurrentAt(Vector3 world)
        {
            var w = Current; float f = LocalFront(world);
            if (f <= 0) return w;
            var p = LocalParams;
            w.coverage = Mathf.Lerp(w.coverage, p.coverage, f); w.thickness = Mathf.Lerp(w.thickness, p.thickness, f); w.density = Mathf.Lerp(w.density, p.density, f);
            w.precipitation = Mathf.Lerp(w.precipitation, p.precipitation, f); w.fog = Mathf.Lerp(w.fog, p.fog, f); w.ambient = Mathf.Lerp(w.ambient, p.ambient, f);
            w.sunlight = Mathf.Lerp(w.sunlight, p.sunlight, f); w.temperature = Mathf.Lerp(w.temperature, p.temperature, f);
            w.lightning = Mathf.Lerp(w.lightning, p.lightning, f); w.tint = Color.Lerp(w.tint, p.tint, f);
            return w;
        }

        CloudField.Shape Shape(in WeatherParams w)
        {
            var s = new CloudField.Shape
            {
                coverage = w.coverage, thickness = w.thickness, density = w.density, precipitation = w.precipitation, spread = Spread, seed = seedOffset,
            };
            if (State != null && State.localOn)
            {
                var p = LocalParams;
                s.localCover = p.coverage - w.coverage; s.localThick = p.thickness - w.thickness; s.localRain = p.precipitation; s.localDensity = p.density - w.density;
            }
            return s;
        }

        /// <summary>The cloud column above a place (as simulated, 32 m), and its extent in world metres.</summary>
        public CloudField.Column ColumnAt(Vector3 world, out float bottom, out float top)
        {
            var w = Current; float size = Settings.columnSize;
            double ux = (world.x - State.driftX) / size, uz = (world.z - State.driftZ) / size;
            int cx = CloudField.WrapIndex(ux), cz = CloudField.WrapIndex(uz);
            var c = CloudField.At(cx, cz, Front(world), LocalFront(world), Shape(w));
            CloudField.Extent(c, cx + (float)(ux - Math.Floor(ux)), cz + (float)(uz - Math.Floor(uz)), w.altitude, Settings.tallestColumn, out bottom, out top);
            return c;
        }

        /// <summary>Direct sunlight left after the clouds between a place and the sun, 0..1 (1 = clear sky), as the shaders shade it.</summary>
        public float CloudLight(Vector3 world, Vector3 toSun)
        {
            var w = Current;
            float lift = Mathf.Max(w.altitude + 60 - world.y, 0) / Mathf.Max(toSun.y, .2f);
            var c = ColumnAt(world + new Vector3(toSun.x, 0, toSun.z) * lift, out _, out _);
            return 1 - Settings.shadowStrength * Mathf.Clamp01(c.opacity * Mathf.Lerp(.55f, 1, c.thickness));
        }

        /// <summary>The weather at any place. Biomes are blended over a few hundred metres, so crossing a border never snaps.</summary>
        public WeatherSample Sample(Vector3 world, bool shelter = false)
        {
            var w = CurrentAt(world); var s = new WeatherSample { kind = LocalFront(world) > .5f ? State.localKind : Kind, cloudCover = w.coverage };
            float r = Settings.blendRadius, total = 0, temp = 0, humid = 0, exposure = 0, fog = 0;
            int region = Biomes.Grassland;
            for (int k = 0; k < 5; k++)
            {
                var at = world + (k == 0 ? Vector3.zero : new Vector3(k == 1 ? r : k == 2 ? -r : 0, 0, k == 3 ? r : k == 4 ? -r : 0));
                int id = terrain ? WorldRegions.At(terrain, at) : Biomes.Grassland;
                if (k == 0) region = id;
                float weight = k == 0 ? 2 : 1;
                var climate = Settings.Climate(id);
                float baseTemp = id < Biomes.Count ? Biomes.All[id].temperature : .5f, baseHumid = id < Biomes.Count ? Biomes.All[id].humidity : .8f;
                temp += weight * (Mathf.Lerp(Settings.climateRange.x, Settings.climateRange.y, baseTemp) + climate.temperature);
                humid += weight * (baseHumid + climate.humidity);
                exposure += weight * climate.windExposure;
                fog += weight * climate.fog;
                total += weight;
            }
            temp /= total; humid /= total; exposure /= total; fog /= total;
            float above = Mathf.Max(0, world.y - MapPanel.SeaLevel);
            float phase = clock != null ? (float)clock.Phase : .4f;
            s.region = region;
            s.temperature = temp + w.temperature + Settings.dayNightSwing * Mathf.Sin(2 * Mathf.PI * (phase - .07f)) - Settings.lapseRate * above / 1000;
            float front = Front(world);
            float precipitation = w.precipitation * (Spread + (1 - Spread) * front);
            s.humidity = Mathf.Clamp01(humid * .6f + precipitation * .5f + w.fog * .3f);
            float gust = 1 + .25f * Mathf.Sin((float)(State.time * .37)) * Mathf.Sin((float)(State.time * 1.13) + world.x * .01f);
            s.windSpeed = w.windSpeed * exposure * (1 + Mathf.Clamp01(above / 600) * .6f) * gust;
            float rad = w.windDirection * Mathf.Deg2Rad;
            s.wind = -new Vector3(Mathf.Sin(rad), 0, Mathf.Cos(rad)) * s.windSpeed;
            float snowy = SmoothStep(Settings.snowBelow + 1, Settings.snowBelow - 1, s.temperature);
            s.snow = precipitation * snowy; s.rain = precipitation - s.snow;
            // ground fog where the air is damp, mostly around dawn; sea fog along the coast
            float dawn = Mathf.Exp(-Mathf.Pow((Mathf.Repeat(phase + .5f, 1) - .5f - .02f) / .06f, 2));
            s.fog = Mathf.Clamp01(w.fog + fog * (.35f + .65f * s.humidity) * (.5f + dawn));
            var light = sun ? -sun.transform.forward : Vector3.up;
            // the sun's height from the clock (at night the sky's light is the moon): nothing once it is down
            s.sunlight = w.sunlight * CloudLight(world, light.y > .05f ? light : Vector3.up) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, .52f, Mathf.Sin(2 * Mathf.PI * phase)));
            s.exposure = shelter ? Exposure(world, s.wind) : 1;
            return s;
        }

        /// <summary>
        /// 1 in the open, 0 under cover: a ray straight up and one leaning into the wind, against anything solid (roofs, rock
        /// overhangs). Cheap enough for a few callers a frame; cache it for many.
        /// </summary>
        public static float Exposure(Vector3 world, Vector3 wind)
        {
            const float reach = 40;
            var lean = (Vector3.up * 9 - wind).normalized; // rain falls ~9 m/s and drifts with the wind
            float open = 0;
            if (!Physics.Raycast(world, Vector3.up, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) open += .5f;
            if (!Physics.Raycast(world, lean, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) open += .5f;
            return open;
        }

        // ---------------------------------------------------------------- clouds on the GPU

        void LateUpdate()
        {
            if (State == null) return;
            RefreshCells();
            SleepSpots.Rainfall = Authority ? Mathf.Max(0, Current.precipitation * Spread) : SleepSpots.Rainfall;
            var cam = Camera.main;
            if (!cam) return;
            if (!mapMaterial)
            {
                var shader = Settings.cloudMap ? Settings.cloudMap : Shader.Find("Hidden/Primal/Cloud Map");
                if (!shader) return;
                mapMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            if (!map)
            {
                map = new RenderTexture(MapColumns, MapColumns, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
                { useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "Cloud Map" };
                map.Create();
            }
            var w = Current; float size = Settings.columnSize;
            var at = cam.transform.position;
            // the map is anchored to the clouds: its first column is a whole cloud-space index, recentred as the camera moves
            double firstX = Math.Floor((at.x - State.driftX) / size) - MapColumns / 2, firstZ = Math.Floor((at.z - State.driftZ) / size) - MapColumns / 2;
            float relX = (float)(firstX * size + State.driftX - at.x), relZ = (float)(firstZ * size + State.driftZ - at.z);
            mapMaterial.SetVector("_CloudOrigin", new Vector4(CloudField.WrapIndex(firstX), CloudField.WrapIndex(firstZ), relX + size / 2, relZ + size / 2));
            mapMaterial.SetVector("_CloudShape", new Vector4(w.coverage, w.thickness, w.density, size));
            mapMaterial.SetVector("_CloudSeed", new Vector4(seedOffset.x, seedOffset.y, w.precipitation, Spread));
            mapMaterial.SetVector("_CloudHigh", new Vector4(Mathf.Clamp01(.15f + w.coverage * .7f) * (1 - w.precipitation * .6f), 0, 0, 0));
            mapMaterial.SetFloat("_CloudColumns", MapColumns);
            for (int k = 0; k < 4; k++)
                shaderCells[k] = k < cells.Count ? new Vector4(cells[k].x - at.x, cells[k].y - at.z, cells[k].z, cells[k].w) : Vector4.zero;
            mapMaterial.SetVectorArray("_WeatherCells", shaderCells);
            var shape = Shape(w); var local = State.localOn ? LocalCentre : Vector2.zero;
            mapMaterial.SetVector("_CloudLocal", new Vector4(local.x - at.x, local.y - at.z, State.localRadius, LocalStrength));
            mapMaterial.SetVector("_CloudLocalShape", new Vector4(shape.localCover, shape.localThick, shape.localRain, shape.localDensity));
            Graphics.Blit(null, map, mapMaterial);
            Shader.SetGlobalTexture(MapId, map);
            Shader.SetGlobalVector(FrameId, new Vector4(relX, relZ, size, MapColumns));
            Shader.SetGlobalVector(LayerId, new Vector4(w.altitude, Settings.tallestColumn, w.altitude + Settings.highLayerAbove, Settings.shadowStrength));
            Shader.SetGlobalVector(CameraId, at);
            Shader.SetGlobalVector(AnchorId, new Vector4(CloudField.WrapIndex(firstX), CloudField.WrapIndex(firstZ), 0, 0));
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Shader.SetGlobalVector(LayerId, Vector4.zero); // no clouds or cloud shadows outside the world (the menu)
            SleepSpots.Rainfall = 0;
            if (map) { map.Release(); Destroy(map); }
            if (mapMaterial) Destroy(mapMaterial);
        }

        // ---------------------------------------------------------------- network

        public void Write(BinaryWriter w)
        {
            var s = State;
            w.Write(s.step); w.Write((byte)s.from); w.Write((byte)s.to); s.a.Write(w); s.b.Write(w);
            w.Write(s.progress); w.Write(s.transitionSeconds); w.Write(s.holdSeconds);
            w.Write(s.time); w.Write(s.driftX); w.Write(s.driftZ); w.Write(s.stepDriftX); w.Write(s.stepDriftZ); w.Write(s.lastDriftX); w.Write(s.lastDriftZ);
            w.Write(Paused); foreach (var o in overrides) w.Write(o);
            w.Write(s.localOn); w.Write((byte)s.localKind); w.Write(s.localX); w.Write(s.localZ);
            w.Write(s.localRadius); w.Write(s.localAge); w.Write(s.localLife); w.Write(s.localRise);
        }

        public void Read(BinaryReader r)
        {
            var s = State ?? new WeatherState();
            s.valid = true; s.step = r.ReadInt32(); s.from = (WeatherKind)r.ReadByte(); s.to = (WeatherKind)r.ReadByte();
            s.a = WeatherParams.Read(r); s.b = WeatherParams.Read(r);
            s.progress = r.ReadSingle(); s.transitionSeconds = r.ReadSingle(); s.holdSeconds = r.ReadSingle();
            s.time = r.ReadDouble(); s.driftX = r.ReadDouble(); s.driftZ = r.ReadDouble();
            s.stepDriftX = r.ReadDouble(); s.stepDriftZ = r.ReadDouble(); s.lastDriftX = r.ReadDouble(); s.lastDriftZ = r.ReadDouble();
            Paused = r.ReadBoolean(); for (int i = 0; i < overrides.Length; i++) overrides[i] = r.ReadSingle();
            s.localOn = r.ReadBoolean(); s.localKind = (WeatherKind)r.ReadByte(); s.localX = r.ReadDouble(); s.localZ = r.ReadDouble();
            s.localRadius = r.ReadSingle(); s.localAge = r.ReadSingle(); s.localLife = r.ReadSingle(); s.localRise = r.ReadSingle();
            State = s;
        }

        // ---------------------------------------------------------------- console

        static readonly string[] KindWords = { "clear", "partlycloudy", "overcast", "lightrain", "heavyrain", "thunderstorm", "fog", "snow" };
        public static string Name(WeatherKind k) => k == WeatherKind.PartlyCloudy ? "Partly cloudy" : k == WeatherKind.LightRain ? "Light rain"
            : k == WeatherKind.HeavyRain ? "Heavy rain" : k.ToString();

        static bool TryKind(string word, out WeatherKind kind)
        {
            string bare = ConsoleCommands.Bare(word);
            if (bare == "storm") bare = "thunderstorm"; else if (bare == "partly" || bare == "cloudy") bare = "partlycloudy"; else if (bare == "rain") bare = "lightrain";
            int i = Array.FindIndex(KindWords, k => k == bare);
            kind = (WeatherKind)Mathf.Max(0, i);
            return i >= 0;
        }

        public const string Usage = "weather [set kind [seconds] | next | pause | auto | cover|thickness|rain 0-1|auto | wind deg m/s|auto | quality 0-2|auto | check]";

        /// <summary>The weather console command. Changes need the world authority; everyone may look.</summary>
        public string Command(IList<string> args, Vector3 here, bool mayChange)
        {
            string verb = args.Count > 0 ? args[0].ToLowerInvariant() : "";
            if (verb == "" || verb == "info") return Report(here);
            if (verb == "check") return CloudField.Check();
            if (verb == "list") return "Weather: " + string.Join(", ", KindWords) + " (also storm, rain, partly)";
            if (verb == "quality")
            {
                if (args.Count != 2) return Usage;
                if (args[1] == "auto") { qualityOverride = -1; return $"Atmosphere quality follows Settings ({Quality})."; }
                if (!int.TryParse(args[1], out int q) || q < 0 || q > 2) return "Quality is 0, 1 or 2.";
                qualityOverride = q; return $"Atmosphere quality {q} (this screen only).";
            }
            if (!mayChange) return "Only the host can change the weather.";
            float Value(int i) => args.Count > i && float.TryParse(args[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : float.NaN;
            switch (verb)
            {
                case "set":
                {
                    if (args.Count < 2 || !TryKind(args[1], out var kind)) return "Usage: weather set kind [seconds]    kinds: " + string.Join(" ", KindWords);
                    float seconds = args.Count > 2 ? Value(2) : 20;
                    if (float.IsNaN(seconds) || seconds < 0) return "Seconds is a number, 0 for at once.";
                    Change(kind, seconds);
                    return $"Weather turning to {Name(kind)} over {seconds:0.#} s.";
                }
                case "next": Change(PickNext(), -1); return $"Weather turning to {Name(State.to)} over {State.transitionSeconds / 60:0.#} min.";
                case "pause": Paused = true; return "Weather progression paused (clouds still drift).";
                case "auto":
                    Paused = false; State.localOn = false; for (int i = 0; i < overrides.Length; i++) overrides[i] = -1;
                    return "Weather progression and values back to automatic.";
                case "cover": case "thickness": case "rain":
                {
                    int slot = verb == "cover" ? 0 : verb == "thickness" ? 1 : 2;
                    if (args.Count == 2 && args[1] == "auto") { overrides[slot] = -1; return $"{verb} back to the weather's own."; }
                    float v = Value(1);
                    if (float.IsNaN(v) || v < 0 || v > 1) return $"Usage: weather {verb} 0-1|auto";
                    overrides[slot] = v; return $"{verb} held at {v:0.##}.";
                }
                case "wind":
                {
                    if (args.Count == 2 && args[1] == "auto") { overrides[3] = overrides[4] = -1; return "Wind back to the weather's own."; }
                    float dir = Value(1), speed = Value(2);
                    if (float.IsNaN(dir) || float.IsNaN(speed) || speed < 0 || speed > 60) return "Usage: weather wind degrees(from) m/s|auto";
                    overrides[3] = Mathf.Repeat(dir, 360); overrides[4] = speed;
                    return $"Wind held from {overrides[3]:0}° at {speed:0.#} m/s.";
                }
            }
            return Usage;
        }

        public const string SetUsage = "setweather clear|cloudy|overcast|rain|heavyrain|storm|fog|snow [local] [seconds] | auto | info";

        /// <summary>
        /// setweather: the convenient front to the weather. A kind sets the island's prevailing condition and holds it (rain and
        /// storms still arrive in drifting cells, biomes and height still bend it); "local" instead builds a cell of that weather
        /// around <paramref name="here"/> that drifts with the wind; "auto" hands everything back to the weather.
        /// </summary>
        public string SetWeather(IList<string> args, Vector3 here, bool mayChange)
        {
            string verb = args.Count > 0 ? args[0].ToLowerInvariant() : "info";
            if (verb == "info") return Report(here);
            if (!mayChange) return "Only the host can change the weather.";
            if (verb == "auto")
            {
                Paused = false; State.localOn = false; for (int i = 0; i < overrides.Length; i++) overrides[i] = -1;
                return "Weather back to automatic: it changes by itself again; overrides and the local cell are cleared.";
            }
            if (!TryKind(verb, out var kind)) return SetUsage;
            bool local = false; float seconds = -1;
            for (int i = 1; i < args.Count; i++)
            {
                if (args[i].ToLowerInvariant() == "local") local = true;
                else if (float.TryParse(args[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) && v >= 0) seconds = v;
                else return SetUsage;
            }
            if (local)
            {
                PlaceLocal(kind, here, seconds < 0 ? 20 : seconds);
                return $"{Name(kind)} building around you over {State.localRise:0} s: {State.localRadius / 1000:0.#} km across, lasts {State.localLife / 60:0.#} min, " +
                    "drifting with the wind. The rest of the island keeps its weather.";
            }
            if (seconds < 0) seconds = 30;
            Change(kind, seconds); Paused = true;
            string spread = Settings.Profile(kind).cells > 0 ? " Rain still comes heaviest in drifting cells, so it varies across the island." : "";
            return $"Weather turning to {Name(kind)} over {seconds:0.#} s and holding there (setweather auto to release).{spread}";
        }

        string Report(Vector3 here)
        {
            var s = State; var w = Current; var at = Sample(here + Vector3.up * 2.3f, true);
            string change = s.progress < 1 ? $"{Name(s.from)} -> {Name(s.to)} {s.progress * 100:0}%" : $"{Name(s.to)} (holds {Mathf.Max(0, s.holdSeconds) / 60:0.#} min more)";
            string local = s.localOn ? $"\nlocal {Name(s.localKind)} cell {Vector2.Distance(LocalCentre, new Vector2(here.x, here.z)):0} m away, strength {LocalStrength:0.00} here {LocalFront(here):0.00}, {(s.localLife - s.localAge) / 60:0.#} min left" : "";
            return $"Weather: {change}{(Paused ? ", held" : "")}{local}\n" +
                $"clouds cover {w.coverage:0.00} thick {w.thickness:0.00} dense {w.density:0.00} base {w.altitude:0} m; wind {w.windSpeed:0.0} m/s from {w.windDirection:0}°; rain {w.precipitation:0.00} fog {w.fog:0.00} storms {w.lightning:0.0}/min\n" +
                $"here ({WorldRegions.Name(at.region)}): {at.temperature:0.0} °C, humidity {at.humidity:0.00}, wind {at.windSpeed:0.0} m/s, rain {at.rain:0.00}, snow {at.snow:0.00}, fog {at.fog:0.00}, sun {at.sunlight:0.00}, {(at.exposure < .5f ? "sheltered" : "exposed")}";
        }
    }
}

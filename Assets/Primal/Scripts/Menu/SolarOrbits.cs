using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Primal.UI;
using Primal.WorldGen;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Primal
{
    /// <summary>Shared solar renderer. Orbits and hit testing use the unscaled body radii.</summary>
    sealed class SolarOrbits : IDisposable
    {
        sealed class Body
        {
            public SaveData save;
            public Transform planet, moon;
            public SoulStage berth;
            public Mesh lunarMesh;
            public Material surface, rock, atmosphere;
            public LineRenderer path;
            public float phase, orbit, speed, spin, radius, moonRadius, moonDistance, moonPhase, moonRate, inclination, offset, lunarOffset;
            public Texture2D map, detail;
            public bool pending;
            public int ocean = -1;
            public Action choose;
        }

        internal const int LayerMask = 1 << Layer;
        const int Layer = 27, Width = 512, Height = Width / 2;
        readonly List<Body> planets = new List<Body>();
        readonly List<Material> materials = new List<Material>();
        readonly Shader shader = Resources.Load<Shader>("PlanetaryResonance");
        readonly RectTransform frame;
        readonly RawImage image;
        readonly RectTransform home;
        readonly Material composite;
        RenderTexture occupants;
        Task<(Color32[] pixels,int ocean)> fine;
        Body landing, draft;
        Texture2D draftPrevious, draftColours, draftPreviousColours;
        float draftFormation, morph, startRadius, targetRadius, resize, duration;
        float distance, zoomDistance;
        Quaternion inspection, intended;
        WorldSettings displayed;
        Vector3 feedback, goal;
        Material stars;
        public bool CanBlend => morph >= 1;
        public bool DraftSettled => draft != null && draft.map && draftFormation >= 1 && morph >= 1 && resize >= 1;
        int slot;
        float panelWidth, startYaw, startAngle;
        public float Flight, Formation = 1;
        public RenderTexture View => target;
        public bool Docked => occupants;
        readonly Transform system, star;
        readonly Camera camera;
        readonly RenderTexture target;
        readonly Text details;
        readonly Material tracks;
        readonly Mesh sphere;
        // A long editor or texture upload frame must not skip the approach or the impact.
        public static float Step => Mathf.Min(Time.unscaledDeltaTime,1f/30);
        float clock;
        float zoomGoal = 1, zoom = 1;
        Vector2 anchor, anchorGoal;
        Body building, lastBuilt;
        Task<WorldPlan> plan, lastPlan;
        Task<(Color32[] pixels, int ocean)> sampling;
        static readonly Vector3 Origin = new Vector3(0,-4000,0);
        static Vector3 Orbit(float a, float distance) => new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*distance;

        // Other saves contribute only their display identity, size and a small
        // channel map. Never send their seeds, names or gameplay records.
        const int PreviewWidth = 32;
        static readonly Dictionary<string,string> previews = new Dictionary<string,string>();
        static string Preview(Color32[] pixels)
        {
            var bytes = new byte[PreviewWidth*PreviewWidth*2];
            int step = Width/PreviewWidth;
            for (int i=0;i<bytes.Length/4;i++)
            {
                var p = pixels[(i/PreviewWidth*step+step/2)*Width+i%PreviewWidth*step+step/2];
                bytes[4*i] = p.r;
                bytes[4*i+1] = p.g;
                bytes[4*i+2] = p.b;
                bytes[4*i+3] = p.a;
            }
            return Convert.ToBase64String(bytes);
        }
        [Serializable] internal sealed class SkyData
        {
            public int occupied;
            public double epoch, start;
            public float[] offsets, lunarOffsets;
            public int[] identities, sizes;
            public string[] maps;

            public bool Valid()
            {
                int n = identities?.Length ?? 0;
                if (n<1 || n>SolarMenuPage.Limit || occupied<0 || occupied>=n ||
                    sizes?.Length!=n || maps?.Length!=n || double.IsInfinity(epoch) || double.IsNaN(epoch)
                    || double.IsInfinity(start) || double.IsNaN(start)) return false;
                if (lunarOffsets != null && lunarOffsets.Length != 0 && lunarOffsets.Length != n) return false;
                if (lunarOffsets != null) foreach (float angle in lunarOffsets)
                    if (float.IsNaN(angle) || float.IsInfinity(angle)) return false;
                if (offsets != null && offsets.Length != 0 && offsets.Length != n) return false;
                if (offsets != null) foreach (float angle in offsets)
                    if (float.IsNaN(angle) || float.IsInfinity(angle)) return false;
                foreach (var map in maps)
                {
                    if (string.IsNullOrEmpty(map)) continue;
                    try { if (map.Length>2800 || Convert.FromBase64String(map).Length!=PreviewWidth*PreviewWidth*2) return false; }
                    catch (FormatException) { return false; }
                }
                return true;
            }
        }

        internal static List<SaveData> Catalogue()
        {
            var saves = SaveSystem.ListSaves();
            saves.RemoveAll(s => s.remote);
            foreach (var s in saves) menuTime = Math.Max(menuTime,s.solarTime);
            saves.Sort((a,b) => a.createdTicks != b.createdTicks ? a.createdTicks.CompareTo(b.createdTicks)
                : string.CompareOrdinal(a.id,b.id));
            return saves;
        }

        internal static SkyData Single(SaveData save) => new SkyData
        {
            identities = new[] { SaveSystem.SeedToInt(save.id) },
            lunarOffsets = new[] { save.lunarRotation }, offsets = new[] { save.solarRotation }, sizes = new[] { save.world.sizeKm2 }, maps = new string[1], epoch = save.solarTime,
            start = save.daysSurvived + (save.hasWorldClock ? save.dayProgress : Gameplay.WorldClock.Afternoon + save.dayProgress)
        };

        static double menuTime;
        internal static void Capture(SaveData save)
        {
            if (save.sky != null) return; // retries and late joins share the initial epoch
            var list = Catalogue();
            int index = list.FindIndex(s => s.id == save.id);
            if (index < 0) { list.Add(save); index = list.Count-1; }
            int first = index / SolarMenuPage.Limit * SolarMenuPage.Limit;
            int count = Math.Min(SolarMenuPage.Limit,list.Count-first);
            var clock = new Gameplay.WorldClock();
            clock.Begin(save);
            var data = new SkyData {
                occupied = index-first, epoch = Math.Max(menuTime,save.solarTime), start = clock.Day+clock.Phase,
                lunarOffsets = new float[count], offsets = new float[count], identities = new int[count], sizes = new int[count], maps = new string[count]
            };
            for (int i=0;i<count;i++)
            {
                var s = list[first+i];
                data.identities[i] = SaveSystem.SeedToInt(s.id);
                data.lunarOffsets[i] = i == data.occupied ? save.lunarRotation : s.lunarRotation;
                data.offsets[i] = i == data.occupied ? save.solarRotation : s.solarRotation;
                data.sizes[i] = s.world?.sizeKm2 ?? 0;
                if (i != data.occupied) previews.TryGetValue(s.id,out data.maps[i]);
            }
            save.sky = data;
        }

        // Solar units. Slot zero sets the reference diameter. Every outer
        // orbit clears the full radial excursion of both satellite systems.
        const float SunRadius = 6, DaySeconds = 1440;
        static float Envelope(Body b) => b.moonDistance + 1.1f*b.moonRadius;
        static float Wrapped(double angle) => (float)(angle % (2*Math.PI));
        static void Pose(Body b, double seconds)
        {
            float longitude = Wrapped(b.phase+seconds*b.speed);
            b.planet.localPosition = Quaternion.AngleAxis(b.inclination,Vector3.right)
                * Orbit(longitude,b.orbit);
            b.planet.localRotation = Quaternion.Euler(0,b.offset+(float)(seconds*b.spin%360),0);
            b.moon.localPosition = b.planet.localPosition + Quaternion.AngleAxis(12+b.inclination,Vector3.right)
                * Orbit(Wrapped(b.moonPhase+seconds*b.moonRate),b.moonDistance);
            b.moon.localRotation = Quaternion.Euler(0,b.lunarOffset+(float)(seconds*b.moonRate*Mathf.Rad2Deg*.37%360),0);
        }

        readonly Body occupied;
        readonly SkyData sky;
        readonly Mesh quad;
        public SolarOrbits(SkyData data)
        {
            sky = data;
            system = new GameObject("Solar system").transform;
            system.position = Origin;
            camera = Child("Celestial background").AddComponent<Camera>();
            camera.cullingMask = 1 << Layer;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.nearClipPlane = .005f;
            camera.farClipPlane = 2000;
            camera.useOcclusionCulling = false;
            target = new RenderTexture(16,16,24,SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf) ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32);
            camera.allowHDR = true;
            camera.targetTexture = target;
            var field = Starfield(camera,Layer);
            field.SetFloat("_SolarPerspective",1);
            materials.Add(field);
            sphere = Sphere();
            quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            star = BodyMesh("Sun",1,0,out _);
            for (int i=0;i<data.identities.Length;i++)
            {
                Add(new SaveData { worldName="Planet", world=new WorldSettings { sizeKm2=data.sizes[i] } },
                    null,data.identities[i]);
                var b = planets[i];
                if (data.lunarOffsets?.Length == data.identities.Length) b.lunarOffset = data.lunarOffsets[i];
                if (data.offsets?.Length == data.identities.Length) b.offset = data.offsets[i];
                if (!string.IsNullOrEmpty(data.maps[i]))
                {
                    b.map = new Texture2D(PreviewWidth,PreviewWidth/2,TextureFormat.RGBA32,true,true)
                        { wrapModeV=TextureWrapMode.Clamp };
                    b.map.SetPixelData(Convert.FromBase64String(data.maps[i]),0);
                    b.map.Apply(true,true);
                    b.surface.mainTexture = b.map;
                    b.surface.SetFloat("_Mapped",1);
                }
            }
            occupied = planets[data.occupied];
            occupied.pending = false;
            occupied.planet.gameObject.SetActive(false);
        }

        // Planet XY maps to solar XZ. Positive Unity yaw moves surface
        // longitude west, so increasing the yaw delays local noon.
        internal static double LocalPhase(Vector3 radial, Quaternion spin, Vector3 centre)
        {
            var sun = Quaternion.Inverse(spin)*(-centre);
            double phase = .25 + (Math.Atan2(radial.z,radial.x)-Math.Atan2(sun.z,sun.x))/(2*Math.PI);
            return phase-Math.Floor(phase);
        }

        internal Vector3 Home => occupied.planet.localPosition;
        internal Vector3 Moon => occupied.moon.localPosition;
        internal float HomeRadius => occupied.radius;
        internal float MoonRadius => occupied.moonRadius;
        internal Quaternion Spin => occupied.planet.localRotation;
        internal Quaternion MoonSpin => occupied.moon.localRotation;
        internal int MoonSeed => sky.identities[sky.occupied];
        internal Vector3 SkyOrigin => Origin;

        // OriginShift translates scene roots, including the isolated sky.
        // Restore its frame before reading world-space occluders or drawing.
        internal void RestoreOrigin() => system.position = Origin;
        internal int SkyLayer => Layer;
        internal static Vector3 Swap(Vector3 p) => new Vector3(p.x,p.z,p.y);
        internal Quaternion Basis(Vector3 up, Vector3 north) =>
            Spin * Quaternion.LookRotation(Swap(north), Swap(up));

        internal void Advance(Gameplay.WorldClock time)
        {
            RestoreOrigin();
            double turns = time.Day + time.Phase - sky.start;
            double t = sky.epoch + turns*DaySeconds;
            occupied.offset = time.Rotation;
            occupied.lunarOffset = time.LunarRotation;
            if (SaveSystem.Current != null && !SaveSystem.Current.remote)
            {
                SaveSystem.Current.solarTime = menuTime = t;
                SaveSystem.Current.lunarRotation = occupied.lunarOffset;
                SaveSystem.Current.solarRotation = occupied.offset;
            }
            foreach (var b in planets)
            {
                Pose(b,t);
                b.atmosphere.SetVector("_SunDirection",-b.planet.localPosition.normalized);
                b.atmosphere.SetFloat("_Formation",1);
                Vector4 moon = b.moon.position, planet = b.planet.position;
                moon.w = b.moonRadius;
                planet.w = b.radius;
                b.surface.SetVector("_Occluder",moon);
                b.rock.SetVector("_Occluder",planet);
            }
            occupied.moon.gameObject.SetActive(false); // LunarTerrain draws the home satellite.
            star.localRotation = Quaternion.Euler(0,(float)(t*2%360),0);
        }

        public Vector3 Observe(Camera eye, Vector3 observer, Quaternion rotation, float space)
        {
            camera.transform.localPosition = observer;
            camera.transform.localRotation = rotation*eye.transform.rotation;
            camera.depth = eye.depth-1;
            camera.fieldOfView = eye.fieldOfView;
            camera.aspect = eye.aspect;
            int w = Mathf.Max(1,eye.pixelWidth), h = Mathf.Max(1,eye.pixelHeight);
            if (target.width!=w || target.height!=h)
            {
                camera.targetTexture = null;
                target.Release();
                target.width = w; target.height = h;
                camera.targetTexture = target;
            }
            star.localScale = Vector3.one * SunRadius;
            foreach (var b in planets) if (b != occupied) Project(b.moon,b.rock,b.moonRadius,camera.transform.position,space);
            Shader.SetGlobalTexture("_SolarView",target);
            return Quaternion.Inverse(rotation)*(-observer).normalized;
        }

        // Analytic discs use the mesh shader's own surface functions. At the
        // handoff both project the same sphere, with only one draw per body.
        void Project(Transform body, Material mat, float radius, Vector3 observer, float space)
        {
            bool disc = space < .35f;
            var filter = body.GetComponent<MeshFilter>();
            filter.sharedMesh = disc ? quad : sphere;
            body.localScale = Vector3.one * radius;
            mat.SetFloat("_Disc",disc ? radius : 0);
            mat.SetFloat("_Coverage",radius/Mathf.Max(.001f,Vector3.Distance(body.position,observer)
                *Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f)));
        }

        public SolarOrbits(RectTransform parent)
        {
            home = parent;
            clock = (float)menuTime;
            composite = new Material(Resources.Load<Shader>("OrbitalArrival"));
            materials.Add(composite);
            frame = UIFactory.Stretch(parent, "Solar camera");
            image = frame.gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            target = new RenderTexture(Mathf.Max(1,Screen.width),Mathf.Max(1,Screen.height),24,RenderTextureFormat.ARGBHalf) { antiAliasing = 2 };
            image.texture = target;
            system = new GameObject("Solar system").transform;
            system.position = Origin;
            camera = Child("Locked view").AddComponent<Camera>();
            camera.allowHDR = true;
            camera.gameObject.AddComponent<Primal.SolarOptics>();
            camera.transform.rotation = Quaternion.Euler(32,0,0);
            camera.orthographic = true;
            camera.backgroundColor = Color.black;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.cullingMask = 1 << Layer;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 1000;
            camera.targetTexture = target;
            camera.depth = 20;
            stars = Starfield(camera, Layer);
            materials.Add(stars);
            tracks = new Material(Shader.Find("Sprites/Default"));
            materials.Add(tracks);
            sphere = Sphere();
            star = BodyMesh("Sun",1,0,out _);
            star.localScale = Vector3.one * SunRadius;
            details = UIFactory.Label(frame,"",Theme.Sans,18,Theme.Text,TextAnchor.MiddleLeft,1);
            details.supportRichText = false;
            details.raycastTarget = false;
            details.rectTransform.anchorMin = details.rectTransform.anchorMax = Vector2.one*.5f;
            details.rectTransform.pivot = Vector2.one*.5f;
            details.rectTransform.sizeDelta = new Vector2(360,116);
        }

        internal static Material Starfield(Camera view, int layer)
        {
            var sky = new GameObject("Distant stars") { layer = layer };
            sky.transform.SetParent(view.transform,false);
            sky.transform.localPosition = Vector3.forward * 2;
            sky.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var material = new Material(Resources.Load<Shader>("DistantStars"));
            var renderer = sky.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.sharedMaterial = material;
            return material;
        }

        GameObject Child(string name)
        {
            var go = new GameObject(name) { layer = Layer };
            go.transform.SetParent(system,false);
            return go;
        }

        static Mesh Sphere()
        {
            const int n = 128, m = n/2;
            var vertices = new Vector3[(n+1)*(m+1)];
            var triangles = new int[6*n*m];
            int k = 0;
            for (int y=0; y<=m; y++)
            {
                float lat = Mathf.PI*(y/(float)m-.5f);
                for (int x=0; x<=n; x++)
                {
                    int i = y*(n+1)+x;
                    vertices[i] = Orbit(x*Mathf.PI*2/n,Mathf.Cos(lat)) + Vector3.up*Mathf.Sin(lat);
                    if (x==n || y==m) continue;
                    triangles[k++] = i; triangles[k++] = i+n+1; triangles[k++] = i+1;
                    triangles[k++] = i+1; triangles[k++] = i+n+1; triangles[k++] = i+n+2;
                }
            }
            return new Mesh { name="Menu sphere", vertices=vertices, normals=vertices, triangles=triangles };
        }

        Transform BodyMesh(string name, int kind, float seed, out Material mat)
        {
            var go = Child(name);
            go.AddComponent<MeshFilter>().sharedMesh = sphere;
            mat = new Material(shader);
            materials.Add(mat);
            mat.SetFloat("_Kind",kind);
            mat.SetFloat("_Seed",seed);
            mat.SetVector("_Sun",Origin);
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go.transform;
        }

        public void Add(SaveData save, Action choose, int? identity = null)
        {
            var random = new System.Random(identity ?? SaveSystem.SeedToInt(save.id));
            float Next() => (float)random.NextDouble();
            int slot = planets.Count;
            var b = new Body
            {
                save = save, choose = choose, phase = Next()*Mathf.PI*2,
                lunarOffset = save.lunarRotation, offset = save.solarRotation, inclination = slot*.55f, moonPhase = Next()*Mathf.PI*2,
                radius = .82f + Mathf.Sqrt(Mathf.Max(0,save.world?.sizeKm2 ?? 0))*.041f,
                moonRadius = .18f + Next()*.14f, moonRate = 2*Mathf.PI/(580+slot*61+Next()*35),
                pending = save.IsPlanet && save.Unplayable == null
            };
            SetOrbit(b,slot);
            b.planet = BodyMesh(save.worldName,0,Next()*60,out b.surface);
            b.planet.localScale = Vector3.one*b.radius;
            var air = Child("Upper atmosphere");
            air.transform.SetParent(b.planet,false);
            air.transform.localScale = Vector3.one*1.09f;
            air.AddComponent<MeshFilter>().sharedMesh = sphere;
            b.atmosphere = new Material(Resources.Load<Shader>("UpperAtmosphere"));
            materials.Add(b.atmosphere);
            var shell = air.AddComponent<MeshRenderer>();
            shell.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            shell.sharedMaterial = b.atmosphere;
            b.moon = BodyMesh("Satellite",2,Next()*60,out b.rock);
            b.moon.localScale = Vector3.one*b.moonRadius;
            if (sky != null) { planets.Add(b); return; }
            b.lunarMesh = Planet.LunarTerrain.Satellite(sphere,SaveSystem.SeedToInt(save.id));
            b.moon.GetComponent<MeshFilter>().sharedMesh = b.lunarMesh;
            b.rock.shader = Resources.Load<Shader>("LunarRock");
            b.path = Child("Stellar orbit").AddComponent<LineRenderer>();
            b.path.sharedMaterial = tracks;
            b.path.useWorldSpace = false;
            b.path.loop = true;
            b.path.positionCount = 256;
            SetPath(b);
            var page = home.GetComponent<SolarMenuPage>();
            b.berth = SoulStage.Berth(Child("Orbital berth").transform,page ? page.Resident(save) : null);
            planets.Add(b);
        }

        void SetOrbit(Body b, int index)
        {
            b.moonDistance = 3*b.radius + b.moonRadius;
            b.orbit = index == 0 ? 100*b.radius :
                planets[index-1].orbit + Envelope(planets[index-1]) + Envelope(b) + 2;
            b.speed = .00016f*Mathf.Pow(100/b.orbit,1.5f);
            b.spin = -360/DaySeconds - b.speed*Mathf.Rad2Deg;
        }

        static void SetPath(Body b)
        {
            for (int i=0; i<b.path.positionCount; i++)
                b.path.SetPosition(i,Quaternion.AngleAxis(b.inclination,Vector3.right)*Orbit(i*Mathf.PI/128,b.orbit));
        }

        public void BeginDraft(SaveData save)
        {
            Add(save,null);
            draft = planets[planets.Count-1];
            draft.pending = false;
            draft.planet.gameObject.SetActive(false);
            draft.surface.SetFloat("_Form",0);
            draftFormation = 0;
            morph = resize = 1;
            startRadius = targetRadius = draft.radius;
            displayed = null;
            feedback = goal = Vector3.zero;
            var vestige = Resources.Load<GameObject>("Vestige").GetComponent<Renderer>().sharedMaterial;
            duration = Mathf.Max(.05f,vestige.GetFloat("_ReshapeDuration"));
            draft.surface.SetTexture("_Cloud",vestige.GetTexture("_Cloud"));
            draft.surface.SetFloat("_Inspect",1);
            Pose(draft,menuTime);
            var view = Quaternion.AngleAxis(36,Vector3.up)*draft.planet.localPosition.normalized;
            inspection = intended = Quaternion.LookRotation(view + Vector3.down*.26f);
            distance = zoomDistance = 5.6f;
        }

        public void AdjustDraft(WorldSettings settings)
        {
            float radius = .82f + Mathf.Sqrt(settings.sizeKm2)*.041f;
            if (radius != targetRadius)
            {
                startRadius = draft.radius;
                targetRadius = radius;
                resize = 0;
            }
            if (displayed == null) return;
            goal = new Vector3(settings.sea-displayed.sea, settings.roughness-displayed.roughness,
                settings.temperatureOffset-displayed.temperatureOffset);
        }

        public void RotateDraft(Vector2 delta)
        {
            intended *= Quaternion.Euler(delta.y*.35f,-delta.x*.35f,0);
        }

        public void ShowDraft(WorldPlan world, Color32[][] maps, PreviewMode mode)
        {
            var settings = world.Settings;
            bool coast = displayed != null && displayed.sea != settings.sea;
            bool relief = displayed != null && displayed.roughness != settings.roughness;
            draft.surface.SetVector("_Changes",new Vector4(coast ? 1 : 0,relief ? 1 : 0,0,0));
            displayed = settings;
            morph = draft.map ? 0 : 1;
            draft.surface.SetVector("_StartFeedback",feedback);
            feedback = goal = Vector3.zero;
            if (draftPrevious) Object.Destroy(draftPrevious);
            draftPrevious = draft.map;
            draft.map = Upload(maps[0],true);
            draft.surface.mainTexture = draft.map;
            draft.surface.SetFloat("_Mapped",1);
            draft.surface.SetTexture("_Previous",draftPrevious);
            draft.surface.SetFloat("_Reshaping",draftPrevious ? 1 : 0);
            draft.ocean = (int)Math.Round(world.SeaShare*100);
            ShowDraftMode(maps,mode,true);
        }

        static Texture2D Upload(Color32[] pixels, bool linear)
        {
            var map = new Texture2D(Width,Height,TextureFormat.RGBA32,true,linear) { wrapModeV=TextureWrapMode.Clamp };
            map.SetPixels32(pixels);
            map.Apply(true,true);
            return map;
        }

        public void ShowDraftMode(Color32[][] maps, PreviewMode mode, bool reshape = false)
        {
            if (draftPreviousColours) Object.Destroy(draftPreviousColours);
            draftPreviousColours = reshape ? draftColours : null;
            if (!reshape && draftColours) Object.Destroy(draftColours);
            draftColours = mode == PreviewMode.Natural ? null : Upload(maps[(int)mode],false);
            draft.surface.SetTexture("_Survey",draftColours);
            draft.surface.SetFloat("_Surveying",draftColours ? 1 : 0);
            draft.surface.SetTexture("_PreviousSurvey",draftPreviousColours);
            draft.surface.SetFloat("_SurveyReshaping",draftPreviousColours && draftColours ? 1 : 0);
        }

        public void EndDraft(bool keep, WorldPlan world = null, Color32[] pixels = null, Action choose = null)
        {
            if (draft == null) return;
            camera.orthographic = true;
            camera.ResetProjectionMatrix();
            stars.SetFloat("_SolarPerspective",0);
            stars.SetFloat("_Offset",0);
            if (draftPrevious) Object.Destroy(draftPrevious);
            if (draftColours) Object.Destroy(draftColours);
            if (draftPreviousColours) Object.Destroy(draftPreviousColours);
            draftPrevious = draftColours = draftPreviousColours = null;
            if (keep)
            {
                draft.choose = choose;
                SetPath(draft);
                draft.surface.SetFloat("_Inspect",0);
                draft.surface.SetVector("_Feedback",Vector4.zero);
                draft.surface.SetFloat("_Reshaping",0);
                draft.surface.SetFloat("_Surveying",0);
                draft.planet.name = draft.save.worldName;
                previews[draft.save.id] = Preview(pixels);
                lastBuilt = draft;
                lastPlan = Task.FromResult(world);
            }
            else
            {
                planets.RemoveAt(planets.Count-1);
                Object.Destroy(draft.planet.gameObject);
                Object.Destroy(draft.lunarMesh);
                Object.Destroy(draft.moon.gameObject);
                Object.Destroy(draft.berth.gameObject);
                Object.Destroy(draft.path.gameObject);
                if (draft.map) Object.Destroy(draft.map);
                foreach (var mat in new[] { draft.surface,draft.rock,draft.atmosphere })
                {
                    materials.Remove(mat);
                    Object.Destroy(mat);
                }
            }
            draft = null;
        }

        internal static Color32[][] SampleDraft(WorldPlan world)
        {
            var maps = new[] { new Color32[Width*Height], new Color32[Width*Height],
                new Color32[Width*Height], new Color32[Width*Height] };
            Sample(world,Width,maps);
            return maps;
        }

        // Store physical channels, not map colours. The shader lights the rotating sphere.
        static (Color32[],int) Sample(WorldPlan world, int width=Width, Color32[][] maps=null)
        {
            int rows = width/2;
            var pixels = maps == null ? new Color32[width*rows] : maps[0];
            for (int y=0; y<rows; y++)
            {
                double lat = Math.PI*((y+.5)/rows-.5);
                for (int x=0; x<width; x++)
                {
                    double lon = 2*Math.PI*((x+.5)/width-.5);
                    var p = world.Surface.Locate(Math.Cos(lon)*Math.Cos(lat),Math.Sin(lon)*Math.Cos(lat),Math.Sin(lat));
                    int i = world.Index(p.x,p.z);
                    int height = (int)Math.Round(128+world.Metres(i)*.44);
                    pixels[y*width+x] = new Color32((byte)Math.Min(255,Math.Max(0,height)),
                        world.temperature[i],world.moisture[i],world.ice?[i] ?? 0);
                    if (maps != null)
                        for (int mode=1; mode<maps.Length; mode++)
                            maps[mode][y*width+x] = PlanPainter.Colour(world,i,(PreviewMode)mode);
                }
            }
            return (pixels,(int)Math.Round(world.SeaShare*100));
        }

        static Task<WorldPlan> Generate(Body b)
        {
            int seed = SaveSystem.SeedToInt(b.save.seed);
            var settings = b.save.world.Copy();
            return Task.Run(() => WorldGenerator.Build(seed,settings));
        }

        // Keep the original camera, live lighting, material and rotation throughout the lobby.
        public void Approach(int index, float panel)
        {
            slot = index;
            panelWidth = panel;
            landing = planets[slot];
            startAngle = landing.phase + clock*landing.speed;
            startYaw = Mathf.DeltaAngle(0,145-startAngle*Mathf.Rad2Deg);
            Flight = 0;
            if (!landing.save.IsPlanet || landing.detail) return;
            if (landing.pending && building != landing) StartBuild(landing);
            var source = building == landing ? plan : lastBuilt == landing ? lastPlan : Generate(landing);
            fine = source.ContinueWith(t => Sample(t.GetAwaiter().GetResult(),1536),TaskScheduler.Default);
        }

        public void Connect(RectTransform canvas, Camera stage)
        {
            frame.SetParent(canvas,false);
            UIFactory.StretchLabel(frame);
            var back = canvas.Find("Backdrop");
            frame.SetSiblingIndex(back ? back.GetSiblingIndex()+1 : 0);
            details.enabled = false;
            occupants = new RenderTexture(target.width,target.height,24) { name="Orbital occupants" };
            occupants.Create();
            stage.targetTexture = occupants;
            composite.SetTexture("_Stage",occupants);
            var resonance = Resources.Load<GameObject>("Vestige").GetComponent<Renderer>().sharedMaterial;
            composite.SetTexture("_Cloud",resonance.GetTexture("_Cloud"));
            foreach (var key in new[] { "_Density", "_Transparency", "_Drift", "_Frequency", "_Amplitude", "_Distortion" })
                composite.SetFloat(key,resonance.GetFloat(key));
            // Let the stage cameras render before sampling their new targets.
            image.material = null;
        }

        public SoulStage Berth => landing.berth;

        // The character camera renders in a separate coordinate frame. Match the
        // apparent directions of both sources without moving either camera.
        public void LightDirections(Camera stage, out Vector3 sun, out Vector3 planet)
        {
            var rotation = stage.transform.rotation * Quaternion.Inverse(camera.transform.rotation);
            var observer = Berth.transform.localPosition;
            sun = rotation * (star.localPosition-observer).normalized;
            planet = rotation * (landing.planet.localPosition-observer).normalized;
        }
        public void Track()
        {
            Draw(slot,Flight,Formation,panelWidth,true,false);
            // At this distance the occupants are still subpixel. Keep the original
            // feed through the extreme near/far range at both ends of the trip.
            image.material = Flight > .22f ? composite : null;
        }

        // Bridge the solar camera's orthographic units to the character camera's metres.
        // Follow the orbit's actual projection while moving out to subpixel distance.
        public void PlaceCamera(Camera stage,Vector3 dock)
        {
            float away = 1-Flight;
            float retreat = 8*(Mathf.Pow(2048,away)-1);
            var projected = camera.WorldToViewportPoint(Berth.transform.position);
            float span = 2*retreat*Mathf.Tan(stage.fieldOfView*.5f*Mathf.Deg2Rad);
            var tr = stage.transform;
            tr.localPosition = dock - tr.forward*retreat
                - span*(tr.right*((projected.x-.5f)*camera.aspect) + tr.up*(projected.y-.5f));
        }

        public void OrbitFrame(Vector3 center, Color tint, float strike)
        {
            composite.SetVector("_Strike",new Vector4(center.x,center.y,strike,camera.aspect));
            composite.SetColor("_Resonance",tint);
        }

        public void Disconnect(Camera stage)
        {
            stage.targetTexture = null;
            image.material = null;
            frame.SetParent(home,false);
            frame.SetAsFirstSibling();
            UIFactory.StretchLabel(frame);
            composite.SetTexture("_Stage",null);
            occupants.Release();
            Object.Destroy(occupants);
            occupants = null;
            landing = null;
            fine = null;
        }

        void Refine()
        {
            if (fine == null || !fine.IsCompleted) return;
            var task = fine;
            fine = null;
            if (task.IsFaulted) { Debug.LogWarning(task.Exception.GetBaseException()); return; }
            landing.detail = new Texture2D(1536,768,TextureFormat.RGBA32,true,true) { wrapModeV=TextureWrapMode.Clamp };
            landing.detail.SetPixels32(task.Result.pixels);
            landing.detail.Apply(true,true);
            landing.surface.SetTexture("_Fine",landing.detail);
        }

        void StartBuild(Body b)
        {
            building = b;
            plan = Generate(b);
            sampling = plan.ContinueWith(t => Sample(t.GetAwaiter().GetResult()),TaskScheduler.Default);
        }

        void Prepare(int focus, bool flying)
        {
            if (building != null)
            {
                if (!sampling.IsCompleted) return;
                building.pending = false;
                if (sampling.IsFaulted) Debug.LogWarning(sampling.Exception.GetBaseException());
                else
                {
                    lastBuilt = building;
                    lastPlan = plan;
                    building.ocean = sampling.Result.ocean;
                    var map = new Texture2D(Width,Height,TextureFormat.RGBA32,true,true) { wrapModeV=TextureWrapMode.Clamp };
                    map.SetPixels32(sampling.Result.pixels);
                    map.Apply(true,true);
                    previews[building.save.id] = Preview(sampling.Result.pixels);
                    building.map = map;
                    building.surface.mainTexture = map;
                }
                building = null;
                sampling = null;
                plan = null;
            }
            if (flying) return;
            var next = focus >= 0 && planets[focus].pending ? planets[focus] : planets.Find(b => b.pending);
            if (next != null) StartBuild(next);
        }

        // Keep the berth and view on the same inclined path, independent of surface spin.
        // Bounded excursions keep the illuminated horizon in frame during long stays.
        Vector2 StationAngles(float yaw)
        {
            float phase = clock*.021f;
            return new Vector2(20+5*Mathf.Sin(phase),yaw+19*Mathf.Sin(phase*.83f));
        }

        void Frame(int focus, float flight, float panel, bool flying)
        {
            int w = Mathf.Max(1,Screen.width), h = Mathf.Max(1,Screen.height);
            if (target.width != w || target.height != h)
            {
                camera.targetTexture = null;
                target.Release(); target.width = w; target.height = h; target.Create();
                camera.targetTexture = target;
                if (occupants)
                {
                    occupants.Release();
                    occupants.width=w; occupants.height=h;
                    occupants.Create();
                }
            }
            float aspect = camera.aspect = w/(float)h;
            float extent = planets.Count == 0 ? 9 : planets[planets.Count-1].orbit+6;
            float half = extent * Mathf.Max(.61f,1.025f/(aspect*(1-panel)));
            float wheel = Input.mouseScrollDelta.y;
            if (!flying && wheel != 0)
            {
                zoomGoal = Mathf.Clamp(zoomGoal*Mathf.Exp(wheel*.15f),.75f,24);
                if (wheel > 0)
                {
                    Vector3 point = camera.ScreenToWorldPoint(new Vector3(Input.mousePosition.x,Input.mousePosition.y,140))-Origin;
                    anchorGoal = new Vector2(point.x,Vector3.Dot(point,camera.transform.up));
                }
                if (zoomGoal <= 1) anchorGoal = Vector2.zero;
            }
            float ease = 1-Mathf.Exp(-Step*9);
            zoom = Mathf.Lerp(zoom,zoomGoal,ease);
            anchor = Vector2.Lerp(anchor,anchorGoal,ease);
            float size = half/zoom;
            Vector2 center = anchor*Mathf.Clamp01(1-1/zoom) - Vector2.right*(panel*aspect*size);
            var tr = camera.transform;
            var overview = Quaternion.Euler(32,0,0);
            tr.rotation = overview;
            if (flight > 0)
            {
                Body b = planets[focus];
                float radius = Mathf.Min(.46f*aspect,1.1f);
                float final = b.radius/(2*radius);
                float original = size;
                size *= Mathf.Pow(final/size,flight);
                Vector3 p = b.planet.localPosition;
                // Frame the sunlit limb from a shallow tangent. Project the moving target
                // after rotation so orientation and framing follow the same reversible curve.
                Vector2 initial = new Vector2(p.x,Vector3.Dot(p,tr.up));
                float angle = b.phase + clock*b.speed;
                float yaw = startYaw-(angle-startAngle)*Mathf.Rad2Deg;
                var station = StationAngles(yaw);
                tr.rotation = Quaternion.Euler(Mathf.Lerp(32,station.x,flight),station.y*flight,0);
                Vector2 destination = new Vector2(Vector3.Dot(p,tr.right),Vector3.Dot(p,tr.up));
                center = destination + (center-initial)*((1-flight)*size/original) - new Vector2(radius,.41f-radius)*(2*size*flight);
            }
            camera.orthographicSize = size;
            tr.position = Origin + tr.right*center.x + tr.up*center.y - tr.forward*400;
        }

        void FrameDraft(float panel)
        {
            var tr = camera.transform;
            float ease = 1-Mathf.Exp(-Step*14);
            inspection = Quaternion.Slerp(inspection,intended,ease);
            if (Input.mousePosition.x > panel*Screen.width)
                zoomDistance = Mathf.Clamp(zoomDistance*Mathf.Exp(-Input.mouseScrollDelta.y*.14f),2,15);
            distance = Mathf.Lerp(distance,zoomDistance,ease);
            // Keep the near plane outside the highest displaced vertex.
            float range = Mathf.Max(distance,1.35f*draft.radius);
            tr.SetPositionAndRotation(draft.planet.position-inspection*Vector3.forward*range,inspection);
            camera.orthographic = false;
            camera.fieldOfView = 44;
            var projection = Matrix4x4.Perspective(44,camera.aspect,camera.nearClipPlane,camera.farClipPlane);
            projection.m02 = -panel;
            camera.projectionMatrix = projection;
            stars.SetFloat("_SolarPerspective",1);
            stars.SetFloat("_Offset",panel);
            camera.orthographicSize = range/projection.m11;
        }

        void AdvanceDraft()
        {
            if (draft.map) draftFormation = Mathf.MoveTowards(draftFormation,1,Step*.9f);
            morph = Mathf.MoveTowards(morph,1,Step/.55f);
            feedback = Vector3.Lerp(feedback,goal,1-Mathf.Exp(-Step*12));
            draft.surface.SetVector("_Feedback",feedback);
            draft.surface.SetFloat("_Blend",Mathf.SmoothStep(0,1,morph));
            resize = Mathf.MoveTowards(resize,1,Step/duration);
            float travel = Mathf.SmoothStep(0,1,resize);
            draft.surface.SetFloat("_Travel",travel);
            draft.surface.SetFloat("_Energy",Mathf.Clamp01(Mathf.Abs(targetRadius-startRadius)*6));
            draft.radius = Mathf.Lerp(startRadius,targetRadius,travel);
            SetOrbit(draft,planets.Count-1);
        }

        int Hit(float panel)
        {
            Vector2 mouse = Input.mousePosition;
            if (mouse.x < panel*Screen.width || mouse.x > Screen.width || mouse.y < 0 || mouse.y > Screen.height) return -1;
            float nearest = float.MaxValue;
            int hit = -1;
            for (int i=0; i<planets.Count; i++)
            {
                var b = planets[i];
                Vector3 p = camera.WorldToScreenPoint(b.planet.position);
                float radius = b.radius*Screen.height/(2*camera.orthographicSize);
                if (p.z < nearest && Vector2.Distance(mouse,p) <= Mathf.Max(11,radius))
                { hit = i; nearest = p.z; }
            }
            return hit;
        }

        void Describe(Body b)
        {
            var s = b.save.world;
            string climate = s == null || !s.Round ? "Legacy world" :
                !s.Hybrid ? "Looping planet" : s.temperatureOffset < -7 ? "Cold" : s.temperatureOffset > 6 ? "Hot" : "Temperate";
            string ocean = b.ocean >= 0 ? "    " + b.ocean + "% ocean" : "";
            string area = s != null && s.sizeKm2 > 0 ? s.sizeKm2 + " km²    " : "";
            details.text = b.save.worldName.ToUpperInvariant()+"\n"+area+climate+ocean+"\nDay "+(b.save.daysSurvived+1)+"    Seed "+b.save.seed;
            Vector3 p = camera.WorldToViewportPoint(b.planet.position);
            var size = frame.rect.size;
            float r = b.radius*size.y/(2*camera.orthographicSize);
            float x = (p.x-.5f)*size.x;
            float y = (p.y-.5f)*size.y;
            details.rectTransform.anchoredPosition = new Vector2(
                Mathf.Clamp(x,-size.x*.5f+190,size.x*.5f-190),
                y > size.y*.5f-r-140 ? y-r-78 : y+r+78);
        }

        public void Draw(int focus, float flight, float formation, float panel, bool flying, bool interactive)
        {
            if (draft == null) Prepare(focus,flying);
            Refine();
            menuTime += Step;
            clock = (float)menuTime;
            float t = clock;
            if (draft != null) AdvanceDraft();
            star.localRotation = Quaternion.Euler(0,(float)(menuTime*2%360),0);
            foreach (var b in planets)
            {
                Pose(b,menuTime);
                var angles = StationAngles(145-(b.phase+t*b.speed)*Mathf.Rad2Deg);
                var radial = Quaternion.Euler(angles.x,angles.y,0);
                b.berth.transform.localPosition = b.planet.localPosition
                    + radial*new Vector3(-1.16f,.53f,-.32f)*b.radius;
            }
            if (draft == null) Frame(focus,flight,panel,flying);
            else
            {
                Frame(-1,0,panel,true);
                FrameDraft(panel);
            }
            int hit = interactive ? Hit(panel) : -1;
            details.enabled = hit >= 0;
            if (hit >= 0) Describe(planets[hit]);
            float recede = 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.38f,.78f,flight));
            star.localScale = Vector3.one*(SunRadius);
            star.gameObject.SetActive(recede > 0);
            var optics = camera.GetComponent<Primal.SolarOptics>();
            if (optics) optics.SetSun(camera.WorldToViewportPoint(star.position), recede, 1);
            for (int i=0; i<planets.Count; i++)
            {
                var b = planets[i];
                bool visible = i==focus || recede > 0;
                b.planet.gameObject.SetActive(visible && (b != draft || draft.map));
                float moonScale = i==focus ? 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.38f,.7f,flight)) : recede;
                b.moon.gameObject.SetActive(moonScale > 0);
                b.moon.localScale = Vector3.one*b.moonRadius;
                b.planet.localScale = Vector3.one*b.radius;
                b.path.enabled = draft == null;
                b.path.widthMultiplier = camera.orthographicSize*3/target.height;
                b.path.startColor = b.path.endColor = new Color(.65f,.72f,.8f,.19f*Mathf.Clamp01(1-flight*3));
                b.surface.SetFloat("_Form",b == draft ? draftFormation : i==focus ? formation : 1);
                b.atmosphere.SetVector("_SunDirection",-b.planet.localPosition.normalized);
                b.atmosphere.SetFloat("_Formation",b == draft ? Mathf.SmoothStep(0,1,draftFormation) : i==focus ? Mathf.SmoothStep(0,1,Mathf.InverseLerp(.55f,1,formation)) : 1);
                // Orthographic distance is expressed by the fraction of the view occupied.
                b.surface.SetFloat("_Coverage",b.radius/camera.orthographicSize);
                b.rock.SetVector("_LightDir",-b.moon.localPosition.normalized);
                var towardPlanet = b.planet.localPosition-b.moon.localPosition;
                float separation = Vector3.Cross(towardPlanet,b.moon.localPosition.normalized).magnitude;
                float eclipse = Vector3.Dot(towardPlanet,b.moon.localPosition) < 0 && (b != draft || draft.map)
                    ? Mathf.InverseLerp(b.radius-b.moonRadius,b.radius+b.moonRadius,separation) : 1;
                b.rock.SetFloat("_Illumination",eclipse);
                if (b.detail) b.surface.SetFloat("_FineBlend",Mathf.MoveTowards(b.surface.GetFloat("_FineBlend"),1,Step*1.45f));
                if (b.map) b.surface.SetFloat("_Mapped",Mathf.MoveTowards(b.surface.GetFloat("_Mapped"),1,Step*2));
                Vector4 moon = b.moon.position;
                moon.w = b.moonRadius;
                b.surface.SetVector("_Occluder",moon);
            }
            if (hit >= 0 && Input.GetMouseButtonDown(0)) planets[hit].choose();
        }

        public void Dispose()
        {
            EndDraft(false);
            // Scene unload can destroy the camera root before its owner.
            if (camera)
            {
                camera.enabled = false;
                camera.targetTexture = null;
            }
            if (target) { target.Release(); Object.Destroy(target); }
            foreach (var body in planets) if (body.lunarMesh) Object.Destroy(body.lunarMesh);
            Object.Destroy(sphere);
            if (system) Object.Destroy(system.gameObject);
            if (frame) Object.Destroy(frame.gameObject);
            foreach (var mat in materials) Object.Destroy(mat);
            if (occupants) { occupants.Release(); Object.Destroy(occupants); }
            foreach (var b in planets)
            {
                if (b.map) Object.Destroy(b.map);
                if (b.detail) Object.Destroy(b.detail);
            }
        }
    }
}

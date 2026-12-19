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
    /// <summary>Menu-only display. Orbits and hit testing use the unscaled body radii.</summary>
    sealed class SolarOrbits : IDisposable
    {
        sealed class Body
        {
            public SaveData save;
            public Transform planet, moon;
            public SoulStage berth;
            public Material surface, rock, atmosphere;
            public LineRenderer path;
            public float phase, orbit, speed, spin, radius, moonRadius, moonDistance, hover;
            public Texture2D map, detail;
            public bool pending;
            public int ocean = -1;
            public Action choose;
        }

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
        Body landing;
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
        float clock = Time.unscaledTime;
        float zoomGoal = 1, zoom = 1;
        Vector2 anchor, anchorGoal;
        Body building, lastBuilt;
        Task<WorldPlan> plan, lastPlan;
        Task<(Color32[] pixels, int ocean)> sampling;
        static readonly Vector3 Origin = new Vector3(0,-4000,0);
        static Vector3 Orbit(float a, float distance) => new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*distance;

        public SolarOrbits(RectTransform parent)
        {
            home = parent;
            composite = new Material(Resources.Load<Shader>("OrbitalArrival"));
            materials.Add(composite);
            frame = UIFactory.Stretch(parent, "Solar camera");
            image = frame.gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            target = new RenderTexture(Mathf.Max(1,Screen.width),Mathf.Max(1,Screen.height),24) { antiAliasing = 2 };
            image.texture = target;
            system = new GameObject("Solar system").transform;
            system.position = Origin;
            camera = Child("Locked view").AddComponent<Camera>();
            camera.transform.rotation = Quaternion.Euler(32,0,0);
            camera.orthographic = true;
            camera.backgroundColor = Color.black;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.cullingMask = 1 << Layer;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 300;
            camera.targetTexture = target;
            camera.depth = 20;
            materials.Add(Starfield(camera, Layer));
            tracks = new Material(Shader.Find("Sprites/Default"));
            materials.Add(tracks);
            sphere = Sphere();
            star = BodyMesh("Sun",1,0,out _);
            star.localScale = Vector3.one * 3.7f;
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

        public void Add(SaveData save, Action choose)
        {
            var random = new System.Random(SaveSystem.SeedToInt(save.id));
            float Next() => (float)random.NextDouble();
            int slot = planets.Count;
            var b = new Body
            {
                save = save, choose = choose, phase = Next()*Mathf.PI*2,
                orbit = 9 + slot*5.2f, speed = .0032f/(1+slot*.29f), spin = .09f+Next()*.13f,
                radius = .82f + Mathf.Sqrt(Mathf.Max(0,save.world?.sizeKm2 ?? 0))*.041f,
                moonRadius = .18f + Next()*.14f, moonDistance = 1.98f + Next()*.34f,
                pending = save.IsPlanet && save.Unplayable == null
            };
            b.planet = BodyMesh(save.worldName,0,Next()*60,out b.surface);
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
            b.path = Child("Stellar orbit").AddComponent<LineRenderer>();
            b.path.sharedMaterial = tracks;
            b.path.useWorldSpace = false;
            b.path.loop = true;
            b.path.positionCount = 256;
            for (int i=0; i<256; i++) b.path.SetPosition(i,Orbit(i*Mathf.PI/128,b.orbit));
            var page = home.GetComponent<SolarMenuPage>();
            b.berth = SoulStage.Berth(Child("Orbital berth").transform,page ? page.Resident(save) : null);
            planets.Add(b);
        }

        // Store physical channels, not map colours. The shader lights the rotating sphere.
        static (Color32[],int) Sample(WorldPlan world, int width=Width)
        {
            int rows = width/2;
            var pixels = new Color32[width*rows];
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
            float extent = planets.Count == 0 ? 9 : planets[planets.Count-1].orbit+2.7f;
            float half = extent * Mathf.Max(.61f,1.025f/(aspect*(1-panel)));
            float wheel = Input.mouseScrollDelta.y;
            if (!flying && wheel != 0)
            {
                zoomGoal = Mathf.Clamp(zoomGoal*Mathf.Exp(wheel*.15f),.75f,4);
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
            tr.position = Origin + tr.right*center.x + tr.up*center.y - tr.forward*Mathf.Lerp(140,72,flight);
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
            Prepare(focus,flying);
            Refine();
            clock += Step;
            float t = clock;
            star.Rotate(Vector3.up,Step*2);
            foreach (var b in planets)
            {
                b.planet.localPosition = Orbit(b.phase+t*b.speed,b.orbit);
                b.planet.localRotation = Quaternion.Euler(0,t*b.spin,0);
                var angles = StationAngles(145-(b.phase+t*b.speed)*Mathf.Rad2Deg);
                var radial = Quaternion.Euler(angles.x,angles.y,0);
                b.berth.transform.localPosition = b.planet.localPosition
                    + radial*new Vector3(-1.16f,.53f,-.32f)*b.radius;
                b.moon.localPosition = b.planet.localPosition + Orbit(b.phase*3+t*.038f,b.moonDistance);
                b.moon.localRotation = Quaternion.Euler(0,t*1.2f,0);
            }
            Frame(focus,flight,panel,flying);
            int hit = interactive ? Hit(panel) : -1;
            details.enabled = hit >= 0;
            if (hit >= 0) Describe(planets[hit]);
            float recede = 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.38f,.78f,flight));
            star.localScale = Vector3.one*(3.7f*recede);
            star.gameObject.SetActive(recede > 0);
            for (int i=0; i<planets.Count; i++)
            {
                var b = planets[i];
                bool visible = i==focus || recede > 0;
                b.planet.gameObject.SetActive(visible);
                float moonScale = i==focus ? 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.38f,.7f,flight)) : recede;
                b.moon.gameObject.SetActive(moonScale > 0);
                b.moon.localScale = Vector3.one*(b.moonRadius*moonScale);
                b.hover = Mathf.Lerp(b.hover,i==hit ? 1 : 0,1-Mathf.Exp(-9*Step));
                b.planet.localScale = Vector3.one*(b.radius*(1+.115f*b.hover)*(i==focus ? 1 : recede));
                b.path.widthMultiplier = camera.orthographicSize*3/target.height;
                b.path.startColor = b.path.endColor = new Color(.65f,.72f,.8f,.19f*Mathf.Clamp01(1-flight*3));
                b.surface.SetFloat("_Form",i==focus ? formation : 1);
                b.atmosphere.SetVector("_SunDirection",-b.planet.localPosition.normalized);
                b.atmosphere.SetFloat("_Formation",i==focus ? Mathf.SmoothStep(0,1,Mathf.InverseLerp(.55f,1,formation)) : 1);
                // Orthographic distance is expressed by the fraction of the view occupied.
                b.surface.SetFloat("_Coverage",b.radius/camera.orthographicSize);
                b.rock.SetFloat("_Coverage",b.moonRadius/camera.orthographicSize);
                if (b.detail) b.surface.SetFloat("_FineBlend",Mathf.MoveTowards(b.surface.GetFloat("_FineBlend"),1,Step*1.45f));
                if (b.map) b.surface.SetFloat("_Mapped",Mathf.MoveTowards(b.surface.GetFloat("_Mapped"),1,Step*2));
                Vector4 moon = b.moon.position, planet = b.planet.position;
                moon.w = b.moonRadius*moonScale;
                planet.w = b.radius;
                b.surface.SetVector("_Occluder",moon);
                b.rock.SetVector("_Occluder",planet);
            }
            if (hit >= 0 && Input.GetMouseButtonDown(0)) planets[hit].choose();
        }

        public void Dispose()
        {
            camera.enabled = false;
            camera.targetTexture = null;
            target.Release();
            Object.Destroy(target);
            Object.Destroy(sphere);
            Object.Destroy(system.gameObject);
            Object.Destroy(frame.gameObject);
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

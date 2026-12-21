using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Primal
{
    /// <summary>
    /// The soul lobby's 3D scene, isolated from the menu camp on its own cameras and layers.
    /// Vestige uses a shared mesh and material with per-member shader overrides.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed partial class SoulStage : MonoBehaviour
    {
        public const int Layer = 30;
        static readonly Vector3 Origin = new Vector3(0, -1000, 0);
        static readonly Vector3[] Positions = {
            new Vector3(-.9f, 1.15f, 0), new Vector3(.8f, 2.35f, 1.1f),
            new Vector3(-2.35f, 2.05f, 1.7f), new Vector3(2.2f, 1.25f, 2.3f),
            new Vector3(-1.95f, -.15f, 2.7f)
        };
        static readonly Vector3[] Attitudes = {
            new Vector3(0, 0, -7), new Vector3(12, 24, 18), new Vector3(-14, -28, -22),
            new Vector3(18, 40, 25), new Vector3(-12, -42, 14)
        };

        sealed class Soul
        {
            public Transform root, chest;
            public Renderer effect;
            public Vector3 restOffset;
            public readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
            public Color tint;
            public Vector3 target;
            public float alpha, phase, vacancy, driftTime;
            public bool leaving;
            // body: none until a survivor is chosen, then it grows out of the soul; switching dissolves it back first
            public CharacterKind? wanted, shown;
            public string wantedId = "", shownId = ""; // which survivor: two of one gender still dissolve and re-form when switched
            public float manifest, reshape;
            public AnimationState idle;
            public Soul next;
            public Surface surface;
            public Transform pivot;
            public Material bodyMat, forming;
            public SkinnedMeshRenderer skin;
            public Mesh pose;
            public readonly List<Vector3> vertices = new List<Vector3>();
            public readonly Vector4[] slices = new Vector4[160];
            public readonly Vector2[] ranges = new Vector2[5];
            public int[] region;
            public float yaw;
            public int slot;
            public CharacterAppearance wantedLook, shownLook; // skin, hair and shape: re-applied live without re-forming the body
            public OriginalSurvivorLook look;
            // customization: eyes open, how far the hanging body has turned to bring its face to the camera, the way towards
            // the camera, and the player's own turn about the upright line
            public bool open;
            public float portrait, spin;
            public Vector3 viewer;
        }

        const float FaceYaw = 145f; // FaceYaw: world heading of the body, right of screen turned 55 deg towards the camera
        static readonly System.Collections.Generic.Dictionary<CharacterKind, AnimationClip> clips = new System.Collections.Generic.Dictionary<CharacterKind, AnimationClip>();
        Light sunlight, planetLight;

        readonly Dictionary<string, Soul> souls = new Dictionary<string, Soul>();
        MenuController menu;
        LobbyService lobby;
        Camera cam;
        Image backdrop;
        readonly System.Collections.Generic.List<GameObject> shade = new System.Collections.Generic.List<GameObject>();
        readonly System.Collections.Generic.List<Canvas> hidden = new System.Collections.Generic.List<Canvas>();
        GameObject vestige;
        static readonly int Party = Shader.PropertyToID("_Party");
        static readonly int Seconds = Shader.PropertyToID("_Seconds");
        static readonly Color32[] Palette = {
            new Color32(117,185,255,255), new Color32(255,193,107,255),
            new Color32(117,217,160,255), new Color32(186,149,255,255),
            new Color32(255,130,149,255)
        };
        bool dirty = true;
        sealed class Demo { public int color; public bool formed; }
        readonly List<Demo> demos = new List<Demo>();
        int localColor = Palette.Length; // The extra local swatch uses the material RGB.
        bool debugOpen, focused, previewVacancy;
        const string IntensityKey = "Vestige.Unoccupied.Intensity", SpeedKey = "Vestige.Unoccupied.Speed";
        float instability = .72f, instabilitySpeed = 1;
        public void FocusLocal(bool focus) { if (focused != focus) Recentre(); focused = focus; }
        static readonly string[] ColorNames = { "Blue", "Amber", "Green", "Violet", "Rose", "Custom" };

        public Camera Camera => cam;

        bool departing;
        AudioSource flightAudio;
        AudioClip rush, contact;
        float arrival;
        public bool Arriving => arrival > 0;
        const float Contact = .56f;
        const float FlightSeconds = 1f / 18f; // Also used by the OrbitalArrival wake.
        const float RushLead = .115f;
        SolarOrbits solar;
        public bool InOrbit => solar != null;
        public void Depart() { departing = true; arrival = 0; }

        internal static SoulStage Prepare(MenuController menu, SolarOrbits sky)
        {
            return OpenStage(menu,sky);
        }

        public void Arrive(SurvivorProfile profile, float duration)
        {
            var local = lobby.Local;
            if (local != null)
                lobby.SetSurvivor(profile?.id,profile?.character ?? local.character,profile?.appearance ?? local.appearance);
            arrival = duration;
            flightAudio = gameObject.AddComponent<AudioSource>();
            flightAudio.playOnAwake = false;
            flightAudio.spatialBlend = 0;
            rush = Resources.Load<AudioClip>("SoulRush");
            contact = Resources.Load<AudioClip>("SoulContact");
            var berth = solar.Berth;
            if (local != null && berth.souls.TryGetValue("resident",out var resident))
            {
                berth.souls.Clear();
                if ((profile?.id ?? "") == resident.wantedId)
                {
                    MoveResident(resident,transform,false);
                    souls[local.id] = resident;
                }
                else Release(resident);
            }
            dirty = true;
        }

        // Each planet keeps its suspended model and running idle clip between visits.
        // Subpixel residents need no draw calls in the system camera.
        internal static SoulStage Berth(Transform anchor, SurvivorProfile profile)
        {
            var berth = anchor.gameObject.AddComponent<SoulStage>();
            berth.enabled = false;
            berth.vestige = Resources.Load<GameObject>("Vestige");
            var s = berth.Create("resident",0);
            berth.souls.Add("resident",s);
            s.alpha = 1;
            if (profile != null)
            {
                s.wanted = profile.character;
                s.wantedId = profile.id;
                s.wantedLook = profile.appearance;
                s.manifest = .88f;
                s.vacancy = 1;
                berth.Manifest(s,0);
            }
            MoveResident(s,anchor,true);
            return berth;
        }

        static void MoveResident(Soul s,Transform parent,bool parked)
        {
            s.root.SetParent(parent,false);
            s.effect.forceRenderingOff = parked;
            if (s.pivot)
            {
                s.pivot.SetParent(parent,false);
                s.skin.forceRenderingOff = parked;
            }
        }

        public void Park()
        {
            if (lobby.LocalId != null && souls.TryGetValue(lobby.LocalId,out var s) && s.next == null)
            {
                var berth = solar.Berth;
                souls.Remove(lobby.LocalId);
                MoveResident(s,berth.transform,true);
                berth.souls["resident"] = s;
            }
            Exit();
        }

        public static SoulStage Enter(MenuController menu) => OpenStage(menu,null);

        static SoulStage OpenStage(MenuController menu,SolarOrbits sky)
        {
            var go = new GameObject("Soul Stage") { layer = Layer };
            go.transform.position = Origin;
            var stage = go.AddComponent<SoulStage>();
            stage.solar = sky;
            stage.Begin(menu);
            return stage;
        }

        void Begin(MenuController controller)
        {
            menu = controller; lobby = menu.lobby;
            instability = Mathf.Clamp01(PlayerPrefs.GetFloat(IntensityKey,.72f));
            instabilitySpeed = Mathf.Clamp(PlayerPrefs.GetFloat(SpeedKey,1),0,2);
            vestige = Resources.Load<GameObject>("Vestige");

            var camGo = new GameObject("Soul Camera") { layer = Layer };
            camGo.transform.SetParent(transform, false);
            camGo.transform.localPosition = new Vector3(0, 1.1f, -8f);
            camGo.transform.localRotation = Quaternion.Euler(4, 0, 0);
            cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            cam.cullingMask = 1 << Layer; cam.fieldOfView = 38; cam.nearClipPlane = .1f; cam.farClipPlane = 40;
            cam.allowHDR = true; cam.allowMSAA = false; cam.depth = 50;
            camGo.AddComponent<Primal.SolarOptics>();
            BeginComposition();

            sunlight = Light(new Color(1,.93f,.81f), 1.58f, Quaternion.LookRotation(-GlobeSun));
            planetLight = Light(new Color(.43f,.69f,1), .64f, Quaternion.LookRotation(new Vector3(-1,.55f,-.32f)));
            Light(new Color(.69f,.76f,.92f), .33f, Quaternion.Euler(22,24,0));

            // The camera and the backdrop swap in the same frame: the screen is black before, during and after.
            var back = menu.Canvas.Find("Backdrop");
            if (back) { backdrop = back.GetComponent<Image>(); backdrop.enabled = false; }
            // The menu camera renders into the "PS1 World" texture and a full-screen overlay canvas draws it over everything the
            // soul camera shows. Hide that overlay while the stage is up (runtime state only, never saved into the scene).
            foreach (var canvas in Resources.FindObjectsOfTypeAll<Canvas>())
                if (canvas.gameObject.scene.IsValid() && canvas.name == "PS1 Output" && canvas.enabled) { canvas.enabled = false; hidden.Add(canvas); }
            // Pure black: the menu's gradients and vignettes go for as long as the stage is up.
            foreach (var name in new[] { "Left Gradient", "Top Vignette", "Bottom Vignette" })
            { var g = menu.Canvas.Find(name); if (g && g.gameObject.activeSelf) { g.gameObject.SetActive(false); shade.Add(g.gameObject); } }
            lobby.Changed += MarkDirty;
        }

        Light Light(Color color, float intensity, Quaternion rotation)
        {
            var go = new GameObject("Soul Light") { layer = Layer };
            go.transform.SetParent(transform, false); go.transform.localRotation = rotation;
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional; l.color = color; l.intensity = intensity; l.shadows = LightShadows.None; l.cullingMask = (1 << Layer) | (1 << RemoteLayer);
            return l;
        }

        public void Exit()
        {
            enabled = false;
            if (lobby) lobby.Changed -= MarkDirty;
            if (backdrop) backdrop.enabled = true; // black again before the stage disappears
            foreach (var canvas in hidden) if (canvas) canvas.enabled = true;
            hidden.Clear();
            foreach (var g in shade) if (g) g.SetActive(true);
            shade.Clear();
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            foreach (var s in souls.Values) Release(s);
            CloseComposition();
        }

        void MarkDirty() { if (this) dirty = true; }

        void Sync()
        {
            dirty = false;
            var order = new List<string>();
            var local = lobby.Local; if (local != null) order.Add(local.id);
            foreach (var m in lobby.Members) if (m.id != lobby.LocalId) order.Add(m.id);
            int realCount = order.Count;
            for (int i = 0; i < demos.Count && order.Count < 5; i++) order.Add("__soul_demo_" + i);

            foreach (var s in souls) if (!order.Contains(s.Key)) s.Value.leaving = true;
            for (int i = 0; i < order.Count; i++)
            {
                if (!souls.TryGetValue(order[i], out var soul)) souls[order[i]] = soul = Create(order[i], i);
                soul.leaving = false;
                soul.slot = i;
                soul.target = Positions[i];
                SetSoulLayer(soul, order[i] == lobby.LocalId ? Layer : RemoteLayer);
                // Member order stays independent of the local-first camera layout.
                int slot = 0;
                foreach (var m in lobby.Members) { if (m.id == order[i]) break; slot++; }
                bool demo = i >= realCount;
                int demoIndex = i - realCount;
                int swatch = demo ? demos[demoIndex].color : i == 0 ? localColor : slot % Palette.Length;
                soul.tint = swatch == Palette.Length ? soul.effect.sharedMaterial.GetColor(Party) : Palette[swatch];
                if (demo)
                {
                    soul.wanted = demos[demoIndex].formed ? (demoIndex % 2 == 0 ? CharacterKind.Caveman : CharacterKind.Cavewoman) : (CharacterKind?)null;
                    soul.wantedId = demos[demoIndex].formed ? "demo-" + demoIndex : "";
                    soul.wantedLook = new CharacterAppearance(2, 0, 0);
                    continue;
                }
                var member = lobby.Find(order[i]);
                // a player with no formed survivor stays an unformed soul
                bool formed = member != null && !string.IsNullOrEmpty(member.survivor);
                soul.wanted = formed ? member.character : (CharacterKind?)null; soul.wantedId = formed ? member.survivor : "";
                soul.wantedLook = member != null ? member.appearance : default;
            }
        }

        Soul Create(string id, int i)
        {
            var root = new GameObject("Soul " + id) { layer = Layer }.transform;
            root.SetParent(transform, false);
            var s = new Soul { root = root, phase = Random.value * 10, alpha = solar != null ? 1 : 0 };
            var instance = Instantiate(vestige, root, false);
            instance.layer = i == 0 ? Layer : RemoteLayer;
            root.gameObject.layer = instance.layer;
            s.effect = instance.GetComponent<Renderer>();
            s.restOffset = instance.transform.localPosition;
            var target = Positions[Mathf.Clamp(i, 0, Positions.Length - 1)];
            root.localPosition = target;
            return s;
        }

        static void DisposeOwned(Object obj)
        {
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        static void DropBody(Soul s)
        {
            if (s.next!=null) FinishChange(s,false);
            if (s.pivot) { s.pivot.gameObject.SetActive(false); DisposeOwned(s.pivot.gameObject); }
            if (s.pose) DisposeOwned(s.pose);
            if (s.forming) DisposeOwned(s.forming);
            if (s.bodyMat) DisposeOwned(s.bodyMat);
            s.shown = null;
            s.pivot = null;
            s.skin = null;
            s.idle = null;
            s.look = null;
        }

        static void Release(Soul s)
        {
            DropBody(s);
            if (s.root) DisposeOwned(s.root.gameObject);
        }

        static AnimationClip Clip(CharacterKind kind)
        {
            if (clips.TryGetValue(kind, out var c) && c) return c;
            foreach (var asset in Resources.LoadAll<AnimationClip>("Characters/Original/Original_" + (kind == CharacterKind.Cavewoman ? "Female" : "Male") + "@Soul_Suspended_Idle"))
                if (!asset.name.StartsWith("__preview")) return clips[kind] = asset;
            return null;
        }

        /// <summary>The original survivor, hanging in the dark: the suspended idle, hips on the soul, turned right and a little to the viewer.</summary>
        void Spawn(Soul s, CharacterKind kind)
        {
            var prefab = OriginalSurvivorLook.Model(kind);
            if (!prefab) { Debug.LogError("[Primal] The original survivor model is missing from Resources/Characters/Original."); return; }
            s.pivot = new GameObject("Survivor pivot") { layer = s.root.gameObject.layer }.transform;
            s.pivot.SetParent(transform, false);
            var body = Instantiate(prefab, s.pivot);
            foreach (var t in body.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = s.root.gameObject.layer;
            body.transform.localPosition = Vector3.zero; body.transform.localRotation = Quaternion.identity;

            // hips on the pivot, whatever the model's own origin; and the way its toes point decides the turn
            Transform hips = null, foot = null, toes = null;
            foreach (var t in body.GetComponentsInChildren<Transform>()) { if (t.name == "Hips") hips = t; else if (t.name == "Foot.L") foot = t; else if (t.name == "Toes.L") toes = t; }
            if (hips) body.transform.localPosition = -(hips.position - body.transform.position);
            var forward = foot && toes ? Vector3.ProjectOnPlane(toes.position - foot.position, Vector3.up) : Vector3.forward;
            s.yaw = FaceYaw - Quaternion.LookRotation(forward.sqrMagnitude > 1e-6 ? forward : Vector3.forward).eulerAngles.y;


            var smr = body.GetComponentInChildren<SkinnedMeshRenderer>();
            smr.updateWhenOffscreen = true; smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            s.bodyMat = new Material(smr.sharedMaterial);
            foreach (var flat in new[] { "_Smoothness", "_Glossiness", "_Metallic", "_SpecularHighlights", "_EnvironmentReflections" }) if (s.bodyMat.HasProperty(flat)) s.bodyMat.SetFloat(flat, 0);
            var closed = Resources.Load<Texture2D>("Characters/Original/Original_" + (kind == CharacterKind.Cavewoman ? "Female" : "Male") + "_ClosedEyes");
            if (closed) s.bodyMat.mainTexture = closed; // the same 128x128 map with the eyes painted shut
            s.skin = smr;
            // Four folds trace the core, one each follows a limb. Classify once
            // from the dominant skin influence, including fingers and toes.
            var bones = smr.bones;
            s.chest = System.Array.Find(bones, bone => bone.name == "Chest");
            int[] groups = new int[bones.Length];
            for (int i = 0; i < bones.Length; i++)
                for (var bone = bones[i]; bone; bone = bone.parent)
                {
                    if (bone.name == "UpperArm.L") { groups[i] = 1; break; }
                    if (bone.name == "UpperArm.R") { groups[i] = 2; break; }
                    if (bone.name == "UpperLeg.L") { groups[i] = 3; break; }
                    if (bone.name == "UpperLeg.R") { groups[i] = 4; break; }
                }
            var weights = smr.sharedMesh.boneWeights;
            s.region = new int[weights.Length];
            for (int i = 0; i < weights.Length; i++) s.region[i] = groups[weights[i].boneIndex0];
            s.pose = new Mesh { name = "Suspended silhouette" };
            s.forming = new Material(Resources.Load<Shader>("VestigeBody"));
            var fields=s.effect.sharedMaterial;
            foreach (string key in new[]{"_Cloud","_Grid"}) s.forming.SetTexture(key,fields.GetTexture(key));
            foreach (string key in new[]{"_Density","_Transparency","_Drift","_Frequency","_Amplitude","_Distortion","_Emission","_Speed","_Samples","_Blend"})
                s.forming.SetFloat(key,fields.GetFloat(key));
            s.forming.SetVector("_Primary",fields.GetVector("_Primary"));
            s.forming.color = s.bodyMat.color;
            smr.sharedMaterial = s.forming;
            // skin, hair colour and the adult rig's shape come from the survivor's appearance, before the animation first runs
            s.look = body.AddComponent<OriginalSurvivorLook>();
            s.look.Init(smr, s.bodyMat, s.bodyMat.mainTexture as Texture2D, kind);
            s.look.Dress(s.wantedLook); s.shownLook = s.wantedLook;

            var clip = Clip(kind);
            if (clip)
            {
                var anim = body.GetComponent<Animation>() ?? body.AddComponent<Animation>();
                anim.AddClip(clip, clip.name); anim.wrapMode = WrapMode.Loop; anim.cullingType = AnimationCullingType.AlwaysAnimate;
                anim.Play(clip.name); s.idle = anim[clip.name]; anim[clip.name].speed = .5f; anim[clip.name].time = Random.value * clip.length; anim.Sample(); // each body is at its own point in the loop
            }
            s.shown = kind; s.shownId = s.wantedId;
        }

        void Manifest(Soul s, float dt)
        {
            if (!s.shown.HasValue && s.wanted.HasValue && !s.leaving) Spawn(s, s.wanted.Value);
            if (!s.shown.HasValue) return;

            var settings = s.effect.sharedMaterial;
            bool change = s.wanted.HasValue && s.shown != s.wanted;
            if (change && s.next==null && s.manifest>0) BeginChange(s);
            if (s.next!=null)
            {
                float seconds=Mathf.Max(.05f,settings.GetFloat("_ReshapeDuration"));
                s.reshape=Mathf.MoveTowards(s.reshape,change ? 1 : 0,dt/seconds);
                if (change) s.next.shownId=s.wantedId;
                if (s.reshape>=.99999f || (!change && s.reshape<.00001f)) FinishChange(s,change);
            }
            bool forward = s.shown == s.wanted && s.shownId == s.wantedId;
            float duration = Mathf.Max(.1f, settings.GetFloat("_Duration"));
            s.manifest=Mathf.MoveTowards(s.manifest,forward || s.next!=null ? 1 : 0,dt/duration);
            if (s.manifest<=0 && !forward) { DropBody(s); return; }
            Position(s,s,forward || (s.next!=null && s.wantedId==s.shownId));
            if (s.next!=null) Position(s,s.next,change);
        }

        static void Position(Soul s,Soul body,bool update)
        {
            body.look.colourDuration=Mathf.Max(.01f,s.effect.sharedMaterial.GetFloat("_ColourDuration"));
            float growth=Mathf.SmoothStep(.24f,1,Mathf.InverseLerp(.02f,.88f,s.manifest));
            body.pivot.localScale=Vector3.one*growth;
            body.forming.SetFloat("_Growth",growth);
            if (update && !body.shownLook.SameAs(s.wantedLook))
            {
                body.look.Dress(s.wantedLook);
                body.shownLook=s.wantedLook;
            }
            body.look.SetOpen(s.open);
            body.pivot.position=s.root.position;
            var attitude = Attitudes[s.slot];
            body.pivot.rotation=Quaternion.Euler(attitude.x, body.yaw + attitude.y + Mathf.Sin(Time.unscaledTime*.21f+s.phase)*4f, attitude.z);
            if (s.portrait>0 && body.look.Head(out _,out var facing,out var up,out _))
            {
                // The whole limp body turns, never the neck; the head keeps some of its droop and loll.
                var local=Quaternion.Inverse(body.pivot.rotation)*Quaternion.LookRotation(facing,up);
                var turned=Quaternion.LookRotation(s.viewer,Vector3.up)*Quaternion.Euler(Droop,0,Loll)*Quaternion.Inverse(local);
                body.pivot.rotation=Quaternion.Slerp(body.pivot.rotation,turned,Mathf.SmoothStep(0,1,s.portrait));
            }
            body.pivot.rotation=Quaternion.AngleAxis(s.spin,Vector3.up)*body.pivot.rotation;
            var mat=s.manifest>=1 && body.surface==null && !body.look.Active ? body.bodyMat : body.forming;
            if (body.skin.sharedMaterial!=mat) body.skin.sharedMaterial=mat;
        }

        // After OriginalSurvivorLook.LateUpdate, measure the animated, dressed mesh
        // in the effect's own coordinates. Empty rows interpolate across gaps.
        static void FitFolds(Soul s)
        {
            s.skin.BakeMesh(s.pose);
            s.pose.GetVertices(s.vertices);
            var matrix = s.effect.transform.worldToLocalMatrix * s.skin.localToWorldMatrix;
            var ranges = s.ranges;
            var rows = s.slices;
            for (int i = 0; i < ranges.Length; i++)
                ranges[i] = new Vector2(float.PositiveInfinity, float.NegativeInfinity);
            for (int i = 0; i < s.vertices.Count; i++)
            {
                var v = matrix.MultiplyPoint3x4(s.vertices[i]);
                s.vertices[i] = v;
                int g = s.region[i];
                ranges[g].x = Mathf.Min(ranges[g].x, v.y);
                ranges[g].y = Mathf.Max(ranges[g].y, v.y);
            }
            for (int i = 0; i < rows.Length; i++)
                rows[i] = new Vector4(float.PositiveInfinity, float.NegativeInfinity, 0, 0);
            for (int j = 0; j < s.vertices.Count; j++)
            {
                var v = s.vertices[j];
                int g = s.region[j];
                int i = 32*g + Mathf.RoundToInt(31 * Mathf.InverseLerp(ranges[g].x, ranges[g].y, v.y));
                rows[i].x = Mathf.Min(rows[i].x, v.x);
                rows[i].y = Mathf.Max(rows[i].y, v.x);
                rows[i].z++;
                rows[i].w += v.z;
            }
            for (int g = 0; g < ranges.Length; g++)
            {
                int first = 32*g, last = first;
                if (ranges[g].y <= ranges[g].x)
                {
                    for (int i = 0; i < 32; i++) rows[first+i] = g == 0 ? Vector4.zero : rows[i];
                    continue;
                }
                for (int i = first; i < first+32; i++)
                {
                    if (rows[i].z == 0) continue;
                    rows[i].w /= rows[i].z;
                    rows[i].z = Mathf.Lerp(ranges[g].x, ranges[g].y, (i-first)/31f);
                    for (int j = last+1; j < i; j++)
                        rows[j] = Vector4.Lerp(rows[last], rows[i], (j-last)/(float)(i-last));
                    last = i;
                }
            }
            s.properties.SetVectorArray("_Slices", rows);
        }

        static void Configure(Soul s,Soul body)
        {
            var m=body.forming;
            m.mainTexture=body.bodyMat.mainTexture;
            m.SetMatrix("_ToSoul",s.root.worldToLocalMatrix);
            m.SetColor(Party,s.tint);
            m.SetFloat("_Clock",Time.unscaledTime+s.phase);
            m.SetFloat("_Form",s.manifest);
            body.look.SetFields(m);
        }

        void LateUpdate()
        {
            foreach (var s in souls.Values)
            {
                if (!s.skin) continue;
                bool preview = debugOpen && previewVacancy && !focused && !Arriving &&
                    s.slot == 0 && s.manifest >= 1 && s.next == null && !s.look.Active;
                if (preview) s.skin.sharedMaterial = s.forming;
                float vacant = preview ? 1 : s.vacancy;
                if (s.forming.GetFloat("_Dormant") != vacant) s.forming.SetFloat("_Dormant",vacant);
                if (s.manifest>=1 && s.next==null && s.skin.sharedMaterial==s.bodyMat) continue;
                Configure(s,s);
                if (vacant > 0)
                {
                    var chest = s.root.InverseTransformPoint(Chest(s));
                    float wave = Arriving && s.slot == 0 ? Mathf.Clamp01((Contact-arrival)/.54f) : 0;
                    s.forming.SetVector("_Restore",new Vector4(chest.x,chest.y,chest.z,wave));
                    // Integrate speed so changing it while previewing does not jump between patterns.
                    s.driftTime += Time.unscaledDeltaTime * instabilitySpeed;
                    s.forming.SetFloat("_Clock",s.driftTime+s.phase);
                    s.forming.SetFloat("_Instability",instability);
                }
                if (s.next!=null)
                {
                    Configure(s,s.next);
                    float t=Mathf.SmoothStep(0,1,s.reshape);
                    s.surface.Sample(); s.next.surface.Sample();
                    s.surface.Draw(s.next.surface,t,false);
                    s.next.surface.Draw(s.surface,t,true);
                }
                if (!s.effect.enabled || s.manifest <= 0 || (Arriving && s.slot == 0)) continue;
                FitFolds(s);
                s.effect.SetPropertyBlock(s.properties);
            }

            float dt = Time.unscaledDeltaTime;
            var cameraTarget = new Vector3(0, 1.1f, -8f);
            closeness = Mathf.SmoothDamp(closeness, focused ? 1 : 0, ref approach, .4f, Mathf.Infinity, dt);
            UpdateView(dt);
            if (closeness > .0001f && lobby.Local != null && souls.TryGetValue(lobby.Local.id, out var local))
                cameraTarget = Vector3.Lerp(cameraTarget, FocusPosition(local), closeness);
            if (solar != null && solar.Flight < 1)
                solar.PlaceCamera(cam,cameraTarget);
            else
                cam.transform.localPosition = cameraTarget; // already eased; following exactly keeps the head in frame while it is turned
            if (Arriving && souls.TryGetValue(lobby.LocalId,out var incoming))
                FlyIn(incoming,Contact-arrival);
            UpdateComposition(dt);
        }

        static Vector3 Chest(Soul s) => s.chest ? s.chest.position : s.root.position;

        // Constant speed in a straight line in the orbital camera frame.
        void FlyIn(Soul s,float t)
        {
            if (t > .08f)
            {
                s.effect.transform.localPosition = s.restOffset;
                return;
            }
            var target = cam.WorldToViewportPoint(Chest(s));
            // Hold outside the frustum until launch, even when the planet is low in view.
            float h = t < -FlightSeconds ? Mathf.Max(.68f,1.15f-target.y) : .68f*Mathf.Clamp01(-t/FlightSeconds);
            target.x -= .92f*h/cam.aspect;
            target.y += h;
            s.effect.transform.position = cam.ViewportToWorldPoint(target) + s.root.TransformVector(s.restOffset);
        }

        void Update()
        {
            if (solar != null)
            {
                solar.Track();
                transform.position = solar.Berth.transform.position;
                solar.LightDirections(cam,out var sun,out var planet);
                sunlight.transform.rotation = Quaternion.LookRotation(-sun);
                planetLight.transform.rotation = Quaternion.LookRotation(-planet);
                planetLight.intensity = Mathf.Lerp(.2f,.82f,.5f-.5f*Vector3.Dot(sun,planet));
            }
            if (Input.GetKeyDown(KeyCode.F8))
            {
                debugOpen = !debugOpen;
                if (!debugOpen) previewVacancy = false;
            }
            if (Arriving)
            {
                float previous = arrival;
                arrival = Mathf.Max(0,arrival-SolarOrbits.Step);
                if (previous > Contact+RushLead && arrival <= Contact+RushLead && rush)
                    flightAudio.PlayOneShot(rush,.51f);
                if (previous > Contact && arrival <= Contact && contact)
                    flightAudio.PlayOneShot(contact,.55f);
                if (!Arriving && souls.TryGetValue(lobby.LocalId,out var local))
                {
                    local.vacancy = 0;
                }
            }
            if (dirty && !departing) Sync();
            float dt = Time.unscaledDeltaTime, time = Time.unscaledTime;
            List<string> gone = null;
            foreach (var pair in souls)
            {
                var s = pair.Value;
                s.alpha = Mathf.MoveTowards(s.alpha, s.leaving ? 0 : 1, dt / .7f);
                if (s.leaving && s.alpha <= 0) { (gone ??= new List<string>()).Add(pair.Key); continue; }
                var bob = new Vector3(Mathf.Sin(time * .19f + s.phase) * .08f, Mathf.Cos(time * .23f + s.phase) * .07f, Mathf.Sin(time * .16f + s.phase * 1.7f) * .06f);
                s.root.localPosition = Vector3.Lerp(s.root.localPosition, s.target + bob, 1 - Mathf.Exp(-dt * 3f));
                s.root.rotation = cam.transform.rotation; // billboards
                bool inbound = Arriving && pair.Key == lobby.LocalId;
                bool subject = focused && pair.Key == lobby.LocalId;
                s.open = subject && eyes;
                s.portrait = Mathf.MoveTowards(s.portrait, subject && region.face ? 1 : 0, dt / .9f);
                s.spin = pair.Key == lobby.LocalId ? spin : 0;
                s.viewer = towardsViewer;
                if (inbound)
                {
                    float merge = Mathf.Clamp01((Contact-arrival)/.54f);
                    if (s.wanted.HasValue)
                    {
                        s.manifest = Mathf.Lerp(.88f,1,merge);
                        Manifest(s,0);
                        s.vacancy = merge < 1 ? 1 : 0;
                    }
                }
                else Manifest(s, dt);
                float residual = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.35f, .96f, s.manifest));
                if (inbound)
                {
                    float t = Contact-arrival;
                    residual = 1;
                    if (s.wanted.HasValue)
                        residual *= 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.075f,t));
                }
                s.tint.a = s.alpha * residual;
                s.properties.SetFloat("_Form", inbound ? 0 : s.manifest);
                s.effect.enabled = s.tint.a > 0;
                if (s.effect.enabled)
                {
                    s.properties.SetColor(Party, s.tint);
                    s.properties.SetFloat(Seconds, time - Time.time + s.phase);
                    if (!s.skin || inbound) s.effect.SetPropertyBlock(s.properties);
                }
            }
            if (gone != null) foreach (var id in gone) { Release(souls[id]); souls.Remove(id); }
        }

        // Debug occupants exist only in this stage; they never enter LobbyService or SurvivorStore.
        void OnGUI()
        {
            if (!debugOpen) return;
            GUILayout.BeginArea(new Rect(20, 20, 310, 510), GUI.skin.box);
            GUILayout.Label("SOUL LOBBY DEBUG  ·  F8");
            previewVacancy = GUILayout.Toggle(previewVacancy, "Preview instability on selected survivor");
            Tune("Instability intensity",IntensityKey,ref instability,1);
            Tune("Animation speed",SpeedKey,ref instabilitySpeed,2);
            if (GUILayout.Button("Your soul: " + ColorNames[localColor])) SetDebugColor(-1, (localColor + 1) % ColorNames.Length);
            GUILayout.BeginHorizontal();
            GUI.enabled = lobby.Members.Count + demos.Count < 5;
            if (GUILayout.Button("Add demo"))
            {
                int color = 0;
                while (color < Palette.Length && (color == localColor || demos.Exists(d => d.color == color))) color++;
                demos.Add(new Demo { color = color % Palette.Length }); dirty = true;
            }
            GUI.enabled = demos.Count > 0;
            if (GUILayout.Button("Remove demo")) { demos.RemoveAt(demos.Count - 1); dirty = true; }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            for (int i = 0; i < demos.Count; i++)
            {
                var demo = demos[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label("Demo " + (i + 1), GUILayout.Width(65));
                if (GUILayout.Button(ColorNames[demo.color])) SetDebugColor(i, (demo.color + 1) % Palette.Length);
                if (GUILayout.Button(demo.formed ? "Survivor" : "Soul")) { demo.formed = !demo.formed; dirty = true; }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndArea();
        }

        static void Tune(string label, string key, ref float value, float max)
        {
            GUILayout.Label(label+"   "+value.ToString("0.00"));
            float next = GUILayout.HorizontalSlider(value,0,max);
            if (Mathf.Approximately(next,value)) return;
            value = next;
            PlayerPrefs.SetFloat(key,value);
        }

        void SetDebugColor(int index, int color)
        {
            int previous = index < 0 ? localColor : demos[index].color;
            if (index >= 0 && localColor == color) localColor = previous;
            for (int i = 0; i < demos.Count; i++)
                if (i != index && demos[i].color == color) demos[i].color = previous;
            if (index < 0) localColor = color; else demos[index].color = color;
            dirty = true;
        }
    }
}



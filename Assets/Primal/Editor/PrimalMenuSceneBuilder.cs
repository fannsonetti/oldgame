using Primal.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Primal.EditorTools
{
    /// <summary>Creates Assets/Scenes/MainMenu.unity with every component wired. Safe to re-run.</summary>
    public static class PrimalMenuSceneBuilder
    {
        const string ScenePath = "Assets/Scenes/MainMenu.unity";

        static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!a) Debug.LogWarning($"[Primal] Missing asset {path}");
            return a;
        }

        static Texture2D Tex(string n) => Load<Texture2D>($"Assets/Art/Textures/{n}.png");
        static AudioClip Clip(string n) => Load<AudioClip>($"Assets/Audio/{n}.wav");

        /// <summary>The camp's buildings, seats and scattered gear, from the game's own building definitions and item models (see MenuCamp).</summary>
        public static void PlaceProps(Transform camp)
        {
            var props = new GameObject("Props").transform; props.SetParent(camp, false);
            var menuCamp = props.gameObject.AddComponent<MenuCamp>();
            menuCamp.Build();
            FreezeCamp(props);
        }

        // ------------------------------------------------------------------ baking: what the game generates at runtime becomes scene content
        const string BakeFolder = "Assets/Scenes/MainMenuBaked";
        static int bakeCount;
        static readonly System.Collections.Generic.Dictionary<Object, Object> baked = new System.Collections.Generic.Dictionary<Object, Object>();

        static void FreshBakeFolder()
        {
            if (AssetDatabase.IsValidFolder(BakeFolder)) AssetDatabase.DeleteAsset(BakeFolder);
            AssetDatabase.CreateFolder("Assets/Scenes", "MainMenuBaked");
            baked.Clear(); bakeCount = 0;
        }

        static string BakePath(string name, string ext)
        {
            foreach (var c in System.IO.Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return AssetDatabase.GenerateUniqueAssetPath($"{BakeFolder}/{name.Trim()}_{bakeCount++}.{ext}");
        }

        static Texture2D SaveTexture(Texture2D tex)
        {
            if (!tex || AssetDatabase.Contains(tex)) return tex;
            if (baked.TryGetValue(tex, out var done)) return (Texture2D)done;
            var path = BakePath(tex.name.Length > 0 ? tex.name : "texture", "png");
            if (tex == Texture2D.whiteTexture) { tex = new Texture2D(4, 4); for (int x = 0; x < 4; x++) for (int y = 0; y < 4; y++) tex.SetPixel(x, y, Color.white); tex.Apply(); }
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.filterMode = tex.filterMode; importer.wrapMode = tex.wrapMode; importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed; importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
            var saved = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            baked[tex] = saved; return saved;
        }

        static Sprite SaveSprite(Sprite sprite)
        {
            if (!sprite || AssetDatabase.Contains(sprite)) return sprite;
            if (baked.TryGetValue(sprite, out var done)) return (Sprite)done;
            var path = AssetDatabase.GetAssetPath(SaveTexture(sprite.texture));
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
            importer.SaveAndReimport();
            var saved = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            baked[sprite] = saved; return saved;
        }

        static Object Persist(Object o, string name, string ext)
        {
            if (!o || AssetDatabase.Contains(o)) return o;
            o.hideFlags = HideFlags.None;
            if (string.IsNullOrEmpty(o.name)) o.name = name;
            AssetDatabase.CreateAsset(o, BakePath(o.name, ext));
            return o;
        }

        /// <summary>The camp's pieces are generated meshes with game logic attached. Save the meshes and materials as assets and keep only the visuals,
        /// so the camp is plain scene content that can be selected, moved and saved.</summary>
        internal static void FreezeCamp(Transform props)
        {
            foreach (var c in props.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            for (int pass = 0; pass < 3; pass++)
                foreach (var b in props.GetComponentsInChildren<MonoBehaviour>(true)) if (b && !(b is MenuCamp)) Object.DestroyImmediate(b);
            foreach (var mf in props.GetComponentsInChildren<MeshFilter>(true)) mf.sharedMesh = (Mesh)Persist(mf.sharedMesh, mf.name, "asset");
            foreach (var r in props.GetComponentsInChildren<Renderer>(true))
            {
                var materials = r.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    var m = materials[i]; if (!m) continue;
                    if (!AssetDatabase.Contains(m))
                    {
                        foreach (var property in m.GetTexturePropertyNames())
                            if (m.GetTexture(property) is Texture2D t && !AssetDatabase.Contains(t)) m.SetTexture(property, SaveTexture(t));
                        materials[i] = (Material)Persist(m, "material", "mat");
                    }
                }
                r.sharedMaterials = materials;
            }
        }

        /// <summary>Generates the forest, ground, ridges and sky once and keeps them as ordinary scene objects with saved meshes,
        /// then removes the generator so the scene no longer rebuilds them (and no longer needs a rebuild to look right in the editor).</summary>
        static void FreezeEnvironment(Transform camp, CampsiteEnvironment env)
        {
            env.Rebuild();
            var generated = camp.Find("Campsite (generated)");
            var scenery = new GameObject("Environment").transform; scenery.SetParent(camp, false);
            foreach (Transform child in generated)
            {
                var copy = Object.Instantiate(child.gameObject, scenery, false); copy.name = child.name; copy.hideFlags = HideFlags.None;
                var mf = copy.GetComponent<MeshFilter>(); mf.sharedMesh = Object.Instantiate(mf.sharedMesh);   // the generator destroys its own meshes and materials
                var r = copy.GetComponent<MeshRenderer>(); r.sharedMaterial = Object.Instantiate(r.sharedMaterial);
            }
            Object.DestroyImmediate(env);
            FreezeCamp(scenery);
            Debug.Log($"Baked environment: {scenery.childCount} meshes under {BakeFolder}");
        }

        /// <summary>The menu canvas is built by code at runtime; baked into the scene its sprites need to be assets.</summary>
        static void FreezeUi(Transform canvas)
        {
            foreach (var image in canvas.GetComponentsInChildren<UnityEngine.UI.Image>(true)) image.sprite = SaveSprite(image.sprite);
        }

        [MenuItem("PRIMAL/Rebuild Main Menu Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            FreshBakeFolder();
            var lit = Shader.Find("Primal/PS1 Lit");
            var unlit = Shader.Find("Primal/PS1 Unlit");

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.13f, 0.14f, 0.2f);
            RenderSettings.fog = false; // PS1 shaders fog per vertex themselves
            RenderSettings.skybox = null;

            // light
            var sun = new GameObject("Dusk Light", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(0.45f, 0.42f, 0.6f);
            sun.intensity = 0.35f;
            sun.shadows = LightShadows.None;
            sun.renderMode = LightRenderMode.ForcePixel;
            sun.transform.rotation = Quaternion.Euler(14, 200, 0);

            // campsite
            var camp = new GameObject("Campsite");
            var env = camp.AddComponent<CampsiteEnvironment>();
            env.tuftCount = 420; env.tuftHeight = .6f; // low, sparse foreground grass
            env.litShader = lit; env.unlitShader = unlit;
            env.floorTex = Tex("forest_floor"); env.barkTex = Tex("bark"); env.pineTex = Tex("pine_foliage");
            env.leavesTex = Tex("leaves"); env.rockTex = Tex("rock");
            env.grassTex = Tex("grass_tuft"); env.mountainTex = Tex("mountain");
            FreezeEnvironment(camp.transform, env);

            PlaceProps(camp.transform);

            // fire
            var fire = new GameObject("Campfire");
            fire.transform.SetParent(camp.transform);
            fire.transform.position = new Vector3(0, 0.05f, 0);
            var fl = new GameObject("Fire Light", typeof(Light)).GetComponent<Light>();
            fl.transform.SetParent(fire.transform, false);
            fl.transform.localPosition = new Vector3(0, 0.55f, 0);
            fl.type = LightType.Point; fl.range = 9.5f; fl.color = new Color(1f, 0.55f, 0.24f); fl.intensity = 2.3f;
            fl.shadows = LightShadows.None; fl.renderMode = LightRenderMode.ForceVertex;
            var cf = fire.AddComponent<Campfire>();
            cf.fireLight = fl; cf.particleShader = unlit; cf.smokeTex = Tex("smoke");

            var fill = new GameObject("Preview Fill", typeof(Light)).GetComponent<Light>();
            fill.transform.SetParent(camp.transform, false);
            fill.transform.localPosition = new Vector3(-0.9f, 1.6f, 1.4f);
            fill.type = LightType.Point; fill.range = 6f; fill.color = new Color(0.7f, 0.62f, 0.75f); fill.intensity = 1.1f;
            fill.shadows = LightShadows.None; fill.renderMode = LightRenderMode.ForceVertex;

            // characters
            var show = new GameObject("Characters").AddComponent<CharacterShowcase>();
            show.shader = lit; show.previewFill = fill;
            show.characters = new[]   // index = CharacterKind; bodies come from Resources/Characters/Bodies
            {
                new CharacterShowcase.Entry { displayName = "Caveman", yawOffset = 180 },
                new CharacterShowcase.Entry { displayName = "Cavewoman", yawOffset = 180 },
            };

            // what a seated survivor holds (the game's item models); aim is in seat space (+Z towards the fire)
            CharacterShowcase.HeldProp Held(ItemId item, Vector3 aim) => new CharacterShowcase.HeldProp { item = item, aim = aim };
            show.seatProps = new[]
            {
                Held(ItemId.None, Vector3.up), Held(ItemId.None, Vector3.up), Held(ItemId.None, Vector3.up), Held(ItemId.None, Vector3.up),
                Held(ItemId.RawMeat, Vector3.up), // seat 4, across the fire, holds meat out to the flames
            };
            // camera
            var camGo = new GameObject("Menu Camera", typeof(Camera), typeof(AudioListener));
            camGo.tag = "MainCamera";
            var cam = camGo.GetComponent<Camera>();
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 400f; cam.allowHDR = false; cam.allowMSAA = false;
            var ps1 = camGo.AddComponent<PS1Renderer>();
            ps1.ditherStrength = .18f; // a touch less noise over the faces and flames
            var rig = camGo.AddComponent<MenuCameraRig>();

            // the shots are scene objects (select one to see its frustum); the camera is posed at the menu shot
            var shots = new GameObject("Menu Shots").transform;
            MenuShotMarker Marker(string name, MenuCameraRig.Shot s) { var go = new GameObject(name); go.transform.SetParent(shots, false); var m = go.AddComponent<MenuShotMarker>(); m.Set(s); return m; }
            rig.campfireMarker = Marker("Shot Campfire", rig.campfire); rig.lobbyMarker = Marker("Shot Lobby", rig.lobby); rig.characterMarker = Marker("Shot Character", rig.character);
            camGo.transform.SetPositionAndRotation(rig.campfireMarker.transform.position, rig.campfireMarker.transform.rotation);
            cam.fieldOfView = rig.campfire.fov;

            // audio
            var amb = new GameObject("Ambience").AddComponent<AmbienceDirector>();
            amb.fire = fire.transform;
            amb.fireLoop = Clip("fire_loop"); amb.windLoop = Clip("wind_loop"); amb.musicLoop = Clip("music_loop");
            amb.distantCalls = new[] { Clip("animal_owl"), Clip("animal_wolf"), Clip("animal_bird"), Clip("forest_twig") };

            // menu
            var menu = new GameObject("Main Menu").AddComponent<MenuController>();
            menu.cameraRig = rig; menu.showcase = show; menu.ambience = amb;
            menu.hoverSound = Clip("ui_hover"); menu.selectSound = Clip("ui_select"); menu.backSound = Clip("ui_back");
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

            // the canvas, its chrome and the main menu page are saved in the scene; the other pages are built when opened
            menu.BakeUi();
            FreezeUi(menu.transform.Find("Menu Canvas"));
            AssetDatabase.SaveAssets();

            EditorSceneManager.SaveScene(scene, ScenePath);

            var list = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            list.RemoveAll(s => s.path == ScenePath);
            list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
            Debug.Log("[Primal] Main menu scene built: " + ScenePath);
        }
    }
}


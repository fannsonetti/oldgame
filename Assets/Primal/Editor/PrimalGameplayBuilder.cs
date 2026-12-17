using System.Collections.Generic;
using System.Linq;
using Primal.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using BodyPart = Primal.Gameplay.BodyPart;

namespace Primal.EditorTools
{
    public static class PrimalGameplayBuilder
    {
        const string ScenePath = "Assets/Scenes/Game.unity";
        [InitializeOnLoadMethod]
        static void Initialize()
        {
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && !System.IO.File.Exists(ScenePath)) Build();
            };
        }
        static T Asset<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path);
        [MenuItem("PRIMAL/Build Gameplay Foundation")]
        public static void Build()
        {
            if (EditorApplication.isPlaying) return;
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            RenderSettings.skybox = null; RenderSettings.fog = false;
            var light = new GameObject("Afternoon Sun", typeof(Light)).GetComponent<Light>(); light.type = LightType.Directional; light.renderMode = LightRenderMode.ForcePixel;
            var campGo = new GameObject("Playable Campsite"); campGo.SetActive(false);
            var env = campGo.AddComponent<CampsiteEnvironment>(); env.litShader = Shader.Find("Primal/PS1 Lit"); env.unlitShader = Shader.Find("Primal/PS1 Unlit");
            env.floorTex = Tex("forest_floor"); env.barkTex = Tex("bark"); env.pineTex = Tex("pine_foliage"); env.leavesTex = Tex("leaves"); env.rockTex = Tex("rock"); env.grassTex = Tex("grass_tuft"); env.mountainTex = Tex("mountain");
            // the menu campsite is only the title backdrop: gameplay gets its own landscape and no camp
            env.seed = 4211; env.noiseOffset = new Vector2(173.4f, -96.2f); env.campClearing = false; env.sunsetAzimuth = 140; env.harvestable = true;
            // open plain at the map's central settlement dot; the forest, bushes and rocks are to be redesigned
            campGo.transform.position = Vector3.zero; env.pineCount = env.broadleafCount = env.bushCount = env.boulderCount = 0;

            var session = new GameObject("Gameplay Session").AddComponent<GameplaySession>(); session.environment = env; session.characterShader = env.litShader;
            session.worldSkyShader = Shader.Find("Primal/World Sky");
            
            session.playerPrefab = PlayerPrefab(); session.localCameraPrefab = CameraPrefab();
            var ps1 = session.localCameraPrefab.GetComponent<PS1Renderer>(); ApplyLook(env, light, ps1); campGo.SetActive(true); EditorUtility.SetDirty(session.localCameraPrefab); AssetDatabase.SaveAssets();
            session.characters = new[] {
                new CharacterShowcase.Entry { displayName = "Caveman", model = Asset<GameObject>("Assets/Art/Characters/Caveman.fbx"), texture = Asset<Texture2D>("Assets/Art/Characters/caveman_tex.png"), yawOffset = 180 },
                new CharacterShowcase.Entry { displayName = "Cavewoman", model = Asset<GameObject>("Assets/Art/Characters/Cavewoman.fbx"), texture = Asset<Texture2D>("Assets/Art/Characters/cavewoman_tex.png"), yawOffset = 180 }
            };
            session.spawnPoints = new Transform[5];
            for (int i=0;i<5;i++) { var point = new GameObject("Spawn " + (i+1)).transform; point.SetParent(session.transform); point.position = new Vector3(i*1.5f,2,0); session.spawnPoints[i] = point; }
            EditorSceneManager.SaveScene(scene,ScenePath);
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes); scenes.RemoveAll(s=>s.path==ScenePath); scenes.Add(new EditorBuildSettingsScene(ScenePath,true)); EditorBuildSettings.scenes = scenes.ToArray();
            EditorSceneManager.CloseScene(scene,true); if(previous.IsValid()) SceneManager.SetActiveScene(previous);
            Debug.Log("[Primal] Gameplay scene configured with five spawn slots, existing campsite, and both original character models.");
        }
        static Texture2D Tex(string name) => Asset<Texture2D>("Assets/Art/Textures/" + name + ".png");
        static GameObject PlayerPrefab()
        {
            const string path = "Assets/Primal/Prefabs/GameplayPlayer.prefab";
            var existing = Asset<GameObject>(path); if(existing) return existing;
            System.IO.Directory.CreateDirectory("Assets/Primal/Prefabs");
            var go = new GameObject("Gameplay Player"); go.layer=2;
            var cc=go.AddComponent<CharacterController>(); cc.height=1.8f;cc.radius=.28f;cc.center=Vector3.up*.92f;cc.skinWidth=.025f;cc.stepOffset=.32f;cc.slopeLimit=48;cc.minMoveDistance=0;
            go.AddComponent<AnatomicalHealth>();go.AddComponent<PlayerStamina>();go.AddComponent<PlayerMotor>();go.AddComponent<LocalPlayerInput>();
            var prefab=PrefabUtility.SaveAsPrefabAsset(go,path);Object.DestroyImmediate(go);return prefab;
        }
        static GameObject CameraPrefab()
        {
            const string path="Assets/Primal/Prefabs/LocalGameplayCamera.prefab";
            var existing=Asset<GameObject>(path);if(existing)return existing;
            var go=new GameObject("Local Gameplay Camera",typeof(Camera),typeof(AudioListener));go.tag="MainCamera";
            var camera=go.GetComponent<Camera>();camera.nearClipPlane=.1f;camera.farClipPlane=3500;camera.allowHDR=false;
            go.AddComponent<PS1Renderer>();go.AddComponent<ThirdPersonCamera>();
            var prefab=PrefabUtility.SaveAsPrefabAsset(go,path);Object.DestroyImmediate(go);return prefab;
        }
        /// <summary>Single source for the gameplay picture: cool sky light against a warm, shadow-casting sun, blue distance haze.</summary>
        static void ApplyLook(CampsiteEnvironment env, Light sun, PS1Renderer ps1)
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.40f,.48f,.60f);
            sun.name = "Afternoon Sun"; sun.color = new Color(1f,.86f,.62f); sun.intensity = 1.5f; sun.transform.rotation = Quaternion.Euler(38,320,0);
            sun.shadows = LightShadows.Hard; sun.shadowStrength = .88f; sun.shadowBias = .05f; sun.shadowNormalBias = .35f;
            env.realShadows = true;
            env.skyZenith = new Color(.16f,.31f,.55f); env.skyHorizon = new Color(.44f,.57f,.66f); env.sunsetGlow = new Color(.96f,.74f,.47f);
            env.groundTint = new Color(.80f,1.12f,.66f); env.groundPatch = new Color(1.30f,1.12f,.80f);
            env.pineTint = new Color(.78f,1.18f,1.0f); env.leafTint = new Color(1.0f,1.35f,.62f); env.grassTint = new Color(1.25f,1.6f,.72f);
            ps1.fogColor = new Color(.40f,.53f,.63f); ps1.sunFog = new Color(.90f,.72f,.48f,.85f); ps1.ambientGround = new Color(.30f,.27f,.17f,1);
            ps1.fogStart = 14; ps1.fogDensityScale = .12f; ps1.fogFloor = .3f; ps1.contrast = .12f; ps1.saturation = -.12f; ps1.shadowTint = new Color(0,.012f,.045f,0); ps1.ditherStrength = .2f;
        }
        [MenuItem("PRIMAL/Apply Gameplay Look")]
        public static void ApplyLookToScene()
        {
            if (EditorApplication.isPlaying) return;
            var scene = EditorSceneManager.OpenScene(ScenePath);
            var session = Object.FindObjectOfType<GameplaySession>();
            Light sun = null; foreach (var light in Object.FindObjectsOfType<Light>()) if (light.type == LightType.Directional) sun = light;
            var ps1 = session.localCameraPrefab.GetComponent<PS1Renderer>();
            ApplyLook(session.environment, sun, ps1);
            session.environment.Rebuild();
            EditorUtility.SetDirty(session.environment); EditorUtility.SetDirty(ps1); EditorUtility.SetDirty(sun); AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        }
        [MenuItem("PRIMAL/Play Gameplay Foundation")]
        public static void Play()
        {
            if (EditorApplication.isPlaying) { SceneManager.LoadScene("Game"); return; }
            if (!System.IO.File.Exists(ScenePath)) Build();
            EditorSceneManager.OpenScene(ScenePath); EditorApplication.isPlaying = true;
        }
        [MenuItem("PRIMAL/Run Gameplay Play Mode Checks")]
        public static void RunPlayChecks()
        {
            if (!EditorApplication.isPlaying) { Debug.LogError("Enter Play Mode first."); return; }
            new GameObject("Gameplay Play Mode Checks").AddComponent<GameplayPlayModeChecks>();
        }
        [MenuItem("PRIMAL/Run Harvest Play Mode Checks")]
        public static void RunHarvestChecks()
        {
            if (EditorApplication.isPlaying) new GameObject("Harvest Play Mode Checks").AddComponent<HarvestPlayModeChecks>();
        }
        [MenuItem("PRIMAL/Run Contact Locomotion Checks")]
        public static void RunContactChecks()
        {
            if(EditorApplication.isPlaying)new GameObject("Contact locomotion checks").AddComponent<ContactLocomotionChecks>();
        }
        [MenuItem("PRIMAL/Capture Movement Strips")]
        public static void CaptureMovement()
        {
            if(EditorApplication.isPlaying)new GameObject("Movement capture").AddComponent<MovementCaptureChecks>();
        }
        [MenuItem("PRIMAL/Run Injury Play Mode Checks")]
        public static void RunInjuryChecks()
        {
            if(!EditorApplication.isPlaying)return;
            new GameObject("Injury Play Mode Checks").AddComponent<InjuryPlayModeChecks>();
        }
        [MenuItem("PRIMAL/Preview Running Pose")]
        public static void PreviewRunningPose()
        {
            var session=Object.FindObjectOfType<GameplaySession>();if(!EditorApplication.isPlaying||!session||!session.Players.ContainsKey(0))return;
            var player=session.Players[0];player.GetComponent<LocalPlayerInput>().enabled=false;
            session.ResetPlayer(0);
            for(int i=0;i<30;i++)player.Simulate(new PlayerCommand{move=Vector2.up,sprint=true},1f/60);
        }
        [MenuItem("PRIMAL/Validate Gameplay Foundation")]
        public static void Validate()
        {
            var go = new GameObject("Foundation Validation");
            try
            {
                var h = go.AddComponent<AnatomicalHealth>(); h.ResetHealth();
                foreach (BodyPart p in System.Enum.GetValues(typeof(BodyPart))) Debug.Assert(h.GetHealth(p)==100, "Initial health " + p);
                h.ApplyDamage(BodyPart.LeftLeg,100); Debug.Assert(!h.CanSprint && h.MovementMultiplier < 1,"Destroyed leg penalty");
                h.Heal(BodyPart.LeftLeg,50); Debug.Assert(h.CanSprint && h.MovementMultiplier < 1,"Progressive leg healing");
                h.ApplyDamage(BodyPart.Torso,50); Debug.Assert(h.StaminaCapacity < 1 && h.StaminaCapacity > h.injuredTorsoCapacity,"Torso capacity");
                h.ApplyDamage(BodyPart.LeftArm,75); Debug.Assert(h.PhysicalEffectiveness < 1,"Arm effectiveness");
                h.ApplyDamage(BodyPart.Head,90); Debug.Assert(h.HeadImpairment>.5f && !h.IsDead,"Head impairment");
                h.ApplyDamage(BodyPart.Head,10); Debug.Assert(h.IsDead,"Head death");
                h.ResetHealth(); Debug.Assert(!h.IsDead && h.CanSprint,"Reset health");
                h.ApplyImpactDamage(BodyPart.LeftArm, 60);
                Debug.Assert(!h.CanBandage(BodyPart.LeftArm), "Blunt damage does not need bandaging");
                h.Bandage(BodyPart.LeftArm);
                Debug.Assert(h.GetHealth(BodyPart.LeftArm) == 40, "Bandages cannot restore health");
                h.SimulateRecovery(h.recoveryRestTime);
                Debug.Assert(h.GetHealth(BodyPart.LeftArm) == 40, "Recovery waits through the whole rest delay");
                h.SimulateRecovery(10);
                Debug.Assert(Mathf.Abs(h.GetHealth(BodyPart.LeftArm) - 46) < .01f, "Serious injuries recover slowly after rest");
                h.SimulateRecovery(60, false);
                Debug.Assert(Mathf.Abs(h.GetHealth(BodyPart.LeftArm) - 46) < .01f, "Movement interrupts recovery");
                h.ApplyDamage(BodyPart.RightLeg, 100); h.Bandage(BodyPart.RightLeg);
                Debug.Assert(h.GetHealth(BodyPart.RightLeg) == 0, "Bandages do not repair disabled limbs");
                h.SimulateRecovery(h.recoveryRestTime + 1);
                Debug.Assert(h.GetHealth(BodyPart.RightLeg) > 0, "Rest recovers attached disabled limbs");
                h.Sever(BodyPart.LeftLeg); h.Bandage(BodyPart.LeftLeg);
                Debug.Assert(h.GetHealth(BodyPart.LeftLeg) == 0 && h.Bleeding(BodyPart.LeftLeg) == 0 && !h.CanBandage(BodyPart.LeftLeg), "A severed limb stops bleeding without regrowing");
                h.ResetHealth(); h.ApplyDamage(BodyPart.Head, 100); h.Bandage(BodyPart.Head);
                Debug.Assert(h.IsDead, "Bandages do not revive the dead");
                h.ResetHealth(); h.ApplyDamage(BodyPart.Torso, 50); h.hasStateAuthority = false; h.Bandage(BodyPart.Torso);
                Debug.Assert(h.GetHealth(BodyPart.Torso) == 50 && !h.CanBandage(BodyPart.Torso), "Remote proxies cannot apply treatment");
                h.hasStateAuthority = true; h.ResetHealth();
                var s=go.AddComponent<PlayerStamina>(); s.SetValue(0); s.Simulate(1,true); Debug.Assert(s.CanSprint && h.GetHealth(BodyPart.LeftLeg) < 100,"Sprinting while exhausted hurts the legs"); h.ResetHealth(); s.SetValue(0); s.Simulate(s.regenerationDelay,false); Debug.Assert(s.Current==0,"Regeneration delay"); s.Simulate(1,false); Debug.Assert(s.CanSprint,"Sprint recovery");
                h.hasStateAuthority=false; h.ApplyDamage(BodyPart.Head,100); Debug.Assert(!h.IsDead,"Remote damage rejected");
                var inv=go.AddComponent<Inventory>();
                h.hasStateAuthority = true; h.ResetHealth();
                var hands = go.AddComponent<PlayerInteraction>();
                const System.Reflection.BindingFlags treatmentFlags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(PlayerInteraction).GetMethod("Awake", treatmentFlags).Invoke(hands, null);
                inv.slots[0] = new ItemStack { item = ItemId.Bandage, count = 2 };
                Debug.Assert(!hands.Treat(0, BodyPart.LeftArm), "Full health rejects treatment without spending a bandage");
                h.Cut(BodyPart.LeftArm, 60);
                Debug.Assert(hands.Treat(0, BodyPart.LeftArm) && h.GetHealth(BodyPart.LeftArm) == 40 && inv.slots[0].count == 2, "Treatment starts without healing or spending early");
                typeof(PlayerInteraction).GetField("treatEnd", treatmentFlags).SetValue(hands, Time.time - 1);
                typeof(PlayerInteraction).GetMethod("ContinueTreating", treatmentFlags).Invoke(hands, null);
                Debug.Assert(!hands.IsTreating && h.GetHealth(BodyPart.LeftArm) == 40 && h.Bleeding(BodyPart.LeftArm) == 0 && inv.slots[0].count == 1, "Completed treatment only stops bleeding and consumes exactly one bandage");
                inv.Load(null); h.ResetHealth();
                Debug.Assert(inv.Add(ItemId.Wood,45)==0 && inv.slots[6].count==30 && inv.slots[7].count==15,"Inventory stacks split at limit");
                Debug.Assert(inv.Add(ItemId.Wood,10)==0 && inv.slots[7].count==25 && inv.slots[8].Empty,"Inventory tops up before new slot");
                Debug.Assert(inv.slots.Take(Inventory.HotbarSize).All(slot => slot.Empty), "New items leave hotbar empty");
                inv.Move(6,0); inv.Move(7,1);
                inv.Add(ItemId.Stone,3); inv.Move(6,10); Debug.Assert(inv.slots[2].Empty && inv.slots[10].item==ItemId.Stone,"Move to empty slot");
                inv.Move(1,0); Debug.Assert(inv.slots[0].count==30 && inv.slots[1].count==25,"Merge into full stack leaves source");
                inv.Move(10,0); Debug.Assert(inv.slots[0].item==ItemId.Stone && inv.slots[10].item==ItemId.Wood,"Swap different items");
                int flints=Items.Get(ItemId.Flint).maxStack;for(int i=0;i<Inventory.Carry;i++)inv.slots[i]=new ItemStack{item=ItemId.Flint,count=flints};
                Debug.Assert(!inv.CanFit(ItemId.Flint) && inv.Add(ItemId.Flint,5)==5 && inv.Count(ItemId.Flint)==Inventory.Carry*flints,"Full inventory rejects");
                var unknown = Enumerable.Range(1, 255).Select(i => (ItemId)i).First(i => !Items.Known(i));
                inv.Load(new[]{new ItemStack{item=ItemId.Stone,count=999},new ItemStack{item=unknown,count=3},new ItemStack{item=ItemId.Wood,count=-4}});
                Debug.Assert(inv.slots[0].count==30 && inv.slots[1].Empty && inv.slots[2].Empty && inv.slots[3].Empty,"Load clamps and drops bad entries");
                inv.Load(null); Debug.Assert(inv.Count(ItemId.Stone)==0,"Load of old save without inventory clears");
                CraftingChecks.Run();
                Debug.Log("[Primal] Foundation health/stamina/inventory API assertions completed.");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [MenuItem("PRIMAL/Validate Harvest Holds")]
        public static void ValidateHarvestHolds()
        {
            var go = new GameObject("Harvest hold validation", typeof(PlayerMotor), typeof(LocalPlayerInput), typeof(PlayerInteraction), typeof(ResourceField), typeof(CharacterPresentation));
            try
            {
                var hands = go.GetComponent<PlayerInteraction>();
                var field = hands.field = go.GetComponent<ResourceField>();
                var body = go.GetComponent<CharacterPresentation>();
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(PlayerInteraction).GetField("body", flags).SetValue(hands, body);
                typeof(PlayerInteraction).GetField("health", flags).SetValue(hands, go.GetComponent<AnatomicalHealth>());
                var select = typeof(PlayerInteraction).GetMethod("SelectHarvestTarget", flags);
                var clear = typeof(PlayerInteraction).GetMethod("ClearHarvest", flags);
                var facing = typeof(PlayerInteraction).GetField("facing", flags);
                void Select(Vector3 direction, bool mouse, bool interact) => select.Invoke(hands, new object[] { direction, mouse, interact });
                void Check(bool condition, string message) { if (!condition) throw new System.InvalidOperationException(message); }
                foreach (var item in new[] { ItemId.Wood, ItemId.Fiber, ItemId.Berries, ItemId.Stone })
                {
                    body.Held = item == ItemId.Stone ? ItemId.HandAxe : ItemId.None;
                    clear.Invoke(hands, null); field.sources.Clear();
                    var source = new ResourceField.Source { item = item, position = Vector3.forward, radius = .3f, remaining = 3, punch = item == ItemId.Wood };
                    field.sources.Add(source);
                    // blows are struck with the mouse, everything else is gathered with the interact key
                    void Hold(Vector3 direction, bool held = true) => Select(direction, held && source.RequiresStrike, held && !source.RequiresStrike);
                    Select(Vector3.forward, !source.RequiresStrike, source.RequiresStrike);
                    Check(!hands.Attacking, item + " ignores the other button");
                    clear.Invoke(hands, null);
                    Hold(Vector3.forward);
                    var startFacing = (Quaternion)facing.GetValue(hands);
                    Hold(Vector3.back);
                    Check(hands.Target == source && hands.Attacking && Quaternion.Angle(startFacing, (Quaternion)facing.GetValue(hands)) < .01f, item + " stays targeted and facing while looking away");
                    Hold(Vector3.back, false);
                    Check(hands.Target == null && !hands.Attacking, item + " releases on button up");
                    Hold(Vector3.forward); source.remaining = 0;
                    Hold(Vector3.back);
                    Check(hands.Target == null && !hands.Attacking, item + " stops when depleted");
                    source.remaining = 3; Hold(Vector3.forward);
                    Check(hands.Target == null, item + " waits for release before restarting");
                    Hold(Vector3.forward, false); Hold(Vector3.forward);
                    go.transform.position = Vector3.right * 20; Hold(Vector3.forward);
                    Check(hands.Target == null && !hands.Attacking, item + " stops out of reach");
                    go.transform.position = Vector3.zero;
                }
                foreach (var item in new[] { ItemId.Fiber, ItemId.Berries })
                {
                    var bush = new ResourceField.Source { item = item, position = Vector3.forward, radius = .3f, remaining = 3, bush = new BushState { berries = item == ItemId.Berries ? 3 : 0, fiber = 3 } };
                    field.sources.Clear(); field.sources.Add(bush);
                    foreach (var held in System.Enum.GetValues(typeof(ItemId)).Cast<ItemId>())
                    {
                        clear.Invoke(hands, null); body.Held = held; Select(Vector3.forward, true, false);
                        Check(!hands.Attacking, "The mouse never harvests a bush: " + held);
                        clear.Invoke(hands, null); Select(Vector3.forward, false, true);
                        Check(hands.Attacking == (held == ItemId.None), "Bush interact harvest requires bare hands: " + held);
                    }
                }
                var pack = go.GetComponent<Inventory>(); pack.Load(null);
                pack.slots[0] = new ItemStack { item = ItemId.Wood, count = 1 };
                Check(pack.Add(ItemId.Wood, 2) == 0 && pack.slots[0].count == 3 && pack.slots[Inventory.HotbarSize].Empty, "Rewards top up a matching hotbar stack first");
                pack.slots[0].count = Items.Get(ItemId.Wood).maxStack;
                for (int i = Inventory.HotbarSize; i < Inventory.Carry; i++) pack.slots[i] = new ItemStack { item = ItemId.Stone, count = 30 };
                Check(!pack.CanFit(ItemId.Wood) && !pack.CanFit(new[] { new ItemStack { item = ItemId.Wood, count = 1 } }) && pack.Add(ItemId.Wood, 1) == 1, "Full pack never overflows into empty hotbar slots");
                Debug.Log("[Primal] Harvest hold and inventory checks PASSED.");
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}

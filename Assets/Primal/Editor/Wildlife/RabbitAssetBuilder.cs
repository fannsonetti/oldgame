using System.Linq;
using Primal.Wildlife;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>Import rules for Assets/Art/Wildlife: Generic rig rooted at the "Root" bone, named clips,
    /// loops only on cyclic clips, root motion kept only for turns (everything else is baked into the pose).</summary>
    public static class WildlifeImport
    {
        public static bool Handles(string path) => path.StartsWith("Assets/Art/Wildlife/");
        static readonly string[] Looping = { "Idle", "Graze", "Hop", "Run", "Walk", "WalkInjured", "RunInjured", "Crawl", "Eat", "Drink", "Rest", "Alert", "DownedIdle" }; // LieDown, StandUp and Collapse play once

        public static void Model(ModelImporter m)
        {
            m.animationType = ModelImporterAnimationType.Generic;
            m.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            m.motionNodeName = "Root";
            m.materialImportMode = ModelImporterMaterialImportMode.None;
            m.bakeAxisConversion = true;
            m.importCameras = false; m.importLights = false; m.importBlendShapes = false;
            m.optimizeGameObjects = false;
            m.isReadable = true;   // a dead one is made solid from its skin
            m.importAnimation = true;
            m.resampleCurves = false; m.animationCompression = ModelImporterAnimationCompression.Off; // keep authored keys exactly
        }

        public static void Clips(ModelImporter m)
        {
            var clips = m.defaultClipAnimations;
            foreach (var c in clips)
            {
                string n = c.takeName.Contains("|") ? c.takeName.Substring(c.takeName.LastIndexOf('|') + 1) : c.takeName;
                if (n.StartsWith("Sheep") && n.Contains("_")) n = n.Substring(n.IndexOf('_') + 1);   // SheepEwe_Walk
                c.name = n;
                bool loop = Looping.Contains(n), turn = n.StartsWith("Turn");
                c.loopTime = loop; c.loopPose = false; c.wrapMode = loop ? WrapMode.Loop : WrapMode.ClampForever;
                c.lockRootRotation = !turn; c.keepOriginalOrientation = true;
                c.lockRootHeightY = true; c.keepOriginalPositionY = true;
                c.lockRootPositionXZ = true; c.keepOriginalPositionXZ = true;
            }
            m.clipAnimations = clips;
        }
    }

    public static class RabbitAssetBuilder
    {
        const string Dir = "Assets/Art/Wildlife/Rabbit/";
        const string Fbx = Dir + "Rabbit.fbx";

        [MenuItem("Primal/Wildlife/Rebuild Rabbit Assets")]
        public static void Build()
        {
            AssetDatabase.ImportAsset(Fbx, ImportAssetOptions.ForceUpdate);
            var clips = AssetDatabase.LoadAllAssetsAtPath(Fbx).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToDictionary(c => c.name);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx);

            // material: the characters' PS1 shader, point-filtered texture (filtering comes from the Art postprocessor)
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Dir + "Rabbit_MAT.mat");
            if (!mat) { mat = new Material(Shader.Find("Primal/PS1 Lit")); AssetDatabase.CreateAsset(mat, Dir + "Rabbit_MAT.mat"); }
            mat.shader = Shader.Find("Primal/PS1 Lit");
            mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "rabbit_tex.png");
            EditorUtility.SetDirty(mat);

            var controller = BuildController(clips);

            // prefab: an unanimated root + the FBX hierarchy as a child carrying the Animator (clip paths are relative to it) + body collider.
            // Blender front (-Y) imports as -Z; the game expects the nose on +Z. The clips key Rabbit_Rig's rotation, so the 180 turn
            // must sit above the Animator or it is overwritten. Not on the prefab root: RabbitField spawns with its own rotation.
            var go = new GameObject("Rabbit");
            try {
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, go.transform);
            visual.transform.localRotation = Quaternion.Euler(0, 180, 0) * visual.transform.localRotation;
            var animator = visual.GetComponent<Animator>(); if (!animator) animator = visual.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.avatar = AssetDatabase.LoadAllAssetsAtPath(Fbx).OfType<Avatar>().FirstOrDefault();
            animator.applyRootMotion = true;   // locomotion clips are in place; only turns carry yaw
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; // same renderer settings as the player characters
                r.receiveShadows = true;
                if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = true;
            }
            var body = go.GetComponent<CapsuleCollider>(); if (!body) body = go.AddComponent<CapsuleCollider>();
            var b = go.GetComponentInChildren<SkinnedMeshRenderer>().bounds; // bind pose, world == prefab space here
            body.direction = 2; body.radius = 0.085f; body.height = Mathf.Max(b.size.z - 0.06f, 0.2f);
            body.center = new Vector3(0, 0.13f, b.center.z);
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, Dir + "Rabbit.prefab");
            AssetDatabase.SaveAssets();
            var nose = go.GetComponentsInChildren<Transform>().First(t => t.name == "Nose");
            Debug.Log($"[Primal] Rabbit rebuilt: {clips.Count} clips, nose at {nose.position} (should be +Z), bounds centre {b.center} size {b.size}, prefab {AssetDatabase.GetAssetPath(prefab)}");
            } finally { Object.DestroyImmediate(go); }
        }

        static AnimatorController BuildController(System.Collections.Generic.Dictionary<string, AnimationClip> c)
        {
            string path = Dir + "Rabbit.controller";
            AssetDatabase.DeleteAsset(path);
            var ac = AnimatorController.CreateAnimatorControllerAtPath(path);
            ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ac.AddParameter("Alert", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Grazing", AnimatorControllerParameterType.Bool);
            ac.AddParameter(new AnimatorControllerParameter { name = "Grounded", type = AnimatorControllerParameterType.Bool, defaultBool = true });
            ac.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("TurnLeft", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("TurnRight", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Dead", AnimatorControllerParameterType.Bool);
            var sm = ac.layers[0].stateMachine;

            var loco = ac.CreateBlendTreeInController("Locomotion", out var tree, 0);
            tree.blendType = BlendTreeType.Simple1D; tree.blendParameter = "Speed"; tree.useAutomaticThresholds = false;
            tree.AddChild(c["Idle"], 0f);
            tree.AddChild(c["Hop"], RabbitAnimationPreview.HopSpeed);
            tree.AddChild(c["Run"], RabbitAnimationPreview.RunSpeed);
            sm.defaultState = loco;
            AnimatorState S(string n, Vector3 pos) { var s = sm.AddState(n, pos); s.motion = c[n]; return s; }
            var alert = S("Alert", new Vector3(300, 0)); var graze = S("Graze", new Vector3(300, 80));
            var jump = S("Jump", new Vector3(300, 160)); var land = S("Land", new Vector3(520, 160));
            var tl = S("TurnLeft", new Vector3(300, 240)); var tr = S("TurnRight", new Vector3(300, 320));
            var hit = S("Hit", new Vector3(300, 400)); var death = S("Death", new Vector3(300, 480));

            AnimatorStateTransition T(AnimatorState a, AnimatorState b, float dur, float exit = -1)
            {
                var t = a.AddTransition(b); t.duration = dur; t.hasExitTime = exit >= 0; if (exit >= 0) t.exitTime = exit; t.hasFixedDuration = true; return t;
            }
            AnimatorStateTransition Any(AnimatorState b, float dur)
            {
                var t = sm.AddAnyStateTransition(b); t.duration = dur; t.hasFixedDuration = true; t.canTransitionToSelf = false;
                if (b != death) t.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");
                return t;
            }
            T(loco, alert, 0.2f).AddCondition(AnimatorConditionMode.If, 0, "Alert");
            T(alert, loco, 0.25f).AddCondition(AnimatorConditionMode.IfNot, 0, "Alert");
            T(alert, loco, 0.15f).AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed"); // flee straight out of alert
            var toGraze = T(loco, graze, 0.35f); toGraze.AddCondition(AnimatorConditionMode.If, 0, "Grazing"); toGraze.AddCondition(AnimatorConditionMode.Less, 0.05f, "Speed");
            T(graze, loco, 0.3f).AddCondition(AnimatorConditionMode.IfNot, 0, "Grazing");
            T(graze, loco, 0.2f).AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
            Any(jump, 0.08f).AddCondition(AnimatorConditionMode.If, 0, "Jump");
            T(jump, land, 0.04f, 1f).AddCondition(AnimatorConditionMode.If, 0, "Grounded"); // holds the airborne pose until grounded
            T(land, loco, 0.18f, 0.88f);
            Any(tl, 0.12f).AddCondition(AnimatorConditionMode.If, 0, "TurnLeft");
            Any(tr, 0.12f).AddCondition(AnimatorConditionMode.If, 0, "TurnRight");
            T(tl, loco, 0.12f, 0.9f); T(tr, loco, 0.12f, 0.9f);
            Any(hit, 0.04f).AddCondition(AnimatorConditionMode.If, 0, "Hit");
            T(hit, loco, 0.15f, 0.85f);
            Any(death, 0.08f).AddCondition(AnimatorConditionMode.If, 0, "Dead");
            T(death, loco, 0.3f).AddCondition(AnimatorConditionMode.IfNot, 0, "Dead"); // development revive only
            EditorUtility.SetDirty(ac);
            return ac;
        }

        [MenuItem("Primal/Wildlife/Place Test Rabbit In Game Scene")]
        public static void PlaceTestRabbit()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != "Assets/Scenes/Game.unity") scene = EditorSceneManager.OpenScene("Assets/Scenes/Game.unity");
            var old = GameObject.Find("Test Rabbit"); if (old) Object.DestroyImmediate(old);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Dir + "Rabbit.prefab");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            go.name = "Test Rabbit";
            var spawn = GameObject.Find("Spawn 1");
            var p = spawn ? spawn.transform.position : Vector3.zero;
            go.transform.SetPositionAndRotation(p + new Vector3(1.2f, 0, 2.4f), Quaternion.Euler(0, 200, 0));
            go.AddComponent<RabbitAnimationPreview>();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Primal] Test Rabbit placed at " + go.transform.position);
        }
    }
}

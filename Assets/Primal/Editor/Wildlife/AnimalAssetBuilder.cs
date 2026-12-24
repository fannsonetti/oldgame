using System.Collections.Generic;
using System.Linq;
using Primal.Gameplay;
using Primal.Wildlife;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Builds the wolf's prefab and controller from whatever clips its FBX holds (re-run after new clips arrive), and
    /// creates any missing species asset. Existing species assets are never overwritten: they are where tuning lives.
    /// </summary>
    public static class AnimalAssetBuilder
    {
        const string WolfDir = "Assets/Art/Wildlife/Wolf/", ChickenDir = "Assets/Art/Wildlife/Chicken/", SpeciesDir = "Assets/Primal/Resources/Wildlife";

        [MenuItem("Primal/Wildlife/Rebuild Wolf Assets And Species")]
        public static void Build()
        {
            if (!AssetDatabase.IsValidFolder(SpeciesDir)) AssetDatabase.CreateFolder("Assets/Primal/Resources", "Wildlife");
            var wolf = Species("Wolf", Wolf);
            wolf.prefab = Prefab("Wolf", WolfDir, "wolf_tex.png", wolf.animation);
            EditorUtility.SetDirty(wolf);
            var rabbit = Species("Rabbit", Rabbit);
            rabbit.prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Wildlife/Rabbit/Rabbit.prefab");
            EditorUtility.SetDirty(rabbit);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Chicken.fbx holds both sexes on one rig: the prefab shows the hen's material, ChickenLook swaps in the rooster.</summary>
        [MenuItem("Primal/Wildlife/Rebuild Chicken Assets And Species")]
        public static void BuildChicken()
        {
            var chicken = Species("Chicken", Chicken);
            var prefab = Prefab("Chicken", ChickenDir, "chicken_hen_tex.png", chicken.animation);
            var rooster = AssetDatabase.LoadAssetAtPath<Material>(ChickenDir + "Chicken_Rooster_MAT.mat");
            if (!rooster) { rooster = new Material(Shader.Find("Primal/PS1 Lit")); AssetDatabase.CreateAsset(rooster, ChickenDir + "Chicken_Rooster_MAT.mat"); }
            rooster.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(ChickenDir + "chicken_rooster_tex.png");
            EditorUtility.SetDirty(rooster);
            var root = PrefabUtility.LoadPrefabContents(AssetDatabase.GetAssetPath(prefab));
            try
            {
                var look = root.AddComponent<ChickenLook>();
                foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (r.name == "Chicken_Hen") look.hen = r; else if (r.name == "Chicken_Rooster") { look.rooster = r; r.enabled = false; }
                look.roosterMaterial = rooster;
                chicken.prefab = PrefabUtility.SaveAsPrefabAsset(root, AssetDatabase.GetAssetPath(prefab));
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            EditorUtility.SetDirty(chicken);
            AssetDatabase.SaveAssets();
        }

        internal static AnimalSpecies Species(string name, System.Action<AnimalSpecies> defaults)
        {
            string path = $"{SpeciesDir}/{name}.asset";
            var species = AssetDatabase.LoadAssetAtPath<AnimalSpecies>(path);
            if (species) return species;
            species = ScriptableObject.CreateInstance<AnimalSpecies>();
            species.displayName = name; defaults(species);
            AssetDatabase.CreateAsset(species, path);
            return species;
        }

        /// <summary>
        /// Makes a body die as a ragdoll and nothing else: limp at once, solid out to its skin, legs that fold only the way they bend, a neck and tail
        /// that drop. Leg limits (degrees back, forward from how it stands) are what the clips use, lying down included.
        /// </summary>
        internal static void Limp(string name, AnimalSpecies.BodyConfig body)
        {
            body.ragdoll = body.solidSkin = true; body.ragdollAfter = 0;
            Vector2 Bend(string bone) => name == "Chicken" ? bone switch { "Thigh" => new Vector2(-20, 110), "Shin" => new Vector2(-90, 55), "Tarsus" => new Vector2(-80, 60), _ => Vector2.zero }
                : name == "Rabbit" ? bone switch { "Thigh" => new Vector2(-65, 65), "Shin" => new Vector2(-40, 100), "Foot" => new Vector2(-95, 20), "UpperArm" => new Vector2(-90, 90), "Forearm" => new Vector2(-80, 90), _ => Vector2.zero }
                : bone switch { "UpperArm" => new Vector2(-65, 65), "Forearm" => new Vector2(-30, 145), "Cannon" => new Vector2(-140, 15), "Thigh" => new Vector2(-40, 95), "Shin" => new Vector2(-100, 25), "HindCannon" => new Vector2(-30, 100), _ => Vector2.zero };
            foreach (var box in body.hitboxes)
            {
                string bone = box.bone.Split('.')[0]; box.bend = Bend(bone);
                if (box.bend != Vector2.zero) { bool upper = bone == "UpperArm" || bone == "Thigh"; box.twist = upper ? 15 : 6; box.swing = upper ? 25 : 10; }
                else if (bone == "Head") box.swing = 60;
                else if (bone == "Wing") box.swing = 85;
            }
            Neck(body);
        }

        /// <summary>A neck hangs down as far as it likes, but tips back only a little: without this a running animal's head is flung up as its chest drops.</summary>
        internal static void Neck(AnimalSpecies.BodyConfig body)
        {
            bool bird = System.Array.Exists(body.hitboxes, b => b.bone.StartsWith("Tarsus"));
            foreach (var box in body.hitboxes)
                if (box.bone.StartsWith("Neck")) { box.bend = new Vector2(-90, 10); box.twist = 20; box.swing = 35; }
                else if (box.bone == "Head" && !bird) { box.bend = new Vector2(-60, 25); box.twist = 25; box.swing = 30; }   // a bird's folds right up along its neck
        }

        /// <summary>control: builds the controller instead of <see cref="Controller"/>, for a body the shared states do not suit.</summary>
        internal static GameObject Prefab(string name, string dir, string texture, AnimalSpecies.AnimationConfig speeds,
            System.Func<string, Dictionary<string, AnimationClip>, AnimatorController> control = null)
        {
            string fbx = dir + name + ".fbx";
            AssetDatabase.ImportAsset(fbx, ImportAssetOptions.ForceUpdate);
            var clips = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToDictionary(c => c.name);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(dir + name + "_MAT.mat");
            if (!mat) { mat = new Material(Shader.Find("Primal/PS1 Lit")); AssetDatabase.CreateAsset(mat, dir + name + "_MAT.mat"); }
            mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + texture);
            EditorUtility.SetDirty(mat);
            var controller = control != null ? control(dir + name + ".controller", clips) : Controller(dir + name + ".controller", clips, speeds);
            // an unanimated root + the FBX turned about: Blender front (-Y) imports as -Z, the game expects the nose on +Z
            var root = new GameObject(name);
            try
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(fbx), root.transform);
                visual.transform.localRotation = Quaternion.Euler(0, 180, 0) * visual.transform.localRotation;
                var animator = visual.GetComponent<Animator>(); if (!animator) animator = visual.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.avatar = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Avatar>().FirstOrDefault();
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // hurtboxes ride the bones, seen or not
                foreach (var r in root.GetComponentsInChildren<Renderer>())
                {
                    r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; r.receiveShadows = true;
                    if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = true;
                }
                return PrefabUtility.SaveAsPrefabAsset(root, dir + name + ".prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }

        // Idle/Walk/Run are required. Everything else is used when present: WalkInjured, RunInjured, Crawl, Eat or Graze,
        // Drink, Rest (with LieDown/StandUp), Alert, Hit, Collapse, DownedIdle, Death.
        internal static AnimatorController Controller(string path, Dictionary<string, AnimationClip> c, AnimalSpecies.AnimationConfig speeds)
        {
            AssetDatabase.DeleteAsset(path);
            var ac = AnimatorController.CreateAnimatorControllerAtPath(path);
            AnimationClip Clip(params string[] names) => names.Where(c.ContainsKey).Select(n => c[n]).FirstOrDefault();
            void Param(string n, AnimatorControllerParameterType type) => ac.AddParameter(n, type);
            Param("Speed", AnimatorControllerParameterType.Float); Param("Injury", AnimatorControllerParameterType.Float);
            Param("Dead", AnimatorControllerParameterType.Bool);

            var loco = ac.CreateBlendTreeInController("Locomotion", out var injury, 0);
            injury.blendType = BlendTreeType.Simple1D; injury.blendParameter = "Injury"; injury.useAutomaticThresholds = false;
            void Gait(float at, AnimationClip walk, AnimationClip run)
            {
                var tree = injury.CreateBlendTreeChild(at);
                tree.blendType = BlendTreeType.Simple1D; tree.blendParameter = "Speed"; tree.useAutomaticThresholds = false;
                tree.AddChild(c["Idle"], 0); tree.AddChild(walk, speeds.walkClipSpeed); tree.AddChild(run, speeds.runClipSpeed);
            }
            Gait(0, c["Walk"], c["Run"]);
            Gait(1, Clip("WalkInjured", "Walk"), Clip("RunInjured", "Run"));
            if (c.ContainsKey("Crawl")) Gait(2, c["Crawl"], c["Crawl"]);
            var sm = ac.layers[0].stateMachine; sm.defaultState = loco;

            AnimatorStateTransition Fixed(AnimatorStateTransition t, float duration) { t.duration = duration; t.hasFixedDuration = true; t.hasExitTime = false; return t; }
            AnimatorState State(string name, AnimationClip clip) { var s = sm.AddState(name); s.motion = clip; return s; }
            void Then(AnimatorState a, AnimatorState b) { var t = Fixed(a.AddTransition(b), .2f); t.hasExitTime = true; t.exitTime = .92f; }
            // a held pose, with optional one-shot clips on the way in and out
            void Held(string state, string parameter, AnimationClip clip, AnimationClip into = null, AnimationClip outOf = null)
            {
                if (!clip) return;
                Param(parameter, AnimatorControllerParameterType.Bool);
                var s = State(state, clip);
                var first = into ? State(state + "In", into) : s;
                Fixed(loco.AddTransition(first), .35f).AddCondition(AnimatorConditionMode.If, 0, parameter);
                if (into) Then(first, s);
                var leave = outOf ? State(state + "Out", outOf) : loco;
                Fixed(s.AddTransition(leave), .3f).AddCondition(AnimatorConditionMode.IfNot, 0, parameter);
                if (outOf) Then(leave, loco);
            }
            Held("Eat", "Grazing", Clip("Eat", "Graze"));
            Held("Drink", "Drinking", Clip("Drink"));
            Held("Rest", "Resting", Clip("Rest"), Clip("LieDown"), Clip("StandUp"));
            Held("Alert", "Alert", Clip("Alert"), Clip("Startle"));   // the startled jump, where a species has one
            // from any state, so a bite starts on time out of the watchful pause between bites
            foreach (var (name, parameter) in new[] { ("Attack", "Attacking"), ("LegBite", "LegBiting") })
            {
                if (!c.ContainsKey(name)) continue;
                Param(parameter, AnimatorControllerParameterType.Bool);
                var attack = State(name, c[name]);
                var t = Fixed(sm.AddAnyStateTransition(attack), .1f); t.canTransitionToSelf = false; t.AddCondition(AnimatorConditionMode.If, 0, parameter);
                Fixed(attack.AddTransition(loco), .15f).AddCondition(AnimatorConditionMode.IfNot, 0, parameter);
            }
            Param("Downed", AnimatorControllerParameterType.Bool);
            var death = State("Death", c["Death"]);
            // until a DownedIdle clip exists a crippled animal topples and lies as in death
            var downed = State("Downed", Clip("DownedIdle", "Death"));
            var collapse = c.ContainsKey("Collapse") ? State("Collapse", c["Collapse"]) : null;
            if (collapse) Then(collapse, downed);
            // entered from each standing state rather than from Any, so a collapse is not restarted once it is down
            Fixed(loco.AddTransition(collapse ? collapse : downed), .3f).AddCondition(AnimatorConditionMode.If, 0, "Downed");
            Fixed(downed.AddTransition(loco), .6f).AddCondition(AnimatorConditionMode.IfNot, 0, "Downed");
            foreach (var child in sm.states)
            {
                var other = child.state; if (other == loco || other == downed || other == collapse || other == death) continue;
                Fixed(other.AddTransition(collapse ? collapse : downed), .3f).AddCondition(AnimatorConditionMode.If, 0, "Downed");
            }
            if (c.ContainsKey("Hit"))
            {
                Param("Hit", AnimatorControllerParameterType.Trigger);
                var hit = State("Hit", c["Hit"]);
                var t = Fixed(sm.AddAnyStateTransition(hit), .08f);
                t.AddCondition(AnimatorConditionMode.If, 0, "Hit"); t.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead"); t.AddCondition(AnimatorConditionMode.IfNot, 0, "Downed");
                var back = Fixed(hit.AddTransition(loco), .15f); back.hasExitTime = true; back.exitTime = .85f;
                Fixed(hit.AddTransition(collapse ? collapse : downed), .3f).AddCondition(AnimatorConditionMode.If, 0, "Downed");
            }
            var die = Fixed(sm.AddAnyStateTransition(death), .1f); die.canTransitionToSelf = false; die.AddCondition(AnimatorConditionMode.If, 0, "Dead");
            EditorUtility.SetDirty(ac);
            return ac;
        }

        // ---------- first values of each species ----------

        static void Rabbit(AnimalSpecies s)
        {
            s.networkId = 0;
            s.population = new AnimalSpecies.PopulationConfig { count = 14, maximumBodies = 10, respawnSeconds = 45, spawnMin = 10, spawnMax = 45, territory = 40, leftBehind = 150 };
            s.anatomy.regions = new[] { new AnimalSpecies.Region { name = "Body", kind = AnimalRegionKind.Body, health = 1 } }; // one hit
            s.behaviour = new AnimalSpecies.BehaviourConfig { temperament = AnimalSpecies.Temperament.Skittish, hunted = true, fleesPredators = true };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = RabbitAnimationPreview.HopSpeed, runClipSpeed = RabbitAnimationPreview.RunSpeed };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = 2, gatherTime = .9f, radius = .3f };
        }

        // A Tier I bird: one pool and a ragdoll like the rabbit, flocks only in grassland, flees people and hunters alike.
        // Real hen size: the model is exported ×1.25 (chicken_build.GAME_SCALE); radii below were measured at ×1.
        const float Size = 1.25f;
        static void Chicken(AnimalSpecies s)
        {
            s.networkId = 2;
            s.population = new AnimalSpecies.PopulationConfig
            {
                count = 18, maximumBodies = 6, respawnSeconds = 90, spawnMin = 12, spawnMax = 45, territory = 30, leftBehind = 150, spread = true,
                packMin = 2, packMax = 4, loneChance = .1f, packSpacing = 6, spawnWeight = 0,
                biomes = new[] { new AnimalSpecies.BiomeRule { biome = "Grassland", weight = 1, packMin = 2, packMax = 4, loneChance = .1f } },
            };
            s.anatomy.regions = new[] { new AnimalSpecies.Region { name = "Body", kind = AnimalRegionKind.Body, health = 1 } }; // one hit
            AnimalSpecies.Hitbox Box(string bone, string to, float radius, float mass, float twist, float swing) =>
                new AnimalSpecies.Hitbox { bone = bone, to = to, radius = radius * Size, mass = mass * Size * Size * Size, twist = twist, swing = swing };
            var boxes = new List<AnimalSpecies.Hitbox>
            {
                Box("Pelvis", "Spine", .075f, .5f, 0, 0), Box("Spine", "Neck1", .07f, .45f, 10, 15),
                Box("Neck1", "Neck2", .025f, .06f, 20, 35), Box("Neck2", "Head", .022f, .06f, 25, 40),
            };
            foreach (var side in new[] { ".L", ".R" })
            {
                boxes.Add(Box("Wing" + side, "WingTip" + side, .03f, .06f, 10, 25));
                boxes.Add(Box("Thigh" + side, "Shin" + side, .025f, .08f, 10, 45)); boxes.Add(Box("Shin" + side, "Tarsus" + side, .016f, .05f, 5, 45));
                boxes.Add(Box("Tarsus" + side, "Toe" + side, .01f, .03f, 5, 35));
            }
            s.body = new AnimalSpecies.BodyConfig { hitboxes = boxes.ToArray(), localHits = false, hitRadius = .25f, hitHeight = .25f };
            Limp(s.displayName, s.body);
            s.movement = new AnimalSpecies.MovementConfig { walkSpeed = .375f, runSpeed = 3.2f, turnSpeed = 480, castHeight = .25f, castRadius = .1f, castDistance = .56f };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = .375f, runClipSpeed = 2.5f };
            s.behaviour = new AnimalSpecies.BehaviourConfig
            {
                idle = new AnimalSpecies.Pastime(1, 2, 5), wander = new AnimalSpecies.Pastime(1.2f, 2, 6), eat = new AnimalSpecies.Pastime(1.6f, 3, 8),
                wanderTurn = 120, crouching = 2, still = 3, walking = 5, sprinting = 9, alertRange = 1.6f, fleesPredators = true, hunted = true, rushRange = 3,
                fleeMinimum = 1.5f, fleeMaximum = 3, fleeScatter = 40,
            };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = 1, gatherTime = .8f, radius = .3f };
            CarcassPart Part(string name, string label, string attach, float meat, float thickness, float fat, int bones, float swing, float twist,
                int organs = 0, int animalFat = 0, bool secured = false) =>
                new CarcassPart { name = name, label = label, attach = attach, meat = meat, thickness = thickness, fat = fat, bones = bones, swing = swing, twist = twist, organs = organs, animalFat = animalFat, secured = secured };
            s.carcass = new CarcassConfig
            {
                wholeModel = "Items/ChickenWhole_PS1", skinnedModel = "Items/ChickenSkinned_PS1", pluckedModel = "Items/ChickenPlucked_PS1",
                wholeTexture = "Items/ChickenWholeFeathers", pluckedTexture = "Items/ChickenPluckedSkin", hook = "Hook_Rabbit",
                weight = 2.5f, edibleWhole = true, feathers = 6, pluckSeconds = 5, cutSeconds = 1, meatTexture = "Items/ChickenMeat",
                chunkMeat = .12f, organMeat = .06f, nutrition = .6f,
                parts = new[]
                {
                    Part("Carcass", "Carcass", "", .12f, .06f, .08f, 2, 0, 0, organs: 1, animalFat: 2),
                    Part("Breast", "Breast", "Carcass", .30f, .05f, .05f, 0, 10, 5),
                    Part("HeadNeck", "Head and neck", "Carcass", .04f, .025f, .05f, 1, 40, 20),
                    Part("Wing_L", "Wing", "Carcass", .05f, .025f, .1f, 0, 40, 15), Part("Wing_R", "Wing", "Carcass", .05f, .025f, .1f, 0, 40, 15),
                    Part("Thigh_L", "Thigh", "Carcass", .10f, .04f, .12f, 0, 35, 10), Part("Thigh_R", "Thigh", "Carcass", .10f, .04f, .12f, 0, 35, 10),
                    Part("Drumstick_L", "Drumstick", "Thigh_L", .08f, .035f, .08f, 0, 40, 10), Part("Drumstick_R", "Drumstick", "Thigh_R", .08f, .035f, .08f, 0, 40, 10),
                    Part("Foot_L", "Foot", "Drumstick_L", .02f, .015f, 0, 0, 30, 10, secured: true), Part("Foot_R", "Foot", "Drumstick_R", .02f, .015f, 0, 0, 30, 10, secured: true),
                },
                // Tier I: two breasts, two legs and the carcass that is left
                pieces = new[]
                {
                    new CarcassPiece { name = "Breast", label = "Breast", parts = new[] { "Breast" }, count = 2 },
                    new CarcassPiece { name = "Leg_L", label = "Leg", parts = new[] { "Thigh_L", "Drumstick_L", "Foot_L" } },
                    new CarcassPiece { name = "Leg_R", label = "Leg", parts = new[] { "Thigh_R", "Drumstick_R", "Foot_R" } },
                    new CarcassPiece { name = "Frame", label = "Carcass", parts = new[] { "Carcass", "HeadNeck", "Wing_L", "Wing_R" } },
                },
            };
        }

        static void Wolf(AnimalSpecies s)
        {
            s.networkId = 1;
            s.population = new AnimalSpecies.PopulationConfig { count = 3, maximumBodies = 4, respawnSeconds = 240, spawnMin = 35, spawnMax = 80, territory = 60, leftBehind = 180 };
            s.anatomy = new AnimalSpecies.AnatomyConfig
            {
                wounds = true,
                regions = new[]
                {
                    new AnimalSpecies.Region { name = "Head", kind = AnimalRegionKind.Head, health = 120 },
                    new AnimalSpecies.Region { name = "Torso", kind = AnimalRegionKind.Torso, health = 100, resistance = 1.1f },
                    new AnimalSpecies.Region { name = "Legs", kind = AnimalRegionKind.Mobility, health = 70, vital = false, fractureDamage = 18 },
                },
            };
            AnimalSpecies.Hitbox Box(string bone, string to, float radius, int region, float mass, float twist, float swing, float reach = 1) =>
                new AnimalSpecies.Hitbox { bone = bone, to = to, radius = radius, region = region, mass = mass, twist = twist, swing = swing, reach = reach };
            var boxes = new List<AnimalSpecies.Hitbox>
            {
                // parents before children: each joins the nearest listed bone above it
                Box("Pelvis", "Spine", .2f, 1, 10, 0, 0), Box("Spine", "Chest", .21f, 1, 9, 10, 15), Box("Chest", "Neck", .22f, 1, 12, 10, 15),
                Box("Neck", "Head", .13f, 1, 4, 20, 35), Box("Head", "Jaw", .12f, 0, 4, 25, 30, 2.5f),
            };
            foreach (var side in new[] { ".L", ".R" })
            {
                boxes.Add(Box("UpperArm" + side, "Forearm" + side, .085f, 2, 3, 10, 40)); boxes.Add(Box("Forearm" + side, "Paw" + side, .06f, 2, 1.5f, 5, 40));
                boxes.Add(Box("Thigh" + side, "Shin" + side, .095f, 2, 3.5f, 10, 40)); boxes.Add(Box("Shin" + side, "Foot" + side, .065f, 2, 1.5f, 5, 40));
            }
            s.body = new AnimalSpecies.BodyConfig { hitboxes = boxes.ToArray(), hitRadius = .5f, hitHeight = .6f, recoil = 14 };
            Limp(s.displayName, s.body);
            s.movement = new AnimalSpecies.MovementConfig { walkSpeed = .7f, runSpeed = 5.4f, crawlSpeed = .2f, turnSpeed = 240, injuredSpeedFloor = .35f, castHeight = .55f, castRadius = .25f, castDistance = 1.3f, slopeLength = 1.2f, arcTurns = true };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = .7f, runClipSpeed = 3, injuredWalkClipSpeed = .5f, injuredRunClipSpeed = 2, crawlClipSpeed = .2f, hitClipDamage = 15 };
            s.behaviour = new AnimalSpecies.BehaviourConfig
            {
                idle = new AnimalSpecies.Pastime(2, 3, 7), wander = new AnimalSpecies.Pastime(3, 5, 12), rest = new AnimalSpecies.Pastime(1, 8, 18),
                eat = new AnimalSpecies.Pastime(.5f, 2, 5), drink = new AnimalSpecies.Pastime(.5f, 4, 8),
                wanderTurn = 110, crouching = 5, still = 9, walking = 14, sprinting = 22, alertRange = 1.6f, fleeMinimum = 3, fleeMaximum = 6, fleeScatter = 30,
                temperament = AnimalSpecies.Temperament.Opportunistic, huntsWildlife = true, aggroRadius = 14, legBiteChance = .5f,
            };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = 5, gatherTime = 1.2f, radius = .5f };
        }
    }
}

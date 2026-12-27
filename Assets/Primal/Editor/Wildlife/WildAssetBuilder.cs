using System.Collections.Generic;
using System.Linq;
using Primal.Gameplay;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Fox, ibex, desert monitor, ostrich and rattlesnake. Rebuilds prefabs and controllers from the FBXs that
    /// Modeling/Animals/Wildlife/animate.py writes to Assets/Art/Wildlife; species assets are made once, then tuned there.
    /// All five start with a population of 0: they appear only when spawned by hand until biomes and numbers are agreed.
    /// </summary>
    public static class WildAssetBuilder
    {
        [MenuItem("Primal/Wildlife/Rebuild Fox, Ibex, Monitor, Ostrich And Rattlesnake")]
        public static void Build()
        {
            Make("Fox", Fox); Make("Ibex", Ibex); Make("Monitor", Monitor); Make("Ostrich", Ostrich); Make("Rattlesnake", Rattlesnake, SnakeController);
            AssetDatabase.SaveAssets();
        }

        internal static void Make(string name, System.Action<AnimalSpecies> defaults, System.Func<string, Dictionary<string, AnimationClip>, AnimatorController> control = null)
        {
            string dir = $"Assets/Art/Wildlife/{name}/";
            var species = AnimalAssetBuilder.Species(name, defaults);
            var prefab = AnimalAssetBuilder.Prefab(name, dir, name.ToLowerInvariant() + "_tex.png", species.animation, control);
            var root = PrefabUtility.LoadPrefabContents(AssetDatabase.GetAssetPath(prefab));
            try
            {
                // the FBX's own pose is a frame of its first clip: stand it as it idles
                var animator = root.GetComponentInChildren<Animator>();
                AssetDatabase.LoadAllAssetsAtPath(dir + name + ".fbx").OfType<AnimationClip>().First(c => c.name == "Idle").SampleAnimation(animator.gameObject, 0);
                // the head's hitbox needs a bone to reach to: a marker on the muzzle, the mesh's foremost point
                var body = root.GetComponentInChildren<SkinnedMeshRenderer>(); var head = root.GetComponentsInChildren<Transform>().First(t => t.name == "Head");
                var baked = new Mesh(); body.BakeMesh(baked, true);
                var nose = baked.vertices.Select(v => body.transform.TransformPoint(v)).OrderByDescending(p => p.z).First();
                Object.DestroyImmediate(baked);
                var tip = new GameObject("HeadTip").transform; tip.SetParent(head, false); tip.position = Vector3.Lerp(head.position, nose, .85f);
                root.AddComponent<Animal>();
                if (control == SnakeController) root.AddComponent<SnakeAnimationDriver>();
                species.prefab = PrefabUtility.SaveAsPrefabAsset(root, AssetDatabase.GetAssetPath(prefab));
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            EditorUtility.SetDirty(species);
        }

        // ---------- the rattlesnake: at rest it is coiled, and it must uncoil before it can travel. It strikes and flinches from either shape ----------
        static AnimatorController SnakeController(string path, Dictionary<string, AnimationClip> c)
        {
            AssetDatabase.DeleteAsset(path);
            var ac = AnimatorController.CreateAnimatorControllerAtPath(path);
            ac.AddParameter("Speed", AnimatorControllerParameterType.Float); ac.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            foreach (var flag in new[] { "Alert", "Attacking", "Dead", "Stretched" }) ac.AddParameter(flag, AnimatorControllerParameterType.Bool);
            var sm = ac.layers[0].stateMachine;
            AnimatorState State(string name) { var s = sm.AddState(name); s.motion = c[name]; return s; }
            AnimatorState idle = State("Idle"), alert = State("Alert"), attack = State("Attack"), hit = State("Hit"), death = State("Death"),
                uncoil = State("Uncoil"), walk = State("Walk"), coil = State("Coil"), stretched = State("DeathStretched"),
                attackOut = State("AttackStretched"), hitOut = State("HitStretched");
            sm.defaultState = idle;
            AnimatorStateTransition Go(AnimatorState from, AnimatorState to, float duration, float exit = 0)
            {
                var t = from.AddTransition(to); t.hasFixedDuration = true; t.duration = duration; t.hasExitTime = exit > 0; t.exitTime = exit;
                return t;
            }
            const float Still = .02f;
            foreach (var coiled in new[] { idle, alert, attack, hit }) Go(coiled, death, .1f).AddCondition(AnimatorConditionMode.If, 0, "Dead");
            foreach (var laid in new[] { uncoil, walk, coil, attackOut, hitOut }) Go(laid, stretched, .15f).AddCondition(AnimatorConditionMode.If, 0, "Dead");
            foreach (var coiled in new[] { idle, alert, hit }) Go(coiled, attack, .06f).AddCondition(AnimatorConditionMode.If, 0, "Attacking");
            foreach (var coiled in new[] { idle, alert, attack }) Go(coiled, hit, .06f).AddCondition(AnimatorConditionMode.If, 0, "Hit");
            foreach (var laid in new[] { walk, hitOut }) Go(laid, attackOut, .12f).AddCondition(AnimatorConditionMode.If, 0, "Attacking");
            foreach (var laid in new[] { walk, attackOut }) Go(laid, hitOut, .06f).AddCondition(AnimatorConditionMode.If, 0, "Hit");
            foreach (var between in new[] { uncoil, coil })                            // half way from one to the other: whichever is nearer
                foreach (var (flag, coiled, laid) in new[] { ("Hit", hit, hitOut), ("Attacking", attack, attackOut) })
                {
                    var t = Go(between, laid, .15f); t.AddCondition(AnimatorConditionMode.If, 0, flag); t.AddCondition(AnimatorConditionMode.If, 0, "Stretched");
                    t = Go(between, coiled, .15f); t.AddCondition(AnimatorConditionMode.If, 0, flag); t.AddCondition(AnimatorConditionMode.IfNot, 0, "Stretched");
                }
            // both end on Walk's first frame, which Coil starts on
            var on = Go(attackOut, walk, .1f); on.AddCondition(AnimatorConditionMode.IfNot, 0, "Attacking"); on.AddCondition(AnimatorConditionMode.Greater, Still, "Speed");
            Go(attackOut, coil, .1f).AddCondition(AnimatorConditionMode.IfNot, 0, "Attacking");
            Go(hitOut, walk, .1f, .85f).AddCondition(AnimatorConditionMode.Greater, Still, "Speed");
            Go(hitOut, coil, .1f, .85f);
            Go(attack, idle, .15f).AddCondition(AnimatorConditionMode.IfNot, 0, "Attacking");
            Go(hit, idle, .15f, .85f);
            Go(idle, alert, .3f).AddCondition(AnimatorConditionMode.If, 0, "Alert");
            foreach (var coiled in new[] { idle, alert }) Go(coiled, uncoil, .15f).AddCondition(AnimatorConditionMode.Greater, Still, "Speed");
            Go(alert, idle, .3f).AddCondition(AnimatorConditionMode.IfNot, 0, "Alert");
            Go(uncoil, walk, .05f, .98f);                                              // Uncoil ends on Walk's first frame, Coil starts on it
            Go(walk, coil, .3f).AddCondition(AnimatorConditionMode.Less, Still, "Speed");
            Go(coil, idle, .05f, .98f);
            EditorUtility.SetDirty(ac);
            return ac;
        }

        // ---------- first values. Sizes are the models' (Modeling/Animals/Wildlife/*/NOTES.md); clip speeds are animate.py's ----------

        internal static AnimalSpecies.Region Region(string name, AnimalRegionKind kind, float health, bool vital = true, float fracture = 0) =>
            new AnimalSpecies.Region { name = name, kind = kind, health = health, vital = vital, fractureDamage = fracture };
        internal static AnimalSpecies.Hitbox Box(string bone, string to, float radius, int region, float mass, float twist, float swing) =>
            new AnimalSpecies.Hitbox { bone = bone, to = to, radius = radius, region = region, mass = mass, twist = twist, swing = swing };
        /// <summary>A leg bone: back and forward are how far its lower end may fold from how it stands.</summary>
        internal static AnimalSpecies.Hitbox Leg(string bone, string to, float radius, int region, float mass, float back, float forward, float twist, float swing)
        {
            var box = Box(bone, to, radius, region, mass, twist, swing); box.bend = new Vector2(back, forward); return box;
        }
        internal static AnimalSpecies.BiomeRule Biome(string name, float weight, int min = 1, int max = 1, float lone = 1) =>
            new AnimalSpecies.BiomeRule { biome = name, weight = weight, packMin = min, packMax = max, loneChance = lone };
        internal static AnimalSpecies.PopulationConfig Nowhere(params AnimalSpecies.BiomeRule[] proposed) => new AnimalSpecies.PopulationConfig
            { count = 0, maximumBodies = 3, respawnSeconds = 420, spawnMin = 35, spawnMax = 90, territory = 60, leftBehind = 200, spread = true, spawnWeight = 0, biomes = proposed };
        internal static IEnumerable<AnimalSpecies.Hitbox> Sides(System.Func<string, int, IEnumerable<AnimalSpecies.Hitbox>> side) => side(".L", 0).Concat(side(".R", 1));

        static void Fox(AnimalSpecies s)
        {
            s.networkId = 8;
            s.population = Nowhere(Biome("Temperate Woodland", .5f), Biome("Grassland", .3f), Biome("Taiga", .5f), Biome("Tundra", .2f));
            s.anatomy = new AnimalSpecies.AnatomyConfig { wounds = true, regions = new[]
            {
                Region("Head", AnimalRegionKind.Head, 35), Region("Torso", AnimalRegionKind.Torso, 40), Region("Legs", AnimalRegionKind.Mobility, 25, false, 10),
            } };
            var boxes = new List<AnimalSpecies.Hitbox>
            {
                Box("Pelvis", "Tail1", .08f, 1, 1.4f, 0, 0), Box("Spine", "Chest", .095f, 1, 1.4f, 8, 14), Box("Chest", "Neck1", .1f, 1, 1.6f, 8, 22),
                Box("Neck1", "Head", .075f, 1, .5f, 20, 60), Box("Head", "HeadTip", .055f, 0, .5f, 25, 45), Box("Tail1", "Tail3", .045f, 1, .2f, 20, 60),
            };
            boxes.AddRange(Sides((e, i) => new[]
            {
                Leg("UpperArm" + e, "Forearm" + e, .035f, 2, .25f, -90, 55, 15, 25), Leg("Forearm" + e, "Hand" + e, .025f, 2, .15f, -30, 110, 6, 8), Leg("Hand" + e, "Paw" + e, .02f, 2, .1f, -160, 15, 6, 10),
                Leg("Thigh" + e, "Shin" + e, .05f, 2, .4f, -40, 80, 15, 25), Leg("Shin" + e, "HindFoot" + e, .028f, 2, .2f, -95, 35, 6, 8), Leg("HindFoot" + e, "HindPaw" + e, .02f, 2, .1f, -50, 85, 6, 10),
            }));
            s.body = new AnimalSpecies.BodyConfig { hitboxes = boxes.ToArray(), ragdoll = true, solidSkin = true, hitRadius = .3f, hitHeight = .3f, recoil = 14 };
            AnimalAssetBuilder.Neck(s.body);
            s.movement = new AnimalSpecies.MovementConfig { walkSpeed = .75f, runSpeed = 5.4f, crawlSpeed = .15f, turnSpeed = 320, castHeight = .3f, castRadius = .12f, castDistance = .8f, slopeLength = .5f, arcTurns = true };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = .75f, runClipSpeed = 2.4f, hitClipDamage = 8 };
            s.behaviour = new AnimalSpecies.BehaviourConfig
            {
                temperament = AnimalSpecies.Temperament.Skittish, sight = 26, hearing = 18, viewAngle = 260,
                idle = new AnimalSpecies.Pastime(2, 3, 6), wander = new AnimalSpecies.Pastime(3.5f, 4, 10), eat = new AnimalSpecies.Pastime(2, 3, 8), drink = new AnimalSpecies.Pastime(.3f, 3, 6),
                wanderTurn = 110, crouching = 3, still = 6, walking = 11, sprinting = 18, alertRange = 1.7f, rushRange = 5, predatorRange = 14, fleesPredators = true, hunted = true,
                fleeMinimum = 3, fleeMaximum = 6, fleeScatter = 45,
            };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = 2, gatherTime = 1, radius = .35f };
        }

        static void Ibex(AnimalSpecies s)
        {
            s.networkId = 9;
            s.population = Nowhere(Biome("Alpine Meadow", 1, 2, 5, .2f), Biome("Mountain Rock", .6f, 1, 3, .4f));
            s.anatomy = new AnimalSpecies.AnatomyConfig { wounds = true, regions = new[]
            {
                Region("Head", AnimalRegionKind.Head, 90), Region("Neck", AnimalRegionKind.Neck, 90), Region("Torso", AnimalRegionKind.Torso, 130),
                Region("ForelegL", AnimalRegionKind.Limb, 55, false, 22), Region("ForelegR", AnimalRegionKind.Limb, 55, false, 22),
                Region("HindLegL", AnimalRegionKind.Limb, 55, false, 22), Region("HindLegR", AnimalRegionKind.Limb, 55, false, 22),
            } };
            var boxes = new List<AnimalSpecies.Hitbox>
            {
                Box("Pelvis", "Tail1", .2f, 2, 20, 0, 0), Box("Spine", "Chest", .25f, 2, 24, 8, 12), Box("Chest", "Neck1", .24f, 2, 22, 8, 16),
                Box("Neck1", "Head", .14f, 1, 7, 20, 70), Box("Head", "HeadTip", .085f, 0, 6, 25, 45),
            };
            boxes.AddRange(Sides((e, i) => new[]
            {
                Leg("UpperArm" + e, "Forearm" + e, .075f, 3 + i, 2.5f, -60, 55, 15, 25), Leg("Forearm" + e, "Cannon" + e, .06f, 3 + i, 1.3f, -30, 110, 6, 8), Leg("Cannon" + e, "Hoof" + e, .042f, 3 + i, .7f, -135, 20, 6, 10),
                Leg("Thigh" + e, "Shin" + e, .1f, 5 + i, 4, -40, 70, 15, 25), Leg("Shin" + e, "HindCannon" + e, .065f, 5 + i, 1.8f, -95, 25, 6, 8), Leg("HindCannon" + e, "HindHoof" + e, .042f, 5 + i, .8f, -55, 85, 6, 10),
            }));
            s.body = new AnimalSpecies.BodyConfig { hitboxes = boxes.ToArray(), ragdoll = true, solidSkin = true, hitRadius = .6f, hitHeight = .7f, recoil = 11 };
            AnimalAssetBuilder.Neck(s.body);
            s.movement = new AnimalSpecies.MovementConfig { walkSpeed = .85f, runSpeed = 6.6f, crawlSpeed = .2f, turnSpeed = 220, injuredSpeedFloor = .3f, injuredBelow = .97f, canRunAbove = .85f,
                castHeight = .6f, castRadius = .22f, castDistance = 1.4f, slopeLength = .85f, arcTurns = true };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = .85f, runClipSpeed = 4.4f, hitClipDamage = 14 };
            s.behaviour = new AnimalSpecies.BehaviourConfig
            {
                temperament = AnimalSpecies.Temperament.Skittish, sight = 34, hearing = 16, viewAngle = 310,
                idle = new AnimalSpecies.Pastime(2, 4, 9), wander = new AnimalSpecies.Pastime(2, 4, 10), eat = new AnimalSpecies.Pastime(4, 8, 18), drink = new AnimalSpecies.Pastime(.3f, 4, 8),
                wanderTurn = 80, crouching = 4, still = 8, walking = 14, sprinting = 22, alertRange = 1.8f, rushRange = 6, predatorRange = 18, fleesPredators = true, hunted = true,
                fleeMinimum = 4, fleeMaximum = 7, fleeScatter = 30,
            };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = 7, gatherTime = 1.4f, radius = .6f };
        }

        // Gapes at whoever comes near and bites only when rushed or hurt.
        static void Monitor(AnimalSpecies s)
        {
            s.networkId = 10;
            s.population = Nowhere(Biome("Desert Sand", .5f), Biome("Badlands", .5f), Biome("Savanna", .3f));
            s.anatomy.regions = new[] { Region("Body", AnimalRegionKind.Body, 40) };
            var boxes = new List<AnimalSpecies.Hitbox>
            {
                Box("Pelvis", "Tail1", .05f, 0, .9f, 0, 0), Box("Spine1", "Chest", .055f, 0, 1, 8, 15), Box("Chest", "Neck1", .055f, 0, .8f, 8, 15), Box("Neck1", "Head", .042f, 0, .3f, 12, 25), Box("Head", "HeadTip", .035f, 0, .3f, 15, 25),
                Box("Tail1", "Tail4", .04f, 0, .5f, 10, 25), Box("Tail4", "Tail7", .028f, 0, .3f, 10, 30),
            };
            boxes.AddRange(Sides((e, i) => new[]
            {
                Box("UpperArm" + e, "Forearm" + e, .024f, 0, .15f, 10, 40), Box("Forearm" + e, "Hand" + e, .018f, 0, .1f, 5, 40),
                Box("Thigh" + e, "Shin" + e, .03f, 0, .2f, 10, 40), Box("Shin" + e, "Foot" + e, .02f, 0, .12f, 5, 40),
            }));
            // low and thin: a blow only has to come close
            s.body = new AnimalSpecies.BodyConfig { hitboxes = boxes.ToArray(), localHits = false, ragdoll = true, solidSkin = true, hitRadius = .3f, hitHeight = .08f };
            s.movement = new AnimalSpecies.MovementConfig { walkSpeed = .25f, runSpeed = 1.4f, turnSpeed = 200, castHeight = .12f, castRadius = .07f, castDistance = .6f, slopeLength = .45f, arcTurns = true };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = .25f, runClipSpeed = .56f, hitClipDamage = 6 };
            s.behaviour = new AnimalSpecies.BehaviourConfig
            {
                temperament = AnimalSpecies.Temperament.Defensive, sight = 6, hearing = 3, viewAngle = 300, rushRange = 3, predatorRange = 8, fleesPredators = true,
                idle = new AnimalSpecies.Pastime(3, 4, 10), wander = new AnimalSpecies.Pastime(3, 5, 12), eat = new AnimalSpecies.Pastime(1, 3, 6), wanderTurn = 90,
                aggroRadius = 5, giveUpRadius = 7, biteReach = .95f, biteDamage = 8, biteCooldown = 2.2f, retreatHealth = .5f, leash = 10, pursuitSeconds = 6, endurance = 4, memorySeconds = 3,
                fleeMinimum = 3, fleeMaximum = 5, fleeScatter = 35,
            };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = 2, gatherTime = 1, radius = .35f };
        }

        static void Ostrich(AnimalSpecies s)
        {
            s.networkId = 11;
            s.population = Nowhere(Biome("Savanna", 1, 2, 5, .2f), Biome("Desert Sand", .15f, 1, 2, .5f));
            s.anatomy = new AnimalSpecies.AnatomyConfig { wounds = true, minimumSupportingLimbs = 2, regions = new[]
            {
                Region("Head", AnimalRegionKind.Head, 40), Region("Neck", AnimalRegionKind.Neck, 45), Region("Torso", AnimalRegionKind.Torso, 130),
                Region("Legs", AnimalRegionKind.Mobility, 70, false, 24),
            } };
            var boxes = new List<AnimalSpecies.Hitbox>
            {
                Box("Pelvis", "Tail", .31f, 2, 40, 0, 0), Box("Spine", "Neck1", .31f, 2, 35, 6, 24),
                Box("Neck1", "Neck3", .1f, 1, 4, 20, 65), Box("Neck3", "Head", .06f, 1, 3, 20, 75), Box("Head", "HeadTip", .065f, 0, 1, 25, 80),
            };
            boxes.AddRange(Sides((e, i) => new[]
            {
                Box("Wing" + e, "Hand" + e, .06f, 2, 1.5f, 15, 90),
                Leg("Thigh" + e, "Shin" + e, .15f, 3, 7, -40, 100, 15, 25), Leg("Shin" + e, "Tarsus" + e, .085f, 3, 5, -95, 70, 6, 8), Leg("Tarsus" + e, "Toe" + e, .045f, 3, 2, -20, 120, 6, 10),
            }));
            s.body = new AnimalSpecies.BodyConfig { hitboxes = boxes.ToArray(), ragdoll = true, solidSkin = true, hitRadius = .7f, hitHeight = 1.2f, recoil = 10 };
            AnimalAssetBuilder.Neck(s.body);
            s.movement = new AnimalSpecies.MovementConfig { walkSpeed = 1.3f, runSpeed = 9.5f, crawlSpeed = .2f, turnSpeed = 200, injuredSpeedFloor = .3f, castHeight = .9f, castRadius = .25f, castDistance = 1.8f, arcTurns = true };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = 1.3f, runClipSpeed = 6.6f, hitClipDamage = 14 };
            s.behaviour = new AnimalSpecies.BehaviourConfig
            {
                temperament = AnimalSpecies.Temperament.Skittish, sight = 45, hearing = 14, viewAngle = 320,
                idle = new AnimalSpecies.Pastime(2, 3, 8), wander = new AnimalSpecies.Pastime(2.5f, 5, 12), eat = new AnimalSpecies.Pastime(3, 7, 15), drink = new AnimalSpecies.Pastime(.2f, 4, 8),
                wanderTurn = 80, crouching = 6, still = 10, walking = 16, sprinting = 26, alertRange = 1.7f, rushRange = 8, predatorRange = 24, fleesPredators = true, hunted = true,
                fleeMinimum = 4, fleeMaximum = 8, fleeScatter = 30,
            };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = 9, gatherTime = 1.5f, radius = .7f };
        }

        // Stays coiled and rattles at anyone in sight; strikes only what comes within reach, never gives chase, and leaves once let alone or hurt.
        static void Rattlesnake(AnimalSpecies s)
        {
            s.networkId = 12;
            s.population = Nowhere(Biome("Desert Sand", .4f), Biome("Badlands", .6f), Biome("Dry Soil", .3f));
            s.anatomy.regions = new[] { Region("Body", AnimalRegionKind.Body, 15) };
            // limp, it is a rope of parts two vertebrae long, forward and back from the middle of the body. Joint limits are measured from the coil it
            // is spawned in, so they are wide enough to let it lie straight too
            var boxes = new List<AnimalSpecies.Hitbox>();
            void Rope(string side, string end, string on, params float[] radii)
            {
                for (int i = 0; i < radii.Length; i++)
                {
                    int at = 1 + i * 2; bool last = i == radii.Length - 1; string bone = $"Spine{side}{at:00}";
                    boxes.Add(new AnimalSpecies.Hitbox { bone = bone, to = last ? end : $"Spine{side}{at + 2:00}", radius = radii[i], mass = .1f, twist = 20, swing = 85, reach = last && side == "R" ? 2 : 1, on = i == 0 ? on : null });
                }
            }
            Rope("F", "Head", null, .023f, .023f, .023f, .022f, .021f, .02f, .018f, .015f, .014f);
            boxes.Add(Box("Head", "HeadTip", .017f, 0, .1f, 20, 50));
            Rope("R", "Rattle", "SpineF01", .022f, .021f, .02f, .018f, .015f, .013f, .01f);
            s.body = new AnimalSpecies.BodyConfig { hitboxes = boxes.ToArray(), localHits = false, ragdoll = true, selfCollision = true, hitRadius = .28f, hitHeight = .08f };   // a blow only has to come close
            s.movement = new AnimalSpecies.MovementConfig { walkSpeed = .367f, runSpeed = .8f, turnSpeed = 90, castHeight = .12f, castRadius = .06f, castDistance = .7f, slopeLength = .7f, arcTurns = true };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = .367f, runClipSpeed = .367f, hitClipDamage = 4 };
            s.behaviour = new AnimalSpecies.BehaviourConfig
            {
                temperament = AnimalSpecies.Temperament.Aggressive, sight = 5, hearing = 1, viewAngle = 360, rushRange = 0, predatorRange = 0,
                idle = new AnimalSpecies.Pastime(5, 15, 40), wander = new AnimalSpecies.Pastime(1, 8, 16), eat = new AnimalSpecies.Pastime(0), wanderTurn = 80,
                aggroRadius = .6f, biteReach = .6f, giveUpRadius = .75f, biteDamage = 18, biteCooldown = 2, retreatHealth = .99f, leash = 3, recovery = 6, memorySeconds = 2,
                fleeMinimum = 5, fleeMaximum = 8, fleeScatter = 30,
            };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = 1, gatherTime = .8f, radius = .3f };
        }
    }
}

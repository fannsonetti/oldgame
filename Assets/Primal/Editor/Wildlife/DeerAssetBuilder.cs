using System.Collections.Generic;
using System.Linq;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// White-tailed deer (a region per limb, like the horse): does in small woodland herds ("Doe") and the stag ("Stag"),
    /// alone or with a herd. Rebuilds prefabs and controllers from Modeling/Animals/Deer's rigged FBXs (copied into
    /// Assets/Art/Wildlife/Deer); species assets are made once, then tuned there.
    /// </summary>
    public static class DeerAssetBuilder
    {
        const string Dir = "Assets/Art/Wildlife/Deer/";

        [MenuItem("Primal/Wildlife/Rebuild Deer Assets And Species")]
        public static void Build()
        {
            var stag = AnimalAssetBuilder.Species("Stag", s => Defaults(s, true));
            var doe = AnimalAssetBuilder.Species("Doe", s => Defaults(s, false));
            if (!doe.population.herdLeader) doe.population.herdLeader = stag;
            stag.prefab = Prefab("Stag", stag); EditorUtility.SetDirty(stag);
            doe.prefab = Prefab("Doe", doe); EditorUtility.SetDirty(doe);
            AssetDatabase.SaveAssets();
        }

        static Material Material(string name)   // textures are point filtered by PrimalAssetPostprocessor
        {
            string path = Dir + "Deer_" + name + "_MAT.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat) { mat = new Material(Shader.Find("Primal/PS1 Lit")); AssetDatabase.CreateAsset(mat, path); }
            mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "deer_" + name.ToLowerInvariant() + ".png");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static GameObject Prefab(string sex, AnimalSpecies species)
        {
            string fbx = Dir + sex + ".fbx";
            AssetDatabase.ImportAsset(fbx, ImportAssetOptions.ForceUpdate);
            var clips = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToDictionary(c => c.name);
            var root = new GameObject(sex);
            try
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(fbx), root.transform);
                visual.transform.localRotation = Quaternion.Euler(0, 180, 0) * visual.transform.localRotation; // Blender -Y front to +Z
                var animator = visual.GetComponent<Animator>(); if (!animator) animator = visual.AddComponent<Animator>();
                animator.runtimeAnimatorController = AnimalAssetBuilder.Controller(Dir + sex + ".controller", clips, species.animation);
                animator.avatar = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Avatar>().FirstOrDefault();
                animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                foreach (var r in root.GetComponentsInChildren<Renderer>())   // the antlers are plain meshes on the head's sockets
                {
                    r.sharedMaterial = Material(r is SkinnedMeshRenderer ? sex : "Antler");
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; r.receiveShadows = true;
                }
                var body = root.GetComponentInChildren<SkinnedMeshRenderer>(); body.updateWhenOffscreen = true;

                // the head's hitbox needs a bone to reach to: a marker on the muzzle, the mesh's foremost point
                var head = root.GetComponentsInChildren<Transform>().First(t => t.name == "Head");
                var tip = new GameObject("HeadTip").transform; tip.SetParent(head, false);
                var baked = new Mesh(); body.BakeMesh(baked, true);
                var nose = baked.vertices.Select(v => body.transform.TransformPoint(v)).OrderByDescending(p => p.z).First();
                Object.DestroyImmediate(baked);
                tip.position = Vector3.Lerp(head.position, nose, .85f);
                root.AddComponent<Animal>();
                return PrefabUtility.SaveAsPrefabAsset(root, Dir + sex + ".prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }

        // ---------- first values (Odocoileus virginianus: stag .98 m at the withers, ~90 kg; doe .86 m, ~60 kg) ----------
        static void Defaults(AnimalSpecies s, bool stag)
        {
            float size = stag ? 1 : .875f, k = stag ? 1 : .67f;   // length and weight against the stag's
            float tough = stag ? 1 : .8f;
            s.networkId = (byte)(stag ? 6 : 7);
            AnimalSpecies.BiomeRule Biome(string name, float weight, int min, int max, float lone) =>
                new AnimalSpecies.BiomeRule { biome = name, weight = weight, packMin = min, packMax = max, loneChance = lone };
            s.population = new AnimalSpecies.PopulationConfig
            {
                count = stag ? 2 : 10, maximumBodies = stag ? 2 : 3, respawnSeconds = 420, spawnMin = 35, spawnMax = 90, territory = 60, leftBehind = 200, spread = true,
                packMin = stag ? 1 : 2, packMax = stag ? 1 : 4, loneChance = stag ? 1 : .15f, packSpacing = 8, spawnWeight = 0, leaderChance = stag ? 0 : .4f,
                // forest animals that come out to feed at its edge
                biomes = stag ? new[] { Biome("Temperate Woodland", 1, 1, 1, 1), Biome("Grassland", .12f, 1, 1, 1) }
                    : new[] { Biome("Temperate Woodland", 1, 2, 4, .15f), Biome("Grassland", .12f, 2, 3, .15f) },
            };
            AnimalSpecies.Region Region(string name, AnimalRegionKind kind, float health, bool vital = true, float fracture = 0) =>
                new AnimalSpecies.Region { name = name, kind = kind, health = health * tough, vital = vital, fractureDamage = fracture * tough };
            s.anatomy = new AnimalSpecies.AnatomyConfig
            {
                wounds = true,
                regions = new[]
                {
                    Region("Head", AnimalRegionKind.Head, 75), Region("Neck", AnimalRegionKind.Neck, 90), Region("Torso", AnimalRegionKind.Torso, 130),
                    Region("ForelegL", AnimalRegionKind.Limb, 55, false, 20), Region("ForelegR", AnimalRegionKind.Limb, 55, false, 20),
                    Region("HindLegL", AnimalRegionKind.Limb, 55, false, 20), Region("HindLegR", AnimalRegionKind.Limb, 55, false, 20),
                },
            };
            AnimalSpecies.Hitbox Box(string bone, string to, float radius, int region, float mass, float twist, float swing) =>
                new AnimalSpecies.Hitbox { bone = bone, to = to, radius = radius * size, region = region, mass = mass * k, twist = twist, swing = swing };
            var boxes = new List<AnimalSpecies.Hitbox>
            {
                // parents before children
                Box("Pelvis", "Spine", .17f, 2, 18, 0, 0), Box("Spine", "Chest", .18f, 2, 18, 8, 12), Box("Chest", "Neck1", .18f, 2, 18, 8, 12),
                Box("Neck1", "Neck2", .09f, 1, 4, 15, 30), Box("Neck2", "Head", .075f, 1, 3, 15, 30), Box("Head", "HeadTip", .075f, 0, 4, 20, 30),
            };
            for (int i = 0; i < 2; i++)
            {
                string side = i == 0 ? ".L" : ".R";
                boxes.Add(Box("UpperArm" + side, "Forearm" + side, .06f, 3 + i, 2.5f, 8, 35)); boxes.Add(Box("Forearm" + side, "Cannon" + side, .04f, 3 + i, 1.2f, 5, 40));
                boxes.Add(Box("Cannon" + side, "Pastern" + side, .028f, 3 + i, .7f, 5, 40));
                boxes.Add(Box("Thigh" + side, "Shin" + side, .08f, 5 + i, 3.5f, 8, 35)); boxes.Add(Box("Shin" + side, "HindCannon" + side, .045f, 5 + i, 1.5f, 5, 40));
                boxes.Add(Box("HindCannon" + side, "HindPastern" + side, .028f, 5 + i, .8f, 5, 40));
            }
            s.body = new AnimalSpecies.BodyConfig { hitboxes = boxes.ToArray(), hitRadius = .55f * size, hitHeight = .75f * size, recoil = 12 };
            AnimalAssetBuilder.Limp(s.displayName, s.body);
            s.movement = new AnimalSpecies.MovementConfig { walkSpeed = .95f * size, runSpeed = stag ? 7 : 6.8f, crawlSpeed = .2f, turnSpeed = 210, injuredSpeedFloor = .3f,
                injuredBelow = .97f, canRunAbove = .85f, // mobility averages the four legs: one broken (.84) or ruined (.75) ends the run
                castHeight = .6f * size, castRadius = .2f, castDistance = 1.5f, slopeLength = 1.1f * size, arcTurns = true };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = .95f * size, runClipSpeed = 7 * size, injuredWalkClipSpeed = .65f * size, injuredRunClipSpeed = 3.2f * size, hitClipDamage = 14 };
            s.behaviour = new AnimalSpecies.BehaviourConfig
            {
                temperament = AnimalSpecies.Temperament.Skittish,
                idle = new AnimalSpecies.Pastime(2, 3, 7), wander = new AnimalSpecies.Pastime(2.5f, 4, 10), rest = new AnimalSpecies.Pastime(.8f, 12, 30),
                eat = new AnimalSpecies.Pastime(4, 8, 18), drink = new AnimalSpecies.Pastime(.4f, 4, 8), sight = 32, hearing = 20, viewAngle = 310,
                wanderTurn = 80, crouching = 3.5f, still = 7, walking = 13, sprinting = 22, alertRange = 1.8f,   // shy: stalk it or shoot it
                rushRange = 5, predatorRange = 16, fleesPredators = true, hunted = true, fleeMinimum = 4, fleeMaximum = 7, fleeScatter = 30,
            };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = stag ? 8 : 6, gatherTime = 1.4f, radius = .6f };
            CarcassPart Part(string name, string label, string attach, float meat, float thickness, float fat, int bones, int animalFat, int organs, int chunks, float swing, float twist, bool secured = false) =>
                new CarcassPart { name = name, label = label, attach = attach, meat = meat * k, thickness = thickness * size, fat = fat, bones = bones, animalFat = animalFat, organs = organs, chunks = chunks, swing = swing, twist = twist, secured = secured };
            string m = stag ? "Stag" : "Doe";
            s.carcass = new CarcassConfig
            {
                hauled = true, hook = "Hook_Wolf", weight = 90 * k, edibleWhole = false, skinSeconds = stag ? 14 : 12, cutSeconds = 2.2f, antlers = stag ? 2 : 0,
                wholeModel = $"Items/{m}Whole_PS1", skinnedModel = $"Items/{m}Skinned_PS1", peltModel = $"Items/{m}Pelt_PS1",
                wholeTexture = $"Items/{m}WholeFur", peltTexture = $"Items/{m}PeltFur",
                chunkMeat = .4f, organMeat = .55f, nutrition = .6f, meatName = "Venison",
                parts = new[]
                {
                    Part("Loin", "Loin", "", 5.5f, .16f, .06f, 1, 1, 1, 2, 0, 0),
                    Part("Ribs", "Ribs", "Loin", 4, .12f, .1f, 2, 1, 1, 1, 8, 6),
                    Part("Neck", "Neck", "Ribs", 2.5f, .12f, .06f, 1, 0, 0, 1, 14, 8),
                    Part("Head", "Head", "Neck", 0, .11f, 0, 2, 0, 0, 0, 16, 10),
                    Part("HindLeg_L", "Haunch", "Loin", 5.5f, .15f, .05f, 1, 0, 0, 1, 35, 10, true),
                    Part("HindLeg_R", "Haunch", "Loin", 5.5f, .15f, .05f, 1, 0, 0, 1, 35, 10, true),
                    Part("Foreleg_L", "Shoulder", "Ribs", 2.8f, .11f, .05f, 1, 0, 0, 0, 45, 12),
                    Part("Foreleg_R", "Shoulder", "Ribs", 2.8f, .11f, .05f, 1, 0, 0, 0, 45, 12),
                },
            };
        }
    }
}

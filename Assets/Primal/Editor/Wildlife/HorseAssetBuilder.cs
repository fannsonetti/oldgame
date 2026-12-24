using System.Collections.Generic;
using System.Linq;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// The wild horse (Tier III: a region per limb). Rebuilds the prefab from Modeling/Animals/Horse's rigged FBX (copied into
    /// Assets/Art/Wildlife/Horse); the species asset is made once, then tuned there. An FBX without Idle, Walk,
    /// Run and Death gives a prefab with no controller: such a horse must not spawn (population 0).
    /// </summary>
    public static class HorseAssetBuilder
    {
        const string Dir = "Assets/Art/Wildlife/Horse/", Fbx = Dir + "Horse.fbx";
        static readonly string[] Coats = { "Bay", "Dun", "Chestnut", "Grey" };
        static readonly string[] Required = { "Idle", "Walk", "Run", "Death" };

        [MenuItem("Primal/Wildlife/Rebuild Horse Assets And Species")]
        public static void Build()
        {
            var horse = AnimalAssetBuilder.Species("Horse", Defaults);
            horse.prefab = Prefab(horse);
            EditorUtility.SetDirty(horse);
            AssetDatabase.SaveAssets();
        }

        static Material Material(string coat)
        {
            string path = Dir + "Horse_" + coat + "_MAT.mat", tex = Dir + "horse_" + coat.ToLowerInvariant() + ".png";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat) { mat = new Material(Shader.Find("Primal/PS1 Lit")); AssetDatabase.CreateAsset(mat, path); }
            if (AssetImporter.GetAtPath(tex) is TextureImporter ti && (ti.filterMode != FilterMode.Point || ti.mipmapEnabled))
            {
                ti.filterMode = FilterMode.Point; ti.mipmapEnabled = false; ti.textureCompression = TextureImporterCompression.Uncompressed; ti.SaveAndReimport();
            }
            mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(tex);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static GameObject Prefab(AnimalSpecies species)
        {
            AssetDatabase.ImportAsset(Fbx, ImportAssetOptions.ForceUpdate);
            var clips = AssetDatabase.LoadAllAssetsAtPath(Fbx).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToDictionary(c => c.name);
            bool animated = Required.All(clips.ContainsKey);
            if (!animated) Debug.LogWarning("[Primal] Horse.fbx lacks " + string.Join(", ", Required.Where(n => !clips.ContainsKey(n))) + ": prefab built without a controller. Keep its population at 0.");
            var root = new GameObject("Horse");
            try
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Fbx), root.transform);
                visual.transform.localRotation = Quaternion.Euler(0, 180, 0) * visual.transform.localRotation; // Blender -Y front to +Z
                var animator = visual.GetComponent<Animator>(); if (!animator) animator = visual.AddComponent<Animator>();
                if (animated) animator.runtimeAnimatorController = AnimalAssetBuilder.Controller(Dir + "Horse.controller", clips, species.animation);
                animator.avatar = AssetDatabase.LoadAllAssetsAtPath(Fbx).OfType<Avatar>().FirstOrDefault();
                animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                var body = root.GetComponentInChildren<SkinnedMeshRenderer>();
                body.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; body.receiveShadows = true; body.updateWhenOffscreen = true;
                var coat = root.AddComponent<HorseCoat>();
                coat.body = body; coat.coats = Coats.Select(Material).ToArray();
                body.sharedMaterial = coat.coats[0];

                // the head's hitbox needs a bone to reach to: a marker on the muzzle, the mesh's foremost point
                var head = root.GetComponentsInChildren<Transform>().First(t => t.name == "Head");
                var tip = new GameObject("HeadTip").transform; tip.SetParent(head, false);
                var baked = new Mesh(); body.BakeMesh(baked, true);
                var nose = baked.vertices.Select(v => body.transform.TransformPoint(v)).OrderByDescending(p => p.z).First();
                Object.DestroyImmediate(baked);
                tip.position = Vector3.Lerp(head.position, nose, .85f);
                root.AddComponent<Animal>();
                return PrefabUtility.SaveAsPrefabAsset(root, Dir + "Horse.prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }

        // ---------- first values (a wild horse of 1.43 m at the withers: ~300 kg; walk ~1.5 m/s, gallop ~12 m/s) ----------
        static void Defaults(AnimalSpecies s)
        {
            s.networkId = 5;
            s.population = new AnimalSpecies.PopulationConfig
            {
                count = 6, // a herd or two
                maximumBodies = 2, respawnSeconds = 600, spawnMin = 45, spawnMax = 110, territory = 80, leftBehind = 220, spread = true,
                packMin = 3, packMax = 5, loneChance = .1f, packSpacing = 10, spawnWeight = 0,
                biomes = new[] { new AnimalSpecies.BiomeRule { biome = "Grassland", weight = 1, packMin = 3, packMax = 5, loneChance = .1f } },
            };
            AnimalSpecies.Region Limb(string name) =>
                new AnimalSpecies.Region { name = name, kind = AnimalRegionKind.Limb, health = 110, vital = false, fractureDamage = 35 };
            s.anatomy = new AnimalSpecies.AnatomyConfig
            {
                wounds = true,
                regions = new[]
                {
                    new AnimalSpecies.Region { name = "Head", kind = AnimalRegionKind.Head, health = 150 },
                    new AnimalSpecies.Region { name = "Neck", kind = AnimalRegionKind.Neck, health = 180 },
                    new AnimalSpecies.Region { name = "Torso", kind = AnimalRegionKind.Torso, health = 300, resistance = 1.2f },
                    Limb("ForelegL"), Limb("ForelegR"), Limb("HindLegL"), Limb("HindLegR"),
                },
            };
            AnimalSpecies.Hitbox Box(string bone, string to, float radius, int region, float mass, float twist, float swing) =>
                new AnimalSpecies.Hitbox { bone = bone, to = to, radius = radius, region = region, mass = mass, twist = twist, swing = swing };
            var boxes = new List<AnimalSpecies.Hitbox>
            {
                // parents before children
                Box("Pelvis", "Spine", .30f, 2, 65, 0, 0), Box("Spine", "Chest", .31f, 2, 65, 8, 10), Box("Chest", "Neck1", .31f, 2, 65, 8, 10),
                Box("Neck1", "Neck2", .15f, 1, 16, 15, 30), Box("Neck2", "Head", .12f, 1, 12, 15, 30), Box("Head", "HeadTip", .11f, 0, 14, 20, 30),
            };
            for (int i = 0; i < 2; i++)
            {
                string side = i == 0 ? ".L" : ".R";
                boxes.Add(Box("UpperArm" + side, "Forearm" + side, .09f, 3 + i, 8, 8, 35)); boxes.Add(Box("Forearm" + side, "Cannon" + side, .06f, 3 + i, 4, 5, 40));
                boxes.Add(Box("Cannon" + side, "Pastern" + side, .04f, 3 + i, 2, 5, 40));
                boxes.Add(Box("Thigh" + side, "Shin" + side, .13f, 5 + i, 12, 8, 35)); boxes.Add(Box("Shin" + side, "HindCannon" + side, .07f, 5 + i, 5, 5, 40));
                boxes.Add(Box("HindCannon" + side, "HindPastern" + side, .04f, 5 + i, 2.5f, 5, 40));
            }
            s.body = new AnimalSpecies.BodyConfig { hitboxes = boxes.ToArray(), hitRadius = .8f, hitHeight = 1.05f, recoil = 8 };
            AnimalAssetBuilder.Limp(s.displayName, s.body);
            s.movement = new AnimalSpecies.MovementConfig { walkSpeed = 1.5f, runSpeed = 10, crawlSpeed = .25f, turnSpeed = 150, injuredSpeedFloor = .3f,
                injuredBelow = .97f, canRunAbove = .85f, // mobility averages the four legs: one broken (.84) or ruined (.75) ends the gallop
                castHeight = .9f, castRadius = .32f, castDistance = 2, slopeLength = 1.6f, arcTurns = true };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = 1.5f, runClipSpeed = 10, injuredWalkClipSpeed = .9f, injuredRunClipSpeed = 4, crawlClipSpeed = 0, // a horse does not crawl: WalkInjured plays
                hitClipDamage = 25 };
            s.behaviour = new AnimalSpecies.BehaviourConfig
            {
                temperament = AnimalSpecies.Temperament.Skittish,
                idle = new AnimalSpecies.Pastime(2, 3, 8), wander = new AnimalSpecies.Pastime(2.5f, 5, 12), rest = new AnimalSpecies.Pastime(.5f, 10, 25),
                eat = new AnimalSpecies.Pastime(4, 8, 22), drink = new AnimalSpecies.Pastime(.4f, 4, 9), sight = 32, hearing = 18, viewAngle = 320,
                wanderTurn = 70, crouching = 4, still = 8, walking = 14, sprinting = 24, alertRange = 1.8f,
                rushRange = 6, predatorRange = 18, fleesPredators = true, fleeMinimum = 4, fleeMaximum = 8, fleeScatter = 20,
            };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = 14, gatherTime = 1.8f, radius = .9f };
            CarcassPart Part(string name, string label, string attach, float meat, float thickness, float fat, int bones, int animalFat, int organs, int chunks, float swing, float twist, bool secured = false) =>
                new CarcassPart { name = name, label = label, attach = attach, meat = meat, thickness = thickness, fat = fat, bones = bones, animalFat = animalFat, organs = organs, chunks = chunks, swing = swing, twist = twist, secured = secured };
            s.carcass = new CarcassConfig
            {
                hauled = true, hook = "Hook_Wolf", weight = 300, edibleWhole = false, skinSeconds = 20, cutSeconds = 3,
                wholeModel = "Items/HorseWhole_PS1", skinnedModel = "Items/HorseSkinned_PS1", peltModel = "Items/HorsePelt_PS1",
                wholeTexture = "Items/HorseWholeFur", peltTexture = "Items/HorsePeltFur",
                chunkMeat = .5f, organMeat = .8f, nutrition = .6f, meatName = "Horse",
                parts = new[]
                {
                    Part("Loin", "Loin", "", 14, .24f, .08f, 2, 2, 2, 3, 0, 0),
                    Part("Ribs", "Ribs", "Loin", 12, .18f, .12f, 4, 2, 2, 3, 8, 6),
                    Part("Neck", "Neck", "Ribs", 6, .16f, .08f, 2, 1, 0, 2, 14, 8),
                    Part("Head", "Head", "Neck", 0, .18f, 0, 3, 0, 0, 0, 16, 10),
                    Part("HindLeg_L", "Leg", "Loin", 14, .24f, .06f, 2, 0, 0, 2, 35, 10, true),
                    Part("HindLeg_R", "Leg", "Loin", 14, .24f, .06f, 2, 0, 0, 2, 35, 10, true),
                    Part("Foreleg_L", "Shoulder", "Ribs", 8, .18f, .06f, 2, 0, 0, 1, 45, 12),
                    Part("Foreleg_R", "Shoulder", "Ribs", 8, .18f, .06f, 2, 0, 0, 1, 45, 12),
                },
            };
        }
    }
}

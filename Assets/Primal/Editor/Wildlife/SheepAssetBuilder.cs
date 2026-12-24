using System.Collections.Generic;
using System.Linq;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// The sheep: a ewe ("Sheep", the herd) and a ram ("Ram", now and then leading one), each one rig with four coats
    /// (full fleece, half, short, shorn) shown by <see cref="AnimalCoat"/>. Rebuilds prefabs and controllers from
    /// Modeling/Animals/Sheep's rigged FBXs (copied into Assets/Art/Wildlife/Sheep); species assets are made once, then tuned there.
    /// </summary>
    public static class SheepAssetBuilder
    {
        const string Dir = "Assets/Art/Wildlife/Sheep/";
        static readonly string[] Coats = { "", "_Half", "_Short", "_Shorn" };
        static readonly string[] Wools = { "wool", "half_wool", "short_wool", "shorn_wool" };

        [MenuItem("Primal/Wildlife/Rebuild Sheep Assets And Species")]
        public static void Build()
        {
            var ram = AnimalAssetBuilder.Species("Ram", s => Defaults(s, true));
            var ewe = AnimalAssetBuilder.Species("Sheep", s => Defaults(s, false));
            if (!ewe.population.herdLeader) ewe.population.herdLeader = ram;
            ram.prefab = Prefab("Ram", ram); EditorUtility.SetDirty(ram);
            ewe.prefab = Prefab("Ewe", ewe); EditorUtility.SetDirty(ewe);
            AssetDatabase.SaveAssets();
        }

        static Material Material(string name, string texture)
        {
            string path = Dir + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat) { mat = new Material(Shader.Find("Primal/PS1 Lit")); AssetDatabase.CreateAsset(mat, path); }
            string tex = Dir + texture + ".png";
            if (AssetImporter.GetAtPath(tex) is TextureImporter ti && (ti.filterMode != FilterMode.Point || ti.mipmapEnabled))
            {
                ti.filterMode = FilterMode.Point; ti.mipmapEnabled = false; ti.textureCompression = TextureImporterCompression.Uncompressed; ti.SaveAndReimport();
            }
            mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(tex);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static GameObject Prefab(string sex, AnimalSpecies species)
        {
            string fbx = Dir + "Sheep_" + sex + ".fbx", lower = sex.ToLowerInvariant();
            AssetDatabase.ImportAsset(fbx, ImportAssetOptions.ForceUpdate);
            var clips = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToDictionary(c => c.name);
            var controller = AnimalAssetBuilder.Controller(Dir + "Sheep_" + sex + ".controller", clips, species.animation);
            var body = Material("Sheep_" + sex + "_Body_MAT", "sheep_" + lower + "_body");
            var root = new GameObject(species.displayName);
            try
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(fbx), root.transform);
                visual.transform.localRotation = Quaternion.Euler(0, 180, 0) * visual.transform.localRotation; // Blender -Y front to +Z
                var animator = visual.GetComponent<Animator>(); if (!animator) animator = visual.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.avatar = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Avatar>().FirstOrDefault();
                animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var coat = root.AddComponent<AnimalCoat>();
                coat.coats = new SkinnedMeshRenderer[Coats.Length]; coat.woolSlot = 1;
                foreach (var r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    int stage = System.Array.FindLastIndex(Coats, c => r.name == "Sheep_" + sex + c);
                    if (stage < 0) continue;
                    r.sharedMaterials = new[] { body, Material("Sheep_" + sex + Coats[stage] + "_Wool_MAT", "sheep_" + lower + "_" + Wools[stage]) };
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; r.receiveShadows = true; r.updateWhenOffscreen = true;
                    r.enabled = stage == 0;
                    coat.coats[stage] = r;
                }
                // the head's hitbox needs a bone to reach to: a marker on the muzzle, the mesh's foremost point
                var head = root.GetComponentsInChildren<Transform>().First(t => t.name == "Head");
                var tip = new GameObject("HeadTip").transform; tip.SetParent(head, false);
                var full = coat.coats[0]; var baked = new Mesh(); full.BakeMesh(baked, true);
                var nose = baked.vertices.Select(v => full.transform.TransformPoint(v)).OrderByDescending(p => root.transform.InverseTransformPoint(p).z).First();
                Object.DestroyImmediate(baked);
                tip.position = Vector3.Lerp(head.position, nose, .85f);
                root.AddComponent<Animal>();
                return PrefabUtility.SaveAsPrefabAsset(root, Dir + "Sheep_" + sex + ".prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }

        static AudioClip Sound(string name) => AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/" + name + ".wav");

        // ---------- first values (Ovis aries: ewe ~45-60 kg, ram ~70-90 kg; walk ~0.7 m/s, flight gallop ~5 m/s) ----------
        static void Defaults(AnimalSpecies s, bool ram)
        {
            float k = ram ? 1.3f : 1;   // the ram is heavier all round
            s.networkId = (byte)(ram ? 4 : 3);
            s.population = ram
                ? new AnimalSpecies.PopulationConfig { count = 0, maximumBodies = 2, respawnSeconds = 300, territory = 40, leftBehind = 160, packSpacing = 7, spawnWeight = 0 }
                : new AnimalSpecies.PopulationConfig
                {
                    count = 12, maximumBodies = 4, respawnSeconds = 300, spawnMin = 25, spawnMax = 70, territory = 40, leftBehind = 160, spread = true,
                    packMin = 2, packMax = 4, loneChance = .05f, packSpacing = 7, spawnWeight = 0, leaderChance = .7f,
                    biomes = new[] { new AnimalSpecies.BiomeRule { biome = "Grassland", weight = 1, packMin = 2, packMax = 4, loneChance = .05f } },
                };
            s.anatomy = new AnimalSpecies.AnatomyConfig
            {
                wounds = true,
                regions = new[]
                {
                    new AnimalSpecies.Region { name = "Head", kind = AnimalRegionKind.Head, health = 60 * k },
                    new AnimalSpecies.Region { name = "Torso", kind = AnimalRegionKind.Torso, health = 90 * k },
                    new AnimalSpecies.Region { name = "Legs", kind = AnimalRegionKind.Mobility, health = 50 * k, vital = false, fractureDamage = 16 * k },
                },
            };
            AnimalSpecies.Hitbox Box(string bone, string to, float radius, int region, float mass, float twist, float swing) =>
                new AnimalSpecies.Hitbox { bone = bone, to = to, radius = radius * k, region = region, mass = mass * k, twist = twist, swing = swing };
            var boxes = new List<AnimalSpecies.Hitbox>
            {
                // parents before children
                Box("Pelvis", "Spine", .19f, 1, 12, 0, 0), Box("Spine", "Chest", .21f, 1, 14, 10, 15), Box("Chest", "Neck", .19f, 1, 12, 10, 15),
                Box("Neck", "Head", .085f, 1, 3, 20, 35), Box("Head", "HeadTip", .08f, 0, 3, 25, 30),
            };
            foreach (var side in new[] { ".L", ".R" })
            {
                boxes.Add(Box("UpperArm" + side, "Forearm" + side, .07f, 2, 2.5f, 10, 40)); boxes.Add(Box("Forearm" + side, "Cannon" + side, .045f, 2, 1, 5, 40));
                boxes.Add(Box("Thigh" + side, "Shin" + side, .08f, 2, 3, 10, 40)); boxes.Add(Box("Shin" + side, "HindCannon" + side, .05f, 2, 1.2f, 5, 40));
            }
            s.body = new AnimalSpecies.BodyConfig { hitboxes = boxes.ToArray(), hitRadius = .5f, hitHeight = .55f, recoil = 14 };
            AnimalAssetBuilder.Limp(s.displayName, s.body);
            s.movement = new AnimalSpecies.MovementConfig { walkSpeed = .6f, runSpeed = 4.5f, crawlSpeed = .2f, turnSpeed = 200, injuredSpeedFloor = .35f, castHeight = .5f, castRadius = .22f, castDistance = 1.2f, slopeLength = 1, arcTurns = true };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = .6f, runClipSpeed = 4.5f, injuredWalkClipSpeed = .45f, injuredRunClipSpeed = 2, crawlClipSpeed = .2f, hitClipDamage = 12 };
            s.behaviour = new AnimalSpecies.BehaviourConfig
            {
                idle = new AnimalSpecies.Pastime(2, 3, 8), wander = new AnimalSpecies.Pastime(2, 4, 10), rest = new AnimalSpecies.Pastime(1, 10, 25),
                eat = new AnimalSpecies.Pastime(4, 6, 18), drink = new AnimalSpecies.Pastime(.4f, 4, 8),
                wanderTurn = 80, crouching = 1.2f, still = 2.2f, walking = 4.5f, sprinting = 10, alertRange = 2,
                rushRange = ram ? 2.75f : 4, predatorRange = ram ? 9 : 12, fleesPredators = true, hunted = true, fleeMinimum = 3, fleeMaximum = 6, fleeScatter = 25,
            };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = 4, gatherTime = 1.2f, radius = .5f };
            var cream = new Color(.93f, .88f, .76f); var fawn = new Color(.62f, .52f, .42f); var dark = new Color(.3f, .26f, .23f);
            s.wool = new AnimalSpecies.WoolConfig
            {
                grows = true, fullYield = ram ? 5 : 4, regrowDays = 3, minimumShear = .35f, shearSeconds = ram ? 7 : 6, spawnMin = .55f, spawnMax = 1,
                colours = new[] { Color.white, Color.white, Color.white, Color.white, Color.white, cream, cream, fawn, dark },
            };
            s.voice = new AnimalSpecies.VoiceConfig
            {
                calls = ram ? new[] { Sound("animal_ram_bleat"), Sound("animal_ram_bleat"), Sound("animal_sheep_bleat3") }
                    : new[] { Sound("animal_sheep_bleat1"), Sound("animal_sheep_bleat2"), Sound("animal_sheep_bleat3") },
                alarm = Sound("animal_sheep_alarm"), callMin = 12, callMax = 35, volume = .6f,
                pitchMin = ram ? .85f : .95f, pitchMax = ram ? .95f : 1.08f, maxDistance = 30,
            };
            string m = ram ? "Ram" : "Ewe";
            CarcassPart Part(string name, string label, string attach, float meat, float thickness, float fat, int bones, int animalFat, int organs, int chunks, float swing, float twist, bool secured = false) =>
                new CarcassPart { name = name, label = label, attach = attach, meat = meat * k, thickness = thickness * Mathf.Pow(k, 1 / 3f), fat = fat, bones = bones, animalFat = animalFat, organs = organs, chunks = chunks, swing = swing, twist = twist, secured = secured };
            s.carcass = new CarcassConfig
            {
                hauled = true, hook = "Hook_Wolf", weight = 45 * k, edibleWhole = false, skinSeconds = 10, cutSeconds = 1.8f,
                wholeModel = $"Items/Sheep{m}Whole_PS1", skinnedModel = $"Items/Sheep{m}Skinned_PS1", peltModel = $"Items/Sheep{m}Pelt_PS1",
                shornModel = $"Items/Sheep{m}Shorn_PS1", wholeTexture = $"Items/Sheep{m}WholeFur", shornTexture = $"Items/Sheep{m}ShornFur", peltTexture = $"Items/Sheep{m}PeltFur",
                chunkMeat = .35f, organMeat = .45f, nutrition = .6f, wool = ram ? 4 : 3, meatName = "Mutton",
                parts = new[]
                {
                    Part("Loin", "Loin", "", 3.5f, .14f, .25f, 1, 2, 1, 1, 0, 0),
                    Part("Ribs", "Ribs", "Loin", 3f, .1f, .3f, 2, 1, 1, 1, 8, 6),
                    Part("Neck", "Neck", "Ribs", 1.2f, .09f, .15f, 1, 0, 0, 1, 14, 8),
                    Part("Head", "Head", "Neck", 0, .1f, 0, 2, 0, 0, 0, 16, 10),
                    Part("HindLeg_L", "Leg", "Loin", 3.2f, .13f, .15f, 1, 0, 0, 0, 35, 10, true),
                    Part("HindLeg_R", "Leg", "Loin", 3.2f, .13f, .15f, 1, 0, 0, 0, 35, 10, true),
                    Part("Foreleg_L", "Shoulder", "Ribs", 1.8f, .1f, .15f, 1, 0, 0, 0, 45, 12),
                    Part("Foreleg_R", "Shoulder", "Ribs", 1.8f, .1f, .15f, 1, 0, 0, 0, 45, 12),
                },
            };
        }
    }
}

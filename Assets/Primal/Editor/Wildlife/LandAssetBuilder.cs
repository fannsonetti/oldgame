using System.Collections.Generic;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;
using static Primal.EditorTools.WildAssetBuilder;

namespace Primal.EditorTools
{
    /// <summary>
    /// The brown bear, boar, bison, moose and lynx: prefabs and controllers from their FBX files, and first species values where there is no asset yet.
    /// None of them appear by themselves (population count 0). Clip speeds are land_clips.py's.
    /// </summary>
    public static class LandAssetBuilder
    {
        [MenuItem("Primal/Wildlife/Rebuild Brown Bear, Boar, Bison, Moose And Lynx")]
        public static void Build()
        {
            Make("BrownBear", BrownBear); Make("Boar", Boar); Make("Bison", Bison); Make("Moose", Moose); Make("Lynx", Lynx);
            AssetDatabase.SaveAssets();
        }

        internal static AnimalSpecies.AnatomyConfig FourLimbs(float head, float neck, float torso, float leg, float fracture) => new AnimalSpecies.AnatomyConfig { wounds = true, regions = new[]
        {
            Region("Head", AnimalRegionKind.Head, head), Region("Neck", AnimalRegionKind.Neck, neck), Region("Torso", AnimalRegionKind.Torso, torso),
            Region("ForelegL", AnimalRegionKind.Limb, leg, false, fracture), Region("ForelegR", AnimalRegionKind.Limb, leg, false, fracture),
            Region("HindLegL", AnimalRegionKind.Limb, leg, false, fracture), Region("HindLegR", AnimalRegionKind.Limb, leg, false, fracture),
        } };

        internal static AnimalSpecies.BodyConfig Body(List<AnimalSpecies.Hitbox> boxes, float hitRadius, float hitHeight, float recoil)
        {
            var body = new AnimalSpecies.BodyConfig { hitboxes = boxes.ToArray(), ragdoll = true, solidSkin = true, hitRadius = hitRadius, hitHeight = hitHeight, recoil = recoil };
            AnimalAssetBuilder.Neck(body); return body;
        }

        // Keeps to itself, but stands its ground: a person who rushes or hurts it is charged and swatted.
        static void BrownBear(AnimalSpecies s)
        {
            s.displayName = "Brown Bear"; s.networkId = 13;
            s.population = Nowhere(Biome("Taiga", .5f), Biome("Temperate Woodland", .4f), Biome("Alpine Meadow", .3f));
            s.anatomy = FourLimbs(200, 200, 320, 130, 45);
            var boxes = new List<AnimalSpecies.Hitbox>
            {
                Box("Pelvis", "Tail1", .3f, 2, 55, 0, 0), Box("Spine", "Chest", .33f, 2, 60, 8, 12), Box("Chest", "Neck1", .33f, 2, 60, 8, 14), Box("Neck1", "Head", .21f, 1, 15, 20, 60), Box("Head", "HeadTip", .15f, 0, 14, 25, 45),
            };
            boxes.AddRange(Sides((e, i) => new[]
            {
                Leg("UpperArm" + e, "Forearm" + e, .115f, 3 + i, 8, -65, 70, 15, 25), Leg("Forearm" + e, "Hand" + e, .085f, 3 + i, 5, -35, 125, 6, 8), Leg("Hand" + e, "Paw" + e, .065f, 3 + i, 2.5f, -100, 40, 6, 10),
                Leg("Thigh" + e, "Shin" + e, .16f, 5 + i, 12, -45, 85, 15, 25), Leg("Shin" + e, "HindFoot" + e, .09f, 5 + i, 5, -100, 35, 6, 8), Leg("HindFoot" + e, "HindPaw" + e, .065f, 5 + i, 2.5f, -45, 90, 6, 10),
            }));
            s.body = Body(boxes, .8f, .7f, 8);
            s.movement = new AnimalSpecies.MovementConfig { walkSpeed = .85f, runSpeed = 6.8f, crawlSpeed = .2f, turnSpeed = 170, injuredSpeedFloor = .35f, injuredBelow = .95f, canRunAbove = .7f,
                castHeight = .65f, castRadius = .32f, castDistance = 1.7f, slopeLength = 1.1f, arcTurns = true };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = .85f, runClipSpeed = 4.8f, hitClipDamage = 30 };
            s.behaviour = new AnimalSpecies.BehaviourConfig
            {
                temperament = AnimalSpecies.Temperament.Defensive, sight = 24, hearing = 16, viewAngle = 240, rushRange = 5, predatorRange = 0,
                idle = new AnimalSpecies.Pastime(2, 4, 9), wander = new AnimalSpecies.Pastime(3, 6, 14), eat = new AnimalSpecies.Pastime(3, 8, 18), drink = new AnimalSpecies.Pastime(.4f, 4, 9), wanderTurn = 80,
                aggroRadius = 9, giveUpRadius = 16, biteReach = 1.6f, biteDamage = 30, biteCooldown = 2.2f, retreatHealth = .25f, leash = 35, pursuitSeconds = 14, endurance = 10, memorySeconds = 5,
                fleeMinimum = 4, fleeMaximum = 7, fleeScatter = 30,
            };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = 12, gatherTime = 1.8f, radius = .8f };
        }

        static void Boar(AnimalSpecies s)
        {
            s.networkId = 14;
            s.population = Nowhere(Biome("Temperate Woodland", .8f, 1, 4, .5f), Biome("Rainforest", .4f, 1, 3, .5f));
            s.anatomy = FourLimbs(130, 120, 160, 65, 26);
            var boxes = new List<AnimalSpecies.Hitbox>
            {
                Box("Pelvis", "Tail1", .17f, 2, 20, 0, 0), Box("Spine", "Chest", .21f, 2, 26, 8, 10), Box("Chest", "Neck1", .22f, 2, 28, 8, 12), Box("Neck1", "Head", .18f, 1, 10, 18, 40), Box("Head", "HeadTip", .1f, 0, 9, 22, 40),
            };
            boxes.AddRange(Sides((e, i) => new[]
            {
                Leg("UpperArm" + e, "Forearm" + e, .07f, 3 + i, 2.6f, -65, 60, 15, 25), Leg("Forearm" + e, "Cannon" + e, .05f, 3 + i, 1.4f, -30, 115, 6, 8), Leg("Cannon" + e, "Hoof" + e, .036f, 3 + i, .8f, -135, 25, 6, 10),
                Leg("Thigh" + e, "Shin" + e, .1f, 5 + i, 4, -40, 75, 15, 25), Leg("Shin" + e, "HindCannon" + e, .058f, 5 + i, 1.8f, -95, 40, 6, 8), Leg("HindCannon" + e, "HindHoof" + e, .036f, 5 + i, .9f, -55, 90, 6, 10),
            }));
            s.body = Body(boxes, .55f, .5f, 9);
            s.movement = new AnimalSpecies.MovementConfig { walkSpeed = .75f, runSpeed = 6.4f, crawlSpeed = .18f, turnSpeed = 230, injuredSpeedFloor = .35f, injuredBelow = .95f, canRunAbove = .7f,
                castHeight = .45f, castRadius = .2f, castDistance = 1.3f, slopeLength = .8f, arcTurns = true };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = .75f, runClipSpeed = 4, hitClipDamage = 18 };
            s.behaviour = new AnimalSpecies.BehaviourConfig
            {
                temperament = AnimalSpecies.Temperament.Defensive, sight = 16, hearing = 18, viewAngle = 270, rushRange = 4, predatorRange = 0, hunted = true,
                idle = new AnimalSpecies.Pastime(2, 3, 7), wander = new AnimalSpecies.Pastime(3, 5, 12), eat = new AnimalSpecies.Pastime(5, 8, 20), drink = new AnimalSpecies.Pastime(.4f, 4, 8), wanderTurn = 90,
                aggroRadius = 7, giveUpRadius = 13, biteReach = 1.35f, biteDamage = 20, biteCooldown = 2, retreatHealth = .3f, leash = 25, pursuitSeconds = 9, endurance = 7, memorySeconds = 4,
                fleeMinimum = 4, fleeMaximum = 7, fleeScatter = 40,
            };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = 8, gatherTime = 1.4f, radius = .6f };
        }

        static void Bison(AnimalSpecies s)
        {
            s.networkId = 15;
            s.population = Nowhere(Biome("Grassland", 1, 3, 7, .15f));
            s.anatomy = FourLimbs(300, 280, 440, 170, 60);
            var boxes = new List<AnimalSpecies.Hitbox>
            {
                Box("Pelvis", "Tail1", .34f, 2, 130, 0, 0), Box("Spine", "Chest", .4f, 2, 160, 6, 8), Box("Chest", "Neck1", .47f, 2, 200, 6, 8), Box("Neck1", "Head", .33f, 1, 45, 16, 45), Box("Head", "HeadTip", .22f, 0, 40, 20, 40),
            };
            boxes.AddRange(Sides((e, i) => new[]
            {
                Leg("UpperArm" + e, "Forearm" + e, .15f, 3 + i, 16, -65, 60, 12, 20), Leg("Forearm" + e, "Cannon" + e, .1f, 3 + i, 9, -35, 110, 6, 8), Leg("Cannon" + e, "Hoof" + e, .06f, 3 + i, 5, -130, 25, 6, 10),
                Leg("Thigh" + e, "Shin" + e, .18f, 5 + i, 24, -40, 75, 12, 20), Leg("Shin" + e, "HindCannon" + e, .1f, 5 + i, 10, -95, 30, 6, 8), Leg("HindCannon" + e, "HindHoof" + e, .06f, 5 + i, 5, -55, 90, 6, 10),
            }));
            s.body = Body(boxes, 1.1f, 1.1f, 5);
            s.movement = new AnimalSpecies.MovementConfig { walkSpeed = .9f, runSpeed = 7.6f, crawlSpeed = .2f, turnSpeed = 130, injuredSpeedFloor = .3f, injuredBelow = .95f, canRunAbove = .75f,
                castHeight = .95f, castRadius = .42f, castDistance = 2.2f, slopeLength = 1.3f, arcTurns = true };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = .9f, runClipSpeed = 5.4f, hitClipDamage = 38 };
            s.behaviour = new AnimalSpecies.BehaviourConfig
            {
                temperament = AnimalSpecies.Temperament.Defensive, sight = 26, hearing = 14, viewAngle = 300, rushRange = 5, predatorRange = 0,
                idle = new AnimalSpecies.Pastime(2, 5, 11), wander = new AnimalSpecies.Pastime(2, 5, 12), eat = new AnimalSpecies.Pastime(6, 12, 28), drink = new AnimalSpecies.Pastime(.3f, 5, 10), wanderTurn = 60,
                aggroRadius = 9, giveUpRadius = 16, biteReach = 2.15f, biteDamage = 32, biteCooldown = 2.4f, retreatHealth = .3f, leash = 30, pursuitSeconds = 10, endurance = 8, memorySeconds = 4,
                fleeMinimum = 5, fleeMaximum = 9, fleeScatter = 25,
            };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = 20, gatherTime = 2, radius = 1 };
        }

        static void Moose(AnimalSpecies s)
        {
            s.networkId = 16;
            s.population = Nowhere(Biome("Taiga", .7f), Biome("Temperate Woodland", .25f));
            s.anatomy = FourLimbs(220, 210, 340, 120, 42);
            var boxes = new List<AnimalSpecies.Hitbox>
            {
                Box("Pelvis", "Tail1", .3f, 2, 90, 0, 0), Box("Spine", "Chest", .33f, 2, 100, 8, 10), Box("Chest", "Neck1", .34f, 2, 110, 8, 12), Box("Neck1", "Head", .2f, 1, 25, 20, 55), Box("Head", "HeadTip", .13f, 0, 28, 22, 40),
            };
            boxes.AddRange(Sides((e, i) => new[]
            {
                Leg("UpperArm" + e, "Forearm" + e, .11f, 3 + i, 9, -65, 60, 12, 20), Leg("Forearm" + e, "Cannon" + e, .075f, 3 + i, 5, -30, 110, 6, 8), Leg("Cannon" + e, "Hoof" + e, .05f, 3 + i, 3, -135, 25, 6, 10),
                Leg("Thigh" + e, "Shin" + e, .15f, 5 + i, 14, -40, 80, 12, 20), Leg("Shin" + e, "HindCannon" + e, .085f, 5 + i, 6, -100, 30, 6, 8), Leg("HindCannon" + e, "HindHoof" + e, .05f, 5 + i, 3, -55, 95, 6, 10),
            }));
            s.body = Body(boxes, .9f, 1.35f, 6);
            s.movement = new AnimalSpecies.MovementConfig { walkSpeed = 1.2f, runSpeed = 7, crawlSpeed = .2f, turnSpeed = 150, injuredSpeedFloor = .3f, injuredBelow = .95f, canRunAbove = .75f,
                castHeight = 1.2f, castRadius = .35f, castDistance = 2.1f, slopeLength = 1.3f, arcTurns = true };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = 1.2f, runClipSpeed = 4.7f, hitClipDamage = 30 };
            s.behaviour = new AnimalSpecies.BehaviourConfig
            {
                temperament = AnimalSpecies.Temperament.Defensive, sight = 22, hearing = 20, viewAngle = 300, rushRange = 5, predatorRange = 0,
                idle = new AnimalSpecies.Pastime(2, 5, 10), wander = new AnimalSpecies.Pastime(3, 6, 14), eat = new AnimalSpecies.Pastime(5, 10, 22), drink = new AnimalSpecies.Pastime(.6f, 5, 12), wanderTurn = 70,
                aggroRadius = 9, giveUpRadius = 15, biteReach = 2.2f, biteDamage = 26, biteCooldown = 2.4f, retreatHealth = .35f, leash = 25, pursuitSeconds = 8, endurance = 6, memorySeconds = 4,
                fleeMinimum = 5, fleeMaximum = 8, fleeScatter = 30,
            };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = 17, gatherTime = 1.9f, radius = .9f };
        }

        // Never seen for long: it freezes low, and is gone.
        static void Lynx(AnimalSpecies s)
        {
            s.networkId = 17;
            s.population = Nowhere(Biome("Taiga", .4f), Biome("Temperate Woodland", .2f), Biome("Mountain Rock", .2f));
            s.anatomy = new AnimalSpecies.AnatomyConfig { wounds = true, regions = new[] { Region("Head", AnimalRegionKind.Head, 55), Region("Torso", AnimalRegionKind.Torso, 65), Region("Legs", AnimalRegionKind.Mobility, 40, false, 14) } };
            var boxes = new List<AnimalSpecies.Hitbox>
            {
                Box("Pelvis", "Tail1", .11f, 1, 5, 0, 0), Box("Spine", "Chest", .125f, 1, 5.5f, 10, 16), Box("Chest", "Neck1", .125f, 1, 5.5f, 10, 20), Box("Neck1", "Head", .085f, 1, 1.6f, 20, 60), Box("Head", "HeadTip", .075f, 0, 1.6f, 25, 45),
            };
            boxes.AddRange(Sides((e, i) => new[]
            {
                Leg("UpperArm" + e, "Forearm" + e, .05f, 2, .9f, -80, 60, 15, 25), Leg("Forearm" + e, "Hand" + e, .036f, 2, .55f, -30, 120, 6, 8), Leg("Hand" + e, "Paw" + e, .03f, 2, .35f, -150, 20, 6, 10),
                Leg("Thigh" + e, "Shin" + e, .07f, 2, 1.5f, -45, 85, 15, 25), Leg("Shin" + e, "HindFoot" + e, .04f, 2, .7f, -100, 35, 6, 8), Leg("HindFoot" + e, "HindPaw" + e, .03f, 2, .4f, -55, 95, 6, 10),
            }));
            s.body = Body(boxes, .4f, .45f, 14);
            s.movement = new AnimalSpecies.MovementConfig { walkSpeed = .72f, runSpeed = 6.6f, crawlSpeed = .16f, turnSpeed = 320, injuredSpeedFloor = .35f, castHeight = .4f, castRadius = .15f, castDistance = 1, slopeLength = .55f, arcTurns = true };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = .72f, runClipSpeed = 3.6f, hitClipDamage = 12 };
            s.behaviour = new AnimalSpecies.BehaviourConfig
            {
                temperament = AnimalSpecies.Temperament.Skittish, sight = 32, hearing = 22, viewAngle = 250,
                idle = new AnimalSpecies.Pastime(3, 4, 10), wander = new AnimalSpecies.Pastime(3, 5, 12), eat = new AnimalSpecies.Pastime(.6f, 5, 10), drink = new AnimalSpecies.Pastime(.3f, 3, 6),
                wanderTurn = 100, crouching = 4, still = 8, walking = 14, sprinting = 24, alertRange = 1.8f, rushRange = 6, predatorRange = 14, fleesPredators = true,
                fleeMinimum = 3, fleeMaximum = 6, fleeScatter = 45,
            };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = 3, gatherTime = 1.1f, radius = .4f };
        }
    }
}

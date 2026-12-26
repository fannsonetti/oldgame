using System.Collections.Generic;
using Primal.Gameplay;
using UnityEditor;
using static Primal.EditorTools.WildAssetBuilder;

namespace Primal.EditorTools
{
    /// <summary>
    /// The beaver, camel, alligator, frog and scorpion: prefabs and controllers from their FBX files, and first species values where there is no asset yet.
    /// None of them appear by themselves (population count 0). Clip speeds are shore_clips.py's.
    /// </summary>
    public static class ShoreAssetBuilder
    {
        [MenuItem("Primal/Wildlife/Rebuild Beaver, Camel, Alligator, Frog And Scorpion")]
        public static void Build()
        {
            Make("Beaver", Beaver); Make("Camel", Camel); Make("Alligator", Alligator); Make("Frog", Frog); Make("Scorpion", Scorpion);
            AssetDatabase.SaveAssets();
        }

        static AnimalSpecies.BodyConfig Small(List<AnimalSpecies.Hitbox> boxes, float hitRadius, float hitHeight) =>   // a blow only has to come close
            new AnimalSpecies.BodyConfig { hitboxes = boxes.ToArray(), localHits = false, ragdoll = true, solidSkin = true, hitRadius = hitRadius, hitHeight = hitHeight };

        static void Beaver(AnimalSpecies s)
        {
            s.networkId = 18;
            s.population = Nowhere(Biome("Temperate Woodland", .3f, 1, 2, .6f), Biome("Taiga", .3f, 1, 2, .6f), Biome("Swamp", .2f));
            s.anatomy.regions = new[] { Region("Body", AnimalRegionKind.Body, 60) };
            var boxes = new List<AnimalSpecies.Hitbox>
            {
                Box("Pelvis", "Tail1", .13f, 0, 7, 0, 0), Box("Spine", "Chest", .14f, 0, 7, 8, 12), Box("Chest", "Neck1", .11f, 0, 4, 8, 12), Box("Head", "HeadTip", .075f, 0, 2, 15, 25), Box("Tail1", "Tail3", .03f, 0, 1, 10, 30),
            };
            // limp legs give way: any stiffer and they prop the belly off the ground
            boxes.AddRange(Sides((e, i) => new[]
            {
                Box("UpperArm" + e, "Forearm" + e, .03f, 0, .5f, 30, 85), Box("Forearm" + e, "Hand" + e, .022f, 0, .3f, 15, 85),
                Box("Thigh" + e, "Shin" + e, .05f, 0, 1, 30, 85), Box("Shin" + e, "HindFoot" + e, .028f, 0, .5f, 15, 85),
            }));
            s.body = Small(boxes, .38f, .2f);
            s.movement = new AnimalSpecies.MovementConfig { walkSpeed = .4f, runSpeed = 2.1f, turnSpeed = 200, castHeight = .2f, castRadius = .12f, castDistance = .8f, slopeLength = .5f, arcTurns = true };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = .4f, runClipSpeed = .9f, hitClipDamage = 10 };
            s.behaviour = new AnimalSpecies.BehaviourConfig
            {
                temperament = AnimalSpecies.Temperament.Skittish, sight = 14, hearing = 18, viewAngle = 260,
                idle = new AnimalSpecies.Pastime(2, 3, 8), wander = new AnimalSpecies.Pastime(3, 5, 12), eat = new AnimalSpecies.Pastime(5, 8, 20), drink = new AnimalSpecies.Pastime(1, 4, 8),
                wanderTurn = 90, crouching = 2.5f, still = 5, walking = 8, sprinting = 14, alertRange = 1.8f, rushRange = 5, predatorRange = 14, fleesPredators = true, hunted = true,
                fleeMinimum = 3, fleeMaximum = 5, fleeScatter = 30,
            };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = 3, gatherTime = 1.1f, radius = .4f };
        }

        static void Camel(AnimalSpecies s)
        {
            s.networkId = 19;
            s.population = Nowhere(Biome("Desert Sand", .6f, 1, 4, .3f), Biome("Dry Soil", .4f, 1, 3, .4f));
            s.anatomy = LandAssetBuilder.FourLimbs(190, 190, 320, 115, 42);
            var boxes = new List<AnimalSpecies.Hitbox>
            {
                Box("Pelvis", "Tail1", .27f, 2, 80, 0, 0), Box("Spine", "Chest", .31f, 2, 100, 6, 8), Box("Chest", "Neck1", .3f, 2, 100, 6, 10), Box("Neck1", "Neck2", .15f, 1, 16, 15, 45), Box("Neck2", "Head", .11f, 1, 12, 15, 40), Box("Head", "HeadTip", .1f, 0, 14, 20, 40),
            };
            boxes.AddRange(Sides((e, i) => new[]
            {
                Leg("UpperArm" + e, "Forearm" + e, .1f, 3 + i, 9, -65, 60, 12, 20), Leg("Forearm" + e, "Cannon" + e, .075f, 3 + i, 6, -30, 110, 6, 8), Leg("Cannon" + e, "Hoof" + e, .055f, 3 + i, 4, -135, 25, 6, 10),
                Leg("Thigh" + e, "Shin" + e, .14f, 5 + i, 14, -40, 80, 12, 20), Leg("Shin" + e, "HindCannon" + e, .08f, 5 + i, 7, -100, 30, 6, 8), Leg("HindCannon" + e, "HindHoof" + e, .055f, 5 + i, 4, -55, 95, 6, 10),
            }));
            s.body = LandAssetBuilder.Body(boxes, .9f, 1.4f, 6);
            s.movement = new AnimalSpecies.MovementConfig { walkSpeed = 1.15f, runSpeed = 7.6f, crawlSpeed = .2f, turnSpeed = 140, injuredSpeedFloor = .3f, injuredBelow = .95f, canRunAbove = .75f,
                castHeight = 1.2f, castRadius = .35f, castDistance = 2.1f, slopeLength = 1.2f, arcTurns = true };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = 1.15f, runClipSpeed = 4.6f, hitClipDamage = 28 };
            s.behaviour = new AnimalSpecies.BehaviourConfig
            {
                temperament = AnimalSpecies.Temperament.Skittish, sight = 30, hearing = 14, viewAngle = 300,
                idle = new AnimalSpecies.Pastime(3, 6, 14), wander = new AnimalSpecies.Pastime(3, 6, 16), eat = new AnimalSpecies.Pastime(4, 8, 20), drink = new AnimalSpecies.Pastime(.4f, 6, 14),
                wanderTurn = 60, crouching = 2, still = 4, walking = 6, sprinting = 12, alertRange = 1.8f, rushRange = 5, predatorRange = 16, fleesPredators = true,
                fleeMinimum = 4, fleeMaximum = 7, fleeScatter = 30,
            };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = 17, gatherTime = 1.9f, radius = .9f };
        }

        // Lies in wait more than it hunts: jaws open as a warning, and then very little time.
        static void Alligator(AnimalSpecies s)
        {
            s.networkId = 20;
            s.population = Nowhere(Biome("Swamp", .8f, 1, 2, .7f), Biome("Rainforest", .2f));
            s.anatomy = LandAssetBuilder.FourLimbs(220, 200, 320, 90, 40);
            var boxes = new List<AnimalSpecies.Hitbox>
            {
                Box("Pelvis", "Tail1", .18f, 2, 45, 0, 0), Box("Spine", "Chest", .2f, 2, 55, 6, 12), Box("Chest", "Neck1", .19f, 2, 50, 6, 12), Box("Neck1", "Head", .15f, 1, 18, 8, 18), Box("Head", "HeadTip", .1f, 0, 20, 8, 15),
                Box("Tail1", "Tail3", .13f, 2, 20, 8, 20), Box("Tail3", "Tail5", .1f, 2, 12, 8, 22), Box("Tail5", "Tail8", .06f, 2, 6, 8, 25),
            };
            // limp legs give way: any stiffer and they prop the belly off the ground
            boxes.AddRange(Sides((e, i) => new[]
            {
                Box("UpperArm" + e, "Forearm" + e, .06f, 3 + i, 3, 30, 85), Box("Forearm" + e, "Hand" + e, .042f, 3 + i, 2, 15, 85),
                Box("Thigh" + e, "Shin" + e, .075f, 5 + i, 4, 30, 85), Box("Shin" + e, "HindFoot" + e, .05f, 5 + i, 2.5f, 15, 85),
            }));
            s.body = new AnimalSpecies.BodyConfig { hitboxes = boxes.ToArray(), ragdoll = true, solidSkin = true, hitRadius = 1, hitHeight = .25f, recoil = 6 };
            s.movement = new AnimalSpecies.MovementConfig { walkSpeed = .32f, runSpeed = 2.4f, crawlSpeed = .12f, turnSpeed = 100, injuredSpeedFloor = .35f, castHeight = .25f, castRadius = .18f, castDistance = 1.9f, slopeLength = 1.4f, arcTurns = true };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = .32f, runClipSpeed = 1, hitClipDamage = 28 };
            s.behaviour = new AnimalSpecies.BehaviourConfig
            {
                temperament = AnimalSpecies.Temperament.Defensive, sight = 14, hearing = 12, viewAngle = 270, rushRange = 4, predatorRange = 0,
                idle = new AnimalSpecies.Pastime(8, 15, 45), wander = new AnimalSpecies.Pastime(1.5f, 5, 12), eat = new AnimalSpecies.Pastime(.5f, 4, 7), wanderTurn = 70,
                aggroRadius = 6, giveUpRadius = 10, biteReach = 2, biteDamage = 45, biteCooldown = 2.6f, retreatHealth = .25f, leash = 14, pursuitSeconds = 6, endurance = 5, memorySeconds = 4,
                fleeMinimum = 4, fleeMaximum = 6, fleeScatter = 30,
            };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = 10, gatherTime = 1.7f, radius = .9f };
        }

        static void Frog(AnimalSpecies s)
        {
            s.networkId = 21;
            s.population = Nowhere(Biome("Swamp", 1, 1, 4, .4f), Biome("Temperate Woodland", .3f), Biome("Rainforest", .5f, 1, 3, .5f));
            s.anatomy.regions = new[] { Region("Body", AnimalRegionKind.Body, 3) };
            var boxes = new List<AnimalSpecies.Hitbox> { Box("Pelvis", "Chest", .015f, 0, .1f, 0, 0), Box("Chest", "Head", .015f, 0, .1f, 8, 12), Box("Head", "HeadTip", .012f, 0, .1f, 10, 15) };
            boxes.AddRange(Sides((e, i) => new[]
            {
                Box("UpperArm" + e, "Forearm" + e, .005f, 0, .03f, 10, 40), Box("Forearm" + e, "Hand" + e, .004f, 0, .03f, 5, 40),
                Box("Thigh" + e, "Shin" + e, .007f, 0, .04f, 10, 45), Box("Shin" + e, "Tarsus" + e, .006f, 0, .04f, 5, 50), Box("Tarsus" + e, "Foot" + e, .004f, 0, .03f, 5, 45),
            }));
            s.body = Small(boxes, .22f, .03f);
            s.movement = new AnimalSpecies.MovementConfig { walkSpeed = .14f, runSpeed = 1.2f, turnSpeed = 360, castHeight = .06f, castRadius = .03f, castDistance = .35f, arcTurns = true };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = .14f, runClipSpeed = .66f, hitClipDamage = 1 };
            s.behaviour = new AnimalSpecies.BehaviourConfig
            {
                temperament = AnimalSpecies.Temperament.Skittish, sight = 6, hearing = 4, viewAngle = 320,
                idle = new AnimalSpecies.Pastime(6, 5, 18), wander = new AnimalSpecies.Pastime(2, 2, 6), eat = new AnimalSpecies.Pastime(1, 2.7f, 5.4f),
                wanderTurn = 140, crouching = .8f, still = 1.6f, walking = 2.4f, sprinting = 3.5f, alertRange = 1.8f, rushRange = 2, predatorRange = 4, fleesPredators = true,
                fleeMinimum = 1.5f, fleeMaximum = 3, fleeScatter = 60,
            };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = 1, gatherTime = .5f, radius = .2f };
        }

        static void Scorpion(AnimalSpecies s)
        {
            s.networkId = 22;
            s.population = Nowhere(Biome("Desert Sand", .8f), Biome("Badlands", .6f), Biome("Dry Soil", .4f));
            s.anatomy.regions = new[] { Region("Body", AnimalRegionKind.Body, 3) };
            var boxes = new List<AnimalSpecies.Hitbox>
            {
                Box("Head", "Chelicera.L", .007f, 0, .1f, 0, 0), Box("Meso1", "Meso7", .007f, 0, .1f, 6, 10),
                Box("Meta1", "Meta3", .004f, 0, .04f, 8, 45), Box("Meta3", "Meta5", .004f, 0, .04f, 8, 45), Box("Meta5", "Telson", .004f, 0, .04f, 8, 45),
            };
            boxes.AddRange(Sides((e, i) => new[]
            {
                Box("PalpFemur" + e, "Chela" + e, .004f, 0, .03f, 10, 35), Box("Chela" + e, "ChelaFinger" + e, .005f, 0, .03f, 10, 35),
                Box("Leg1Femur" + e, "Leg1Tarsus" + e, .0025f, 0, .02f, 10, 40), Box("Leg2Femur" + e, "Leg2Tarsus" + e, .0025f, 0, .02f, 10, 40),
                Box("Leg3Femur" + e, "Leg3Tarsus" + e, .0025f, 0, .02f, 10, 40), Box("Leg4Femur" + e, "Leg4Tarsus" + e, .0025f, 0, .02f, 10, 40),
            }));
            s.body = Small(boxes, .22f, .03f);
            s.movement = new AnimalSpecies.MovementConfig { walkSpeed = .07f, runSpeed = .18f, turnSpeed = 220, castHeight = .05f, castRadius = .025f, castDistance = .2f, arcTurns = true };
            s.animation = new AnimalSpecies.AnimationConfig { walkClipSpeed = .036f, runClipSpeed = .075f, hitClipDamage = 1 };
            s.behaviour = new AnimalSpecies.BehaviourConfig
            {
                temperament = AnimalSpecies.Temperament.Defensive, sight = 2.5f, hearing = 2, viewAngle = 360, rushRange = .8f, predatorRange = 2, fleesPredators = true,
                idle = new AnimalSpecies.Pastime(6, 8, 25), wander = new AnimalSpecies.Pastime(3, 5, 14), eat = new AnimalSpecies.Pastime(.6f, 4, 8), wanderTurn = 110,
                aggroRadius = 1.4f, giveUpRadius = 1.8f, biteReach = .45f, biteDamage = 14, biteCooldown = 2, retreatHealth = .5f, leash = 2, pursuitSeconds = 4, endurance = 3, memorySeconds = 2,
                fleeMinimum = 3, fleeMaximum = 6, fleeScatter = 45,
            };
            s.yield = new AnimalSpecies.YieldConfig { item = ItemId.RawMeat, amount = 1, gatherTime = .5f, radius = .2f };
        }
    }
}

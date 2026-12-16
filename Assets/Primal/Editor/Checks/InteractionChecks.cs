using System;
using System.Reflection;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;
using BodyPart = Primal.Gameplay.BodyPart;

namespace Primal.EditorTools
{
    static class InteractionChecks
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static void Require(bool ok, string message) { if (!ok) throw new Exception(message); }

        [MenuItem("PRIMAL/Validate Pickup and Stone Interactions")]
        public static void Run()
        {
            Require(!Application.isPlaying, "Run outside Play Mode");
            var actor = new GameObject("Interaction fixture");
            try
            {
                var field = actor.AddComponent<ResourceField>();
                var rock = field.RockSource(Vector3.zero, 1);
                field.sources.Add(rock);
                foreach (ItemId item in Enum.GetValues(typeof(ItemId)))
                {
                    int before = rock.remaining;
                    bool axe = item == ItemId.HandAxe || item == ItemId.StoneAxe;
                    Require(field.Use(rock, Vector3.zero, out var reward, item) == axe, "Stone tool gate: " + item);
                    Require(rock.remaining == before - (axe ? 1 : 0), "Stone consumed only by axe: " + item);
                    Require(reward == null, "Boulder chips must be collected from the ground: " + item);
                }
                int remaining = rock.remaining;
                field.Harvest(rock);
                Require(rock.remaining == remaining, "Direct hand gathering cannot bypass stone tool gate");
                var loose = field.PickupSource(ItemId.Flint, Vector3.zero, null);
                field.sources.Add(loose);
                Require(loose.IsPickup && !loose.RequiresStrike && loose.gatherTime == .65f, "Loose items use single pickup timing");
                Require(field.Use(loose, Vector3.zero, out var pickup) && pickup[0].item == ItemId.Flint && !field.sources.Contains(loose), "Pickup rewards exactly once");
                Require(!field.Use(loose, Vector3.zero, out _), "Removed pickup cannot pay twice");
                var stone = field.PickupSource(ItemId.Stone, Vector3.zero, null);
                field.sources.Add(stone);
                Require(!stone.RequiresStrike && stone.gatherTime == .65f, "Loose stones use crouch-and-grab pickup");
                Require(field.Use(stone, Vector3.zero, out var stoneReward) && stoneReward[0].item == ItemId.Stone && stoneReward[0].count == 1, "Loose stones can be picked up bare-handed");
                Require(!field.Use(stone, Vector3.zero, out _), "Loose stones pay once");
                var bush = field.BushSource(Vector3.zero, 1, false, null);
                Require(!bush.IsPickup && !bush.RequiresStrike && bush.gatherTime == .7f, "Bush gathering timing stays unchanged");
                var health = actor.AddComponent<AnatomicalHealth>();
                var hands = actor.AddComponent<PlayerInteraction>();
                typeof(PlayerInteraction).GetField("health", Private).SetValue(hands, health);
                typeof(PlayerInteraction).GetField("bareFist", Private).SetValue(hands, true);
                typeof(PlayerInteraction).GetField("strikingArm", Private).SetValue(hands, BodyPart.LeftArm);
                var hurt = typeof(PlayerInteraction).GetMethod("HurtPunchingArm", Private);
                hurt.Invoke(hands, null); hurt.Invoke(hands, null);
                Require(health.GetHealth(BodyPart.LeftArm) == 98 && health.GetHealth(BodyPart.RightArm) == 100, "Punch contact damages only striking arm, once per swing");
                typeof(PlayerInteraction).GetField("bareFist", Private).SetValue(hands, false);
                typeof(PlayerInteraction).GetField("hurtFist", Private).SetValue(hands, false);
                hurt.Invoke(hands, null);
                Require(health.GetHealth(BodyPart.LeftArm) == 98, "Weapon strikes do not damage own arm");
                Debug.Log("Interaction checks PASS: pickup rewards, bush timing, every stone tool, and punch arm damage.");
            }
            finally { UnityEngine.Object.DestroyImmediate(actor); }
        }
    }
}

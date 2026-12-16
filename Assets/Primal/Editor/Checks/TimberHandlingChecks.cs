using System;
using System.IO;
using System.Reflection;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using BodyPart = Primal.Gameplay.BodyPart;

namespace Primal.EditorTools
{
    public static class TimberHandlingChecks
    {
        static int checks;
        static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
            checks++;
        }
        [MenuItem("PRIMAL/Validation/Timber Handling")]
        public static void Run()
        {
            Require(!Application.isPlaying, "Run outside Play Mode"); checks = 0;
            var actor = new GameObject("Timber handling fixture");
            var log = new GameObject("Timber contact fixture");
            Mesh mesh = null;
            BuildingDefinition def = null;
            try
            {
                var small = new TimberData { r0 = .08f, r1 = .08f, height = 8, y0 = 2, y1 = 4 };
                var large = new TimberData { r0 = .16f, r1 = .16f, height = 8, y0 = 2, y1 = 4,
                    cuts = new[] { new TrunkCut { y = 2, depth = .9f, toward = Vector2.right } } };
                Require(small.Valid && large.Valid && Mathf.Approximately(large.Mass / small.Mass, 4), "Mass follows diameter squared");
                var worldGo = new GameObject("Diameter boundary fixture"); worldGo.transform.SetParent(actor.transform);
                var world = worldGo.AddComponent<BuildingWorld>();
                var piece = worldGo.AddComponent<BuildingPiece>();
                def = ScriptableObject.CreateInstance<BuildingDefinition>();
                def.parts = new[] { new BuildPart { item = ItemId.Log, count = 1, size = new Vector3(.2f, 2, .2f), minLogDiameter = .25f } };
                piece.def = def; piece.state = new BuildingRecord { id = 17 }; piece.BuiltStability = 1; world.pieces[17] = piece;
                var refund = world.Execute(new BuildOp { kind = BuildOpKind.Fit, piece = 17, item = ItemId.Log, amount = 1, timber = small }, worldGo.transform.position);
                Require(piece.state.placed == 0 && refund.Count == 1 && refund[0].timber == small, "Host rejects undersized timber and refunds the original log");
                var shortLog = JsonUtility.FromJson<TimberData>(JsonUtility.ToJson(large)); shortLog.y1 = 3.5f;
                Require(shortLog.Mass < large.Mass, "Shorter logs weigh less");
                Require(TimberData.Checked(new TimberData { r0 = float.NaN }) .Valid, "Invalid save dimensions fall back safely");
                mesh = large.Mesh();
                Require(mesh.subMeshCount == 2 && Mathf.Abs(mesh.bounds.size.y - large.Length) < .02f && Mathf.Abs(mesh.bounds.center.y) < .02f, "Held mesh retains bark, cut wood, length and centred origin");
                var pack = actor.AddComponent<Inventory>();
                pack.CarryLog(small); float lowEffort = pack.LogEffort; pack.ReleaseLog(); pack.CarryLog(large);
                Require(pack.LogEffort > lowEffort && Mathf.Approximately(pack.LogDiameter, .32f), "Carry effort uses the individual log");
                var save = new SaveData { carryingLog = true, carriedTimber = large };
                var restored = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(save));
                pack.Load(null, restored.carryingLog, restored.carriedTimber);
                Require(pack.CarryingLog && pack.CarriedTimber.cuts.Length == 1 && pack.CarriedTimber.y0 == 2 && pack.CarriedTimber.Diameter == large.Diameter, "Save round trip preserves shape and cuts");
                var health = actor.AddComponent<AnatomicalHealth>(); health.ResetHealth();
                var stamina = actor.AddComponent<PlayerStamina>();
                stamina.SetValue(100); stamina.Simulate(1, false, true, lowEffort); float smallDrain = 100 - stamina.Current;
                stamina.SetValue(100); stamina.Simulate(1, false, true, pack.LogEffort);
                Require(100 - stamina.Current > smallDrain * 3.9f, "A thicker log requires more stamina to hold");
                var member = new BuildComponent { minLogDiameter = .2f, maxLogDiameter = .4f };
                Require(!member.AcceptsLog(small.Diameter) && member.AcceptsLog(large.Diameter) && !member.AcceptsLog(.5f) && !member.AcceptsLog(float.NaN), "Building rejects undersized, oversized and invalid diameters");
                var op = new BuildOp { kind = BuildOpKind.Fit, item = ItemId.Log, amount = 1, timber = large };
                using (var stream = new MemoryStream())
                {
                    var writer = new BinaryWriter(stream); op.Write(writer); writer.Flush(); stream.Position = 0;
                    var copy = BuildOp.Read(new BinaryReader(stream));
                    Require(copy.timber.cuts.Length == 1 && copy.timber.Diameter == large.Diameter, "Build network packet retains timber for validation and refunds");
                }
                Require(TimberPiece.ImpactDamage(100, 4) > TimberPiece.ImpactDamage(100, 2) && TimberPiece.ImpactDamage(200, 2) > TimberPiece.ImpactDamage(100, 2) && TimberPiece.ImpactDamage(100, .2f) == 0, "Impact damage follows mass and speed, with harmless slow touches");
                actor.transform.position = new Vector3(5000, 5000, 5000);
                var motor = actor.AddComponent<PlayerMotor>();
                var trunk = log.AddComponent<TimberPiece>(); trunk.r0 = trunk.r1 = .16f; trunk.height = trunk.y1 = 2.4f;
                log.transform.SetPositionAndRotation(actor.transform.position + new Vector3(-1.2f, 1, 0), Quaternion.FromToRotation(Vector3.up, Vector3.right));
                trunk.body = log.AddComponent<Rigidbody>(); trunk.body.useGravity = false; trunk.body.mass = 100; trunk.body.velocity = Vector3.down * 3;
                var regions = new[] { BodyPart.Head, BodyPart.Torso, BodyPart.LeftLeg, BodyPart.RightLeg };
                for (int i = 0; i < regions.Length; i++)
                {
                    var go = new GameObject("Contact " + regions[i]); go.transform.SetParent(actor.transform, false);
                    go.transform.localPosition = new Vector3(-.75f + i * .5f, .97f, 0);
                    var col = go.AddComponent<SphereCollider>(); col.radius = .08f; col.isTrigger = true;
                    var box = go.AddComponent<BodyPartHitbox>(); box.owner = health; box.part = regions[i];
                }
                Physics.SyncTransforms();
                var crush = typeof(TimberPiece).GetMethod("Crush", BindingFlags.Instance | BindingFlags.NonPublic);
                crush.Invoke(trunk, null);
                foreach (var part in regions) Require(health.GetHealth(part) < 100, "Falling timber damages contacted " + part);
                float after = health.GetHealth(BodyPart.Torso); crush.Invoke(trunk, null);
                Require(health.GetHealth(BodyPart.Torso) == after, "Several colliders or physics ticks cannot repeat an impact");
                trunk.body.velocity = Vector3.zero; trunk.body.isKinematic = true;
                typeof(TimberPiece).GetField("lastVelocity", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(trunk, Vector3.zero);
                crush.Invoke(trunk, null);
                Require(health.GetHealth(BodyPart.Torso) == after, "Stopped timber never damages overlapping regions");
                health.ResetHealth(); trunk.body.isKinematic = false; trunk.body.velocity = Vector3.down * 3;
                ((System.Collections.IDictionary)typeof(TimberPiece).GetField("struck", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(trunk)).Clear();
                log.transform.position += Vector3.forward * .17f; Physics.SyncTransforms();
                crush.Invoke(trunk, null);
                Require(health.GetHealth(BodyPart.Torso) == 100, "A moving trunk grazing beside a region is harmless");
                log.transform.position -= Vector3.forward * .17f; Physics.SyncTransforms();
                trunk.body.velocity = Vector3.down * .8f;
                typeof(TimberPiece).GetField("lastVelocity", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(trunk, Vector3.zero);
                crush.Invoke(trunk, null);
                Require(health.GetHealth(BodyPart.Torso) == 100, "A slow overhead touch is harmless");
                stamina.SetValue(0); stamina.Simulate(2, false, true, lowEffort);
                Require(pack.CarryingLog && health.GetHealth(BodyPart.LeftLeg) < 100 && health.GetHealth(BodyPart.RightLeg) < 100 && health.GetHealth(BodyPart.Torso) == 100, "Exhaustion keeps the log and strains only the legs");
                health.hasStateAuthority = false; float remote = health.GetHealth(BodyPart.Torso); crush.Invoke(trunk, null);
                Require(health.GetHealth(BodyPart.Torso) == remote, "Remote proxies never apply a second injury");
                Debug.Log($"[Primal] Timber handling checks PASSED ({checks} assertions).");
            }
            finally
            {
                if (mesh) Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(log); Object.DestroyImmediate(actor);
                if (def) Object.DestroyImmediate(def);
            }
        }
    }
}

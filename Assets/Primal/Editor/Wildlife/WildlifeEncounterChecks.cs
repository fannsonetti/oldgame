using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Primal.Gameplay;
using UnityEngine;

namespace Primal
{
    // Run in a blank editor with -batchmode -executeMethod Primal.WildlifeEncounterChecks.Run -quit
    public static class WildlifeEncounterChecks
    {
        static void Check(bool pass, string label)
        {
            if (!pass) throw new System.Exception(label);
            Debug.Log("[Encounter] PASS " + label);
        }

        static void CheckRegion()
        {
            var data = new TerrainData { heightmapResolution = 33, size = new Vector3(WorldRegions.Res, 100, WorldRegions.Res) };
            var ground = Terrain.CreateTerrainGameObject(data);
            try
            {
                var dry = typeof(AnimalField).GetMethod("Dry", BindingFlags.Static | BindingFlags.NonPublic);
                bool Allowed(int index)
                {
                    var p = new Vector3(index % WorldRegions.Res + .5f, 0, index / WorldRegions.Res + .5f);
                    return (bool)dry.Invoke(null, new object[] { p });
                }
                var map = WorldRegions.Map;
                int grass = System.Array.IndexOf(map, (byte)Biomes.Grassland);
                int other = System.Array.IndexOf(map, (byte)Biomes.Savanna);
                Check(grass >= 0 && other >= 0 && Allowed(grass) && !Allowed(other), "grassland boundary on baked region map");
            }
            finally
            {
                Object.DestroyImmediate(ground);
                Object.DestroyImmediate(data);
            }
        }

        public static void Run()
        {
            var root = new GameObject("Wildlife fixture");
            root.SetActive(false);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.SetActive(false);
            try
            {
                var session = root.AddComponent<GameplaySession>();
                var resources = root.AddComponent<ResourceField>();
                var host = root.AddComponent<AnimalField>();
                var guest = root.AddComponent<AnimalField>();
                host.Begin(session, resources);
                guest.Begin(session, resources);
                guest.populate = host.populate = guest.authority = false;
                session.environment = root.AddComponent<CampsiteEnvironment>();
                var human = new GameObject("Player");
                human.SetActive(false);
                human.transform.SetParent(root.transform);
                var player = human.AddComponent<PlayerMotor>();
                player.GetComponent<AnatomicalHealth>().ResetHealth();
                ((Dictionary<int, PlayerMotor>)session.Players).Add(1, player);
                var simulate = typeof(AnimalField).GetMethod("Simulate", BindingFlags.Instance | BindingFlags.NonPublic);
                void Step(Animal a) => simulate.Invoke(host, new object[] { a, .05f });
                var wolf = host.Species("Wolf");
                foreach (var name in new[] { "Sheep", "Ram", "Chicken", "Rabbit" })
                {
                    var kind = host.Species(name);
                    var a = host.Spawn(kind, Vector3.forward * 2, 180);
                    Step(a);
                    Check((a.brain.Activity == AnimalActivity.Flee) == (name == "Rabbit"), name + " human proximity");
                    a.brain.ResetEncounter();
                    player.Mirror(new MotorState { speed = 6, velocity = Vector3.forward * 6 });
                    Step(a);
                    Check(a.brain.Activity == AnimalActivity.Flee, name + " approaching sprint");
                    player.Mirror(default);
                    a.brain.ResetEncounter();
                    var hunter = host.Spawn(wolf, Vector3.forward * 4, 180);
                    Step(hunter);
                    Step(a);
                    Check(hunter.brain.Target == a.transform.GetInstanceID() && a.brain.Activity == AnimalActivity.Flee, name + " predation");
                    a.brain.ResetEncounter();
                    a.brain.Hurt(a.transform.position, Vector3.zero);
                    Check(a.brain.Activity == AnimalActivity.Flee, name + " injury");
                    host.animals.Clear();
                }

                var lead = host.Spawn(wolf, Vector3.forward * 11, 180);
                var wing = host.Spawn(wolf, Vector3.forward * 11 + Vector3.right, 180);
                lead.pack = wing.pack = 1;
                Step(lead); Step(wing);
                Check(lead.brain.Phase == Encounter.Stalk && wing.brain.Target == lead.brain.Target &&
                    Mathf.Abs(Mathf.DeltaAngle(lead.brain.Yaw, wing.brain.Yaw)) > 5, "pack approach");
                for (int i = 0; i < 33; i++) Step(lead);
                Check(lead.motion.activity == AnimalActivity.Chase, "stalk to chase");
                using (var stream = new MemoryStream())
                {
                    host.Write(new BinaryWriter(stream));
                    stream.Position = 0;
                    guest.Read(new BinaryReader(stream));
                    var copy = guest.Find(lead.id);
                    Check(copy.motion.activity == AnimalActivity.Chase && copy.motion.run &&
                        copy.netPosition == lead.transform.position && stream.Position == stream.Length, "guest snapshot");
                    bool requested = false;
                    guest.Request = blow => requested = blow.id == copy.id;
                    guest.Strike(copy.id);
                    typeof(AnimalField).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(guest, null);
                    Check(requested && !copy.dead && !copy.brain.Engaged && copy.brain.Timer == 0, "guest forwards damage and only mirrors");
                }
                wall.transform.position = new Vector3(0, 1, 4);
                wall.transform.localScale = new Vector3(20, 4, .5f);
                wall.SetActive(true);
                Physics.SyncTransforms();
                Step(lead);
                Check(lead.brain.Phase == Encounter.Search && lead.brain.LastKnown == Vector3.zero, "wall breaks sight");
                for (int i = 0; i < 104; i++) Step(lead);
                Check(!lead.brain.Engaged && lead.transform.position.z > 4, "search expires without crossing wall");
                host.animals.Clear();
                var listener = host.Spawn(wolf, Vector3.forward * 7, 180);
                player.Mirror(new MotorState { speed = 6, velocity = Vector3.right * 6 });
                Step(listener);
                Check(listener.brain.Phase == Encounter.Search && !listener.brain.Engaged, "noise through cover only prompts investigation");
                player.Mirror(default);
                wall.SetActive(false);
                host.animals.Clear();

                int hits = 0;
                host.Bit = (victim, part, damage, item, point, force) => { if (victim == player && damage > 0) hits++; };
                var attacker = host.Spawn(wolf, Vector3.forward, 180);
                for (int i = 0; i < 15; i++) Step(attacker);
                Check(hits > 0, "host dispatches a close bite to player owner");
                host.animals.Clear();
                hits = 0;
                var dodged = host.Spawn(wolf, Vector3.forward, 180);
                Step(dodged);
                player.transform.position = Vector3.back * 6;
                for (int i = 0; i < 15; i++) Step(dodged);
                Check(hits == 0, "dodging during windup prevents a hit");
                host.animals.Clear();

                player.Mirror(new MotorState { speed = 6.4f, velocity = Vector3.back * 6.4f });
                var pursuit = host.Spawn(wolf, player.transform.position + Vector3.forward * 5, 180);
                Step(pursuit);
                Check(pursuit.motion.run, "close wolf pursues immediately");
                for (int i = 0; i < 235; i++)
                {
                    player.transform.position += Vector3.back * (.05f * 6.4f);
                    Step(pursuit);
                }
                Check(!pursuit.brain.Engaged && hits == 0 && pursuit.transform.position.z < -15, "solo sprint escape");
                var brain = new AnimalBrain(wolf.behaviour);
                var contact = new Threat { seen = true, id = 1, distance = 8, position = Vector3.forward * 8 };
                for (int i = 0; i < 125; i++) brain.Think(Vector3.zero, contact, .1f);
                Check(!brain.Engaged && brain.Phase == Encounter.Retreat, "endurance ends uninterrupted pursuit");
                for (int i = 0; i < 100; i++) brain.Think(Vector3.zero, default, .1f);
                Check(brain.Phase == Encounter.Calm && brain.CanHunt, "ordinary activity resumes");
                brain.Think(Vector3.zero, contact, .1f);
                brain.Condition = .1f;
                brain.Think(Vector3.zero, contact, .1f);
                Check(brain.Phase == Encounter.Retreat, "injured wolf disengages");
                host.animals.Clear();
                var ewe = host.Spawn(host.Species("Sheep"), Vector3.forward * 3, 90);
                ewe.pack = 4; ewe.wool = .73f;
                int torso = ewe.anatomy.Find(AnimalRegionKind.Torso);
                float before = ewe.anatomy[torso].health;
                host.Strike(ewe.id, ItemId.None, 5, Vector3.forward);
                Check(ewe.anatomy[torso].health < before && ewe.brain.Activity == AnimalActivity.Flee, "host injury and flight");
                var saved = host.Capture();
                host.animals.Clear();
                typeof(AnimalField).GetMethod("Restore", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(host, new object[] { saved });
                var restored = host.Find(ewe.id);
                Check(restored.wool == ewe.wool && restored.woolTint == ewe.woolTint && restored.pack == ewe.pack &&
                    restored.anatomy[torso].health == ewe.anatomy[torso].health, "persistent fleece, pack and anatomy");
                CheckRegion();
                Debug.Log("[Encounter] COMPLETE");
            }
            finally
            {
                Object.DestroyImmediate(wall);
                Object.DestroyImmediate(root);
            }
        }
    }
}

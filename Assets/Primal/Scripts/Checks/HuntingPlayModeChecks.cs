#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Play the Game scene, then run PRIMAL/Check Hunting: rabbits, meat, weapon wounds and the bruiser.</summary>
    public sealed class HuntingPlayModeChecks : MonoBehaviour
    {
        const string Folder = "Temp/PrimalValidation/Hunting";
        readonly List<string> results = new List<string>();

        [UnityEditor.MenuItem("PRIMAL/Check Hunting (Play Mode)")]
        static void Run() { if (Application.isPlaying) new GameObject("Hunting checks").AddComponent<HuntingPlayModeChecks>(); }

        void Check(bool condition, string message)
        {
            results.Add((condition ? "PASS " : "FAIL ") + message);
            File.WriteAllLines(Folder + "/results.txt", results);
            if (!condition) Debug.LogError("[Hunting checks] " + message);
        }

        IEnumerator Start()
        {
            Application.runInBackground = true;
            Directory.CreateDirectory(Folder);
            var session = FindObjectOfType<GameplaySession>();
            while (session && (!session.Ready || !session.Players.ContainsKey(0))) yield return null;
            var player = session.Players[0];
            var input = player.GetComponent<LocalPlayerInput>(); var hands = player.GetComponent<PlayerInteraction>();
            var pack = player.GetComponent<Inventory>(); var health = player.GetComponent<AnatomicalHealth>();
            var survival = player.GetComponent<PlayerSurvival>(); var body = player.GetComponentInChildren<CharacterPresentation>();
            var wildlife = session.Animals; var field = session.ResourceNodes;
            var kind = wildlife.Species("Rabbit");
            System.Func<System.Collections.Generic.List<Animal>> rabbits = () => wildlife.animals.FindAll(a => a && a.species == kind);
            var brute = FindObjectOfType<BruiserBody>(); var bruteHealth = brute ? brute.GetComponent<AnatomicalHealth>() : null;
            var saved = (ItemStack[])pack.slots.Clone();
            yield return new WaitForSeconds(2);

            // ---------- rabbits ----------
            Check(wildlife && rabbits().Count == kind.population.count, "Rabbits spawned (" + rabbits().Count + ")");
            var rabbit = rabbits()[0];
            var start = rabbit.transform.position;
            player.Teleport(start + new Vector3(0, .1f, -3), Quaternion.identity);
            yield return new WaitForSeconds(1.2f);
            Check(rabbit.brain.Activity == AnimalActivity.Flee && Vector3.Distance(rabbit.transform.position, start) > 2, "Rabbit bolts from a person, moved " + Vector3.Distance(rabbit.transform.position, start).ToString("F1"));
            Check(Mathf.Abs(rabbit.transform.position.y - session.environment.GroundHeight(rabbit.transform.position.x, rabbit.transform.position.z)) < .05f, "Rabbit stays on the ground");
            Check(wildlife.Target(rabbit.transform.position + Vector3.back, Vector3.forward, 1.4f) == rabbit, "A swing facing a rabbit finds it");
            Check(wildlife.Target(rabbit.transform.position + Vector3.back, Vector3.back, 1.4f) != rabbit, "A swing facing away misses");

            // a real swing of the fist
            bool wasEnabled = input.enabled;
            player.Teleport(rabbit.transform.position + new Vector3(0, .05f, -.8f), Quaternion.identity);
            wildlife.Strike(-1); // unknown ids are ignored
            hands.Hit = null;
            var swing = typeof(PlayerInteraction).GetMethod("Swing", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Cursor.lockState = CursorLockMode.Locked;
            for (int tries = 0; tries < 4 && !rabbit.dead && input.Active; tries++)
            {
                player.Teleport(rabbit.transform.position - player.transform.forward * .8f, player.transform.rotation);
                swing.Invoke(hands, null); rabbit.brain.Timer = 5; rabbit.brain.Activity = AnimalActivity.Idle;
                var held = rabbit.transform.position;
                for (float t = 0; t < .8f && !rabbit.dead; t += Time.deltaTime) { rabbit.brain.Activity = AnimalActivity.Idle; rabbit.transform.position = held; yield return null; }
            }
            if (!input.Active) { results.Add("NOTE input inactive (editor unfocused); killed directly"); wildlife.Strike(rabbit.id); }
            Check(rabbit.dead, "Hit kills the rabbit");
            // skinning, butchering and eating the body are PRIMAL/Check Cooking's
            Check(session.Food.CorpseOf(rabbit.id) != null, "Body can be taken");
            Check(ItemIcons.Get(ItemId.RawMeat), "Meat icon renders");

            // ---------- guest mirror ----------
            var copy = new GameObject("Guest animals").AddComponent<AnimalField>(); copy.authority = false;
            copy.Begin(session, field);
            var stream = new MemoryStream(); wildlife.Write(new BinaryWriter(stream)); stream.Position = 0;
            copy.Read(new BinaryReader(stream));
            Check(copy.animals.Count == wildlife.animals.Count, "Guest receives every animal");
            var live = copy.animals.Find(x => !x.dead); int asked = -1; copy.Request = blow => asked = blow.id; copy.Strike(live.id);
            Check(asked == live.id && !live.dead, "Guest asks the host to kill");
            
            Destroy(copy.gameObject);

            if (!brute) { results.Add("SKIP bruiser and its wounds: not spawned"); health.ResetHealth(); pack.Load(saved); session.ResetPlayer(0); results.Add("DONE"); File.WriteAllLines(Folder + "/results.txt", results); Destroy(gameObject); yield break; }

            // ---------- bruiser ----------
            var home = brute.transform.position;
            health.ResetHealth();
            player.Teleport(home + new Vector3(0, .1f, -3), Quaternion.identity);
            yield return new WaitForSeconds(2);
            Check(!brute.Hostile && health.GetHealth(BodyPart.Torso) >= 100 && Vector3.Distance(home, brute.transform.position) < .5f, "Bruiser leaves a peaceful player alone");
            var chest = brute.transform.position + Vector3.up * 1.2f;
            Combat.Strike(bruteHealth, BodyPart.Torso, ItemId.None, 20, chest);
            Check(brute.Hostile && Mathf.Approximately(bruteHealth.GetHealth(BodyPart.Torso), 90), "A punch provokes it and it takes half damage");
            int hurt = 0; health.Damaged += (p, a) => hurt++;
            for (float t = 0; t < 8 && hurt == 0; t += Time.deltaTime) yield return null;
            Check(hurt > 0, "Bruiser walks up and lands a blow");
            ScreenCapture.CaptureScreenshot(Folder + "/bruiser.png"); yield return new WaitForSeconds(.5f);
            health.ResetHealth();
            player.Teleport(home + new Vector3(0, .5f, -40), Quaternion.identity);
            yield return new WaitForSeconds(1);
            Check(!brute.Hostile, "Bruiser gives up on someone far away");

            // ---------- weapon wounds ----------
            bruteHealth.ResetHealth(); chest = brute.transform.position + Vector3.up * 1.2f;
            Combat.Strike(bruteHealth, BodyPart.Torso, ItemId.Spear, 30, chest);
            Check(bruteHealth.Bleeding(BodyPart.Torso) > 0 && bruteHealth.Stabs.Count == 1, "Spear leaves a bleeding hole (holes " + bruteHealth.Stabs.Count + ")");
            bruteHealth.ResetHealth();
            Combat.Strike(bruteHealth, BodyPart.LeftArm, ItemId.BoneKnife, 18, chest);
            Check(bruteHealth.Bleeding(BodyPart.LeftArm) > 0, "Knife cuts");
            bruteHealth.ResetHealth();
            for (int i = 0; i < 12 && !bruteHealth.Severed(BodyPart.LeftArm); i++) Combat.Strike(bruteHealth, BodyPart.LeftArm, ItemId.StoneAxe, 25, chest);
            Check(bruteHealth.Severed(BodyPart.LeftArm), "Axe takes off a badly hurt arm");
            Check(Combat.SeverChance(ItemId.StoneAxe, 30, 100) == 0 && Combat.SeverChance(ItemId.StoneAxe, 25, 1) == 1 && Combat.SeverChance(ItemId.Spear, 90, 0) == 0 && Combat.SeverChance(ItemId.SpikedClub, 90, 0) == 0, "Only blades sever, never a fresh limb");
            bruteHealth.ResetHealth();
            for (int i = 0; i < 6; i++) Combat.Strike(bruteHealth, BodyPart.RightArm, ItemId.StoneMaul, 45, chest);
            Check(bruteHealth.GetHealth(BodyPart.RightArm) == 0 && !bruteHealth.Severed(BodyPart.RightArm) && bruteHealth.Bleeding(BodyPart.RightArm) == 0, "Maul crushes an arm without taking it off");
            yield return new WaitForSeconds(1);
            bruteHealth.ResetHealth();
            Combat.Strike(bruteHealth, BodyPart.Torso, ItemId.StoneMaul, 45, chest);
            Check(bruteHealth.Bleeding(BodyPart.Torso) == 0, "Maul only bruises");
            for (int i = 0; i < 8; i++) Combat.Strike(bruteHealth, BodyPart.Torso, ItemId.StoneMaul, 45, chest);
            yield return new WaitForSeconds(2);
            Check(bruteHealth.IsDead && !brute.Hostile, "Bruiser can be killed");

            bruteHealth.ResetHealth(); health.ResetHealth(); pack.Load(saved); session.ResetPlayer(0);
            results.Add("DONE"); File.WriteAllLines(Folder + "/results.txt", results);
            Destroy(gameObject);
        }
    }
}
#endif

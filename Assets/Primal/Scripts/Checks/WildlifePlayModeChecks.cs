#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Play the Game scene, then run PRIMAL/Check Wildlife: anatomy rules, rabbit and wolf behaviour, damage and death.</summary>
    public sealed class WildlifePlayModeChecks : MonoBehaviour
    {
        const string Folder = "Temp/PrimalValidation/Wildlife";
        readonly List<string> results = new List<string>();

        [UnityEditor.MenuItem("PRIMAL/Check Wildlife (Play Mode)")]
        static void Run() { if (Application.isPlaying) new GameObject("Wildlife checks").AddComponent<WildlifePlayModeChecks>(); }

        void Check(bool condition, string message)
        {
            results.Add((condition ? "PASS " : "FAIL ") + message);
            File.WriteAllLines(Folder + "/results.txt", results);
            if (!condition) Debug.LogError("[Wildlife checks] " + message);
        }

        IEnumerator Start()
        {
            Application.runInBackground = true;
            Directory.CreateDirectory(Folder);
            var session = FindObjectOfType<GameplaySession>();
            while (session && (!session.Ready || !session.Players.ContainsKey(0))) yield return null;
            var player = session.Players[0]; var health = player.GetComponent<AnatomicalHealth>();
            var field = session.Animals; var resources = session.ResourceNodes;
            yield return new WaitForSeconds(2);
            var wolfKind = field.Species("Wolf"); var rabbitKind = field.Species("Rabbit");
            Check(wolfKind && rabbitKind, "Both species load");
            int Count(AnimalSpecies k) => field.animals.FindAll(a => a && a.species == k && !a.dead).Count;
            Check(Count(rabbitKind) == rabbitKind.population.count && Count(wolfKind) == wolfKind.population.count, $"Populations: {Count(rabbitKind)} rabbits, {Count(wolfKind)} wolves");

            // ---------- anatomy rules (no scene objects) ----------
            AnimalAnatomy Wolf() => new AnimalAnatomy(wolfKind);
            var a = Wolf(); int head = a.Find(AnimalRegionKind.Head), torso = a.Find(AnimalRegionKind.Torso), legs = a.Find(AnimalRegionKind.Mobility);
            a.Damage(legs, 10, BlowKind.Blunt);
            Check(a.Normalized(head) == 1 && a.Normalized(torso) == 1 && a.Normalized(legs) < 1 && a[legs].bruising > 0 && !a[legs].fractured, "Leg bruise stays in the shared leg pool");
            var stages = new List<MobilityStage> { Wolf().Stage }; var speeds = new List<float> { Wolf().Speed(true) };
            a = Wolf();
            foreach (var hit in new[] { 22f, 22f, 18f, 20f }) { a.Damage(legs, hit, BlowKind.Cut); stages.Add(a.Stage); speeds.Add(a.Speed(true)); }
            bool falling = true; for (int i = 1; i < speeds.Count; i++) falling &= speeds[i] <= speeds[i - 1] && stages[i] >= stages[i - 1];
            Check(falling && stages.Contains(MobilityStage.Injured) && stages.Contains(MobilityStage.Limping) && a.Stage == MobilityStage.Downed && a.Speed(true) == 0 && !a.Dead,
                "Leg damage slows progressively to downed, alive: " + string.Join(", ", stages) + " / " + string.Join(", ", speeds.ConvertAll(s => s.ToString("F2"))));
            a = Wolf(); a.Damage(legs, 25, BlowKind.Blunt);
            Check(a[legs].fractured && !a.CanRun && a.Speed(true) > 0, "A heavy blunt blow breaks a leg: no running (" + a + ")");
            a = Wolf(); a.Damage(torso, 20, BlowKind.Stab); float before = a.Normalized(torso);
            for (int i = 0; i < 40; i++) a.Tick(1);
            Check(before > a.Normalized(torso), "A stab bleeds the torso");
            for (int i = 0; i < 200; i++) a.Tick(1);
            Check(a.Bleeding == 0 && !a.Dead, "The bleed clots");
            a = Wolf(); a.Damage(head, wolfKind.anatomy.regions[head].health + 5, BlowKind.Blunt); Check(a.Dead, "An empty head pool kills");
            a = Wolf(); a.Damage(torso, 200, BlowKind.Cut); Check(a.Dead, "An empty torso pool kills");
            var tiny = new AnimalAnatomy(rabbitKind); tiny.Damage(0, 2, BlowKind.Blunt); Check(tiny.Dead && tiny.Count == 1, "A rabbit has one pool and dies to one hit");
            // the large-animal shape: individual limbs
            var big = new AnimalSpecies.AnatomyConfig { minimumSupportingLimbs = 3, regions = new AnimalSpecies.Region[6] };
            for (int i = 0; i < 6; i++) big.regions[i] = new AnimalSpecies.Region { kind = i == 0 ? AnimalRegionKind.Head : i == 1 ? AnimalRegionKind.Torso : AnimalRegionKind.Limb, health = 50, vital = i < 2 };
            var bear = new AnimalAnatomy(big, wolfKind.movement);
            bear.Damage(2, 60, BlowKind.Cut); bool three = bear.Mobility > 0 && bear.Mobility < 1;
            bear.Damage(3, 60, BlowKind.Cut); Check(three && bear.Stage == MobilityStage.Downed && !bear.Dead, "Individual limbs: stands on three, collapses on two");

            // ---------- a wolf in the world ----------
            field.populate = false;
            var nature = wolfKind.behaviour.temperament; wolfKind.behaviour.temperament = AnimalSpecies.Temperament.Skittish;
            float aggro = wolfKind.behaviour.aggroRadius; wolfKind.behaviour.aggroRadius = 0; // the flight checks come first
            foreach (var other in field.animals.ToArray()) if (other && other.species == wolfKind) field.Remove(other);
            var origin = player.transform.position;
            Animal Place(float ahead)
            {
                var p = origin + new Vector3(0, 0, ahead); p.y = session.environment.GroundHeight(p.x, p.z);
                var made = field.Spawn(wolfKind, p, 0); made.brain.Timer = 60; made.brain.Activity = AnimalActivity.Idle; return made;
            }
            var wolf = Place(60);
            yield return new WaitForSeconds(.5f);
            var boxes = wolf.GetComponentsInChildren<BodyPartHitbox>();
            Check(boxes.Length == wolfKind.body.hitboxes.Length, "Wolf hurtboxes: " + boxes.Length);
            var nose = System.Array.Find(wolf.GetComponentsInChildren<Transform>(), t => t.name == "Head");
            Check(wolf.transform.InverseTransformPoint(nose.position).z > .3f, "Wolf faces forward");
            float lowest = float.MaxValue; foreach (var t in wolf.GetComponentsInChildren<Transform>()) if (t.name.StartsWith("Paw")) lowest = Mathf.Min(lowest, t.position.y - session.environment.GroundHeight(t.position.x, t.position.z));
            Check(lowest > -.15f && lowest < .3f, "Wolf stands on the ground (paw height " + lowest.ToString("F2") + ")");

            wolf.brain.Activity = AnimalActivity.Wander; wolf.brain.Timer = 30; var from = wolf.transform.position;
            yield return new WaitForSeconds(2);
            float walked = Vector3.Distance(from, wolf.transform.position);
            var animator = wolf.GetComponentInChildren<Animator>();
            Check(walked > .8f && walked < 2.2f && animator.GetFloat("Speed") > .5f, "Wolf walks (" + walked.ToString("F2") + " m in 2 s)");

            player.Teleport(wolf.transform.position + wolf.transform.forward * 12 + Vector3.up * .3f, Quaternion.identity);
            yield return new WaitForSeconds(.5f);
            Check(wolf.brain.Activity == AnimalActivity.Alert || wolf.brain.Activity == AnimalActivity.Flee, "Wolf notices a person: " + wolf.brain.Activity);
            player.Teleport(wolf.transform.position + wolf.transform.forward * 6 + Vector3.up * .3f, Quaternion.identity);
            yield return new WaitForSeconds(.3f); from = wolf.transform.position;
            yield return new WaitForSeconds(1.5f);
            float healthy = Vector3.Distance(from, wolf.transform.position);
            Check(wolf.brain.Activity == AnimalActivity.Flee && healthy > 4, "Wolf flees (" + healthy.ToString("F1") + " m in 1.5 s)");

            // a real arrow-style blow on a hurtbox, then limping flight
            int legBox = wolf.HitboxFor(AnimalRegionKind.Mobility);
            var target = wolf.PartCollider(legBox).GetComponent<BodyPartHitbox>();
            field.Strike(target, ItemId.StoneMaul, 30, wolf.PartCollider(legBox).bounds.center, false, Vector3.forward * 6);
            Check(!wolf.dead && wolf.anatomy.Stage == MobilityStage.Limping && wolf.anatomy[legs].fractured, "Maul to a leg: " + wolf.anatomy);
            yield return new WaitForSeconds(1); wolf.brain.Flee(wolf.transform.position, player.transform.position); from = wolf.transform.position;
            yield return new WaitForSeconds(1.5f);
            float limp = Vector3.Distance(from, wolf.transform.position);
            Check(limp < healthy * .4f && animator.GetFloat("Injury") > .8f, "Wolf limps (" + limp.ToString("F2") + " m, injury blend " + animator.GetFloat("Injury").ToString("F2") + ")");
            float paws = animator.speed * wolfKind.animation.GroundSpeed(wolf.motion.run, animator.GetFloat("Injury"));
            Check(Mathf.Abs(paws - wolf.motion.speed) < .05f && wolfKind.animation.GroundSpeed(false, 2) < .25f, $"Limping paws keep pace ({paws:F2} of {wolf.motion.speed:F2} m/s)");
            field.Strike(target, ItemId.StoneAxe, 90, wolf.PartCollider(legBox).bounds.center, false, default);
            yield return new WaitForSeconds(.3f); from = wolf.transform.position;
            yield return new WaitForSeconds(2);
            Check(!wolf.dead && wolf.anatomy.Stage == MobilityStage.Downed && Vector3.Distance(from, wolf.transform.position) < .05f && animator.GetBool("Downed"), "Destroyed legs leave it downed and alive");

            // ---------- the weapon pipeline reaches it ----------
            var prey = Place(14); yield return new WaitForSeconds(.5f);
            player.Teleport(origin, Quaternion.identity); prey.brain.Activity = AnimalActivity.Idle;
            yield return new WaitForFixedUpdate();
            var chest = prey.PartCollider(2).bounds.center; var side = prey.transform.right;
            var shooter = player.GetComponent<PlayerInteraction>();
            float was = prey.anatomy.Normalized(torso);
            ArrowShot.Fire(shooter, health, chest + side * 4, -side, 30);
            for (float t = 0; t < .6f; t += Time.deltaTime) { prey.brain.Activity = AnimalActivity.Idle; yield return null; }
            Check(prey.anatomy.Normalized(torso) < was && prey.anatomy.Bleeding > 0, "An arrow hits and bleeds the torso: " + prey.anatomy);
            var stuck = prey.GetComponentInChildren<ArrowShot>();
            Check(stuck, "The arrow stays in the wolf");

            // ---------- death keeps momentum ----------
            var runner = Place(30); yield return new WaitForSeconds(.3f);
            runner.brain.Flee(runner.transform.position, runner.transform.position - Vector3.forward * 5); runner.brain.Timer = 30;
            yield return new WaitForSeconds(1.2f);
            Vector3 heading = runner.transform.forward; var start = runner.PartBody(0).position;
            field.Kill(runner.id);
            yield return new WaitForSeconds(wolfKind.body.ragdollAfter);   // the Death clip hands over to the ragdoll mid-fall
            yield return new WaitForFixedUpdate(); yield return new WaitForFixedUpdate();
            var velocity = runner.PartBody(0).velocity;
            Check(runner.dead && runner.Ragdolled && !runner.GetComponentInChildren<Animator>().enabled, "Dead wolf goes limp");
            Check(Vector3.Dot(velocity, heading) > 2, "Ragdoll keeps its running momentum (" + Vector3.Dot(velocity, heading).ToString("F1") + " m/s)");
            yield return new WaitForSeconds(.6f); ScreenCapture.CaptureScreenshot(Folder + "/collapse.png");
            yield return new WaitForSeconds(9);
            var at = runner.Centre; float ground = session.environment.GroundHeight(at.x, at.z);
            Check(runner.Settled && Vector3.Dot(at - start, heading) > .4f && at.y - ground > -.1f && at.y - ground < .8f, $"Carcass slides and settles on the ground (slid {Vector3.Dot(at - start, heading):F1} m, height {at.y - ground:F2})");
            var corpse = session.Food.CorpseOf(runner.id);
            Check(corpse != null && corpse.settled && Vector3.Distance(corpse.position, at) < .6f, "The body can be taken where it settled");

            // taking the body removes it, and any arrow in it is left behind
            field.Kill(prey.id); yield return new WaitForSeconds(1);
            var taken = session.Food.CorpseOf(prey.id);
            var reward = session.Food.Execute(new FoodOp { kind = FoodOpKind.Take, id = taken.id }, session.Food.Where(taken));
            yield return null; yield return null;
            Check(reward.Count == 1 && reward[0].item == ItemId.Carcass && !prey && !session.Food.records.ContainsKey(taken.id), "Taking the body gives the carcass and clears it away");
            Check(stuck && !stuck.transform.parent, "The arrow is left on the ground");

            // ---------- network mirror ----------
            var copy = new GameObject("Guest animals").AddComponent<AnimalField>(); copy.authority = false; copy.Begin(session, resources);
            var stream = new MemoryStream(); field.Write(new BinaryWriter(stream)); long bytes = stream.Length; stream.Position = 0;
            copy.Read(new BinaryReader(stream));
            Check(copy.animals.Count == field.animals.Count && bytes < 1150, $"Guest receives every animal ({copy.animals.Count}, {bytes} bytes)");
            var live = copy.animals.Find(x => !x.dead); bool asked = false; copy.Request = b => asked = b.id == live.id; copy.Strike(live.id);
            Check(asked && !live.dead, "A guest asks the host to apply a blow");
            copy.populate = false; foreach (var x in copy.animals.ToArray()) copy.Remove(x); Destroy(copy.gameObject);

            // ---------- drinking and resting ----------
            var calm = Place(70); calm.brain.FindWater = (p, r) => p + calm.transform.forward * 2;
            wolfKind.behaviour.idle.weight = wolfKind.behaviour.wander.weight = wolfKind.behaviour.rest.weight = wolfKind.behaviour.eat.weight = wolfKind.behaviour.drink.weight = 0;
            var weights = new[] { 2f, 3f, 1f, .5f, .5f };
            wolfKind.behaviour.drink.weight = 1; calm.brain.Timer = 0;
            yield return null; bool seeking = calm.brain.Seeking;
            yield return new WaitForSeconds(4);
            Check(seeking && !calm.brain.Seeking && calm.brain.Activity == AnimalActivity.Drink, "Walks to water, then drinks: " + calm.brain.Activity);
            wolfKind.behaviour.drink.weight = 0; wolfKind.behaviour.rest.weight = 1; calm.brain.Timer = 0;
            yield return null; yield return null;
            Check(calm.brain.Activity == AnimalActivity.Rest, "Rests");
            var all = new[] { wolfKind.behaviour.idle, wolfKind.behaviour.wander, wolfKind.behaviour.rest, wolfKind.behaviour.eat, wolfKind.behaviour.drink };
            for (int i = 0; i < all.Length; i++) all[i].weight = weights[i];


            // ---------- hostility ----------
            wolfKind.behaviour.aggroRadius = aggro; wolfKind.behaviour.temperament = nature;
            float legChance = wolfKind.behaviour.legBiteChance; wolfKind.behaviour.legBiteChance = 0;
            foreach (var other in field.animals.ToArray()) if (other && other.species == wolfKind) field.Remove(other);
            health.ResetHealth(); player.Teleport(origin, Quaternion.identity);
            var hunter = Place(aggro - 2); hunter.heading = hunter.brain.Yaw = 180;
            yield return new WaitForSeconds(.3f);
            Check(aggro > 0 && hunter.brain.Phase == Encounter.Stalk, "A wolf stalks before charging: " + hunter.brain.Activity);
            float Total() { float sum = 0; for (int i = 0; i < 6; i++) sum += health.GetHealth((BodyPart)i); return sum; }
            float full = Total(); bool animated = false; var jaws = hunter.GetComponentInChildren<Animator>();
            for (float t = 0; t < 5; t += Time.deltaTime) { animated |= jaws.GetCurrentAnimatorStateInfo(0).IsName("Attack"); yield return null; }
            Check(animated, "The attack animation plays");
            Check(Total() < full, $"Its bite wounds ({full - Total():F1} health lost)");
            field.Remove(hunter);

            // ---------- the leg bite ----------
            wolfKind.behaviour.legBiteChance = 1;
            health.ResetHealth(); player.Teleport(origin, Quaternion.identity);
            var biter = Place(6); biter.heading = biter.brain.Yaw = 180; jaws = biter.GetComponentInChildren<Animator>();
            float Legs() => health.GetHealth(BodyPart.LeftLeg) + health.GetHealth(BodyPart.RightLeg);
            full = Legs(); float gap = float.MaxValue;
            for (float t = 0; t < 6 && !(gap < float.MaxValue && !biter.grip); t += Time.deltaTime)
            {
                yield return null;
                if (!biter.grip) continue;
                var jaw = System.Array.Find(biter.GetComponentsInChildren<Transform>(), x => x.name == "Jaw");
                float near = float.MaxValue;
                foreach (var box in player.GetComponentsInChildren<BodyPartHitbox>())
                    if (box.part == BodyPart.LeftLeg || box.part == BodyPart.RightLeg) near = Mathf.Min(near, Vector3.Distance(box.GetComponent<Collider>().ClosestPoint(jaw.position), jaw.position));
                if (jaws.GetCurrentAnimatorStateInfo(0).IsName("LegBite")) { if (gap == float.MaxValue) ScreenCapture.CaptureScreenshot(Folder + "/legbite.png"); gap = Mathf.Min(gap, near); }
            }
            Check(gap < .3f, $"Jaws clamp on a leg (jaw bone {gap:F2} m from it)");
            Check(Legs() < full && health.Bleeding(BodyPart.LeftLeg) + health.Bleeding(BodyPart.RightLeg) > 0, $"The leg bite bleeds ({full - Legs():F1} leg health lost)");
            field.Remove(biter); wolfKind.behaviour.legBiteChance = legChance;


            field.populate = true; health.ResetHealth(); session.ResetPlayer(0);
            results.Add("DONE"); File.WriteAllLines(Folder + "/results.txt", results);
            Destroy(gameObject);
        }
    }
}
#endif

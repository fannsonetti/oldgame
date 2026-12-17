#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Play the Game scene, then run PRIMAL/Check Mushrooms: an unknown strain is examined and compared at a research table,
    /// eaten, felt, interpreted and identified; every visible effect is shown and taken off again; Balloonhead's burst kills and
    /// respawn clears it; the record and the doses survive a save and reload. Runs in a temporary world that is deleted after.
    /// Results and pictures go to Temp/PrimalValidation/Mushrooms.
    /// </summary>
    public sealed class MushroomPlayModeChecks : MonoBehaviour
    {
        const string Folder = "Temp/PrimalValidation/Mushrooms";
        readonly List<string> results = new List<string>();
        GameplaySession session; PlayerMotor player; Inventory pack; PlayerKnowledge mind; PlayerResearch research; PlayerSurvival survival;
        AnatomicalHealth health; MushroomEffects effects; CharacterPresentation body;

        [UnityEditor.MenuItem("PRIMAL/Check Mushrooms (Play Mode)")]
        static void Run() { if (Application.isPlaying) new GameObject("Mushroom checks").AddComponent<MushroomPlayModeChecks>(); }

        void Check(bool condition, string message)
        {
            results.Add((condition ? "PASS " : "FAIL ") + message);
            File.WriteAllLines(Folder + "/results.txt", results);
            if (!condition) Debug.LogError("[Mushroom checks] " + message);
        }
        void Note(string message) { results.Add("NOTE " + message); File.WriteAllLines(Folder + "/results.txt", results); }

        IEnumerator Load()
        {
            var op = UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
            while (!op.isDone) yield return null;
            do { session = FindObjectOfType<GameplaySession>(); yield return null; } while (!session || !session.Ready || !session.Players.ContainsKey(0));
            player = session.Players[0]; pack = player.GetComponent<Inventory>(); mind = player.GetComponent<PlayerKnowledge>();
            research = player.GetComponent<PlayerResearch>(); survival = player.GetComponent<PlayerSurvival>(); health = player.GetComponent<AnatomicalHealth>();
            effects = player.GetComponent<MushroomEffects>(); body = player.GetComponentInChildren<CharacterPresentation>();
            yield return new WaitForSeconds(.5f);
        }

        BuildingPiece Table()
        {
            var at = player.transform.position + player.transform.forward * 1.3f; at.y = session.environment.GroundHeight(at.x, at.z);
            var builds = session.Buildings; var before = new HashSet<uint>(builds.pieces.Keys); var need = BuildingDefinition.Find("research_table").research;
            if (!string.IsNullOrEmpty(need) && !mind.State.learned.Contains(need)) mind.State.learned.Add(need); // the builder must know how
            builds.Execute(new BuildOp { kind = BuildOpKind.Place, def = "research_table", position = at, rotation = Quaternion.LookRotation(-player.transform.forward), amount = 1 }, at);
            var piece = builds.pieces.Values.FirstOrDefault(p => !before.Contains(p.Id));
            if (!piece) return null;
            piece.state.placed = piece.Count; piece.state.seated = piece.Hits(piece.Count - 1); piece.Refresh(); builds.Commit(piece);
            return piece;
        }

        static ItemStack Stack(MushroomStrain s, int count = 1) => new ItemStack { item = s.shape, count = count, mushroom = s };

        IEnumerator Study(BuildingPiece table, MushroomStrain strain, string lore)
        {
            Workbench.Slots(table)[ResearchTable.First] = Stack(strain); session.Buildings.Commit(table);
            var e = KnowledgeCatalog.Experiments.First(x => x.lore == lore);
            lastStarted = research.Begin(e, table.Id, ResearchTable.First);
            lastRefusal = research.Notice;
            while (research.Busy) yield return null;
        }
        bool lastStarted; string lastRefusal;

        IEnumerator Start()
        {
            Application.runInBackground = true;
            Directory.CreateDirectory(Folder);
            Note("Running gradual reaction checks");
            DontDestroyOnLoad(gameObject);
            var previous = SaveSystem.Current;
            var world = SaveSystem.Create("Mushroom check (temporary)", "1", 1);
            SaveSystem.Current = world;
            yield return Load();
            var table = Table();
            Check(table && table.Complete && ResearchTable.Of(table) != null, "A finished research table stands beside the survivor");
            if (!table) yield break;

            // ten distinct strains, the first with a cousin of its family among the rest
            var strains = new List<MushroomStrain>();
            for (int patch = 1; strains.Count < 40 && patch < 4000; patch++)
            {
                var s = MushroomStrains.Generate(7, patch, Biomes.Woodland);
                if (s != null && s.Valid && strains.All(o => o.id != s.id)) strains.Add(s);
            }
            var target = strains.First(s => strains.Count(o => o.classification == s.classification) >= 2);
            var cousin = strains.First(s => s != target && s.classification == target.classification);
            var rest = strains.Where(s => s != target && s != cousin).Take(8).ToList();
            Note($"Target strain {target.id}: {target.classification} {target.color} {target.pattern}, primary {target.primary.property}, secondary {target.secondary.property}");

            // ---------------------------------------------------------- unknown
            var stack = Stack(target);
            Check(Items.Name(stack) == "Mushroom", $"An unexamined strain is just \"Mushroom\" ({Items.Name(stack)})");
            string props = MushroomProperties.Get(target.primary.property).Name;
            Check(!MushroomResearch.Findings(mind.State, target).Contains(props), "Unknown properties stay hidden from the findings");

            Time.timeScale = 8;
            yield return Study(table, target, MushroomResearch.Compare);
            Check(!lastStarted && lastRefusal != null, $"Comparing before examining is refused ({lastRefusal})");
            yield return Study(table, target, MushroomResearch.Examine);
            Check(lastStarted && MushroomResearch.Evidence(mind.State, target.id)?.examinedExterior == true, "Examining the exterior records it");
            string firstLook = MushroomResearch.Findings(mind.State, target);
            yield return Study(table, target, MushroomResearch.Examine);
            Check(!lastStarted, $"Examining the same strain again gives nothing new yet ({lastRefusal})");
            yield return Study(table, target, MushroomResearch.Compare);
            Check(!lastStarted, $"Comparing needs a second examined strain ({lastRefusal})");

            foreach (var s in rest.Prepend(cousin))
            {
                yield return Study(table, s, MushroomResearch.Examine);
                yield return Study(table, s, MushroomResearch.Compare);
            }
            yield return Study(table, target, MushroomResearch.Compare);
            Check(lastStarted && MushroomResearch.Evidence(mind.State, target.id).compared, "The strain is compared against the others");
            Check(MushroomResearch.Insight(mind.State), $"After {MushroomResearch.Rules.correlationStrains} compared strains correlations appear ({MushroomResearch.Compared(mind.State)} compared)");
            Check(MushroomResearch.FamilyKnown(mind.State, target.classification) && Items.Name(stack) != "Mushroom", $"The family is recognised ({Items.Name(stack)})");
            yield return Study(table, target, MushroomResearch.Examine);
            Check(lastStarted, "With more knowledge, examining the strain again reveals more");
            Check(!MushroomResearch.Identified(mind.State, target.id), "Comparison alone does not identify it");
            Time.timeScale = 1;

            // ---------------------------------------------------------- eat it
            Workbench.Slots(table)[ResearchTable.First] = default; session.Buildings.Commit(table);
            System.Array.Clear(pack.slots, 0, pack.slots.Length); pack.slots[0] = Stack(target, 2); pack.Touch();
            Check(survival.Eat(pack, 0), "The survivor eats the mushroom");
            yield return new WaitForSeconds(.5f);
            var evidence = MushroomResearch.Evidence(mind.State, target.id);
            Check(evidence.consumedPersonally && evidence.experiences.Count > 0, "Eating records a firsthand experience");
            Check(MushroomResearch.Identified(mind.State, target.id), $"Comparison and consumption together identify it ({Items.Name(stack)})");
            Check(Items.Name(stack).StartsWith(props), $"Identified, it is named for what it does ({Items.Name(stack)})");
            string full = MushroomResearch.Findings(mind.State, target);
            Check(full.Length > firstLook.Length && full.Contains(props) && full.Contains("potency") && full.Contains("ultivation"), "Full research reveals properties, potency, duration, danger and cultivation");
            File.WriteAllText(Folder + "/findings.txt", "First look:\n" + firstLook + "\n\nIdentified:\n" + full);
            Check(mind.NameMushroom(target.id, "Check cap <b>") && Items.Name(stack) == "Check cap b", $"A custom name replaces it, cleaned ({Items.Name(stack)})");
            CheckProgression();

            survival.MushroomDoses.Clear();
            yield return null;
            var head = body.GetComponentsInChildren<Transform>().First(t => t.name == "Head");
            var hand = body.GetComponentsInChildren<Transform>().First(t => t.name == "Hand.R");
            var forearm = body.GetComponentsInChildren<Transform>().First(t => t.name == "LowerArm.R");
            var collider = player.GetComponent<CharacterController>();
            Vector3 headRest = head.localScale, bodyRest = body.transform.localScale;
            float armRest = Vector3.Distance(hand.position, forearm.position);
            float radius = collider.radius;
            double now = Time.timeAsDouble;
            void Give(MushroomProperty property, float level, float age = 0) =>
                survival.MushroomDoses.Record(Dose(property, level), now - age);
            Give(MushroomProperty.Balloonhead, .35f);
            yield return null;
            Check(effects.Level(MushroomProperty.Balloonhead) == 0 && head.localScale == headRest, "A fresh dose begins imperceptibly");
            Check(Mathf.Approximately(player.EffectiveGravity, player.gravity), "Balloonhead leaves gravity alone during onset");

            survival.MushroomDoses.Clear();
            now = Time.timeAsDouble;
            Give(MushroomProperty.Balloonhead, .65f, 23); Give(MushroomProperty.Longfaced, .8f, 23);
            Give(MushroomProperty.NoodleArms, 1, 25); Give(MushroomProperty.Hothead, .7f, 23);
            Give(MushroomProperty.Gigantism, .8f, 25); Give(MushroomProperty.Inflated, .7f, 25);
            Give(MushroomProperty.Radioactive, 1.4f, 38); Give(MushroomProperty.Transracial, .8f, 25);
            yield return new WaitForSeconds(.7f);
            Check(head.localScale.magnitude > headRest.magnitude * 1.4f
                && body.GetComponentsInChildren<Campfire>().Any(c => c.isActiveAndEnabled), "Balloonhead and Hothead combine");
            Check(Mathf.Abs(player.EffectiveGravity / player.gravity - (1 - .43f * effects.Level(MushroomProperty.Balloonhead))) < .005f,
                "Balloonhead gravity scales with head growth toward a 43 percent reduction");
            Check(Vector3.Distance(hand.position, forearm.position) > armRest * 2, "Noodle Arms elongates the held-item arm");
            Check(body.transform.localScale.y > bodyRest.y * 1.4f && collider.radius > radius && effects.Weight > 1 && effects.Strength == 1,
                "Gigantism increases body and controller size while Inflated increases weight");
            Check(body.GetComponentsInChildren<Light>().Any(l => l.name == "Radioactive glow" && l.intensity > 2), "Radioactive lights nearby ground");
            var properties = new MaterialPropertyBlock();
            body.Body.GetPropertyBlock(properties);
            Check(properties.GetVector("_MushroomSkin").y > .7f, "Transracial uses the palette blend");

            var peer = session.SpawnPlayer(1, CharacterKind.Caveman, false, false);
            Check(peer, "A remote survivor representation spawns");
            if (!peer) yield break;
            var remoteBody = peer.GetComponentInChildren<CharacterPresentation>();
            var remote = peer.GetComponent<MushroomEffects>();
            void Send()
            {
                using var packet = new MemoryStream();
                using var writer = new BinaryWriter(packet);
                effects.Write(writer);
                writer.Flush();
                packet.Position = 0;
                using var reader = new BinaryReader(packet);
                remote.Read(reader);
                Check(packet.Position == packet.Length, "The remote consumes the complete effect snapshot");
            }
            Send();
            yield return new WaitForSeconds(.75f);
            Check(Mathf.Abs(remote.Size - effects.Size) < .03f && remote.Level(MushroomProperty.Balloonhead) > .6f
                && Mathf.Abs(remoteBody.transform.localScale.y - body.transform.localScale.y) < .01f, "A peer presents the same gradual size and head transformation");

            now = Time.timeAsDouble;
            Give(MushroomProperty.Vanishing, 1.4f, 40);
            yield return null;
            Send();
            yield return new WaitForSeconds(.75f);
            Check(body.EffectVisibility == 0 && remoteBody.EffectVisibility == 0 && remoteBody.Body.forceRenderingOff && collider.enabled,
                "Full invisibility reaches peers and leaves survivor collision active");

            survival.MushroomDoses.Clear();
            now = Time.timeAsDouble;
            Give(MushroomProperty.Dwarfism, .8f, 25); Give(MushroomProperty.Roided, 1, 25); Give(MushroomProperty.Xenon, 1, 25);
            yield return new WaitForSeconds(.5f);
            Check(effects.Size < .7f && effects.Strength > 1.45f && effects.VoicePitch < .6f, "Dwarfism, Roided and Xenon compose");
            Check(!body.Body.forceRenderingOff && body.EffectVisibility == 1, "Visibility recovers across the rig");

            survival.MushroomDoses.Clear();
            now = Time.timeAsDouble;
            Give(MushroomProperty.Stoned, 1.4f, 50);
            yield return new WaitForSeconds(.2f);
            var statuePose = head.rotation;
            yield return new WaitForSeconds(.3f);
            Check(effects.Petrified && effects.LockedPose && !body.Ragdolled && Quaternion.Angle(statuePose, head.rotation) < .01f,
                "Stoned holds the current pose");
            effects.TryStruggle(3);
            yield return null;
            Check(survival.MushroomDoses.Struggle > .2f && effects.Petrified, "Repeated movement attempts build cracks");
            effects.TryStruggle(10);
            yield return new WaitForSeconds(.2f);
            Check(!effects.Petrified && !effects.LockedPose, "The survivor breaks free and resumes posing");

            survival.MushroomDoses.Clear();
            now = Time.timeAsDouble;
            Give(MushroomProperty.Balloonhead, .96f, 28);
            yield return null;
            Check(!health.IsDead, "Balloonhead remains survivable below the burst threshold");
            Check(player.EffectiveGravity / player.gravity > .57f && player.EffectiveGravity / player.gravity < .60f,
                "Just below the burst threshold, gravity is close to its minimum");
            Give(MushroomProperty.Balloonhead, .25f);
            yield return null;
            Check(!health.IsDead, "A lethal follow-up dose does not kill outright");
            yield return new WaitForSeconds(1.5f);
            Check(health.IsDead && head.localScale.magnitude < headRest.magnitude * .1f,
                "The overgrown head pops, collapses visually, and kills the survivor");
            session.ResetPlayer(0);
            yield return new WaitForSeconds(.5f);
            Check(!health.IsDead && !survival.MushroomDoses.Any(Time.timeAsDouble) && head.localScale == headRest, "Respawn restores the survivor");
            Check(Mathf.Approximately(player.EffectiveGravity, player.gravity), "Respawn restores normal gravity");

            now = Time.timeAsDouble;
            Give(MushroomProperty.Toxic, 1.2f);
            yield return null;
            var regions = (BodyPart[])System.Enum.GetValues(typeof(BodyPart));
            Check(regions.All(p => Mathf.Approximately(health.GetNormalized(p), 1)), "Toxic does not hurt during onset");
            survival.MushroomDoses.Clear();
            now = Time.timeAsDouble;
            Give(MushroomProperty.Toxic, 1.2f, 15);
            yield return new WaitForSeconds(.5f);
            Check(regions.All(p => health.GetNormalized(p) < 1) && !health.IsDead && health.Dizziness == 0 && !health.IsIncapacitated,
                "Toxic drains all six regions without triggering berry-poison dizziness or fainting");
            foreach (var part in regions) health.ApplyDamage(part, health.GetHealth(part) - 1);
            yield return new WaitForSeconds(.7f);
            Check(health.IsDead && regions.All(p => health.GetHealth(p) <= 0), "A fatal Toxic tick reaches every region");
            session.ResetPlayer(0);
            yield return new WaitForSeconds(.5f);
            CheckMirages();

            now = Time.timeAsDouble;
            Give(MushroomProperty.Radioactive, .8f, 10);
            yield return null;
            float savedLevel = effects.Level(MushroomProperty.Radioactive);
            int examined = mind.State.mushroomEvidence.Count;
            session.MarkDirty();
            session.SaveWorld();
            var onDisk = SaveSystem.ListSaves().Find(s => s.id == world.id);
            Check(onDisk != null && onDisk.mushroomDoses?.Count == 1, "Active progression is in the world file");
            SaveSystem.Current = onDisk;
            yield return Load();
            Check(mind.State.mushroomEvidence.Count == examined && MushroomResearch.Identified(mind.State, target.id)
                && Items.Name(Stack(target)) == "Check cap b", "Research survives a world reload");
            Check(effects.Level(MushroomProperty.Radioactive) >= savedLevel && effects.Level(MushroomProperty.Radioactive) < .8f,
                "A save reload resumes development from the saved intensity");

            var file = SaveSystem.Current;
            SaveSystem.Current = previous; file.remote = false;
            yield return Load();
            SaveSystem.Delete(file);
            Note("Done");
            Destroy(gameObject);
        }

        void CheckMirages()
        {
            var origin = player.transform.position;
            var testCamera = new GameObject("Mirage test camera").AddComponent<Camera>();
            testCamera.enabled = false;
            testCamera.transform.position = origin + Vector3.up * 2;
            using (var mirages = new MushroomMirages(testCamera, player.transform, session))
            {
                var nearbyWatch = mirages.TryAdd(MushroomMirages.Kind.Watcher, origin + Vector3.forward * 37, .4f);
                Check(!nearbyWatch, "A black watcher cannot spawn at the old distance");
                var watch = mirages.TryAdd(MushroomMirages.Kind.Watcher, origin + Vector3.forward * 63, .4f);
                Check(watch, "A distant watcher uses an independent survivor rig");
                if (watch)
                {
                    var silhouette = watch.GetComponent<Renderer>();
                    Check(Mathf.Abs(silhouette.bounds.size.y - 1.76f) < .1f
                        && silhouette.sharedMaterial.GetFloat("_MirageSilhouette") == 1,
                        "The distant watcher is a human-sized black silhouette");
                }
                var person = mirages.TryAdd(MushroomMirages.Kind.Person, origin + Vector3.forward * 30, .4f);
                Check(person && person.GetComponentsInChildren<Collider>().Length == 0
                    && person.GetComponent<Renderer>().sharedMaterials.Any(m => m.GetFloat("_IndexedAppearance") == 1
                        && m.GetFloat("_MirageSilhouette") == 0)
                    && person.GetComponent<Renderer>().sharedMaterials.Any(m => m.GetFloat("_Cloth") == 1),
                    "An ordinary survivor mirage has natural skin, clothing, and no collision");
                mirages.Update(0, .5f);
                Check(watch && !watch.activeSelf && person && person.activeSelf,
                    "The silhouette disappears faster than an ordinary survivor");
                Check(!mirages.TryAdd(MushroomMirages.Kind.Watcher, origin + Vector3.forward * 68, 2),
                    "The watcher cooldown prevents an immediate repeat");
                Check(MushroomMirages.ChooseKind(.03f, true, false) == MushroomMirages.Kind.Watcher
                    && MushroomMirages.ChooseKind(.10f, true, false) == MushroomMirages.Kind.Person
                    && MushroomMirages.ChooseKind(.03f, false, false) == MushroomMirages.Kind.Resource
                    && MushroomMirages.ChooseKind(.10f, true, true) == MushroomMirages.Kind.Resource,
                    "Ordinary survivors are more common than watchers and human figures do not stack");
                var front = mirages.TryAdd(MushroomMirages.Kind.Resource, origin + Vector3.forward * 30, .6f);
                var behind = mirages.TryAdd(MushroomMirages.Kind.Resource, origin - Vector3.forward * 24, .6f);
                Check(!front && behind && behind.GetComponentsInChildren<Collider>().Length == 0,
                    "False resources reject visible positions and have no collision");
                if (behind)
                {
                    var renderer = behind.GetComponentInChildren<Renderer>();
                    testCamera.transform.Rotate(0, 180, 0);
                    mirages.Cull(testCamera);
                    Check(!renderer.forceRenderingOff && GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(testCamera), renderer.bounds),
                        "The affected player's camera can see a false resource after turning");
                    mirages.Cull(null);
                    Check(renderer.forceRenderingOff, "Other cameras cannot render the mirage");
                }
                var wolf = Resources.Load<AnimalSpecies>("Wildlife/Wolf");
                var animal = mirages.TryAdd(MushroomMirages.Kind.Wildlife, origin + Vector3.right * 18, 1.8f, wolf);
                Check(animal && !animal.GetComponentInChildren<Animal>() && animal.GetComponentsInChildren<Collider>().Length == 0,
                    "Distorted wildlife keeps its rig without AI or collision");
                if (animal)
                {
                    var skull = animal.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Head");
                    var forearm = animal.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Forearm.L");
                    if (skull && forearm)
                    {
                        var rotation = skull.localRotation;
                        var scale = forearm.localScale;
                        mirages.Update(0, .016f);
                        Check(Quaternion.Angle(rotation, skull.localRotation) > 30 && (forearm.localScale - scale).sqrMagnitude > .0001f,
                            "The wildlife mirage twists its head and stretches the authored limb joints");
                        mirages.RestorePose();
                    }
                    else Check(false, "The wildlife mirage keeps its head and limb joints");
                }
            }
            Destroy(testCamera.gameObject);
        }

        static MushroomDose Dose(MushroomProperty property, float level, float duration = 120) => new MushroomDose
        {
            property = property, duration = duration, potency = level * MushroomProperties.Scale(property),
            accumulation = MushroomAccumulation.AddWithinDuration
        };

        void CheckProgression()
        {
            const MushroomProperty effect = MushroomProperty.Radioactive;
            var reaction = new MushroomExposure();
            reaction.Record(Dose(effect, .4f, 10), 100);
            Check(reaction.Phase(effect, 101) == MushroomPhase.Onset && reaction.Level(effect, 101) == 0, "Onset has no visible intensity");
            float developing = reaction.Level(effect, 107);
            Check(reaction.Phase(effect, 107) == MushroomPhase.Development && developing > 0 && developing < .4f, "One dose develops toward a noticeable peak");
            Check(reaction.Phase(effect, 112) == MushroomPhase.Peak && Mathf.Approximately(reaction.Level(effect, 112), .4f), "A single dose reaches its peak");
            float recovering = reaction.Level(effect, 124);
            Check(reaction.Phase(effect, 124) == MushroomPhase.Recovery && recovering > 0 && recovering < .4f, "Recovery decreases intensity gradually");
            var copy = new MushroomExposure();
            copy.Load(reaction.Save(124), 0);
            Check(Mathf.Abs(copy.Level(effect, 0) - recovering) < .001f && copy.Phase(effect, 0) == MushroomPhase.Recovery, "Save and reconnect preserve recovery progress");
            Check(reaction.Phase(effect, 135) == MushroomPhase.Inactive && reaction.Level(effect, 135) == 0, "Recovery returns fully to normal");

            reaction.Record(Dose(effect, .4f), 140);
            float before = reaction.Level(effect, 146);
            for (int i = 0; i < 10; i++) reaction.Record(Dose(effect, .4f), 146);
            Check(Mathf.Abs(before - reaction.Level(effect, 146)) < .001f, "Stacking does not jump or reset development");
            Check(Mathf.Approximately(reaction.Level(effect, 198), MushroomProperties.Timing(effect).Limit), "Repeated doses reach the configured cap");
            foreach (var retired in new[] { MushroomProperty.Twinning, MushroomProperty.Sleepy, MushroomProperty.FungalGrowth })
                reaction.Record(Dose(retired, .5f), 140);
            Check(reaction.Save(198).Count == 1, "Retired properties are filtered from exposed reactions");
            Check((int)MushroomProperty.FungalGrowth == 21 && (int)MushroomProperty.Twinning == 22
                && (int)MushroomProperty.Sleepy == 23 && (int)MushroomProperty.Deflated == 27, "Serialized IDs remain stable");
            reaction.Record(Dose(MushroomProperty.Deflated, .8f), 150);
            reaction.Record(Dose(MushroomProperty.Inflated, .8f), 150);
            Check(reaction.Level(MushroomProperty.Deflated, 198) == 0 && reaction.Level(MushroomProperty.Inflated, 198) == 0, "Opposite doses cancel when balanced");
        }
    }
}
#endif

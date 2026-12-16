#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Primal.Gameplay
{
    /// <summary>
    /// Run in a disposable Game play session: plans a one-room house as blueprints snapped to blueprints, then builds it
    /// component by component through the real fit, seat, support, grass, save and network paths, and times snapping
    /// among many posts and floors. Results: Temp/PrimalValidation/Building.
    /// </summary>
    public sealed class BuildingPlayModeChecks : MonoBehaviour
    {
        const string Folder = "Temp/PrimalValidation/Building";
        readonly List<string> results = new List<string>();
        BuildingWorld world; PlayerBuilder builder; Transform player; Inventory pack; PlayerMotor motor;
        public bool Done { get; private set; }
        public bool FenceChecksOnly { get; set; }

        void Check(bool ok, string label)
        {
            results.Add((ok ? "PASS " : "FAIL ") + label);
            Directory.CreateDirectory(Folder); File.WriteAllLines(Folder + "/results.txt", results);
            if (!ok) Debug.LogError("[Building checks] FAIL " + label);
        }

        static BuildingDefinition D(string id) => BuildingDefinition.Find(id);
        Ray From(Vector3 target) { var eye = player.position + Vector3.up * 1.7f - player.forward * 2.5f; return new Ray(eye, (target - eye).normalized); }
        BuildingPiece Newest => world.pieces.Values.OrderByDescending(p => p.Id).First();

        BuildingPiece Place(string id, Vector3 aimAt, bool snap, int step, out Placement plan, float yaw = 0)
        {
            plan = world.Solve(D(id), From(aimAt), player, snap, step, yaw);
            if (!plan.valid) return null;
            int before = world.pieces.Count;
            world.Submit(new BuildOp { kind = BuildOpKind.Place, def = id, position = plan.position, rotation = plan.rotation }, player.position);
            Physics.SyncTransforms();
            return world.pieces.Count > before ? Newest : null;
        }

        BuildOp Fit(BuildingPiece p)
        {
            var c = p.Components[p.Next]; var timber = TimberData.Standard;
            timber.r0 = timber.r1 = Mathf.Max(timber.r0, c.minLogDiameter * .5f);
            return new BuildOp { kind = BuildOpKind.Fit, piece = p.Id, item = c.item, count = p.Next, amount = c.amount, timber = c.item == ItemId.Log ? timber : null };
        }
        BuildOp Seat(BuildingPiece p) => new BuildOp { kind = BuildOpKind.Seat, piece = p.Id, count = p.Loose };

        /// <summary>Every component set and struck home by a builder standing at <paramref name="from"/>.</summary>
        void Finish(BuildingPiece p, Vector3 from)
        {
            for (int guard = 0; guard < 400 && p && !p.Complete; guard++)
            {
                if (p.Next >= 0) world.Execute(Fit(p), from);
                else if (p.Loose >= 0) world.Execute(Seat(p), from);
                if (p.Next < 0 && p.Loose < 0 && !p.Complete) break;
            }
        }

        IEnumerator Start()
        {
            // these check building, not progression: everything is known for the run (fences need the fencing engram)
            // (PlayerKnowledge.Bind puts its own hook back when the player loads, so it is set again before the fence sections)
            var researched = BuildingDefinition.Researched; BuildingDefinition.Researched = r => true;
            if (!FenceChecksOnly) yield return CheckBuilding();
            BuildingDefinition.Researched = r => true;
            yield return CheckFencePlacement();
            var knowledge = FindObjectOfType<PlayerKnowledge>();
            BuildingDefinition.Researched = knowledge ? knowledge.Allows : researched;
            Done = true;
            Debug.Log("[Building checks]\n" + string.Join("\n", results));
        }

        IEnumerator CheckBuilding()
        {
            var session = FindObjectOfType<GameplaySession>();
            while (!session || !session.Ready || !PlayerBuilder.Local) yield return null;
            yield return new WaitForSeconds(1);
            world = session.Buildings; builder = PlayerBuilder.Local; player = builder.transform; pack = builder.GetComponent<Inventory>();
            motor = player.GetComponent<PlayerMotor>(); motor.controlsReady = true;
            // a world file that is never written
            SaveSystem.Current = new SaveData { id = Guid.NewGuid().ToString("N"), worldName = "Building check", remote = true };
            Check(BuildingDefinition.All.Length >= 21 && BuildingDefinition.All.All(d => d.Components.Length > 0 && d.Components.All(c => c.item != ItemId.None && c.amount > 0 && c.hits >= 2 && c.hits <= 3)), "21 data-driven definitions load, each component with a material and 2–3 blows");
            Check(D("foundation").Costs.Any(c => c.item == ItemId.Log) && D("wall").Costs.Any(c => c.item == ItemId.Log) && D("wall").Costs.Any(c => c.item == ItemId.Stick) && D("roof_slope").Costs.Any(c => c.item == ItemId.Thatch), "Recipes take logs for frames, sticks for wattle, thatch for roofs");
            Check(BuildingDefinition.All.All(d => d.TotalHits <= 40), $"No structure takes more than 40 blows (most: {BuildingDefinition.All.Max(d => d.TotalHits)})");

            Check(Recipe.All.Any(r => r.outputs[0].Item == ItemId.WoodHammer) && ItemModels.IsTool(ItemId.WoodHammer) && WeaponMove.For(ItemId.WoodHammer) != null, "Wooden hammer is a craftable tool");
            for (int i = 0; i < Inventory.Carry; i++) pack.slots[i] = default; // a known pack: only the hammer
            pack.slots[0] = new ItemStack { item = ItemId.WoodHammer, count = 1 };
            yield return null; yield return null;
            var body = player.GetComponentInChildren<CharacterPresentation>();
            Check(builder.Holding && body.HeldModel, "Hammer is held with its model");

            // a level site a few steps ahead
            Vector3 site = Vector3.zero; bool found = false;
            for (int ring = 0; ring < 40 && !found; ring++)
            {
                var candidate = player.position + Quaternion.Euler(0, ring * 37, 0) * Vector3.forward * (7 + ring * .5f);
                float lo = float.MaxValue, hi = float.MinValue;
                for (int i = 0; i < 9; i++) if (BuildingWorld.GroundHeight(candidate + new Vector3(i % 3 - 1, 0, i / 3 - 1) * 1.6f, 4, out float y)) { lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y); }
                if (hi - lo < .35f && hi > float.MinValue) { site = candidate; site.y = hi; found = true; }
            }
            Check(found, "Found a level building site");
            motor.Teleport(site + new Vector3(0, .1f, -5), Quaternion.identity); Physics.SyncTransforms(); yield return null;

            // planning: free placement, then the hammer puts the structure away once it is down
            var plan = world.Solve(D("foundation"), From(site), player, true, 0, 30);
            Check(plan.valid && !plan.snapped && Mathf.Abs(Mathf.DeltaAngle(plan.rotation.eulerAngles.y, 30)) < .1f, "Free placement on terrain honours the turned yaw (30°)");
            typeof(PlayerBuilder).GetField("<Selected>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(builder, D("foundation"));
            typeof(PlayerBuilder).GetProperty("Plan").SetValue(builder, world.Solve(D("foundation"), From(site), player, true, 0, 0));
            int count0 = world.pieces.Count;
            bool committed = (bool)typeof(PlayerBuilder).GetMethod("Commit", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(builder, new object[] { world });
            var found0 = world.pieces.Count > count0 ? Newest : null;
            Check(committed && found0 && !builder.Selected, "Placing a blueprint puts the structure away: placement mode ends");
            Check(found0 && !found0.Complete && found0.Stability > 0 && found0.grounded && found0.state.placed == 0, "Foundation blueprint stands on the ground with nothing set in it");
            Check(found0.Colliders.All(c => c.isTrigger), "A blueprint is not solid");
            var ghost = found0.GetComponentsInChildren<MeshRenderer>();
            Check(ghost.All(r => r.sharedMaterial.mainTexture && r.sharedMaterial.GetFloat("_CameraVisibility") < 1), "Blueprint components keep their textures, dithered rather than flat colour");
            var atlas = found0.def.ModelTexture;
            Check(atlas ? ghost.All(r => r.sharedMaterial.mainTexture == atlas) : ghost.Select(r => r.sharedMaterial.mainTexture).Distinct().Count() >= 2,
                "Blueprint components use the authored atlas or their individual material textures");
            var overlap = world.Solve(D("foundation"), From(site), player, false, 0, 0);
            Check(!overlap.valid, "A second foundation in the same place is refused: " + overlap.reason);
            var floating = world.Solve(D("beam"), From(site + new Vector3(-3, 0, -2)), player, false, 0, 0);
            Check(!floating.valid && floating.reason == "Unsupported", "A beam alone on the ground is unsupported: " + floating.reason);

            // blueprints snap to blueprints: the whole house is planned before anything is built
            var f = found0.transform; float h = 1.5f, top = .45f;
            Vector3 Edge(Vector3 local) => f.TransformPoint(local + Vector3.up * top - local.normalized * .3f);
            var back = Place("wall", Edge(new Vector3(0, 0, h)), true, 0, out plan);
            Check(back && plan.snapped && Vector3.Distance(back.transform.position, f.TransformPoint(new Vector3(0, top, h))) < .01f, "Wall blueprint snaps onto the foundation blueprint's back edge");
            var flipA = world.Solve(D("wall"), From(Edge(new Vector3(h, 0, 0))), player, true, 0, 0);
            var flipB = world.Solve(D("wall"), From(Edge(new Vector3(h, 0, 0))), player, true, 1, 0);
            Check(flipA.snapped && flipB.snapped && Quaternion.Angle(flipA.rotation, flipB.rotation) > 170 && Vector3.Distance(flipA.position, flipB.position) < .01f, "R turns a snapped wall about its socket");
            var right = Place("wall", Edge(new Vector3(h, 0, 0)), true, 0, out plan);
            var left = Place("window_frame", Edge(new Vector3(-h, 0, 0)), true, 0, out plan);
            var front = Place("doorway", Edge(new Vector3(0, 0, -h)), true, 0, out plan);
            Check(right && left && front, "Side walls, window frame and doorway snap to the other blueprint edges");
            Check(right && right.links.Contains(found0) && front.links.Contains(found0), "Snapped blueprints are joined to the foundation");
            var dup = world.Solve(D("wall"), From(Edge(new Vector3(0, 0, h))), player, true, 0, 0);
            Check(!dup.valid || Vector3.Distance(dup.position, back.transform.position) > .5f, "An occupied edge does not take a second wall");
            var door = Place("door", f.TransformPoint(new Vector3(0, top, -h + .25f)), true, 0, out plan);
            Check(door && plan.snapped && door.links.Contains(front), "Door snaps into the doorway blueprint");
            var roof = Place("roof_slope", back.transform.position + Vector3.up * 2.3f - f.forward * .6f, true, 0, out plan);
            if (!roof) roof = Place("roof_slope", front.transform.position + Vector3.up * 2.3f + f.forward * .6f, true, 0, out plan);
            Check(roof && plan.snapped && roof.Stability > 0 && roof.links.Contains(front) && roof.links.Contains(back), "Sloped roof blueprint rests on both wall blueprints");
            // under the roof's open side, on the side wall's top; R turns its tall end to the ridge
            var sideTop = right.transform.position + Vector3.up * 2.4f; var stood = player.position; var faced = player.rotation;
            motor.Teleport(right.transform.position + f.right * 3.2f, Quaternion.LookRotation(-f.right)); Physics.SyncTransforms(); // aimed at from outside that wall
            var aimSide = From(sideTop - Vector3.up * .15f);
            var gableA = world.Solve(D("gable"), aimSide, player, true, 0, 0); var gableB = world.Solve(D("gable"), aimSide, player, true, 1, 0);
            motor.Teleport(stood, faced); Physics.SyncTransforms();
            Check(gableA.valid && gableB.valid && Vector3.Distance(gableA.position, sideTop) < .01f && Vector3.Distance(gableB.position, sideTop) < .01f && Quaternion.Angle(gableA.rotation, gableB.rotation) > 170,
                "A gable fits on the side wall's top under the roof, either way round: " + gableA.reason + gableB.reason);
            Check(!world.Solve(D("gable"), From(site + new Vector3(-6, 0, -3)), player, true, 0, 0).valid, "A gable does not stand on the ground");

            // grass: cleared under the foundation, without touching the terrain
            yield return null;
            Check(Shader.GetGlobalFloat("_PrimalGrassCutCount") >= 1, "Grass is cleared under the placed foundation");

            // components: the right material, in order, with nobody standing in the way
            var away = site + f.forward * -6;
            var wrong = new BuildOp { kind = BuildOpKind.Fit, piece = found0.Id, item = ItemId.Thatch, count = 0, amount = 6 };
            var back0 = world.Execute(wrong, away);
            Check(found0.state.placed == 0 && back0.Sum(s => s.count) == 6 && back0[0].item == ItemId.Thatch, "The wrong material is refused and handed back");
            motor.Teleport(f.TransformPoint(new Vector3(0, .05f, 0)), Quaternion.identity); Physics.SyncTransforms(); yield return null;
            var blocked = world.Execute(Fit(found0), player.position);
            Check(found0.state.placed == 0 && blocked.Count == 1, "A component cannot be set where a player stands; the material comes back");
            motor.Teleport(site + new Vector3(0, .1f, -5), Quaternion.identity); Physics.SyncTransforms(); yield return null;
            var wallFit = world.Execute(Fit(back), away);
            Check(back.state.placed == 0 && wallFit.Count == 1, "A wall on an unbuilt foundation takes nothing yet");
            world.Execute(Fit(found0), away);
            Check(found0.state.placed == 1 && found0.Loose == 0 && found0.Next < 0, "The footing is set in place, loose; nothing else goes in until it is secured");
            Check(world.Execute(new BuildOp { kind = BuildOpKind.Fit, piece = found0.Id, item = ItemId.Log, count = 1, amount = 1 }, away).Count == 1 && found0.state.placed == 1, "The next component waits for the loose one");
            yield return new WaitForSeconds(.4f);
            var parts = found0.transform.Find("Body");
            var footing = parts.Find("Component 0"); var sill = parts.Find("Component 1");
            Check(Quaternion.Angle(footing.localRotation, Quaternion.identity) > 2 && footing.GetComponent<Renderer>().sharedMaterial == BuildingLook.Loose(ItemId.Stone, atlas), "A loose component sits tilted and aglow");
            Check(sill.GetComponent<Renderer>().sharedMaterial == BuildingLook.Blueprint(ItemId.Log, atlas), "Components not yet set stay blueprint");
            Check(parts.Find("Colliders 0").GetComponentsInChildren<Collider>().All(c => !c.isTrigger), "A component set in place is solid");
            float tilt = Quaternion.Angle(footing.localRotation, Quaternion.identity);
            world.Execute(Seat(found0), away); yield return new WaitForSeconds(.4f);
            Check(Quaternion.Angle(footing.localRotation, Quaternion.identity) < tilt - .5f && found0.Loose == 0, "Each blow knocks it closer to true");
            // two builders striking at once both count, and no blow counts past secured
            int hits = found0.Hits(0); world.Execute(Seat(found0), away); world.Execute(new BuildOp { kind = BuildOpKind.Seat, piece = found0.Id, count = 0 }, away + Vector3.right);
            world.Execute(new BuildOp { kind = BuildOpKind.Seat, piece = found0.Id, count = 0 }, away);
            Check(found0.Secured(0) && found0.state.seated == hits && found0.Next == 1, $"Blows from two builders secure it in {hits}, and the next component is wanted");
            yield return new WaitForSeconds(.4f);
            Check(Quaternion.Angle(footing.localRotation, Quaternion.identity) < .01f && footing.GetComponent<Renderer>().sharedMaterial == BuildingLook.Secured(ItemId.Stone, atlas), "A secured component sits true, distinct from loose and finished");

            // the tooltip keeps every material in view
            var localInput = player.GetComponent<LocalPlayerInput>();
            bool inputEnabled = localInput.enabled;
            if (Application.isBatchMode)
            {
                // The batch editor has no focused window; drive the normal building update with controls enabled.
                localInput.enabled = false;
                typeof(LocalPlayerInput).GetProperty(nameof(LocalPlayerInput.Active)).SetValue(localInput, true);
            }
            var log = TimberData.Standard;
            log.r0 = log.r1 = Mathf.Max(log.r0, found0.Components[1].minLogDiameter * .5f);
            pack.CarryLog(log);
            var follow = localInput.view;
            var camera = follow ? follow.transform : Camera.main.transform;
            if (follow) follow.enabled = false;
            motor.Teleport(found0.ComponentCentre(1) - f.forward * 1.6f, Quaternion.LookRotation(f.forward)); Physics.SyncTransforms();
            yield return null;
            camera.position = player.position + Vector3.up * 1.6f; camera.LookAt(found0.ComponentCentre(1));
            yield return null; yield return null;
            var prompt = GameObject.Find("Building prompt");
            int rows = prompt ? prompt.GetComponentsInChildren<RectTransform>().Count(r => r.name == "Material") : 0;
            Check(prompt && prompt.activeInHierarchy && rows == found0.def.Costs.Length && body.Held == ItemId.Log, $"The prompt lists every material of the structure ({rows} of {found0.def.Costs.Length}) while a log is in hand");
            Check(prompt && prompt.GetComponentsInChildren<UnityEngine.UI.Text>().Any(t => t.text.StartsWith("Next: Log")), "The prompt names what goes in next");
            Check(prompt && prompt.GetComponentsInChildren<UnityEngine.UI.Text>().Any(t => t.text == "LMB") && prompt.GetComponentsInChildren<UnityEngine.UI.Text>().Any(t => t.text.StartsWith("Set the log")), "Holding the next material, the prompt offers to set it with a keycap");
            if (follow) follow.enabled = true;
            pack.ReleaseLog();
            pack.slots[0] = new ItemStack { item = ItemId.WoodHammer, count = 1 };
            motor.Teleport(away + Vector3.up * .1f, Quaternion.identity); Physics.SyncTransforms(); yield return null;

            Finish(found0, away);
            Check(found0.Complete && found0.Colliders.All(c => !c.isTrigger) && found0.state.health == found0.def.maxHealth, "Every component set and secured: the foundation is finished and solid");
            Check(found0.GetComponentsInChildren<MeshRenderer>().All(r => r.sharedMaterial == BuildingLook.Solid(found0.Components[int.Parse(r.name.Split(' ')[1])].item, atlas)), "A finished structure looks finished");
            foreach (var p in new[] { back, right, left, front, door, roof }) Finish(p, away);
            Check(new[] { back, right, left, front, door, roof }.All(p => p.Complete), "Walls, doorway, door and roof are built on it");

            // solid, walkable, sheltered
            Physics.SyncTransforms();
            var inside = f.TransformPoint(new Vector3(.3f, top + .05f, .3f));
            Check(Physics.Raycast(inside + Vector3.up, Vector3.down, out var floorHit, 2, ~0, QueryTriggerInteraction.Ignore) && floorHit.collider.GetComponentInParent<BuildingPiece>() == found0, "The floor is solid underfoot");
            Check(Physics.Raycast(inside + Vector3.up, f.forward, out var wallHit, 3, ~0, QueryTriggerInteraction.Ignore) && wallHit.collider.GetComponentInParent<BuildingPiece>() == back, "The back wall blocks");
            Check(BuildingWorld.Shelter(inside, out float insulation) > .7f && insulation > 0, $"Inside is sheltered ({BuildingWorld.Shelter(inside, out _):F2})");
            world.Submit(new BuildOp { kind = BuildOpKind.Toggle, piece = door.Id }, player.position);
            yield return new WaitForSeconds(90 / BuildingPiece.DoorSwingSpeed + .1f);
            Check(door.state.open && Quaternion.Angle(door.transform.Find("Body").localRotation, Quaternion.identity) > 80, "Interact swings the door open");
            var doorwayRay = new Ray(f.TransformPoint(new Vector3(0, top + .85f, -h - .55f)), f.forward);
            Check(!Physics.SphereCast(doorwayRay, .25f, 1.1f, ~0, QueryTriggerInteraction.Ignore), "Interaction | A character-width path remains clear through the open doorway");

            // the real hammer swing on a loose component
            BuildingDefinition.Researched = r => true;
            var fence = Place("fence", site + new Vector3(-4.5f, 0, -2.5f), false, 0, out plan, 0);
            if (!fence) fence = Place("fence", site + new Vector3(-4.5f, 0, 0), false, 0, out plan, 90);
            Check(fence, "A fence stands freely on the ground: " + plan.reason);
            if (fence)
            {
                world.Execute(Fit(fence), away); player.GetComponent<PlayerStamina>().SetValue(10000);
                typeof(PlayerBuilder).GetField("aimPoint", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(builder, fence.ComponentCentre(0));
                var hammer = typeof(PlayerBuilder).GetMethod("Hammer", BindingFlags.Instance | BindingFlags.NonPublic);
                hammer.Invoke(builder, new object[] { fence, 0 });
                float start = Time.time; string clip = null;
                while (Time.time - start < 2.5f && fence.state.seated == 0) { yield return null; if (body.CombatClip != null && body.CombatClip.Contains("Harvest")) clip = body.CombatClip; }
                Check(clip == "Chop1H_Harvest" && fence.state.seated == 1, "A hammer swing plays the hammering clip and lands one blow on the loose post");
            }
            localInput.enabled = inputEnabled;

            // repair
            world.Damage(back.Id, 120);
            Check(back.Damaged, "Damage leaves the wall needing repair");
            world.Submit(new BuildOp { kind = BuildOpKind.Repair, piece = back.Id, amount = 1 }, player.position);
            Check(back.state.health > back.def.maxHealth - 120, "Hammering repairs it");

            // collapse and refunds: a blueprint gives back what was set in it
            motor.Teleport(site + new Vector3(4, .1f, -4), Quaternion.identity); Physics.SyncTransforms(); yield return null;
            var annex = Place("foundation", f.TransformPoint(new Vector3(h + .6f, 0, 0)), true, 0, out plan);
            Check(annex && plan.snapped && Vector3.Distance(annex.transform.position, f.TransformPoint(new Vector3(3, 0, 0))) < .01f, "A second foundation snaps beside the first");
            BuildingPiece annexWall = annex ? Place("half_wall", annex.transform.TransformPoint(new Vector3(h - .3f, top, 0)), true, 0, out plan) : null;
            if (annex) { world.Execute(Fit(annex), away); world.Execute(Seat(annex), away); }
            yield return null;
            float cuts = Shader.GetGlobalFloat("_PrimalGrassCutCount");
            bool hadWall = annexWall; uint annexId = annex ? annex.Id : 0;
            var refund = annex ? world.Execute(new BuildOp { kind = BuildOpKind.Dismantle, piece = annex.Id }, away) : new List<ItemStack>();
            yield return null;
            Check(hadWall && !annexWall && !world.pieces.ContainsKey(annexId), "Taking the annex apart brings down the wall planned on it");
            Check(refund.Count == 1 && refund[0].item == ItemId.Stone && refund[0].count == 6, "A blueprint gives back what was set in it");
            Check(Shader.GetGlobalFloat("_PrimalGrassCutCount") == cuts - 1, "Its grass comes back when the foundation goes");

            // snapping among many structures stays quick, and an unchanged aim is not searched again
            var bench = Bench(session);
            Check(bench.first < 8 && bench.repeat < .5f, $"Snapping a floor among {bench.pieces} posts and floors takes {bench.first:F2} ms, {bench.repeat:F3} ms when unchanged");

            // persistence and old worlds
            yield return null;
            var json = JsonUtility.ToJson(SaveSystem.Current);
            var saved = world.pieces.Values.Select(p => (p.state.def, p.transform.position, p.state.placed, p.state.seated, p.state.open)).OrderBy(x => x.position.x).ThenBy(x => x.position.z).ThenBy(x => x.position.y).ToList();
            var copy = JsonUtility.FromJson<SaveData>(json); var mine = SaveSystem.Current;
            SaveSystem.Current = copy;
            var reloaded = new GameObject("Reloaded buildings").AddComponent<BuildingWorld>();
            foreach (var p in world.pieces.Values) p.gameObject.SetActive(false);
            reloaded.Begin(session);
            var again = reloaded.pieces.Values.Select(p => (p.state.def, p.transform.position, p.state.placed, p.state.seated, p.state.open)).OrderBy(x => x.position.x).ThenBy(x => x.position.z).ThenBy(x => x.position.y).ToList();
            Check(again.Count == saved.Count && again.Zip(saved, (a, b) => a.def == b.def && (a.position - b.position).sqrMagnitude < 1e-6f && a.placed == b.placed && a.seated == b.seated && a.open == b.open).All(x => x), $"Save and reload restores all {saved.Count} structures, every component's state and the open door");
            Check(reloaded.pieces.Values.Where(p => p.Complete).All(p => p.Stability > 0), "Reloaded structures are still supported");
            var old = BuildingPiece.Create(D("post"), new BuildingRecord { id = 999999, def = "post", position = site + Vector3.right * 40, rotation = Quaternion.identity, progress = 1, health = 200 }, reloaded.transform);
            Check(old.Complete, "A structure finished in an older world is still finished");
            Destroy(reloaded.gameObject); foreach (var p in world.pieces.Values) p.gameObject.SetActive(true);
            SaveSystem.Current = mine;

            // co-op messages
            var op = new BuildOp { kind = BuildOpKind.Fit, piece = 7, def = "wall", position = new Vector3(1, 2, 3), rotation = Quaternion.Euler(0, 90, 0), item = ItemId.Log, count = 2, amount = 1 };
            var stream = new MemoryStream(); op.Write(new BinaryWriter(stream)); stream.Position = 0; var read = BuildOp.Read(new BinaryReader(stream));
            Check(read.kind == op.kind && read.piece == 7 && read.def == "wall" && read.position == op.position && read.item == op.item && read.count == 2 && read.amount == 1, "Build requests survive the network encoding");
            var record = JsonUtility.FromJson<BuildingRecord>(JsonUtility.ToJson(back.state));
            Check(record.id == back.Id && record.placed == back.state.placed && record.seated == back.state.seated, "A structure's state survives the network encoding");

            motor.Teleport(site + new Vector3(-1.5f, .1f, -6), Quaternion.identity);
        }

        IEnumerator CheckFencePlacement()
        {
            var previousWorld = world;
            var previousSave = SaveSystem.Current;
            SaveSystem.Current = new SaveData { id = "fence-checks", remote = true };
            var site = new Vector3(100, 1000, 100);
            var ground = new GameObject("Terrain", typeof(BoxCollider));
            ground.transform.position = site + Vector3.down * .5f;
            ground.GetComponent<BoxCollider>().size = new Vector3(60, 1, 60);
            world = new GameObject("Fence checks").AddComponent<BuildingWorld>();
            var viewer = new GameObject("Fence check eye").transform;
            Physics.SyncTransforms();

            BuildingPiece Build(string id, Vector3 position, Quaternion rotation, bool complete = false)
            {
                int before = world.pieces.Count;
                world.Execute(new BuildOp { kind = BuildOpKind.Place, def = id, position = position, rotation = rotation, amount = complete ? 1 : 0 }, position);
                return world.pieces.Count > before ? Newest : null;
            }
            Placement Solve(string id, Vector3 at, int step, bool snap = true)
            {
                viewer.position = at + Vector3.back * 2;
                return world.Solve(D(id), new Ray(at + Vector3.up * 2, Vector3.down), viewer, snap, step, 0);
            }
            BuildingPiece Aim(Vector3 origin)
            {
                viewer.position = origin - Vector3.up;
                return world.AimAt(new Ray(origin, Vector3.forward), viewer, PlayerBuilder.InteractReach, out _);
            }

            var fence = Build("fence", site, Quaternion.identity);
            Check(fence, "Snapping | Place an isolated fence blueprint");
            if (fence)
            {
                var joint = fence.SocketPosition(1);
                var aim = joint + Vector3.right * .2f;
                bool AtJoint(Placement p, string id) => Vector3.Distance(p.position + p.rotation * D(id).SocketOffset(2), joint) < .001f;
                var straight = Solve("fence", aim, 0);
                var bend = Solve("fence", aim, 2);
                var corner = Solve("fence", aim, 6);
                var turnedGate = Solve("gate", aim, 6);
                Check(straight.valid && straight.snapped && AtJoint(straight, "fence"), "Snapping | A straight fence snaps to the existing post centre");
                Check(bend.valid && corner.valid && AtJoint(bend, "fence") && AtJoint(corner, "fence")
                    && Mathf.Abs(Quaternion.Angle(straight.rotation, bend.rotation) - 30) < .02f
                    && Mathf.Abs(Quaternion.Angle(straight.rotation, corner.rotation) - 90) < .02f, "Rotation | A fence turns 30 and 90 degrees around the same snapped post");
                Check(turnedGate.valid && turnedGate.snapped && AtJoint(turnedGate, "gate") && Quaternion.Angle(turnedGate.rotation, corner.rotation) < .02f,
                    "Rotation | A gate turns around its snapped fence connection");

                var gap = site + new Vector3(0, .65f, -2);
                Check(Aim(gap) == fence && !Physics.Raycast(gap, Vector3.forward, 2.5f, ~0, QueryTriggerInteraction.Collide),
                    "Interaction | Select an unfinished fence through a gap independently of its physical colliders");
                var other = Build("post", site + Vector3.forward * .55f, Quaternion.identity);
                var target = Aim(gap);
                Check(other && target == other, "Interaction | Direct aim on a nearby blueprint takes priority over a fence hitbox");
                if (target == other && other)
                {
                    world.Execute(Fit(target), gap);
                    Check(other.Loose >= 0 && fence.state.placed == 0, "Interaction | Delivered materials only fit the aimed blueprint");
                    world.Execute(new BuildOp { kind = BuildOpKind.Dismantle, piece = other.Id }, gap);
                }
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.position = site + new Vector3(0, .65f, -1);
                wall.transform.localScale = Vector3.one * .3f;
                Physics.SyncTransforms();
                Check(!Aim(gap), "Interaction | Solid scenery occludes the fence hitbox");
                wall.SetActive(false); Destroy(wall);

                using (var wire = new MemoryStream())
                {
                    new BuildOp { kind = BuildOpKind.Place, def = "fence", position = corner.position, rotation = corner.rotation }.Write(new BinaryWriter(wire));
                    wire.Position = 0;
                    world.Execute(BuildOp.Read(new BinaryReader(wire)), gap);
                }
                var section = Newest;
                Check(section != fence && section.PostOwner(0) == fence.Id && section.Next == 1 && section.links.Contains(fence)
                    && section.Colliders.Where(c => section.ComponentOf(c) == 0).All(c => !c.enabled),
                    "Shared supports | The host reuses the snapped post and omits its collider and construction step");
                Check(!Build("fence", corner.position, corner.rotation), "Placement | The host rejects a second request for an occupied fence span");
                if (section != fence)
                {
                    Check(world.Execute(Fit(section), gap).Count == 1 && section.state.placed == 0, "Shared supports | Wait for the source post to be secured");
                    Finish(fence, gap);
                    var unused = world.Execute(new BuildOp { kind = BuildOpKind.Fit, piece = section.Id, count = 0, item = ItemId.Wood, amount = 1 }, gap);
                    int woodUsed = 0, strikes = 0;
                    for (int i = 0; i < 20 && !section.Complete; i++)
                    {
                        if (section.Next >= 0)
                        {
                            var fit = Fit(section);
                            if (world.Execute(fit, gap).Count > 0) break;
                            if (fit.item == ItemId.Wood) woodUsed += (int)fit.amount;
                        }
                        else { world.Execute(Seat(section), gap); strikes++; }
                    }
                    Check(section.Complete && unused.Count == 1 && woodUsed == section.Components[1].amount && strikes == D("fence").TotalHits - section.Hits(0),
                        "Shared supports | Finish with one post's material and no hammer blows for the shared post");
                    var guest = new GameObject("Guest fence checks").AddComponent<BuildingWorld>();
                    foreach (var source in new[] { section, fence }) guest.Apply(JsonUtility.FromJson<BuildingRecord>(JsonUtility.ToJson(source.state)));
                    var replica = guest.pieces[section.Id];
                    Check(replica.Complete && replica.PostOwner(0) == fence.Id && replica.links.Contains(guest.pieces[fence.Id])
                        && Quaternion.Angle(replica.transform.rotation, section.transform.rotation) < .02f
                        && replica.Colliders.Where(c => replica.ComponentOf(c) == 0).All(c => !c.enabled),
                        "Multiplayer | The guest reconstructs the rotated joint and shared post from authoritative records");
                    guest.gameObject.SetActive(false); Destroy(guest.gameObject);
                    world.Execute(new BuildOp { kind = BuildOpKind.Dismantle, piece = fence.Id }, gap);
                    Check(world.pieces.ContainsKey(fence.Id), "Shared supports | A post owner stays in place while another fence uses it");
                }
                var benchAt = site + Vector3.back * .25f;
                var bench = Solve("crafting_station", benchAt, 0, false);
                Check(!bench.valid && bench.reason == "Blocked by fence", "Placement | The preview rejects a bench intersecting a rail: " + bench.reason);
                Check(!Build("crafting_station", benchAt, Quaternion.identity), "Placement | The authority rejects the same intersecting pose");
                Check(Aim(gap) == fence, "Interaction | The completed fence remains selectable through its rails");
                Check(Build("crafting_station", site + Vector3.forward * .65f, Quaternion.identity), "Placement | A clear bench alongside the fence is accepted");
            }

            int row = 0;
            foreach (bool gateFirst in new[] { false, true })
            foreach (bool complete in new[] { false, true })
            {
                string firstId = gateFirst ? "gate" : "fence", secondId = gateFirst ? "fence" : "gate";
                var from = site + Vector3.forward * (6 + 5 * row++);
                var first = Build(firstId, from, Quaternion.identity, complete);
                var plan = first ? Solve(secondId, first.SocketPosition(1) + Vector3.right * .2f, 0) : default;
                var second = plan.valid ? Build(secondId, plan.position, plan.rotation) : null;
                string scenario = $"{firstId} then {secondId}, {(complete ? "built" : "blueprint")}";
                bool reused = second && plan.snapped && plan.SharesPost(0) && second.PostOwner(0) == first.Id && second.Next == 1
                    && second.Colliders.Where(c => second.ComponentOf(c) == 0).All(c => !c.enabled)
                    && !second.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Component 0").enabled;
                Check(reused, "Shared supports | One post at the joint for " + scenario);
                if (!reused) continue;
                if (!complete)
                {
                    Check(world.Execute(Fit(second), from).Count == 1 && second.state.placed == 0,
                        "Shared supports | Waiting for the one shared blueprint post for " + scenario);
                    Finish(first, from);
                }
                int wood = 0, blows = 0;
                for (int i = 0; i < 20 && !second.Complete; i++)
                {
                    if (second.Next >= 0)
                    {
                        var fit = Fit(second);
                        if (world.Execute(fit, from).Count > 0) break;
                        if (fit.item == ItemId.Wood) wood += (int)fit.amount;
                    }
                    else { world.Execute(Seat(second), from); blows++; }
                }
                Check(second.Complete && wood == second.Components[1].amount && blows == second.def.TotalHits - second.Hits(0),
                    "Shared supports | Only the missing post costs materials and blows for " + scenario);
            }

            var gapAt = site + Vector3.left * 12;
            float span = D("fence").SocketOffset(1).x * 2;
            var left = Build("fence", gapAt - Vector3.right * span, Quaternion.identity, true);
            var right = Build("fence", gapAt + Vector3.right * span, Quaternion.identity, true);
            var between = Build("gate", gapAt, Quaternion.identity);
            Check(left && right && between && between.PostOwner(0) == left.Id && between.PostOwner(1) == right.Id && between.Next == 2,
                "Shared supports | A gate between two fences starts with only its leaf to build");

            var gateAt = site + Vector3.right * 10;
            var gate = Build("gate", gateAt, Quaternion.identity, true);
            var stationaryPost = gate ? gate.Colliders.First(c => gate.ComponentOf(c) == 1) : null;
            var closedPostPosition = stationaryPost ? stationaryPost.transform.position : Vector3.zero;
            if (gate) world.Execute(new BuildOp { kind = BuildOpKind.Toggle, piece = gate.Id }, gateAt + Vector3.back * 2);
            yield return new WaitForSeconds(90 / BuildingPiece.GateSwingSpeed + .1f);
            Physics.SyncTransforms();
            var opening = gateAt + new Vector3(0, .7f, -2);
            Check(gate && gate.GateDisplaced && !Physics.SphereCast(new Ray(opening, Vector3.forward), .3f, 4, ~0, QueryTriggerInteraction.Ignore) && Aim(opening) != gate,
                "Interaction | The open gate leaves the doorway clear for movement and aim");
            Check(stationaryPost && (stationaryPost.transform.position - closedPostPosition).sqrMagnitude < .000001f,
                "Shared supports | The unhinged support stays still when the gate swings");
            Check(gate && !Build("crafting_station", gateAt + Vector3.back * .25f, Quaternion.identity), "Placement | The open gate can still close without striking a bench");

            // palisade: same span and joints as the fence, turns of 45 degrees and more, a gate between two sections
            var palAt = site + new Vector3(-12, 0, 14);
            var researched = BuildingDefinition.Researched;
            BuildingDefinition.Researched = r => r != "palisade";
            Check(!Build("palisade", palAt, Quaternion.identity), "Palisade | Refused until its engram is learned");
            BuildingDefinition.Researched = r => true;
            var pal = Build("palisade", palAt, Quaternion.identity);
            Check(pal && D("palisade").SocketOffset(1) == D("fence").SocketOffset(1) && pal.def.Costs.First(c => c.item == ItemId.Log).count == 8,
                "Palisade | Eight logs across the fence's span, ending on the same joints");
            if (pal)
            {
                var palJoint = pal.SocketPosition(1);
                bool AtPalJoint(Placement p, string id) => Vector3.Distance(p.position + p.rotation * D(id).SocketOffset(2), palJoint) < .001f;
                var aim = palJoint + Vector3.right * .2f;
                var straight = Solve("palisade", aim, 0); var turn45 = Solve("palisade", aim, 3); var turn90 = Solve("palisade", aim, 6);
                Check(straight.valid && straight.snapped && AtPalJoint(straight, "palisade") && straight.SharesPost(0), "Palisade | Snaps straight onto a section and shares its end log");
                Check(turn45.valid && turn90.valid && AtPalJoint(turn45, "palisade") && AtPalJoint(turn90, "palisade"), "Palisade | Turns 45 and 90 degrees round the shared log: " + turn45.reason + " / " + turn90.reason);
                var mixed = Solve("fence", aim, 0);
                Check(mixed.valid && mixed.snapped && mixed.SharesPost(0), "Palisade | A cheap fence carries on from a palisade's end log");
                Finish(pal, palAt);
                var turn15 = Solve("palisade", aim, 1); var hairpin = Solve("palisade", aim, 10);
                Check(turn15.valid && AtPalJoint(turn15, "palisade"), "Palisade | A gentle 15-degree bend against a built section is accepted: " + turn15.reason);
                Check(!hairpin.valid || !hairpin.snapped, "Palisade | A 150-degree hairpin would drive logs through each other and is refused: " + hairpin.reason);
                Check(pal.Complete && pal.state.health >= 600, "Palisade | Builds through the fit and seat steps to its full health");
            }
            var palGapAt = site + new Vector3(-12, 0, 22);
            var palL = Build("palisade", palGapAt - Vector3.right * span, Quaternion.identity, true);
            var palR = Build("palisade", palGapAt + Vector3.right * span, Quaternion.identity, true);
            var palGate = Build("palisade_gate", palGapAt, Quaternion.identity);
            Check(palL && palR && palGate && palGate.PostOwner(0) == palL.Id && palGate.PostOwner(1) == palR.Id && palGate.Next == 2,
                "Palisade | A palisade gate between two sections starts with only its leaf to build");
            if (palGate)
            {
                Finish(palGate, palGapAt);
                world.Execute(new BuildOp { kind = BuildOpKind.Toggle, piece = palGate.Id }, palGapAt + Vector3.back * 2);
                yield return new WaitForSeconds(90 / BuildingPiece.GateSwingSpeed + .1f);
                Physics.SyncTransforms();
                var doorway = palGapAt + new Vector3(0, .9f, -2);
                Check(palGate.Complete && palGate.GateDisplaced && !Physics.SphereCast(new Ray(doorway, Vector3.forward), .3f, 4, ~0, QueryTriggerInteraction.Ignore),
                    "Palisade | The finished gate swings open and leaves the doorway clear");
            }
            BuildingDefinition.Researched = researched;

            Destroy(viewer.gameObject); Destroy(ground); Destroy(world.gameObject);
            world = previousWorld; SaveSystem.Current = previousSave;
        }

        /// <summary>A field of posts with floors on them, in a throwaway world: how long a floor snap takes there.</summary>
        (float first, float repeat, int pieces) Bench(GameplaySession session)
        {
            var mine = SaveSystem.Current; SaveSystem.Current = new SaveData { id = "bench", worldName = "bench", remote = true };
            var w = new GameObject("Bench buildings").AddComponent<BuildingWorld>(); w.Begin(session);
            var eye = new GameObject("Bench eye").transform;
            Placement Solve(BuildingDefinition d, Vector3 at) { eye.position = at - Vector3.forward * 3; var from = eye.position + Vector3.up * 1.7f; return w.Solve(d, new Ray(from, (at - from).normalized), eye, true, 0, 0); }
            var origin = player.position + Vector3.right * 30;
            for (int x = 0; x < 8; x++) for (int z = 0; z < 8; z++)
            {
                var at = origin + new Vector3(x * 3, 0, z * 3); if (BuildingWorld.GroundHeight(at, 4, out float y)) at.y = y;
                var p = Solve(D("post"), at); if (p.valid) w.Execute(new BuildOp { kind = BuildOpKind.Place, def = "post", position = p.position, rotation = p.rotation }, p.position);
            }
            foreach (var post in w.pieces.Values.ToList())
            {
                var p = Solve(D("floor"), post.transform.position + Vector3.up * 2.4f + new Vector3(1.4f, 0, 1.4f));
                if (p.valid) w.Execute(new BuildOp { kind = BuildOpKind.Place, def = "floor", position = p.position, rotation = p.rotation }, p.position);
            }
            Physics.SyncTransforms();
            var aim = origin + new Vector3(10.5f, 0, 10.5f); if (BuildingWorld.GroundHeight(aim, 4, out float ay)) aim.y = ay + 2.4f;
            var clock = Stopwatch.StartNew(); const int n = 20;
            for (int i = 0; i < n; i++) Solve(D("floor"), aim + new Vector3(i * .05f, 0, 0));
            float first = (float)clock.Elapsed.TotalMilliseconds / n;
            clock.Restart(); for (int i = 0; i < n; i++) Solve(D("floor"), aim); float repeat = (float)clock.Elapsed.TotalMilliseconds / n;
            int count = w.pieces.Count;
            Destroy(w.gameObject); Destroy(eye.gameObject); SaveSystem.Current = mine;
            return (first, repeat, count);
        }
    }
}
#endif

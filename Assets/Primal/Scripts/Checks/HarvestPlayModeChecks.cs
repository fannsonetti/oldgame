#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Run in a disposable Game Play Mode session; consumes two trees and one bush.</summary>
    public sealed class HarvestPlayModeChecks : MonoBehaviour
    {
        const string Folder = "Temp/PrimalValidation/Harvest";
        readonly List<string> results = new List<string>();
        public bool captureOnly;
        GameObject actor;
        void Check(bool condition, string message)
        {
            results.Add((condition ? "PASS " : "FAIL ") + message);
            File.WriteAllLines(Folder + "/results.txt", results);
            if (!condition) throw new InvalidOperationException("[Harvest checks] " + message);
        }
        static void Set(object target, string field, object value) => target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        static void Call(object target, string method) => target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);
        void OnDestroy() { if (actor) Destroy(actor); }

        IEnumerator Start()
        {
            Directory.CreateDirectory(Folder);
            var session = FindObjectOfType<GameplaySession>();
            while (session && !session.Ready) yield return null;
            if (captureOnly) { yield return Capture(session); Destroy(gameObject); yield break; }
            Check(session && session.Ready, "Gameplay ready");
            var env = session.environment; var field = session.ResourceNodes;
            Check(env.harvestable && env.Trees.Count == env.TreeSites.Count, "Every tree has an individual object");
            Check(env.Bushes.Count == env.BushSites.Count, "Every bush has an individual object");
            Check(env.Trees.All(t => t.GetComponent<CapsuleCollider>()), "Tree trunks have solid colliders");
            Check(env.Trees.All(t => t.GetComponentsInChildren<Collider>().Length == 1), "Branches and foliage have no colliders");
            Check(field.sources.Where(s => s.label == "Boulder").All(s => s.visual), "Every boulder has its own visual");
            Check(env.Bushes.All(b => b.GetComponentsInChildren<Collider>().Length == 0), "Bushes are pass-through like grass");
            Check(env.Bushes.All(b => b.GetComponent<Renderer>().sharedMaterial.GetFloat("_Cutoff") == .5f), "Bush leaf cards use alpha cutout");
            Check(RenderSettings.ambientLight.b > RenderSettings.ambientLight.r, "Gameplay ambient light is cool against the warm sun");

            actor = new GameObject("Harvest check actor", typeof(PlayerMotor), typeof(LocalPlayerInput), typeof(Inventory), typeof(PlayerInteraction));
            actor.GetComponent<CharacterController>().enabled = false;
            var input = actor.GetComponent<LocalPlayerInput>(); input.enabled = false;
            Set(input, "active", true);
            var hands = actor.GetComponent<PlayerInteraction>(); hands.field = field;
            var pack = actor.GetComponent<Inventory>(); var stamina = actor.GetComponent<PlayerStamina>();
            int received = 0; pack.Added += (item, count) => received += count;
            pack.slots[6] = new ItemStack { item = ItemId.Stone, count = 29 };
            for (int i = 7; i < Inventory.Carry; i++) pack.slots[i] = new ItemStack { item = ItemId.Stone, count = 30 };
            Check(pack.Add(ItemId.Stone, 3) == 2 && received == 1, "Pickup event reports only the amount that fits");
            pack.Add(ItemId.Stone, 1);
            Check(received == 1, "A full pack emits no pickup event");
            Array.Clear(pack.slots, 0, pack.slots.Length);
            var health = actor.GetComponent<AnatomicalHealth>(); health.hasStateAuthority = true;
            var tree = field.sources.First(s => s.punch);
            actor.transform.position = tree.position - Vector3.forward * (tree.radius + .7f);
            Set(hands, "<Target>k__BackingField", tree);
            Check(field.Find(actor.transform.position, Vector3.forward, hands.reach) == tree, "Facing tree is targetable");
            int before = tree.remaining;
            Call(hands, "Swing");
            Check(tree.remaining == before && stamina.Current < stamina.Maximum, "Swing spends stamina before damage");
            yield return new WaitForSeconds(hands.impactDelay + .06f);
            Check(tree.remaining == before - 1, "Damage lands at delayed punch impact");
            var mesh = tree.visual.transform.Find("Tree Bark").GetComponent<MeshFilter>().sharedMesh;
            if (tree.notchMaterial) // a modelled species: the bark's shader cuts the notch (ResourceField.CarveShaded)
                Check(tree.notchMaterial.IsKeywordEnabled("PRIMAL_NOTCH") && tree.notchMaterial.GetVector("_NotchU").w > 0, "Punch cuts a notch into the trunk");
            else
            {
                Check(mesh.subMeshCount == 2 && mesh.GetTriangles(1).Length > 0, "Punch strips bark to expose cut wood in the notch");
                Check(mesh.vertices.Zip(tree.barkVerts, (a, b) => Vector3.Distance(a, b)).Max() > .001f, "Notch deforms actual trunk vertices");
            }

            Set(hands, "<Target>k__BackingField", tree); stamina.SetValue(100); Call(hands, "Swing");
            before = tree.remaining; actor.transform.position += Vector3.right * 10;
            yield return new WaitForSeconds(hands.impactDelay + .06f);
            Check(tree.remaining == before, "Walking out of reach cancels delayed damage");
            Check(!field.WithinReach(tree, tree.position + Vector3.up * 3, hands.reach), "Vertical reach is bounded");
            actor.transform.position = tree.position - Vector3.forward * (tree.radius + .7f);
            Set(hands, "<Target>k__BackingField", tree); stamina.SetValue(100); Call(hands, "Swing");
            Set(input, "<Active>k__BackingField", false);
            yield return new WaitForSeconds(hands.impactDelay + .06f);
            Check(tree.remaining == before, "Opening UI cancels pending impact");
            Set(input, "active", true);
            Set(hands, "<Target>k__BackingField", tree); stamina.SetValue(100); Call(hands, "Swing");
            hands.enabled = false;
            yield return new WaitForSeconds(hands.impactDelay + .06f);
            Check(tree.remaining == before, "Disabling interaction cancels pending impact");
            hands.enabled = true;

            int changes = 0; pack.Changed += () => changes++;
            var reward = new[] { new ItemStack { item = ItemId.Wood, count = 5 }, new ItemStack { item = ItemId.Thatch, count = 5 } };
            Check(pack.CanFit(reward) && changes == 0 && pack.Count(ItemId.Wood) == 0, "Reward capacity check never mutates inventory");
            for (int i = 0; i < Inventory.Carry; i++) pack.slots[i] = new ItemStack { item = ItemId.Stone, count = 30 };
            pack.slots[6] = new ItemStack { item = ItemId.Wood, count = 29 };
            Check(pack.CanFit(ItemId.Wood) && !pack.CanFit(reward), "One free wood space cannot accept a whole two-item reward");
            pack.slots[6] = default;
            Check(!pack.CanFit(reward), "Wood and thatch compete for empty slots");
            pack.slots[7] = default;
            Check(pack.CanFit(reward), "Two free slots fit wood and thatch");
            pack.slots[6] = new ItemStack { item = ItemId.Wood, count = 29 };
            pack.slots[7] = new ItemStack { item = ItemId.Stone, count = 30 };
            Check(!pack.CanFit(new[] { new ItemStack { item = ItemId.Wood, count = 1 }, new ItemStack { item = ItemId.Wood, count = 1 } }), "Capacity accounts for repeated reward items");
            Array.Clear(pack.slots, 0, pack.slots.Length);
            pack.slots[6] = new ItemStack { item = ItemId.Stick, count = 10 }; pack.slots[8] = new ItemStack { item = ItemId.Stone, count = 3 }; pack.slots[9] = new ItemStack { item = ItemId.Stick, count = 38 };
            Check(pack.Move(6, 7, 5) && pack.slots[6].count == 5 && pack.slots[7].count == 5, "Split moves part of a stack");
            Check(!pack.Move(6, 8, 2) && pack.slots[6].count == 5 && pack.slots[8].item == ItemId.Stone, "Partial stack cannot swap onto another item");
            Check(pack.Move(6, 8) && pack.slots[8].item == ItemId.Stick && pack.slots[6].item == ItemId.Stone, "Whole stacks swap");
            Check(pack.Move(7, 9) && pack.slots[9].count == 40 && pack.slots[7].count == 3, "Merge stops at stack limit");
            Check(!pack.Move(6, Inventory.Carry, 1, false) && pack.slots[Inventory.Carry].Empty, "Equipment slots refuse items not worn there");
            pack.slots[0] = new ItemStack { item = ItemId.Stick, count = 7 };
            pack.slots[10] = default;
            Check(pack.SwapHotbar(10, 0) && pack.slots[0].Empty && pack.slots[10].count == 7, "Number shortcut moves a hotbar stack to an empty pack slot");
            pack.slots[0] = new ItemStack { item = ItemId.Stick, count = 2 };
            Check(pack.SwapHotbar(10, 0) && pack.slots[0].count == 7 && pack.slots[10].count == 2, "Number shortcut swaps whole matching stacks without merging");
            Check(!pack.SwapHotbar(Inventory.Carry, 0), "Number shortcut does not move equipment");
            Array.Clear(pack.slots, 0, pack.slots.Length);
            while (tree.remaining > TimberRules.Power(ItemId.None)) field.Punch(tree, actor.transform.position);
            float notchY = tree.notch[0].y;
            Array.Clear(pack.slots, 0, pack.slots.Length);
            Set(hands, "<Target>k__BackingField", tree); stamina.SetValue(100); Call(hands, "Swing");
            yield return new WaitForSeconds(hands.impactDelay + .06f);
            Check(tree.remaining == 0 && !field.sources.Contains(tree), "Final punch removes the standing tree");
            Check(pack.slots.All(s => s.Empty), "A felled tree pays nothing into the pack: it falls as timber");
            var stump = field.Get(tree.id);
            Check(stump != null && stump.IsStump && Mathf.Abs(stump.timber.y1 - notchY) < .001f, "A stump stands as high as the cut, under the tree's id");
            var top = field.Timber.pieces.Values.FirstOrDefault(p => !p.stump && p.body);
            Check(top && top.HasCrown && Mathf.Abs(top.y0 - notchY) < .001f, "The top, with its crown, falls from the cut");
            Check(!tree.visual || tree.visual.GetComponentsInChildren<Collider>().All(c => !c.enabled), "The standing tree no longer blocks player or camera");
            Call(hands, "Land");
            Check(pack.slots.All(s => s.Empty), "Repeated impact cannot pay anything");
            var startUp = top.transform.up;
            yield return new WaitForSeconds(.8f);
            Check(top && Vector3.Angle(top.transform.up, startUp) > 1, "The top tips over under physics");

            var berry = field.sources.First(s => s.IsBush && s.bush.berries > 0);
            int berries = berry.bush.berries;
            for (int i = 0; i < berries; i++)
                Check(field.UseBush(berry, false).item == berry.item, "Picking gives one berry");
            Check(berry.bush.stage == 0 && berry.visual.activeSelf && field.UseBush(berry, false).Empty, "Picking leaves a living, depleted bush");
            var bare = field.UseBush(berry, true);
            Check(bare.count == 1 && (bare.item == ItemId.Fiber || bare.item == ItemId.Stick) && !field.BushRemoved(berry.id), "A picked-bare berry bush gives one piece of fibre or a stick");
            berry.bush.nextGrowth = field.GrowthTicks - 1;
            yield return null;
            Check(berry.bush.stage == 1 && berry.bush.berries == 0, "Immature berries grow before picking is possible");
            berry.bush.nextGrowth = field.GrowthTicks - System.TimeSpan.TicksPerDay;
            yield return null;
            Check(berry.bush.stage == 0 && berry.bush.berries == berry.yield, "Berries regrow on the same bush");
            Check(field.UseBush(berry, true).Empty && !field.BushRemoved(berry.id), "A berry bush is picked, never harvested whole");
            var plain = field.sources.First(s => s.IsBush && !s.berryBush);
            int pieces = plain.bush.fiber + plain.bush.sticks;
            for (int i = 0; i < pieces - 1; i++)
                Check(field.UseBush(plain, true).count == 1 && !field.BushRemoved(plain.id), "Harvesting a bush gives one piece per gather");
            var last = field.UseBush(plain, true);
            Check(last.count == 1 && field.BushRemoved(plain.id) && field.UseBush(plain, true).Empty, "The last piece permanently removes the bush");
            yield return new WaitForSeconds(1.2f);
            Check(!plain.visual, "Harvested bush withers and disappears");
            yield return new WaitForSeconds(4.5f);
            Check(top && stump.timber, "The felled tree and its stump stay in the world");
            var boulder = field.sources.First(s => s.regrows && s.item == ItemId.Stone);
            var local = session.Players[0];
            var camera = Camera.main; camera.GetComponent<ThirdPersonCamera>().enabled = false;
            local.Teleport(boulder.position - Vector3.forward * (boulder.radius + 1), Quaternion.identity);
            local.GetComponent<LocalPlayerInput>().enabled = false;
            camera.transform.position = boulder.position + new Vector3(-3,2.3f,-4);
            camera.transform.LookAt(boulder.position + Vector3.up * .5f);
            yield return null;
            CaptureFrame(camera, "stone-intact");
            var rockFilter = boulder.visual.GetComponent<MeshFilter>(); var originalRock = rockFilter.sharedMesh;
            Check(field.Use(boulder, local.transform.position, out var rockReward, ItemId.HandAxe) && rockReward == null, "Rock hits do not add stone directly to inventory");
            Check(!field.sources.Any(s => s.id < 0 && s.IsPickup), "The first blow knocks nothing loose");
            field.Use(boulder, local.transform.position, out _, ItemId.HandAxe); field.Use(boulder, local.transform.position, out _, ItemId.HandAxe);
            var chip = field.sources.FirstOrDefault(s => s.id < 0 && s.IsPickup && s.item == ItemId.Flint);
            Check(chip != null && field.Use(chip, local.transform.position, out var chipReward) && chipReward[0].item == ItemId.Flint, "The third hand axe blow knocks out a flint to pick up");
            Check(boulder.visual.activeSelf && rockFilter.sharedMesh != originalRock, "Axe harvesting visibly chips the boulder using a private mesh");
            Check(rockFilter.sharedMesh.vertexCount > originalRock.vertexCount && rockFilter.sharedMesh.bounds.size.sqrMagnitude > originalRock.bounds.size.sqrMagnitude * .6f, "A blow dents the stone without shrinking it");            Check(boulder.visual.GetComponent<MeshCollider>().sharedMesh == rockFilter.sharedMesh, "Stone collision follows the chipped surface");
            field.Harvest(boulder, ItemId.HandAxe);
            var localPack = local.GetComponent<Inventory>();
            localPack.Add(ItemId.Stone, 2); localPack.Add(ItemId.Flint, 1); localPack.Add(ItemId.Stone, 1);
            var feed = FindObjectOfType<PickupNotices>();
            Check(feed && feed.GetComponentsInChildren<UnityEngine.UI.Text>().Any(t => t.text == "+3  Stone"), "Repeated stone rewards coalesce into a bottom-right pickup notice");
            yield return null;
            CaptureFrame(camera, "stone-chipped-pickups");
            while (boulder.remaining > 0) field.Harvest(boulder, ItemId.HandAxe);
            Check(!boulder.visual.activeSelf && !field.WithinReach(boulder,boulder.position,2), "Broken boulder disappears and cannot be gathered");
            yield return null;
            CaptureFrame(camera, "stone-broken");
            boulder.regrowAt = Time.time - 1;
            yield return null;
            Check(boulder.remaining == boulder.yield, "Boulders still regrow");
            Check(boulder.visual.activeSelf && rockFilter.sharedMesh == originalRock, "Regrowth restores intact rock geometry and collision");
            Debug.Log("[Primal] Harvest checks PASSED: " + results.Count);
            Destroy(gameObject);
        }

        // Batch mode does not present a screen, so render the world and crisp overlay explicitly.
        static void CaptureFrame(Camera camera, string name)
        {
            var rt = RenderTexture.GetTemporary(1920,1080,24);
            var target = camera.targetTexture; var active = RenderTexture.active;
            var ui = new GameObject("Capture UI",typeof(Camera)).GetComponent<Camera>();
            ui.enabled = false; ui.clearFlags = CameraClearFlags.Depth; ui.cullingMask = 1 << 31; ui.targetTexture = rt;
            var overlays = FindObjectsOfType<Canvas>().Where(c => c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay).ToArray();
            var cameras = overlays.Select(c => c.worldCamera).ToArray();
            var distances = overlays.Select(c => c.planeDistance).ToArray();
            var parts = overlays.SelectMany(c => c.GetComponentsInChildren<Transform>(true)).Distinct().ToArray();
            var layers = parts.Select(t => t.gameObject.layer).ToArray();
            var image = new Texture2D(1920,1080,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture = rt; camera.Render();
                foreach (var part in parts) part.gameObject.layer = 31;
                foreach (var canvas in overlays) { canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = ui; canvas.planeDistance = 1; }
                Canvas.ForceUpdateCanvases(); ui.Render();
                RenderTexture.active = rt; image.ReadPixels(new Rect(0,0,1920,1080),0,0); image.Apply();
                File.WriteAllBytes(Folder + "/" + name + ".png",image.EncodeToPNG());
            }
            finally
            {
                for (int i = 0; i < overlays.Length; i++) { overlays[i].renderMode = RenderMode.ScreenSpaceOverlay; overlays[i].worldCamera = cameras[i]; overlays[i].planeDistance = distances[i]; }
                for (int i = 0; i < parts.Length; i++) parts[i].gameObject.layer = layers[i];
                camera.targetTexture = target; RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(rt); Destroy(ui.gameObject); Destroy(image);
            }
        }

        IEnumerator Capture(GameplaySession session)
        {
            var player = session.Players[0]; var input = player.GetComponent<LocalPlayerInput>();
            var hands = player.GetComponent<PlayerInteraction>(); var body = player.GetComponentInChildren<CharacterPresentation>();
            var view = Camera.main.GetComponent<ThirdPersonCamera>();
            float oldStep = Time.captureDeltaTime;
            input.enabled = false; hands.enabled = false; view.enabled = false;
            Time.timeScale = 1; Time.captureDeltaTime = 1f / 60;
            try
            {
                var tree = session.ResourceNodes.sources.Where(s => s.punch && s.radius == .3f).OrderBy(s => s.position.sqrMagnitude).First();
                var pos = tree.position - Vector3.forward * (tree.radius + .42f);
                pos.y = session.environment.GroundHeight(pos.x, pos.z) + .04f;
                player.Teleport(pos, Quaternion.identity);
                for (int i = 0; i < 30; i++) { player.Simulate(default, 1f / 60); yield return null; }
                Camera.main.transform.position = player.transform.position + new Vector3(-1.9f, 1.3f, -.9f);
                Camera.main.transform.LookAt(player.transform.position + Vector3.up * 1.15f + Vector3.forward * .35f);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Folder + "/harvest-idle.png");
                for (int side = 0; side < 2; side++)
                {
                    body.Punch(side);
                    for (int frame = 0; frame < 34; frame++)
                    {
                        yield return new WaitForEndOfFrame();
                        if (frame != 16) continue;
                        session.ResourceNodes.Punch(tree, player.transform.position);
                        ScreenCapture.CaptureScreenshot(Folder + (side == 0 ? "/harvest-left.png" : "/harvest-right.png"));
                    }
                }
                while (tree.remaining > 0) session.ResourceNodes.Punch(tree, player.transform.position);
                yield return new WaitForSeconds(1.1f);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Folder + "/harvest-fall.png");
                Debug.Log("[Primal] Harvest visual captures complete.");
            }
            finally
            {
                Time.captureDeltaTime = oldStep;
                session.ResetPlayer(0); input.enabled = true; hands.enabled = true; view.enabled = true;
            }
        }
    }
}
#endif

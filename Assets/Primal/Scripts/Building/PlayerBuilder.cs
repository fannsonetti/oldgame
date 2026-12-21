using System.Collections.Generic;
using Primal.UI;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// The local player's building. With the wooden hammer: hold right mouse for the structure menu; left mouse places the
    /// chosen structure as a blueprint and puts it away; R turns it, G toggles snapping, Escape cancels. Aimed at a
    /// blueprint within arm's reach: hold one of its materials and left-click to set the next component in place, loose;
    /// then strike it with the hammer until it is secured. Hold X with the hammer to take a structure apart, left mouse
    /// repairs a damaged one, Interact opens doors and gates whatever is in hand.
    /// </summary>
    // before PlayerInteraction, so the mouse is claimed in the frame it is used
    [DefaultExecutionOrder(-50)]
    public sealed class PlayerBuilder : MonoBehaviour, IOriginShift
    {
        /// <summary>The origin moved (see <see cref="IOriginShift"/>): positions kept from earlier frames move with the world.</summary>
        public void OriginMoved(Vector3 by) { aimPoint += by; settingAt += by; }

        public const float InteractReach = 3.6f, DismantleTime = 1.5f, HammerStamina = 2, RepairPerHit = .2f, SetTime = .45f, StrikeSlack = .7f;
        public static PlayerBuilder Local { get; private set; }
        Inventory inventory; PlayerInteraction hands; LocalPlayerInput input; AnatomicalHealth health; PlayerStamina stamina; CharacterPresentation body;
        BuildingMenu menu; BuildingTooltip tip; InventoryPanel inventoryPanel;
        PlayerRest rest;
        GameplayHud gameplayHud;
        PlayerMotor motor;
        public BuildingDefinition Selected { get; private set; }
        public bool Snapping { get; private set; } = true;
        public BuildingPiece Target { get; private set; }
        public Placement Plan { get; private set; }
        int step, hammeringPart; float yaw = float.NaN, dismantle, nextHit, impactAt = -1, busyUntil, settingUntil;
        BuildingPiece hammering, setting; bool repairing; Vector3 aimPoint, settingAt;
        GameObject preview; Renderer[] previewRenderers; ItemId[] previewItems; BuildingDefinition previewDef; int previewValid = -1;
        readonly List<byte> pips = new List<byte>();

        public bool Holding => body && body.Held == ItemId.WoodHammer;
        /// <summary>The prompt, for checks.</summary>
        public BuildingTooltip Tooltip => tip;

        public void Bind(Transform hud, PlayerInteraction interaction, LocalPlayerInput playerInput)
        {
            Local = this; hands = interaction; input = playerInput;
            inventory = GetComponent<Inventory>(); health = GetComponent<AnatomicalHealth>(); stamina = GetComponent<PlayerStamina>();
            rest = GetComponent<PlayerRest>(); motor = GetComponent<PlayerMotor>();
            menu = hud.gameObject.AddComponent<BuildingMenu>(); menu.Bind(hud, inventory);
            inventoryPanel = hud.GetComponent<InventoryPanel>();
            gameplayHud = hud.GetComponent<GameplayHud>();
            tip = new BuildingTooltip(hud); // above the hotbar and the gathering prompt, clear of the character
            BuildingWorld.Instance.Refunded += Refund;
        }

        void OnDestroy()
        {
            if (Local == this) Local = null;
            if (BuildingWorld.Instance) BuildingWorld.Instance.Refunded -= Refund;
            if (preview) Destroy(preview);
        }

        void Refund(ItemId item, int count, TimberData timber)
        {
            if (item == ItemId.Log) { hands.Give(new[] { new ItemStack { item = item, count = count, timber = timber } }); return; }
            int lost = inventory.Add(item, count);
            if (lost > 0) Say($"No room for {lost} {Name(item)}");
        }

        /// <summary>Escape while placing puts the structure away instead of pausing. True when it did.</summary>
        public static bool CancelPlacement()
        {
            var b = Local; if (!b || !b.Selected || !b.Holding || !b.input.Active) return false;
            b.Selected = null; b.HidePreview(); UIAudio.Back(); return true;
        }

        void Say(string text) { if (tip != null) tip.Say(text); }

        // ------------------------------------------------------------------ frame
        void Update()
        {
            if (!body) body = GetComponentInChildren<CharacterPresentation>();
            var world = BuildingWorld.Instance;
            var butcher = PlayerButcher.Local;
            var farmer = PlayerFarmer.Local;
            hands.mouseClaimed = butcher && butcher.ClaimsMouse || farmer && farmer.ClaimsMouse; hands.interactClaimed = butcher && butcher.ClaimsInteract || farmer && farmer.ClaimsInteract;
            if (!world || !body) { Hide(); return; }
            if (TryGetComponent(out PlayerCarry carry) && (carry.Carrying || carry.CarriedBy || carry.Candidate)) { hands.interactClaimed |= carry.Candidate; hands.buildBusy = false; Hide(); return; }
            // food in view has the hands: nothing is built or tended past it
            if (butcher && (butcher.Target != null || butcher.ClaimsInteract)) { dismantle = 0; Hide(); return; }
            if (impactAt >= 0 && Time.time >= impactAt) Land(world);
            hands.buildBusy = Time.time < busyUntil;
            if (hands.buildBusy && hammering) Turn(hammering.ComponentCentre(Mathf.Clamp(hammeringPart, 0, hammering.Count - 1)) - transform.position);
            if (Time.time < settingUntil && setting) { body.Gather(settingAt); Turn(settingAt - transform.position); } // reaching out to set it down

            if (menu.Open)
            {
                input.UiOpen = true;
                if (!Input.GetMouseButton(1) || !Holding || health.IsIncapacitated)
                {
                    var pick = menu.Close(); input.UiOpen = false;
                    if (pick) { Selected = pick; step = 0; yaw = float.NaN; UIAudio.Select(); }
                }
                Hide(); return;
            }
            bool active = input.Active && !health.IsIncapacitated;
            bool placing = Holding && Selected;
            // planning comes first: while a structure is chosen, blueprints in view are snapped to, not worked on
            Target = active && !placing ? Aim(world) : null;
            hands.interactClaimed |= Target && Target.Complete && (Target.def.openable || Target.def.fuelled
                || Target.def.sleepQuality > 0 || CraftingCatalog.Station(Target.def.id) != null);
            if (!active) { Hide(); return; }

            if (Holding)
            {
                if (Input.GetMouseButtonDown(1)) { menu.Show(Selected); input.UiOpen = true; Hide(); return; }
                if (Input.GetKeyDown(KeyCode.G)) { Snapping = !Snapping; Say(Snapping ? "Snapping on" : "Snapping off"); }
                if (Input.GetKeyDown(KeyCode.R)) { step++; yaw += 15; }
            }
            if (placing) { Placing(world); return; }
            HidePreview();
            if (Target) { Work(world, Target); return; }
            dismantle = 0;
            if (Holding) { tip.Begin("Wooden hammer", ""); tip.Key("RMB", "Hold to choose a structure"); tip.End(); }
            else Hide();
        }

        static string KeyName(string action) { var key = KeyCode.E; foreach (var b in GameSettings.Data.bindings) if (b.action == action) key = b.key; return SettingsPage.KeyName(key); }

        /// <summary>The structure the view rests on within reach, nearest first; nothing if a solid thing is in the way.</summary>
        BuildingPiece Aim(BuildingWorld world)
        {
            var cam = input.view ? input.view.transform : Camera.main ? Camera.main.transform : null;
            return cam ? world.AimAt((input.view ? input.view.Aim : new Ray(cam.position, cam.forward)), transform, InteractReach, out aimPoint) : null;
        }

        // ------------------------------------------------------------------ placing a blueprint
        void Placing(BuildingWorld world)
        {
            hands.mouseClaimed = true; dismantle = 0;
            if (float.IsNaN(yaw)) yaw = Mathf.Round((input.view ? input.view.Yaw : transform.eulerAngles.y) / 15) * 15;
            var cam = input.view ? input.view.transform : Camera.main.transform;
            Plan = world.Solve(Selected, (input.view ? input.view.Aim : new Ray(cam.position, cam.forward)), transform, Snapping, step, yaw);
            ShowPreview(Selected, Plan);
            if (Input.GetMouseButtonDown(0) && Commit(world)) return;
            var def = Selected;
            tip.Begin(def.displayName, Plan.valid ? (Plan.snapped ? "Snapped" : "Placing") : "Blocked");
            foreach (var cost in def.Costs)
            {
                pips.Clear(); int needed = 0;
                for (int i = 0; i < def.Components.Length; i++)
                {
                    var c = def.Components[i];
                    if (c.item != cost.item || Plan.SharesPost(i)) continue;
                    pips.Add(BuildingTooltip.Needed); needed += c.amount;
                }
                if (needed == 0) continue;
                int carry = inventory.Count(cost.item);
                tip.Material(cost.item, needed, pips, "carry " + carry, carry < needed);
            }
            tip.Key("LMB", "Place blueprint"); tip.Key("R", "Rotate"); tip.Key("G", Snapping ? "Snap on" : "Snap off"); tip.Key("Esc", "Cancel");
            if (!Plan.valid) tip.Note(Plan.reason ?? "Cannot build there", true);
            else tip.Note("Its materials are set into it after it is placed");
            tip.End();
        }

        /// <summary>Places the planned blueprint and puts the structure away; the menu is a right-click away. False if it may not stand there.</summary>
        bool Commit(BuildingWorld world)
        {
            if (!Plan.valid) { Say(Plan.reason ?? "Cannot build there"); return false; }
            world.Submit(new BuildOp { kind = BuildOpKind.Place, def = Selected.id, position = Plan.position, rotation = Plan.rotation, amount = health.creative ? 1 : 0 }, transform.position);
            BuildingFx.Place(Plan.position);
            Say(Selected.displayName + (health.creative ? " built." : " planned.") + " Hold right mouse to plan another");
            Selected = null; Hide();
            return true;
        }

        // ------------------------------------------------------------------ working on a structure
        void Work(BuildingWorld world, BuildingPiece piece)
        {
            if (Holding && !piece.state.abandoned && Input.GetKey(KeyCode.X))
            {
                dismantle += Time.deltaTime;
                if (dismantle >= DismantleTime)
                {
                    dismantle = 0;
                    if (world.PostInUse(piece)) { Say("Take down the fence sections sharing these posts first"); return; }
                    world.Submit(new BuildOp { kind = BuildOpKind.Dismantle, piece = piece.Id }, transform.position); Target = null; Hide(); return;
                }
            }
            else dismantle = 0;
            if (piece.Complete) { Finished(world, piece); return; }

            int loose = piece.Loose, next = piece.Next; var held = body.Held;
            bool material = held != ItemId.None && !ItemModels.IsTool(held) && Takes(piece, held);
            // the left mouse belongs to the hammer on a loose component, or to a material this structure takes
            if (Holding && loose >= 0) { hands.mouseClaimed = true; if (Input.GetMouseButton(0)) Hammer(piece, loose); }
            else if (material) { hands.mouseClaimed = true; if (Input.GetMouseButtonDown(0)) Set(world, piece, next, held); }
            ShowBlueprint(world, piece, loose, next, held);
        }

        static bool Takes(BuildingPiece piece, ItemId item)
        {
            for (int i = 0; i < piece.Count; i++) if (piece.PostOwner(i) == 0 && piece.Components[i].item == item) return true;
            return false;
        }

        /// <summary>Sets the next component down, loose, from what is in hand.</summary>
        void Set(BuildingWorld world, BuildingPiece piece, int next, ItemId held)
        {
            if (Time.time < settingUntil || hands.Attacking && !hands.buildBusy) return;
            if (next < 0) { Say(piece.Loose >= 0 ? "Strike the loose " + Name(piece.Components[piece.Loose].item) + " home with the hammer first" : "Nothing more goes in"); return; }
            if (!world.CanBuild(piece)) { Say("Finish what holds it up first"); return; }
            var c = piece.Components[next];
            if (held != c.item) { Say($"It needs {Name(c.item)} next, not {Name(held)}"); return; }
            if (held == ItemId.Log && !c.AcceptsLog(inventory.LogDiameter)) { Say(c.LogRequirement + $"; yours is {inventory.LogDiameter * 100:F0} cm"); return; }
            int have = inventory.Available(held);
            if (have < c.amount) { Say($"It takes {c.amount} {Name(held)}; you carry {have}"); return; }
            if (piece.Occupied(next, transform, out bool mine)) { Say(mine ? "Step out of where it goes" : "Someone is standing where it goes"); return; }
            if (piece.DistanceTo(next, transform.position + Vector3.up) > InteractReach) { Say("Get closer to where it goes"); return; }
            if (!health.Functional(BodyPart.LeftArm) && !health.Functional(BodyPart.RightArm)) return;
            var timber = inventory.CarriedTimber;
            inventory.Remove(held, c.amount);
            world.Submit(new BuildOp { kind = BuildOpKind.Fit, piece = piece.Id, item = held, count = next, amount = c.amount, timber = timber }, transform.position);
            setting = piece; settingAt = piece.ComponentCentre(next); settingUntil = busyUntil = Time.time + SetTime;
            BuildingFx.Place(settingAt);
        }

        /// <summary>A hammer blow on component <paramref name="part"/>, or a repair (part -1).</summary>
        void Hammer(BuildingPiece piece, int part)
        {
            if (Time.time < nextHit || impactAt >= 0 || hands.Attacking && !hands.buildBusy || Time.time < settingUntil) return;
            if (part >= 0 && piece.DistanceTo(part, aimPoint) > StrikeSlack) return; // the blow goes where the view rests
            bool repair = part < 0;
            if (repair && !health.creative && (piece.def.Costs.Length == 0 || inventory.Count(piece.def.Costs[0].item) == 0)) { Say("Repairs take " + Name(piece.def.Costs[0].item)); nextHit = Time.time + .5f; return; }
            int side = body.LeadHand; var arm = side == 0 ? BodyPart.LeftArm : BodyPart.RightArm;
            if (!health.Functional(arm)) return;
            var move = WeaponMove.For(ItemId.WoodHammer); float speed = WeaponSwing.Speed(health.ArmEffectiveness(arm));
            if (!stamina.TryPhysicalAction(arm, HammerStamina)) return;
            body.Punch(side, true);
            impactAt = Time.time + move.ImpactTime / speed; nextHit = busyUntil = Time.time + move.interval / speed;
            hammering = piece; hammeringPart = part; repairing = repair;
        }

        void Land(BuildingWorld world)
        {
            impactAt = -1; var piece = hammering;
            if (!piece || !input.Active || health.IsIncapacitated || Vector3.Distance(piece.transform.position, transform.position) > BuildingWorld.HostReach) return;
            var at = aimPoint;
            if (repairing)
            {
                if (!piece.Damaged || !health.creative && inventory.Remove(piece.def.Costs[0].item, 1) == 0) return;
                world.Submit(new BuildOp { kind = BuildOpKind.Repair, piece = piece.Id, amount = RepairPerHit }, transform.position);
            }
            else
            {
                if (piece.Loose != hammeringPart) return; // someone else's blow finished it first
                bool last = hammeringPart == piece.Count - 1 && piece.state.seated + 1 >= piece.Hits(hammeringPart);
                at = piece.ComponentCentre(hammeringPart);
                world.Submit(new BuildOp { kind = BuildOpKind.Seat, piece = piece.Id, count = hammeringPart }, transform.position);
                if (last) { Say(piece.def.displayName + " finished"); BuildingFx.Place(piece.transform.position); }
            }
            piece.Pulse();
            BuildingFx.Hit(at);
        }

        void Turn(Vector3 direction)
        {
            direction.y = 0; if (direction.sqrMagnitude < .0001f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), 540 * Time.deltaTime);
        }

        static string Name(ItemId item) => Items.Get(item).name.ToLowerInvariant();

        // ------------------------------------------------------------------ prompts
        void ShowBlueprint(BuildingWorld world, BuildingPiece piece, int loose, int next, ItemId held)
        {
            var comps = piece.Components;
            int secured = 0, total = 0;
            for (int i = 0; i < comps.Length; i++) if (piece.PostOwner(i) == 0) { total++; if (piece.Secured(i)) secured++; }
            tip.Begin(piece.def.displayName, dismantle > 0 ? $"Taking apart {dismantle / DismantleTime:P0}" : $"Blueprint · {secured}/{total} secured");
            foreach (var cost in piece.def.Costs)
            {
                pips.Clear(); int done = 0, set = 0, needed = 0;
                for (int i = 0; i < comps.Length; i++)
                {
                    if (comps[i].item != cost.item || piece.PostOwner(i) != 0) continue;
                    bool isSecured = piece.Secured(i); needed += comps[i].amount;
                    pips.Add(isSecured ? BuildingTooltip.Secured : i == loose ? BuildingTooltip.Set : i == next ? BuildingTooltip.NextUp : BuildingTooltip.Needed);
                    if (isSecured) done += comps[i].amount; else if (i == loose) set += comps[i].amount;
                }
                if (needed > 0) tip.Material(cost.item, needed, pips, set > 0 ? $"{done}/{needed} · {set} loose" : $"{done}/{needed} secured", false);
            }
            if (loose >= 0)
            {
                var c = comps[loose]; int left = c.hits - piece.state.seated;
                tip.Next(c.item, $"Loose {Name(c.item)}: {left} more {(left == 1 ? "blow" : "blows")} to secure it");
                if (Holding) { tip.Key("LMB", "Strike it home"); if (piece.DistanceTo(loose, aimPoint) > StrikeSlack) tip.Note("Aim at the loose " + Name(c.item)); }
                else tip.Note("Take the wooden hammer to knock it into place");
            }
            else if (next >= 0)
            {
                var c = comps[next]; int have = inventory.Count(c.item);
                if (c.item == ItemId.Log) tip.Note(c.LogRequirement, inventory.CarryingLog && !c.AcceptsLog(inventory.LogDiameter));
                tip.Next(c.item, $"Next: {Items.Get(c.item).name} ×{c.amount}   <color=#{ColorUtility.ToHtmlStringRGBA(HudStyle.Faint)}>you carry {have}</color>");
                if (!world.CanBuild(piece)) tip.Note("Finish what holds it up first", true);
                else if (held == c.item)
                {
                    if (held == ItemId.Log && !c.AcceptsLog(inventory.LogDiameter)) tip.Note($"Your log is {inventory.LogDiameter * 100:F0} cm across", true);
                    else if (have < c.amount) tip.Note($"It takes {c.amount}: gather {c.amount - have} more", true);
                    else if (piece.Occupied(next, transform, out bool mine)) tip.Note(mine ? "Step out of where it goes" : "Someone is standing where it goes", true);
                    else tip.Key("LMB", "Set the " + Name(c.item) + " in place");
                }
                else if (have >= c.amount) tip.Note($"Hold the {Name(c.item)} in your hands to set it");
                else tip.Note($"Gather {c.amount - have} more {Name(c.item)}", have == 0);
            }
            if (Holding) tip.Key("X", "Hold to take apart");
            tip.End();
        }

        /// <summary>Where the view meets <see cref="Target"/>.</summary>
        public Vector3 AimPoint => aimPoint;

        void Finished(BuildingWorld world, BuildingPiece piece)
        {
            bool old = piece.state.abandoned; // left by others: broken up for what it can teach, never mended or neatly taken down
            if (!old && hands.CarryingLog && piece.Damaged && piece.def.Costs.Length > 0 && piece.def.Costs[0].item == ItemId.Log)
            {
                hands.mouseClaimed = true;
                tip.Begin(piece.def.displayName, $"Damaged · {piece.state.health / piece.def.maxHealth:P0}");
                tip.Key("LMB", "Set a replacement log"); tip.End();
                if (Input.GetMouseButtonDown(0) && inventory.Remove(ItemId.Log, 1) == 1)
                {
                    world.Submit(new BuildOp { kind = BuildOpKind.Repair, piece = piece.Id, amount = RepairPerHit }, transform.position);
                    BuildingFx.Place(aimPoint);
                }
                return;
            }
            if (piece.def.fuelled) { Tend(world, piece); return; }
            if (piece.def.IsDryingRack) { TendDrying(piece); return; }
            if (piece.def.IsStorageRack) { TendShelf(piece); return; }
            if (piece.def.openable && LocalPlayerInput.Pressed("Interact")) world.Submit(new BuildOp { kind = BuildOpKind.Toggle, piece = piece.Id }, transform.position);
            if (Holding && piece.Damaged && !old) { hands.mouseClaimed = true; if (Input.GetMouseButton(0)) Hammer(piece, -1); }
            bool sleepSpot = rest && piece.def.sleepQuality > 0;
            var station = CraftingCatalog.Station(piece.def.id);
            if (!old && !Holding && !piece.def.openable && !sleepSpot && station == null) { Hide(); return; }
            tip.Begin(piece.def.displayName, old ? $"Abandoned · {piece.state.health / piece.def.maxHealth:P0}" : dismantle > 0 ? $"Taking apart {dismantle / DismantleTime:P0}" : piece.Damaged ? $"Damaged · {piece.state.health / piece.def.maxHealth:P0}" : "Built");
            if (piece.def.openable) tip.Key(KeyName("Interact"), piece.state.open ? "Close" : "Open");
            if (station != null && inventoryPanel)
            {
                if (hands.Hauling || hands.PickingUp || hands.Attacking || hands.IsEating || hands.IsTreating || hands.Aiming || hands.buildBusy)
                    tip.Note("Free your hands to use the station");
                else
                {
                    tip.Key(KeyName("Interact"), ResearchTable.Of(piece) != null ? "Open research" : piece.def.IsChest ? "Open chest" : "Open crafting");
                    if (LocalPlayerInput.Pressed("Interact") && inventoryPanel.OpenStation(piece, station)) { Hide(); return; }
                }
            }
            if (sleepSpot)
            {
                string refusal = rest.Refusal(piece);
                if (refusal != null) tip.Note(refusal, true);
                else if (hands.Hauling || hands.Attacking || hands.IsEating || hands.IsTreating || hands.Aiming || !motor.Grounded)
                    tip.Note("Settle down and free your hands to sleep");
                else
                {
                    tip.Note($"Rested {rest.Restedness:P0}");
                    tip.Key(KeyName("Interact"), "Sleep");
                    if (LocalPlayerInput.Pressed("Interact")) rest.Request(piece.Id);
                }
            }
            if (old)
            {
                if (KnowledgeCatalog.WreckingPower(body.Held) > 0) tip.Key("LMB", "Break it up");
                else tip.Note("An axe, maul, club or hammer would break it up");
            }
            else
            {
                if (Holding && piece.Damaged) { tip.Key("LMB", "Repair"); tip.Note("Each blow takes one " + Name(piece.def.Costs[0].item)); }
                if (Holding) tip.Key("X", "Hold to take apart");
            }
            tip.End();
        }

        /// <summary>A log or carcass on the shoulder goes onto the rack where the real size of it fits.</summary>
        void StoreCarried(BuildingPiece rack, FoodWorld foodWorld, string key, bool press)
        {
            var stack = inventory.CarryingLog ? new ItemStack { item = ItemId.Log, count = 1, timber = inventory.CarriedTimber }
                : new ItemStack { item = ItemId.Carcass, count = 1, food = inventory.Carcass };
            if (!StorageRack.Fits(rack, stack, out var why)) { tip.Note(why, true); return; }
            tip.Key(key, rack.def.IsLogHolder ? "Stack the log" : stack.item == ItemId.Log ? "Lay the log on the rack" : "Lay the carcass on the rack");
            if (!press) return;
            if (!inventory.ReleaseLog()) inventory.ReleaseCarcass();
            body.Held = ItemId.None;
            foodWorld.Submit(new FoodOp { kind = FoodOpKind.StoreRack, station = rack.Id, part = (int)stack.item, food = stack.food, timber = stack.timber, position = rack.transform.position }, transform.position);
            BuildingFx.Place(rack.transform.TransformPoint(rack.def.bay.Centre));
        }

        /// <summary>A built storage rack: lay the log or carcass on the shoulder on a shelf, or take one off.</summary>
        void TendShelf(BuildingPiece rack)
        {
            var foodWorld = FoodWorld.Instance;
            if (!foodWorld || !gameplayHud) { Hide(); return; }
            hands.interactClaimed = true;
            bool press = LocalPlayerInput.Pressed("Interact");
            string key = KeyName("Interact");
            var cam = input.view ? input.view.transform : Camera.main ? Camera.main.transform : null;
            var stored = cam && !hands.Hauling ? StorageRack.Aimed(rack, (input.view ? input.view.Aim : new Ray(cam.position, cam.forward))) : null;
            bool busy = hands.PickingUp || hands.Attacking || hands.IsEating || hands.IsTreating || hands.Aiming || hands.buildBusy;
            int count = StorageRack.All(rack).Count;
            tip.Begin(rack.def.displayName, stored != null ? $"{Items.Name(stored.Stack)} · {stored.size.x:F1} m" + (rack.def.IsLogHolder ? $" · {stored.size.y * 100:F0} cm across" : "") : count == 0 ? "Empty" : $"{count} stored");
            if (!health.Functional(BodyPart.LeftArm) && !health.Functional(BodyPart.RightArm))
                tip.Note("You need a working arm", true);
            else if ((inventory.CarryingLog || inventory.CarryingCarcass) && !busy)
                StoreCarried(rack, foodWorld, key, press);
            else if (hands.Hauling || busy)
                tip.Note("Free your hands to use the rack");
            else if (stored != null)
            {
                if (!health.Functional(BodyPart.LeftArm) || !health.Functional(BodyPart.RightArm)) tip.Note("It needs both arms", true);
                else if (stamina.Current <= .01f) tip.Note("Too exhausted to lift it", true);
                else if (!StorageRack.Free(rack, stored)) tip.Note("Other logs rest on it: take those first", true);
                else
                {
                    tip.Key(key, "Take the " + Items.Name(stored.Stack).ToLowerInvariant());
                    if (press) foodWorld.Submit(new FoodOp { kind = FoodOpKind.TakeRack, station = rack.Id, id = stored.id, position = rack.transform.position }, transform.position);
                }
            }
            else tip.Note("Carry a log here to store it");
            if (Holding && rack.Damaged && !rack.state.abandoned) { hands.mouseClaimed = true; tip.Key("LMB", "Repair"); if (Input.GetMouseButton(0)) Hammer(rack, -1); }
            if (Holding && !rack.state.abandoned) tip.Key("X", "Hold to take apart");
            tip.End();
        }

        void TendDrying(BuildingPiece rack)
        {
            var foodWorld = FoodWorld.Instance;
            if (!foodWorld || !gameplayHud) { Hide(); return; }
            hands.interactClaimed = true;
            int hook = DryingRack.HookAt(rack, aimPoint, (input.view ? input.view.transform : Camera.main.transform).forward);
            int selected = gameplayHud.SelectedSlot;
            var held = gameplayHud.HandsStowed ? default : inventory.slots[selected];
            var load = DryingRack.At(rack, hook);
            bool press = LocalPlayerInput.Pressed("Interact");
            string key = KeyName("Interact");
            var hint = load == null ? "Empty hook" : load.remaining > 0 ? $"{Items.Name(load.input)} · {Mathf.CeilToInt(load.remaining)} s left" : "Ready to collect";
            tip.Begin(rack.def.displayName, hint);
            if (!health.Functional(BodyPart.LeftArm) && !health.Functional(BodyPart.RightArm))
                tip.Note("You need a working arm", true);
            else if (hands.Hauling || hands.PickingUp || hands.Attacking || hands.IsEating || hands.IsTreating || hands.Aiming || hands.buildBusy)
                tip.Note("Free your hands to use the rack");
            else if (load != null && load.remaining <= 0)
            {
                var stack = load.Stack;
                if (!inventory.CanFit(new[] { stack })) tip.Note("Pack full", true);
                else
                {
                    tip.Key(key, "Collect " + Name(stack.item));
                    if (press) foodWorld.Submit(new FoodOp { kind = FoodOpKind.CollectDrying, station = rack.Id, part = hook, id = load.id }, transform.position);
                }
            }
            else if (load == null)
            {
                if (DryingRack.RecipeFor(held) == null) tip.Note("Hold a fresh meat cut or pelt to hang it");
                else if (inventory.Reserved(selected)) tip.Note("That item is reserved for crafting", true);
                else
                {
                    tip.Key(key, "Hang " + Name(held.item));
                    if (press)
                    {
                        var hung = inventory.Pull(selected, 1);
                        if (!hung.Empty)
                        {
                            foodWorld.Submit(new FoodOp { kind = FoodOpKind.HangDrying, station = rack.Id, part = hook, id = (uint)hung.item, food = hung.food }, transform.position);
                            BuildingFx.Place(rack.transform.TransformPoint(DryingRack.Anchor(hook)));
                        }
                    }
                }
            }
            if (Holding && rack.Damaged) { hands.mouseClaimed = true; tip.Key("LMB", "Repair"); if (Input.GetMouseButton(0)) Hammer(rack, -1); }
            if (Holding) tip.Key("X", "Hold to take apart");
            tip.End();
        }

        /// <summary>A built campfire: Interact adds the wood or thatch in hand, lights a laid fire, puts a burning one out, or clears cold ash.</summary>
        void Tend(BuildingWorld world, BuildingPiece piece)
        {
            var r = piece.state; var held = body.Held; bool fuel = held == ItemId.Wood || held == ItemId.Thatch;
            float f = CampfireFuel.Fuel(r); bool press = LocalPlayerInput.Pressed("Interact"); string key = KeyName("Interact");
            string load = r.wood > 0 || r.thatch > 0 ? $" · wood {Mathf.CeilToInt(r.wood - 1e-3f)}/{CampfireFuel.Slots}, thatch {Mathf.CeilToInt(r.thatch - 1e-3f)}/{CampfireFuel.Slots}" : "";
            tip.Begin(piece.def.displayName, dismantle > 0 ? $"Taking apart {dismantle / DismantleTime:P0}" : CampfireFuel.Describe(r) + load);
            if (fuel)
            {
                if (CampfireFuel.Room(r, held) <= 0) tip.Note("No room for more " + Name(held), true);
                else
                {
                    tip.Key(key, "Add the " + Name(held));
                    if (press && inventory.Remove(held, 1) == 1) { world.Submit(new BuildOp { kind = BuildOpKind.Fuel, piece = piece.Id, item = held, count = 1 }, transform.position); BuildingFx.Place(aimPoint); }
                }
            }
            else if (held == ItemId.Torch && r.lit)
            {
                tip.Key(key, "Light the torch");
                if (press && hands.LightTorch(piece)) BuildingFx.Place(aimPoint);
            }
            else if (r.lit)
            {
                tip.Key("Shift + " + key, "Extinguish");
                if (press && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)))
                    world.Submit(new BuildOp { kind = BuildOpKind.Extinguish, piece = piece.Id }, transform.position);
            }
            else if (f > 0) { tip.Key(key, "Light it"); if (press) world.Submit(new BuildOp { kind = BuildOpKind.Light, piece = piece.Id }, transform.position); }
            else if (r.ash > .01f) { tip.Key(key, "Clear out the ash"); if (press) world.Submit(new BuildOp { kind = BuildOpKind.Clean, piece = piece.Id }, transform.position); }
            else tip.Note("Hold wood or thatch to lay a fire");
            if (Holding) tip.Key("X", "Hold to take apart");
            tip.End();
        }

        void Hide() { tip?.Hide(); HidePreview(); }

        // ------------------------------------------------------------------ preview
        /// <summary>The structure where it would go, each component in its own texture: amber where it may stand, red where it may not.</summary>
        void ShowPreview(BuildingDefinition def, Placement plan)
        {
            if (previewDef != def)
            {
                if (preview) { foreach (var f in preview.GetComponentsInChildren<MeshFilter>()) Destroy(f.sharedMesh); Destroy(preview); }
                previewDef = def; previewValid = -1;
                preview = new GameObject("Building preview");
                var comps = def.Components; previewRenderers = new Renderer[comps.Length]; previewItems = new ItemId[comps.Length];
                for (int i = 0; i < comps.Length; i++)
                {
                    var part = new GameObject("Component " + i, typeof(MeshFilter), typeof(MeshRenderer)); part.transform.SetParent(preview.transform, false);
                    part.GetComponent<MeshFilter>().sharedMesh = def.ComponentMesh(i);
                    previewRenderers[i] = part.GetComponent<MeshRenderer>(); previewRenderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; previewItems[i] = comps[i].item;
                }
            }
            preview.SetActive(true);
            preview.transform.SetPositionAndRotation(plan.position, plan.rotation);
            for (int i = 0; i < previewRenderers.Length; i++) previewRenderers[i].enabled = !plan.SharesPost(i);
            int valid = plan.valid ? 1 : 0;
            if (valid != previewValid)
            {
                previewValid = valid;
                for (int i = 0; i < previewRenderers.Length; i++) previewRenderers[i].sharedMaterial = plan.valid ? BuildingLook.Valid(previewItems[i], previewDef.ModelTexture) : BuildingLook.Invalid(previewItems[i], previewDef.ModelTexture);
            }
        }

        void HidePreview() { if (preview) preview.SetActive(false); }

        void OnDisable() { if (hands) { hands.mouseClaimed = false; hands.buildBusy = false; } Hide(); if (menu && menu.Open) { menu.Close(); if (input) input.UiOpen = false; } }
    }

    /// <summary>Hammer knocks and a puff of chips. The knock is synthesised: there is no recorded one yet.</summary>
    public static class BuildingFx
    {
        static AudioClip knock, thud; static ParticleSystem chips;

        public static void Hit(Vector3 at) { Play(knock ??= Synth("Hammer knock", 210, .16f, 34), at, .8f); Burst(at, 7); }
        public static void Place(Vector3 at) => Play(thud ??= Synth("Building thud", 95, .22f, 22), at, .55f);

        /// <summary>A blow into soil: a dull thud and a spray of earth.</summary>
        public static void Earth(Vector3 at) { Place(at); Burst(at, 14, new Color(.30f, .22f, .14f), new Color(.52f, .40f, .26f), 1.4f); }

        static AudioClip clack, crumble;
        /// <summary>A blow on a boulder, or the heavier sound and spray of it coming apart.</summary>
        public static void Stone(Vector3 at, bool broke)
        {
            Play(clack ??= Synth("Stone clack", 640, .14f, 38, .9f, 55), at, .85f);
            if (broke) Play(crumble ??= Synth("Stone crumble", 62, .9f, 5, 1, 6), at, 1);
            Burst(at, broke ? 60 : 16, new Color(.42f, .39f, .35f), new Color(.80f, .76f, .68f), broke ? 2.2f : 1.3f);
        }

        static void Play(AudioClip clip, Vector3 at, float volume)
        {
            var go = new GameObject("Building sound"); go.transform.position = at;
            var src = go.AddComponent<AudioSource>(); src.clip = clip; src.spatialBlend = 1; src.minDistance = 2; src.maxDistance = 30; src.pitch = Random.Range(.9f, 1.1f);
            src.volume = volume * ChannelVolume.Get(AudioChannel.Effects); src.Play();
            Object.Destroy(go, clip.length + .1f);
        }

        static AudioClip Synth(string name, float pitch, float seconds, float decay, float grit = .35f, float gritDecay = 90)
        {
            const int rate = 22050; int n = (int)(rate * seconds); var data = new float[n]; var rng = new System.Random(3);
            for (int i = 0; i < n; i++) { float t = i / (float)rate; data[i] = (Mathf.Sin(2 * Mathf.PI * pitch * t) * .7f + ((float)rng.NextDouble() * 2 - 1) * grit * Mathf.Exp(-t * gritDecay)) * Mathf.Exp(-t * decay); }
            var clip = AudioClip.Create(name, n, 1, rate, false); clip.SetData(data, 0); return clip;
        }

        static void Burst(Vector3 at, int count) => Burst(at, count, new Color(.55f, .42f, .28f), new Color(.80f, .70f, .50f), 1);

        static void Burst(Vector3 at, int count, Color dark, Color pale, float size)
        {
            if (!chips)
            {
                var go = new GameObject("Building chips"); chips = go.AddComponent<ParticleSystem>();
                chips.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = chips.main; main.playOnAwake = false; main.loop = false; main.startLifetime = .55f; main.startSpeed = new ParticleSystem.MinMaxCurve(.8f, 2.2f);
                main.startSize = new ParticleSystem.MinMaxCurve(.03f, .07f); main.gravityModifier = 1.2f; main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 200;
                var emission = chips.emission; emission.enabled = false;
                var shape = chips.shape; shape.shapeType = ParticleSystemShapeType.Hemisphere; shape.radius = .08f;
                var env = Object.FindObjectOfType<CampsiteEnvironment>();
                var renderer = go.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial = new Material(env && env.unlitShader ? env.unlitShader : Shader.Find("Primal/PS1 Unlit")) { name = "Chips", color = Color.white };
            }
            chips.transform.position = at; chips.transform.rotation = Quaternion.LookRotation(Vector3.up);
            var look = chips.main; // one shared emitter: wood and stone set their own colour and grain each time
            look.startColor = new ParticleSystem.MinMaxGradient(dark, pale);
            look.startSize = new ParticleSystem.MinMaxCurve(.03f * size, .07f * size);
            chips.Emit(count);
        }
    }
}

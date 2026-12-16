using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// The local player's work with carcasses and meat: picking up, hauling, hanging, skinning, butchering, putting food on
    /// the table or the spit, turning it and taking it off. It shows what can be done, never how cooked anything is.
    /// </summary>
    // before PlayerBuilder, which asks whether the hands are already spoken for
    [DefaultExecutionOrder(-60)]
    public sealed class PlayerButcher : MonoBehaviour
    {
        public const float InteractReach = 3.2f, TapTime = .25f;
        public static PlayerButcher Local { get; private set; }
        Inventory inventory; PlayerInteraction hands; LocalPlayerInput input; AnatomicalHealth health; PlayerStamina stamina; CharacterPresentation body; GameplayHud hud;
        BuildingTooltip tip;
        /// <summary>The food being looked at claims Interact and / or the left mouse this frame.</summary>
        public bool ClaimsInteract { get; private set; }
        public bool ClaimsMouse { get; private set; }
        public FoodRecord Target { get; private set; }
        public int TargetPart { get; private set; } = -1;
        public string Prompt { get; private set; }
        FoodBody lit; float work, sent, nextSwing, nextHold; uint turning; uint working; int workingPart = -1;

        public static bool CanSkin(ItemId item) => Items.IsKnife(item) || item == ItemId.HandAxe;
        public static bool Sharp(ItemId item) => Items.IsKnife(item) || item == ItemId.HandAxe || item == ItemId.StoneAxe || item == ItemId.Spear;

        public void Bind(GameplayHud owner, PlayerInteraction interaction, LocalPlayerInput playerInput)
        {
            Local = this; hud = owner; hands = interaction; input = playerInput;
            inventory = GetComponent<Inventory>(); health = GetComponent<AnatomicalHealth>(); stamina = GetComponent<PlayerStamina>();
            tip = new BuildingTooltip(owner.transform);
            if (FoodWorld.Instance) FoodWorld.Instance.Given += Receive;
        }
        void OnDestroy() { if (Local == this) Local = null; if (FoodWorld.Instance) FoodWorld.Instance.Given -= Receive; }
        void OnDisable() { ClaimsInteract = ClaimsMouse = false; tip?.Hide(); Unlight(); ReleaseSpit(); }

        /// <summary>What the hands hold that could go onto a station: the carcass on the shoulder, or the selected food.</summary>
        public FoodData Holding
        {
            get
            {
                if (inventory.CarryingCarcass) return inventory.Carcass;
                int slot = hud ? hud.SelectedSlot : 0;
                if (!hud || hud.HandsStowed || inventory.CarryingLog) return null;
                var s = inventory.slots[slot];
                return !s.Empty && (s.item == ItemId.SeveredLimb || s.item == ItemId.Carcass || s.item == ItemId.RawMeat) && FoodData.Has(s.food) ? s.food : null;
            }
        }

        // ------------------------------------------------------------------ receiving
        /// <summary>Takes what the world hands over: a big carcass onto the shoulder, the rest into the pack, else the ground.</summary>
        public void Receive(ItemStack stack)
        {
            if (stack.item == ItemId.Log)   // taken off a storage rack, or handed back by one
            {
                if (!inventory.Hauling && BothArms && !health.IsIncapacitated && stamina.Current > .01f) { inventory.CarryLog(stack.timber); if (hud) hud.EmptyHands(false); }
                else hands.field?.DropLog(transform.position + transform.forward, stack.timber);
                return;
            }
            if (stack.item == ItemId.Carcass && stack.food.Config.hauled)
            {
                if (!inventory.Hauling && BothArms && !health.IsIncapacitated) { inventory.CarryCarcass(stack.food); if (hud) hud.EmptyHands(false); }
                else DropFood(stack.food);
                return;
            }
            if (FoodData.Has(stack.food))
            {
                if (!inventory.Add(stack))
                {
                    if (stack.item == ItemId.DriedMeat || stack.item == ItemId.Pelt)
                        hands.field?.DropStack(stack, transform.position + transform.forward + Vector3.up * .5f, 0);
                    else DropFood(stack.food);
                    tip.Say("No room: it fell to the ground");
                }
                return;
            }
            var spill = stack; spill.count = inventory.Add(stack.item, stack.count, stack.tint);
            if (spill.count > 0 && hands.field) hands.field.DropStack(spill, transform.position + transform.forward, 0);
        }

        bool BothArms => health.Functional(BodyPart.LeftArm) && health.Functional(BodyPart.RightArm);

        public void DropFood(FoodData food)
        {
            var at = transform.position + transform.forward * (food.Whole && food.Config.hauled ? 1 : .6f) + Vector3.up * (food.Whole ? .7f : .5f);
            FoodWorld.Instance.Submit(new FoodOp { kind = FoodOpKind.Place, food = food, position = at, rotation = transform.rotation * Quaternion.Euler(0, 90, 0) }, transform.position);
        }

        /// <summary>Puts down the carcass on the shoulder.</summary>
        public bool DropCarcass()
        {
            if (!inventory.CarryingCarcass || !FoodWorld.Instance) return false;
            var food = inventory.Carcass; inventory.ReleaseCarcass(); DropFood(food);
            if (body) body.Held = ItemId.None;
            return true;
        }

        bool CanTake(FoodData food, out string refusal)
        {
            refusal = null;
            if (food.Whole && food.Config.hauled)
            {
                if (!BothArms) refusal = "It needs both arms";
                else if (!hands.EmptyHanded) refusal = "Empty your hands to lift it";
            }
            else if (!inventory.CanHold(food)) refusal = "Pack full";
            return refusal == null;
        }

        // ------------------------------------------------------------------ frame
        void Update()
        {
            if (!body) body = GetComponentInChildren<CharacterPresentation>();
            var world = FoodWorld.Instance;
            ClaimsInteract = ClaimsMouse = false; Target = null; TargetPart = -1;
            if (inventory.CarryingCarcass && (!BothArms || health.IsIncapacitated)) DropCarcass();
            var builder = GetComponent<PlayerBuilder>();
            // arms round a companion, in someone's arms, or about to lift one
            if (TryGetComponent(out PlayerCarry carry) && (carry.Carrying || carry.CarriedBy || carry.Candidate)) { ReleaseSpit(); Stop(); tip.Hide(); return; }
            if (!world || !body || !input.Active || health.IsIncapacitated || builder && builder.Holding || hands.PickingUp || hands.IsTreating || hands.IsEating) { ReleaseSpit(); Stop(); tip.Hide(); return; }

            ContinueSpit();
            if (body.Held == ItemId.Shears && hands.animals && ShearTarget(hands.animals) is Animal fleeced) { Stop(); Shear(world, fleeced); return; }
            shearing = -1;
            Aim(world, out var record, out var part, out var station, out var shaft);
            Target = record; TargetPart = part;
            var held = Holding;
            if (record != null && (held == null || !station || !station.def.IsSpit)) { Work(world, record, part); return; }
            Stop();
            if (shaft && held == null)
            {
                ClaimsInteract = true;
                tip.Begin(station.def.displayName, "");
                tip.Key(Key, "Tap to turn 90° or hold to rotate");
                tip.End();
                if (turning == 0 && LocalPlayerInput.Pressed("Interact"))
                {
                    turning = station.Id;
                    nextHold = Time.unscaledTime + TapTime;
                    SubmitSpit(BuildOpKind.SpitPress);
                }
                return;
            }
            if (station && held != null)
            {
                bool fits = world.CanPlace(station, held, out var refusal);
                var kind = FoodWorld.StationOf(station);
                tip.Begin(station.def.displayName, held.Name);
                if (!fits) tip.Note(refusal, true);
                else
                {
                    ClaimsInteract = true;
                    tip.Key(Key, kind == Station.Frame ? "Hang it up" : kind == Station.Table ? "Lay it on the table" : "Put it over the fire");
                    if (LocalPlayerInput.Pressed("Interact")) PlaceHeld(world, held, station);
                }
                tip.End(); return;
            }
            tip.Hide();
        }

        static string Key { get { var key = KeyCode.E; foreach (var b in GameSettings.Data.bindings) if (b.action == "Interact") key = b.key; return SettingsPage.KeyName(key); } }

        void PlaceHeld(FoodWorld world, FoodData held, BuildingPiece station)
        {
            if (inventory.CarryingCarcass) { inventory.ReleaseCarcass(); body.Held = ItemId.None; }
            else if (!inventory.Take(hud.SelectedSlot)) return;
            world.Submit(new FoodOp { kind = FoodOpKind.Place, food = held, station = station.Id, position = station.transform.position }, transform.position);
            BuildingFx.Place(station.transform.position + Vector3.up);
        }

        /// <summary>The food the view rests on (and which part), else the station. Small things on the ground need only be looked at.</summary>
        void Aim(FoodWorld world, out FoodRecord record, out int part, out BuildingPiece station, out bool shaft)
        {
            record = null; part = -1; station = null; shaft = false;
            var cam = input.view ? input.view.transform : Camera.main ? Camera.main.transform : null;
            if (!cam) return;
            var ray = input.view ? input.view.Aim : new Ray(cam.position, cam.forward);
            float best = float.MaxValue, foodAt = float.MaxValue, shaftAt = float.MaxValue;
            float range = Vector3.Distance(ray.origin, transform.position) + InteractReach + 1;
            foreach (var h in Physics.RaycastAll(ray, range, ~0, QueryTriggerInteraction.Collide))
            {
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (Vector3.Distance(h.point, transform.position + Vector3.up) > InteractReach) continue;
                var food = h.collider.GetComponentInParent<FoodBody>();
                if (food)
                {
                    int met = food.PartAt(ray, out float at);
                    if (met >= 0 && at < foodAt && world.records.TryGetValue(food.record, out var r)) { foodAt = at; record = r; part = met; }
                    continue;
                }
                var piece = h.collider.GetComponentInParent<BuildingPiece>();
                if (piece && piece.Complete && piece.def.IsSpit && piece.ComponentOf(h.collider) == piece.def.SpitComponent && h.distance < shaftAt)
                {
                    shaftAt = h.distance;
                    station = piece;
                }
                else if (!h.collider.isTrigger && (!piece || !piece.def.IsSpit)) best = Mathf.Min(best, h.distance);
            }
            if (record != null && foodAt > best + .3f) record = null;
            shaft = station && shaftAt <= best && shaftAt <= foodAt;
            if (shaft) { record = null; return; }
            station = null;
            if (record == null)
            {
                float nearest = Mathf.Min(best, range);
                foreach (var r in world.records.Values)
                {
                    var target = world.Body(r.id);
                    if (!target || !target.PickupAt(ray, out float at) || at >= nearest
                        || Vector3.Distance(ray.GetPoint(at), transform.position + Vector3.up) > InteractReach) continue;
                    nearest = at;
                    record = r;
                    part = 0;
                }
            }
            if (record != null)
            {
                var buildings = BuildingWorld.Instance;
                if (buildings && buildings.pieces.TryGetValue(record.station, out var spit) && spit.def.IsSpit) station = spit;
                return;
            }
            if (BuildingWorld.Instance) station = BuildingWorld.Instance.AimAt(ray, transform, InteractReach, out _);
            if (FoodWorld.StationOf(station) == Station.None) station = null;
            if (station && world.At(station.Id, 0) is FoodRecord hanging && hanging.food.Whole && FoodWorld.StationOf(station) == Station.Frame) { record = hanging; return; }
            // bodies on the ground: the nearest to the middle of the view within reach
            float closest = 1;
            foreach (var r in world.records.Values)
            {
                if (r.station != 0) continue;
                var at = world.Where(r); float size = r.food.Whole && r.food.Config.hauled ? .8f : .45f;
                if (Vector3.Distance(at, transform.position + Vector3.up * .5f) > InteractReach - .6f + size * .5f) continue;
                float along = Vector3.Dot(at - ray.origin, ray.direction);
                float off = along > 0 ? Vector3.Distance(ray.GetPoint(along), at) / size : 1;
                if (off < closest) { closest = off; record = r; }
            }
        }

        void Work(FoodWorld world, FoodRecord r, int part)
        {
            var station = world.StationOf(r); var food = r.food; var held = body.Held;
            if (station == Station.None)
            {
                // a carcass on the ground is labelled in the world like every other pickup
                bool can = CanTake(food, out var lift);
                var marks = hud ? hud.GetComponent<WorldMarkers>() : null;
                if (marks) marks.Hint(world.Where(r), "Pick up " + food.Name, can ? $"{food.TotalMeat:0.0} kg" : lift, can);
                if (can && LocalPlayerInput.Pressed("Interact")) world.Submit(new FoodOp { kind = FoodOpKind.Take, id = r.id }, transform.position);
                tip.Hide(); return;
            }
            tip.Begin(food.Name, $"{food.TotalMeat:0.0} kg");
            if (station == Station.Fire)
            {
                ClaimsInteract = true; ClaimsMouse = true;
                if (CanTake(r.food, out var takeRefusal))
                {
                    tip.Key("LMB", "Take off");
                    if (Input.GetMouseButtonDown(0)) world.Submit(new FoodOp { kind = FoodOpKind.Take, id = r.id }, transform.position);
                }
                else tip.Note(takeRefusal);
                tip.End(); Unlight(); return;
            }

            bool working_ = false; string note = null;   // the first reason wins: one line of it fits
            if (station == Station.Frame && !food.skinned)
            {
                bool pluck = food.Config.Pluckable && !food.plucked;
                if (!pluck && !CanSkin(held)) note = "Use a knife or hand axe";
                else
                {
                    ClaimsMouse = true; tip.Key("LMB", pluck ? "Hold to pluck" : "Hold to skin");
                    if (Input.GetMouseButton(0)) { working_ = true; Skin(world, r); }
                }
            }
            else if (station == Station.Table)
            {
                var view = world.Body(r.id);
                if (!Sharp(held)) note = "A knife or axe will cut it";
                else if (food.Whole && !food.skinned) note = food.Config.Pluckable && !food.plucked ? "Pluck it on the frame first" : "Skin it on the frame first";
                else if (food.Quick)
                {
                    var next = food.NextPiece();
                    if (next != null)
                    {
                        int mask = 0; foreach (var n in next.parts) mask |= 1 << food.Config.Part(n);
                        Light(view, mask); ClaimsMouse = true; tip.Key("LMB", "Hold to butcher");
                        if (Input.GetMouseButton(0)) { working_ = true; Cut(world, r, -1, FoodOpKind.Cut, food.Config.cutSeconds); }
                    }
                }
                else if (food.Whole && part >= 0)
                {
                    var p = food.Config.parts[part];
                    if (food.Holds(part)) note = "Cut away what hangs from the " + p.label.ToLowerInvariant() + " first";
                    else
                    {
                        Light(view, 1 << part); ClaimsMouse = true; tip.Key("LMB", "Hold to cut off the " + p.label.ToLowerInvariant());
                        if (Input.GetMouseButton(0)) { working_ = true; Cut(world, r, part, FoodOpKind.Cut, food.Config.cutSeconds); }
                    }
                }
                else if (!food.Whole && food.CanSplit)
                {
                    Light(view, 1); ClaimsMouse = true; tip.Key("LMB", "Hold to cut in half");
                    if (Input.GetMouseButton(0)) { working_ = true; Cut(world, r, 0, FoodOpKind.Split, 1); }
                }
                if (!ClaimsMouse) Unlight();
            }
            else Unlight();
            if (!working_) { work = 0; working = 0; }

            if (CanTake(food, out var refusal))
            {
                ClaimsInteract = true;
                tip.Key(Key, station == Station.Frame ? "Take down" : "Pick up");
                if (LocalPlayerInput.Pressed("Interact"))
                {

                    world.Submit(new FoodOp { kind = FoodOpKind.Take, id = r.id }, transform.position);
                }
            }
            else note ??= refusal;
            if (note != null) tip.Note(note);
            tip.End();
        }

        // ------------------------------------------------------------------ shearing
        int shearing = -1; float shorn;

        /// <summary>The fleeced living animal in front of the player, within reach of the shears.</summary>
        Animal ShearTarget(AnimalField field)
        {
            var cam = input.view ? input.view.transform : Camera.main ? Camera.main.transform : null;
            var ahead = cam ? cam.forward : transform.forward; ahead.y = 0; ahead.Normalize();
            Animal best = null; float closest = AnimalField.ShearReach;
            foreach (var a in field.animals)
            {
                if (!a || a.dead || !a.species.wool.Grows) continue;
                var to = a.transform.position - transform.position; float rise = to.y; to.y = 0; float d = to.magnitude;
                if (d < closest && Mathf.Abs(rise) < 1 && (d < .6f || Vector3.Dot(to / d, ahead) > .55f)) { closest = d; best = a; }
            }
            return best;
        }

        void Shear(FoodWorld world, Animal a)
        {
            ClaimsMouse = true;
            var why = AnimalField.Unshearable(a);
            tip.Begin(a.species.displayName, $"Fleece {Mathf.Clamp01(a.wool) * 100:0}% grown");
            if (why != null) { tip.Note(why, true); tip.End(); shearing = -1; return; }
            tip.Key("LMB", "Hold to shear");
            if (shearing == a.id && shorn > 0) tip.Note($"{shorn * 100:0}% shorn");
            tip.End();
            if (!Input.GetMouseButton(0)) { sent = 0; return; }
            if (shearing != a.id) { shearing = a.id; shorn = 0; sent = 0; }
            if (!Stroke(a.transform.position + Vector3.up * .6f)) return;
            float step = health.creative ? 1 : Time.deltaTime * Mathf.Max(.3f, health.PhysicalEffectiveness) / a.species.wool.shearSeconds;
            sent += step; shorn += step;
            if (sent < .06f && shorn < 1) return;
            world.Submit(new FoodOp { kind = FoodOpKind.Shear, id = (uint)a.id, amount = sent }, transform.position);
            sent = 0;
            if (shorn < 1) return;
            shearing = -1; shorn = 0;
            WearShears();
        }

        /// <summary>One shearing's wear on the shears in hand; they break when worn out.</summary>
        void WearShears()
        {
            if (!hud || health.creative) return;
            ref var s = ref inventory.slots[hud.SelectedSlot];
            if (s.item != ItemId.Shears) return;
            if (++s.craftWear >= Items.CraftDurability(ItemId.Shears)) { s = default; tip.Say("Your shears broke"); }
            inventory.Touch();
        }

        // Knife work: a stroke every so often while the button is held.
        bool Stroke() => Stroke(FoodWorld.Instance.Where(Target));
        bool Stroke(Vector3 at)
        {
            Face(at);
            if (Time.time < nextSwing) return true;
            var arm = body.LeadHand == 0 ? BodyPart.LeftArm : BodyPart.RightArm;
            if (!health.Functional(arm) || !stamina.TryPhysicalAction(arm, 1.5f)) return false;
            nextSwing = Time.time + .75f / Mathf.Max(.3f, health.ArmEffectiveness(arm));
            body.Punch(body.LeadHand); BuildingFx.Place(at);
            return true;
        }

        void Face(Vector3 at)
        {
            var to = at - transform.position; to.y = 0;
            if (to.sqrMagnitude > .01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 420 * Time.deltaTime);

        }

        void Skin(FoodWorld world, FoodRecord r)
        {
            if (working != r.id) { working = r.id; sent = 0; }
            if (!Stroke()) return;
            var c = r.food.Config; bool pluck = c.Pluckable && !r.food.plucked;
            float edge = pluck ? 1 : Anatomy.WorkingEdge(inventory, inventory.HeldSlot); // plucking is by hand; a dull blade skins slower
            sent += Time.deltaTime * Mathf.Max(.3f, health.PhysicalEffectiveness) * edge / (pluck ? c.pluckSeconds : c.skinSeconds);
            if (health.creative) sent = 1;
            if (sent < .06f && (pluck ? r.food.pluck : r.food.skin) + sent < 1) return;
            world.Submit(new FoodOp { kind = FoodOpKind.Skin, id = r.id, amount = sent }, transform.position);
            sent = 0;
        }

        void Cut(FoodWorld world, FoodRecord r, int part, FoodOpKind kind, float seconds)
        {
            if (working != r.id || workingPart != part) { working = r.id; workingPart = part; work = 0; }
            if (!Stroke()) return;
            work += Time.deltaTime * Mathf.Max(.3f, health.PhysicalEffectiveness) * Anatomy.WorkingEdge(inventory, inventory.HeldSlot) / seconds;
            if (work < 1 && !health.creative) return;
            work = -.4f;   // a beat before the next cut
            world.Submit(new FoodOp { kind = kind, id = r.id, part = part }, transform.position);
        }

        void ContinueSpit()
        {
            if (turning == 0) return;
            var buildings = BuildingWorld.Instance;
            if (!LocalPlayerInput.Held("Interact") || !buildings || !buildings.pieces.TryGetValue(turning, out var spit)
                || Vector3.Distance(transform.position, spit.transform.position) > InteractReach + 1)
            {
                ReleaseSpit();
                return;
            }
            if (Time.unscaledTime < nextHold) return;
            nextHold = Time.unscaledTime + .25f;
            SubmitSpit(BuildOpKind.SpitHold);
        }

        void ReleaseSpit()
        {
            if (turning == 0) return;
            SubmitSpit(BuildOpKind.SpitRelease);
            turning = 0;
        }

        void SubmitSpit(BuildOpKind kind)
        {
            var buildings = BuildingWorld.Instance;
            if (buildings) buildings.Submit(new BuildOp { kind = kind, piece = turning }, transform.position);
        }

        void Light(FoodBody view, int mask) { if (lit && lit != view) lit.Highlight(0); lit = view; if (lit) lit.Highlight(mask); }
        void Unlight() { if (lit) lit.Highlight(0); lit = null; }
        void Stop() { work = 0; working = 0; Unlight(); }
    }
}

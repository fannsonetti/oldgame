using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Local player's hands: gather bushes and collect loose items with Interact (E), and strike boulders with an axe.
    /// Left mouse always punches and never gathers; a punch that reaches a tree damages it until it falls. With a bow or slingshot: hold right mouse to
    /// aim, hold left to draw, let go to loose. Interact picks up a stuck arrow.
    /// </summary>
    [RequireComponent(typeof(Inventory))]
    public sealed class PlayerInteraction : MonoBehaviour, IOriginShift
    {
        /// <summary>The origin moved (see <see cref="IOriginShift"/>): positions kept from earlier frames move with the world.</summary>
        public void OriginMoved(Vector3 by) { pickupPoint += by; stoneAt += by; wreckAt += by; choppedAt += by; timberPoint += by; }

        public ResourceField field;
        public float reach = 1.1f, staminaCost = 4, punchStaminaCost = 6, punchInterval = .6f, impactDelay;
        public ResourceField.Source Target { get; private set; }
        public float Progress { get; private set; }
        public bool Blocked { get; private set; }
        Inventory inventory; AnatomicalHealth health; PlayerStamina stamina; LocalPlayerInput input; CharacterPresentation body; PlayerMotor motor;
        float nextPunch, swingAt = -1, impactAt = -1;ResourceField.Source punched; int punchArm; bool chopping;
        Quaternion facing; float turnUntil;
        ResourceField.Source harvestTarget;
        bool harvestWithMouse, harvestEnded, pickingBerries;
        float attackUntil; bool landedBlow;
        BodyPart strikingArm; bool bareFist, hurtFist;
        ArrowShot pickingArrow; ResourceField.Source picking;
        bool pickupActive, pickupRequested; float pickupStarted, pickupReturnAt = -1;
        Vector3 pickupPoint; ItemStack[] pickupReward;
        float EffectiveReach => reach * (motor ? Mathf.Pow(motor.BodySize, .65f) : 1);
        public const float PickupReachTime = .22f, PickupReturnTime = .25f;
        public bool PickingUp => pickupActive;
        /// <summary>Turning into a swing, or swinging: walking no longer turns the character.</summary>
        public bool Attacking => buildBusy || PickingUp || harvestTarget != null || swingAt >= 0 || Time.time < attackUntil;
        /// <summary>Set each frame by the hammer: it is using the left mouse / Interact on a structure, or mid-blow.</summary>
        [System.NonSerialized] public bool mouseClaimed, interactClaimed, buildBusy;
        public AnimalField animals;
        /// <summary>Set in a shared world: hits on bodies go through the host.</summary>
        public System.Action<BodyPartHitbox, float, ItemId, Vector3, bool, Vector3, float, bool> Hit; // hurtbox, damage, weapon, point, piercing, impulse, depth (m), thrown
        public System.Action<uint, Vector3, Vector3, float, float> Shot;
        /// <summary>Set in a shared world: an item was thrown (id, origin, direction, speed, item) and the others fly a copy.</summary>
        public System.Action<uint, Vector3, Vector3, float, ItemId> Threw;
        public System.Action<uint> ExtractedArrow;
        /// <summary>A stuck arrow close enough to pick up.</summary>
        public ArrowShot Arrow { get; private set; }
        /// <summary>The collectable, or stuck arrow, within reach that the player is looking straight at.</summary>
        public ResourceField.Source Looked { get; private set; }
        public ArrowShot LookedArrow { get; private set; }
        /// <summary>This player's blow did damage at a point in the world: the point, and how much it dealt.</summary>
        public System.Action<Vector3, float> Landed;
        /// <summary>Shows damage this player's blow was found to have done, here or on another machine.</summary>
        public void Mark(Vector3 point, float damage)
        {
            Landed?.Invoke(point, damage);
            // a thrown stone's damage is found out a moment later in a shared world: one event per throw that hurt
            if (damage > 0 && Time.time - stoneTime < 2 && (point - stoneAt).sqrMagnitude < 16) { stoneTime = -10; Throwables.RaiseThrownStoneHurt(this, damage); }
        }
        Vector3 stoneAt; float stoneTime = -10;
        /// <summary>A thrown item is about to land a blow at <paramref name="point"/>.</summary>
        public void ThrownBlow(ItemId item, Vector3 point) { if (item == ItemId.Stone) { stoneAt = point; stoneTime = Time.time; } }
        /// <summary>Why the item cannot be collected right now, or null if it can.</summary>
        public bool CarryingLog => inventory && inventory.CarryingLog;
        bool Carried => TryGetComponent(out PlayerMotor self) && self.Carried;
        /// <summary>Arms full of a log or a carcass.</summary>
        public bool Hauling => inventory && inventory.Hauling;
        public bool HoldingMeasure => body && body.Held == ItemId.MeasuringCord;
        TimberPiece measuredTimber;
        public string Measurement => HoldingMeasure && measuredTimber && measuredTimber == LookedTimber && measuredTimber.Settled ? measuredTimber.Data.Measurements : null;
        public bool TryMeasure(TimberPiece timber)
        {
            Bind();
            if (!HoldingMeasure || !HasArm || health.IsIncapacitated || PickingUp || IsTreating || buildBusy || !timber || timber.stump || !timber.Settled || timber != LookedTimber) return false;
            measuredTimber = timber;
            return true;
        }
        public bool EmptyHanded => !Hauling && (!body || body.Held == ItemId.None);
        public string Refusal(ItemId item) => Refusal(new ItemStack { item = item, count = 1 });
        internal string Refusal(ItemStack stack) => !HasArm ? "No working arm" : Hauling ? "Put down your load first" : !EmptyHanded ? "Empty your hands" : stack.item == ItemId.Log ? !BothArms ? "Logs need both hands" : stamina.Current <= .01f ? "Too exhausted to carry a log" : null : !inventory.CanFit(stack) ? "Pack full" : null;

        // ---------- bow ----------
        /// <summary>Degrees: the spread cone on raising the bow; seconds for it to close; seconds steady before the arms tire; seconds to a full draw; least draw that looses.</summary>
        public const float MaxBloom = 5, BloomCloseTime = 1.1f, SteadyTime = 1.8f, DrawTime = .85f, MinDraw = .2f;
        /// <summary>Right mouse is held with a bow in hand and both arms working.</summary>
        public bool Aiming { get; private set; }
        /// <summary>How far the string is drawn, 0..1: the arrow's speed and damage.</summary>
        public float Draw { get; private set; }
        /// <summary>Half-angle of the spread cone in degrees: wide until the string is drawn, closing to 0 while it is held drawn.</summary>
        public float Bloom { get; private set; } = MaxBloom;
        /// <summary>Degrees of sway in the view (and so the aim): a hard draw trembles, a long hold tires the arms.</summary>
        public float Wobble { get; private set; }
        float steady; bool drawing;
        /// <summary>A bow or a slingshot: aimed and drawn, never swung.</summary>
        public bool HoldingBow => body && Items.Ammo(body.Held) != ItemId.None;
        /// <summary>Shears only cut a fleece (PlayerButcher); they never punch.</summary>
        public bool HoldingShears => body && body.Held == ItemId.Shears;

        void AimBow()
        {
            float dt = Time.deltaTime;
            Aiming = HoldingBow && input.Active && !health.IsIncapacitated && !Carried && !IsTreating && health.Functional(BodyPart.LeftArm) && health.Functional(BodyPart.RightArm) && Input.GetMouseButton(1);
            if (!Aiming) { Draw = 0; drawing = false; Bloom = MaxBloom; steady = 0; Wobble = 0; if (body) body.BowDraw = -1; return; }
            bool pull = Input.GetMouseButton(0); var bow = WeaponMove.For(body.Held);
            if (pull && !drawing && Time.time >= nextPunch && inventory.Count(Items.Ammo(body.Held)) > 0 && stamina.TryPhysicalAction(BodyPart.RightArm, bow.stamina)) drawing = true;
            if (drawing && pull) Draw = Mathf.MoveTowards(Draw, 1, dt * WeaponSwing.Speed(health.ArmEffectiveness(BodyPart.RightArm)) / DrawTime);
            else if (drawing)
            {
                if (Draw >= MinDraw) { Shoot(Draw); nextPunch = Time.time + bow.interval; Bloom = MaxBloom; }
                drawing = false; Draw = 0;
            }
            // only a drawn string steadies the aim; let it down and the spread opens again
            Bloom = Mathf.MoveTowards(Bloom, drawing ? 0 : MaxBloom, dt * MaxBloom / BloomCloseTime * (drawing ? 1 : 3));
            steady = drawing && Bloom <= 0 ? steady + dt : 0;
            Wobble = Draw * .25f + Mathf.Min(3.5f, Mathf.Max(0, steady - SteadyTime) * (.4f + 1.4f * Draw));
            body.BowDraw = Draw;
        }

        // ---------- throwing ----------
        public const float ThrowTime = .9f, MinThrow = .15f, ThrowRange = 60;
        /// <summary>Right mouse is held with a throwable in hand: <see cref="Aiming"/> too, so the camera, crosshair and body aim as they do for a bow.</summary>
        public bool ThrowAiming { get; private set; }
        float throwCharge, throwHold, throwBloom = MaxBloom;
        BodyPart ThrowArm => body && body.LeadHand == 0 ? BodyPart.LeftArm : BodyPart.RightArm;
        bool HoldingThrowable => body && inventory.HeldSlot >= 0 && inventory.slots[inventory.HeldSlot].item == body.Held && Throwables.TryGet(body.Held, out _);

        /// <summary>Hold right mouse to aim and wind up; left-click to throw, or release right mouse to cancel.</summary>
        void AimThrow()
        {
            float dt = Time.deltaTime;
            bool ready = HoldingThrowable && input.Active && !health.IsIncapacitated && !Carried && !Hauling && !IsTreating && !IsEating && !PickingUp && !buildBusy && !mouseClaimed
                && swingAt < 0 && Time.time >= attackUntil && Time.time >= nextPunch && health.Functional(ThrowArm);
            bool held = Input.GetMouseButton(1);
            if (ready && held)
            {
                var arm = ThrowArm;
                throwCharge = Mathf.MoveTowards(throwCharge, 1, dt * WeaponSwing.Speed(health.ArmEffectiveness(arm)) / ThrowTime);
                throwHold = throwCharge >= 1 ? throwHold + dt : 0;
                ThrowAiming = Aiming = true; Draw = throwCharge;
                // steadier as the arm is brought back; a spent arm shakes and a long hold tires it
                Bloom = throwBloom = Mathf.Lerp(MaxBloom, 1, throwCharge) * Mathf.Lerp(1.6f, 1, stamina.Normalized);
                Wobble = throwCharge * .15f + Mathf.Min(2.5f, throwHold * .5f) + (1 - stamina.Normalized) * .6f;
                body.BowDraw = throwCharge;
                if (Input.GetMouseButtonDown(0)) Hurl(Mathf.Max(MinThrow, throwCharge));
                return;
            }
            ThrowAiming = false; throwCharge = throwHold = 0; // AimBow has already let the draw and the spread down
        }

        /// <summary>Where the middle of the screen is over, out to <paramref name="range"/>: what bows and throws converge on.</summary>
        Vector3 AimPoint(Vector3 origin, float range)
        {
            var view = input.view ? input.view.transform : null;
            if (!view) return origin + transform.forward * range;
            var aim = view.position + view.forward * range; float closest = range;
            foreach (var hit in Physics.RaycastAll(view.position, view.forward, range, 1 | 1 << 2, QueryTriggerInteraction.Collide))
            {
                var part = hit.collider.GetComponent<BodyPartHitbox>();
                if (hit.distance >= closest || hit.collider.transform.IsChildOf(transform) || (part ? part.owner == health : hit.collider.isTrigger)) continue;
                if (Vector3.Dot(hit.point - origin, view.forward) <= .5f) continue; // between the camera and the thrower
                closest = hit.distance; aim = hit.point;
            }
            return aim;
        }

        void Hurl(float charge)
        {
            int slot = inventory.HeldSlot; var item = body.Held; var arm = ThrowArm;
            if (!HoldingThrowable || !Throwables.TryGet(item, out var profile)) return;
            // strength: what is left in the body, and how much of the arm is left
            float strength = Mathf.Lerp(.45f, 1, stamina.Normalized) * health.ArmEffectiveness(arm) * (motor ? motor.Strength : 1);
            if (!stamina.TryPhysicalAction(arm, Mathf.Clamp(1.5f + 3 * Mathf.Sqrt(profile.mass), 2, 9), 1.5f)) strength *= .5f; // too tired to put anything behind it
            var stack = Creative ? inventory.slots[slot] : inventory.Pull(slot, 1); stack.count = 1;
            if (stack.Empty) return;
            var origin = transform.position + Vector3.up * 1.4f;
            float speed = Throwables.Speed(profile, strength, charge);
            var direction = Spread(Throwables.Loft(origin, AimPoint(origin, ThrowRange), speed), throwBloom);
            var thrown = ThrownItem.Launch(this, health, field, stack, origin, direction, speed, !Creative);
            if (!thrown) return;
            Threw?.Invoke(thrown.Id, origin, direction, speed, item);
            body.ThrowRelease();
            nextPunch = Time.time + .6f; attackUntil = Time.time + .4f; // the body turns into it, and no swing follows at once
            if (input.view) input.view.BowRelease(.3f);
        }

        /// <summary>A direction picked uniformly from the cone of half-angle <paramref name="degrees"/> around <paramref name="direction"/>.</summary>
        public static Vector3 Spread(Vector3 direction, float degrees)
        {
            var side = Vector3.Cross(direction, Vector3.up); if (side.sqrMagnitude < 1e-6f) side = Vector3.right;
            return Quaternion.AngleAxis(Random.Range(0f, 360f), direction) * Quaternion.AngleAxis(degrees * Mathf.Sqrt(Random.value), side.normalized) * direction;
        }

        void Awake() { inventory = GetComponent<Inventory>(); health = GetComponent<AnatomicalHealth>(); stamina = GetComponent<PlayerStamina>(); input = GetComponent<LocalPlayerInput>(); impactDelay = WeaponMove.Fist.ImpactTime; }
        void Bind() { if (!motor) motor = GetComponent<PlayerMotor>(); if (!body) body = GetComponentInChildren<CharacterPresentation>(); if (body) body.Struck = OnStruck; }

        public const float UnwrapTime = 1.2f;
        public const float ExtractTime = 2;
        BodyPart treated; float treatEnd = -1; int treatSlot; ItemId treatItem;
        bool unwrapping, extracting, unsplinting;
        public bool IsTreating => treatEnd >= 0;
        /// <summary>Applies the treatment in <paramref name="slot"/> when the animation ends.</summary>
        public bool Treat(int slot, BodyPart part)
        {
            if (Hauling || PickingUp || IsTreating || IsEating || !HasArm || slot < 0 || slot >= Inventory.Size || inventory.Reserved(slot)) return false;
            var stack = inventory.slots[slot];
            var treatment = MedicalCare.Of(stack.item);
            if (stack.Empty || !health.hasStateAuthority || treatment == null || MedicalCare.Refusal(health, part, stack.item) != null) return false;
            treated = part; treatSlot = slot; treatItem = stack.item; treatEnd = Time.time + treatment.seconds; swingAt = impactAt = -1; punched = null; Show((int)part);
            return true;
        }
        /// <summary>Removes a bandage, embedded missile, or splint before trying to wash the wound.</summary>
        public bool Unwrap(BodyPart part)
        {
            bool bandage = health.CanRemoveBandage(part);
            bool arrow = !bandage && health.CanExtract(part);
            bool splint = !bandage && !arrow && health.CanRemoveSplint(part);
            if (!bandage && !arrow && !splint) return Rinse(part);
            if (Hauling || PickingUp || IsTreating || IsEating || !HasArm) return false;
            treated = part; unwrapping = bandage; extracting = arrow; unsplinting = splint;
            treatEnd = Time.time + (arrow ? ExtractTime : UnwrapTime); swingAt = impactAt = -1; punched = null; Show((int)part);
            return true;
        }
        /// <summary>Washing a bare wound with handfuls of the water the survivor stands in.</summary>
        public const float RinseTime = 2.5f, RinseAmount = .5f;
        public bool CanRinse(BodyPart part) => health.CanWash(part) && PlayerSurvival.WaterAt(transform.position, out _, out _);
        bool Rinse(BodyPart part)
        {
            if (Hauling || PickingUp || IsTreating || IsEating || !HasArm || !CanRinse(part)) return false;
            treated = part; rinsing = true; skinSlot = -1; treatEnd = Time.time + RinseTime; swingAt = impactAt = -1; punched = null; Show((int)part);
            return true;
        }
        bool rinsing; int skinSlot = -1;

        /// <summary>Washes a waterskin holds when full.</summary>
        public const int SkinWashes = 4;
        /// <summary>How many washes or pourings of water an item holds; 0 for anything that carries none.</summary>
        public static int WaterCapacity(ItemId item) => item == ItemId.Waterskin ? SkinWashes : item == ItemId.WateringVessel ? 8 : 0;
        public bool CanPour(int slot, BodyPart part) => slot >= 0 && slot < Inventory.Size && inventory.slots[slot].item == ItemId.Waterskin && inventory.slots[slot].water > 0 && health.CanWash(part);
        /// <summary>Starts washing a bare wound with the water carried in the waterskin in <paramref name="slot"/>.</summary>
        public bool Pour(int slot, BodyPart part)
        {
            if (Hauling || PickingUp || IsTreating || IsEating || !HasArm || !CanPour(slot, part)) return false;
            treated = part; rinsing = true; skinSlot = slot; treatEnd = Time.time + RinseTime; swingAt = impactAt = -1; punched = null; Show((int)part);
            return true;
        }
        /// <summary>Fills the waterskin or watering vessel in <paramref name="slot"/> from the water the survivor stands in; it carries that water's cleanliness.</summary>
        public bool Fill(int slot)
        {
            ref var skin = ref inventory.slots[slot];
            int full = WaterCapacity(skin.item);
            if (full == 0 || IsTreating || health.IsIncapacitated || !HasArm || !PlayerSurvival.WaterAt(transform.position, out _, out float quality)) return false;
            int clean = Mathf.RoundToInt(quality * 100);
            if (skin.water >= full && skin.purity == clean) return false;
            skin.water = full; skin.purity = clean; inventory.Touch();
            return true;
        }
        /// <summary>Holds the torch in hand to a burning campfire.</summary>
        public bool LightTorch(BuildingPiece fire) => fire && fire.def.fuelled && fire.Complete && fire.state.lit && HasArm && !IsTreating && !IsEating && inventory.SetTorch(inventory.HeldSlot, true);
        /// <summary>A lit torch burns in the hand or at the belt (hotbar): packed away or under water it goes out.</summary>
        void DouseTorches()
        {
            var at = transform.position; bool under = Mathf.Max(WaterMap.Depth(at), MapPanel.SeaLevel - at.y) > 1.2f;
            for (int i = under ? 0 : Inventory.HotbarSize; i < Inventory.Carry; i++) if (inventory.slots[i].item == ItemId.LitTorch) inventory.SetTorch(i, false);
        }
        bool BothArms => health.Functional(BodyPart.LeftArm) && health.Functional(BodyPart.RightArm);
        bool HasArm => health.Functional(BodyPart.LeftArm) || health.Functional(BodyPart.RightArm);
        void Show(int part) { if (!body) body = GetComponentInChildren<CharacterPresentation>(); if (body) body.Treating = part; }
        void StopTreating() { treatEnd = -1; unwrapping = extracting = unsplinting = rinsing = false; skinSlot = -1; Show(-1); }
        void ContinueTreating()
        {
            if (rinsing && skinSlot >= 0 && !CanPour(skinSlot, treated)) for (int i = 0; i < Inventory.Size; i++) if (CanPour(i, treated)) { skinSlot = i; break; } // the skin may have been moved
            bool valid = rinsing ? (skinSlot >= 0 ? CanPour(skinSlot, treated) : CanRinse(treated))
                : extracting ? health.CanExtract(treated)
                : unwrapping ? health.CanRemoveBandage(treated)
                : unsplinting ? health.CanRemoveSplint(treated)
                : MedicalCare.Refusal(health, treated, treatItem) == null;
            if (!valid || !HasArm) { StopTreating(); return; }
            if (Time.time < treatEnd) return;
            if (rinsing)
            {
                float quality;
                if (skinSlot >= 0) { ref var skin = ref inventory.slots[skinSlot]; quality = skin.purity / 100f; skin.water--; inventory.Touch(); }
                else PlayerSurvival.WaterAt(transform.position, out _, out quality);
                health.Wash(treated, quality, RinseAmount); StopTreating(); return;
            }
            if (extracting) { var drawn = health.Extract(treated); if (drawn != ItemId.None && inventory.Add(drawn, 1) > 0 && field) field.DropItem(drawn, transform.position + transform.forward * .5f, transform.eulerAngles.y); StopTreating(); return; }
            if (unwrapping) { health.RemoveBandage(treated); StopTreating(); return; }
            if (unsplinting) { health.RemoveSplint(treated); StopTreating(); return; }
            // the stack may have been moved while the hands were busy
            bool Available(int slot) => !inventory.slots[slot].Empty && inventory.slots[slot].item == treatItem && !inventory.Reserved(slot);
            for (int i = 0; !Available(treatSlot) && i < Inventory.Size; i++) if (Available(i)) treatSlot = i;
            if (Available(treatSlot) && health.Treat(treated, treatItem)) inventory.Take(treatSlot);
            StopTreating();
        }

        /// <summary>Seconds a mouthful takes, and when in it the food reaches the mouth.</summary>
        public const float EatDuration = 1.6f, EatBite = .6f;
        int eatSlot = -1; ItemId eatItem; string eatStrain; float eatStarted; bool bitten;
        public bool IsEating => eatSlot >= 0;
        float nextSip;
        bool CanSip(PlayerSurvival s) => s && s.CanDrink && HasArm && !IsEating && !Hauling && !PickingUp && !IsTreating && !buildBusy && swingAt < 0 && Time.time >= attackUntil && Time.time >= nextSip;
        bool Sip(PlayerSurvival s, float quality) { if (!CanSip(s) || !s.Drink(quality)) return false; nextSip = Time.time + .6f; return true; }
        /// <summary>Right-click on anything but food while standing in a river or stream: cup it to the mouth.</summary>
        public bool CanDrinkRiver(int slot) => slot >= 0 && slot < Inventory.Size && !PlayerSurvival.Edible(inventory.slots[slot]) && CanSip(GetComponent<PlayerSurvival>()) && PlayerSurvival.FreshWaterAt(transform.position, out _);
        public bool CanDrinkSkin(int slot) => slot >= 0 && slot < Inventory.Size && inventory.slots[slot].item == ItemId.Waterskin && inventory.slots[slot].water > 0 && CanSip(GetComponent<PlayerSurvival>());
        bool DrinkSkin(int slot)
        {
            if (!CanDrinkSkin(slot)) return false;
            ref var skin = ref inventory.slots[slot];
            if (!Sip(GetComponent<PlayerSurvival>(), skin.purity / 100f)) return false;
            skin.water--; inventory.Touch(); return true;
        }
        /// <summary>Raises the food in <paramref name="slot"/> to the mouth; it is eaten when it gets there.</summary>
        public bool StartEating(int slot)
        {
            if (slot >= 0 && slot == inventory.HeldSlot && inventory.SetTorch(slot, false)) return true;
            if (slot >= 0 && slot < Inventory.Size && WaterCapacity(inventory.slots[slot].item) > 0) return Fill(slot) || DrinkSkin(slot);
            Bind();
            var survival = GetComponent<PlayerSurvival>();
            if (CanDrinkRiver(slot)) return Sip(survival, PlayerSurvival.FreshWaterAt(transform.position, out float q) ? q : 0);
            if (!survival || slot < 0 || slot >= Inventory.Size || IsEating || Hauling || PickingUp || IsTreating || buildBusy || swingAt >= 0 || Time.time < attackUntil || !HasArm || !survival.CanEat(inventory, slot)) return false;
            eatSlot = slot; eatItem = inventory.slots[slot].item; eatStrain = inventory.slots[slot].mushroom?.id; eatStarted = Time.time; bitten = false; impactAt = -1; punched = null;
            if (body) body.EatTime = 0;
            return true;
        }
        public void StopEating() { eatSlot = -1; if (body) body.EatTime = -1; }
        void ContinueEating()
        {
            float t = Time.time - eatStarted;
            // put away, moved or dropped before the bite: nothing is eaten
            if (health.IsIncapacitated || !HasArm || !bitten && (inventory.slots[eatSlot].Empty || inventory.slots[eatSlot].item != eatItem || inventory.slots[eatSlot].mushroom?.id != eatStrain)) { StopEating(); return; }
            if (body) body.EatTime = t;
            if (!bitten && t >= EatBite) { bitten = true; GetComponent<PlayerSurvival>().Eat(inventory, eatSlot); }
            if (t >= EatDuration) StopEating();
        }

        void Update()
        {
            if ((Time.time < turnUntil || swingAt >= 0) && input.Active && !health.IsIncapacitated)
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, facing, 720 * Time.deltaTime);
            }
            Bind();
            DouseTorches();
            if (field && inventory.LegacyLogs > 0)
            {
                for (int i = 0; i < inventory.LegacyLogs; i++) field.DropLog(transform.position + transform.forward);
                inventory.ClearLegacyLogs();
            }
            if (CarryingLog && (!BothArms || health.IsIncapacitated)) DropLog();
            if (body && input.view) { body.AimPitch = input.view.Pitch; }
            AimBow();
            AimThrow();
            if (Hauling)
            {
                if (CarryingLog && input.Active && !health.IsIncapacitated && !mouseClaimed && !buildBusy && Input.GetMouseButtonDown(0))
                {
                    var facingView = Quaternion.Euler(0, input.view ? input.view.Yaw : transform.eulerAngles.y, 0) * Vector3.forward;
                    var at = transform.position + facingView * Mathf.Max(.85f, .65f + inventory.LogDiameter * .5f);
                    if (field && field.Timber.StandPosition(at, inventory.CarriedTimber, out _)) ReleaseLog(at, true);
                }
                if (IsEating) StopEating();
                Target = Looked = null; Arrow = LookedArrow = null; LookedTimber = null;
                ClearHarvest(); Progress = 0; swingAt = impactAt = -1;
                return;
            }
            Arrow = null; Looked = null; LookedArrow = null;
            if (PickingUp) { ContinuePickup(); Target = null; LookedTimber = null; return; }
            if (IsTreating) { ClearHarvest(); Target = null; Progress = 0; ContinueTreating(); return; }
            if (IsEating) { ClearHarvest(); Target = null; Progress = 0; swingAt = -1; ContinueEating(); return; }
            if (impactAt >= 0 && Time.time >= impactAt) Land();
            var previous = Target; Target = null; Blocked = false;
            if (!field || !input.Active || health.IsIncapacitated || Carried) { pickingArrow = null; ClearHarvest(); Progress = 0; swingAt = -1; return; }
            var forward = Quaternion.Euler(0, input.view ? input.view.Yaw : transform.eulerAngles.y, 0) * Vector3.forward;
            bool mouseHeld = Input.GetMouseButton(0) && !mouseClaimed && !buildBusy && !ThrowAiming, gatherHeld = LocalPlayerInput.Held("Interact") && !interactClaimed;
            if (input.view)
            {
                var sight = input.view.Aim;
                Looked = field.LookedAt(sight, transform.position, EffectiveReach);
                if (Looked == null) LookedArrow = ArrowShot.LookedAt(sight, transform.position, EffectiveReach + .4f);
                LookedTimber = field.Timber.Aimed(sight, transform.position, EffectiveReach, out timberPoint);
            }
            else LookedTimber = null;
            if (measuredTimber != LookedTimber || !HoldingMeasure) measuredTimber = null;
            if (HoldingMeasure)
            {
                ClearHarvest(); Progress = 0; swingAt = impactAt = -1;
                if (LookedTimber && !interactClaimed && !buildBusy && LocalPlayerInput.Pressed("Interact")) TryMeasure(LookedTimber);
                return;
            }
            SelectHarvestTarget(forward, mouseHeld, gatherHeld);
            if (Target != previous) Progress = 0;
            if (Target != null) Blocked = Target.IsBush
                ? !CanGather(Target) || !inventory.CanFit(Target.bush.berries > 0 ? Target.item : Target.bush.fiber > 0 ? ItemId.Fiber : ItemId.Stick)
                : !CanGather(Target) || (Target.item == ItemId.Log ? Refusal(ItemId.Log) != null : Target.RequiresStrike ? Target.punch && !inventory.CanFit(Target.felled) : !inventory.CanFit(Target.PickupStack));
            Arrow = Target != null ? null : LookedArrow ? LookedArrow : ArrowShot.Near(transform.position, forward, EffectiveReach + .4f);
            if (Arrow && !interactClaimed && Time.time >= attackUntil && LocalPlayerInput.Pressed("Interact") && TryPickup(null, Arrow)) return;
            if (harvestEnded) { Progress = 0; swingAt = -1; return; }
            bool gathering = Target != null && !Target.RequiresStrike && gatherHeld;
            // a head injury delays the swing just like movement input
            // the click turns the character to where the camera looks; the blow starts once they face it
            if (!gathering && swingAt < 0 && mouseHeld && Time.time >= nextPunch && !HoldingBow && !HoldingShears) { swingAt = Time.time + health.ActionDelay; if (harvestTarget == null) FaceAttack(forward); }
            if (swingAt >= 0)
            {
                Progress = 0;
                if (Time.time >= swingAt && Quaternion.Angle(transform.rotation, facing) < 3) { swingAt = -1; Throw(); }
                return;
            }
            if (!gathering || Blocked || Time.time < attackUntil) { Progress = 0; return; }
            if (Target.IsPickup) { TryPickup(Target); return; }
            Face(Target.position - transform.position);
            if (!body) body = GetComponentInChildren<CharacterPresentation>();
            var toMe = transform.position - Target.position; toMe.y = 0;
            if (body) body.Gather(Target.IsPickup ? Target.position : Target.position + toMe.normalized * Target.radius * .5f + Vector3.up * Mathf.Min(.35f, Target.radius), Target.IsPickup);
            field.Rustle(Target, .5f);
            // injured arms gather slower but never lock the player out entirely
            Progress += Time.deltaTime * Mathf.Max(.2f, health.PhysicalEffectiveness) / Target.gatherTime;
            if (Progress < 1) return;
            Progress = 0;
            if (Target.IsBush)
            {
                bool harvest = !pickingBerries;
                bool lastBerry = pickingBerries && Target.bush.berries == 1;
                if (field.BushRequest != null) field.BushRequest(Target.id, harvest);
                else
                {
                    var reward = field.UseBush(Target, harvest);
                    if (!reward.Empty) { Earn(Target); Give(new[] { reward }); }
                }
                // picking stops with the last berry: stripping the bush takes a fresh press
                if (lastBerry) { harvestTarget = null; harvestEnded = true; }
            }
            else Take(Target);
        }

        BodyPart StrongArm() => health.ArmEffectiveness(BodyPart.RightArm) >= health.ArmEffectiveness(BodyPart.LeftArm) ? BodyPart.RightArm : BodyPart.LeftArm;

        bool CanGather(ResourceField.Source source) => HasArm && (!source.IsStone || source.IsPickup || HoldingAxe) && (!(source.IsPickup || source.IsBush) || EmptyHanded);

        /// <summary>Start one reach. Contact claims the object; the return puts its reward into the pack.</summary>
        public bool TryPickup(ResourceField.Source source, ArrowShot arrow = null)
        {
            Bind();
            var item = source != null ? source.item : ItemId.Arrow;
            if (PickingUp || IsEating || (!arrow && (source == null || !source.IsPickup)) || Refusal(source?.PickupStack ?? new ItemStack { item = item, count = 1 }) != null) return false;
            if (source != null && (!field.sources.Contains(source) || !field.WithinReach(source, transform.position, EffectiveReach) || source.timber && !source.timber.Settled)) return false;
            if (arrow && Vector3.Distance(arrow.transform.position, transform.position) > EffectiveReach + .8f) return false;
            picking = source; pickingArrow = arrow; pickupActive = true; pickupRequested = false; pickupReward = null;
            pickupStarted = Time.time; pickupReturnAt = -1;
            pickupPoint = arrow ? arrow.transform.position : source.timber && input.view ? source.timber.Nearest(input.view.Aim) : ResourceField.Centre(source, out _);
            ClearHarvest(); swingAt = impactAt = -1; Progress = 0;
            Face(pickupPoint - transform.position);
            if (body) body.GatherPickup(pickupPoint, 0, source?.timber);
            return true;
        }

        void ContinuePickup()
        {
            float duration = PickupReachTime / Mathf.Max(.2f, health.PhysicalEffectiveness);
            bool liftingLog = picking != null && picking.item == ItemId.Log;
            float returnTime = liftingLog ? .5f : PickupReturnTime;
            float t = pickupReturnAt >= 0 ? CharacterPresentation.PickupContact + (1 - CharacterPresentation.PickupContact) * Mathf.Clamp01((Time.time - pickupReturnAt) / returnTime)
                : CharacterPresentation.PickupContact * Mathf.Clamp01((Time.time - pickupStarted) / duration);
            if (body) body.GatherPickup(pickupPoint, t, picking?.timber);
            Face(pickupPoint - transform.position);
            Progress = t;
            if (!pickupRequested)
            {
                bool available = picking != null ? field && field.sources.Contains(picking) && field.WithinReach(picking, transform.position, EffectiveReach) : pickingArrow && Vector3.Distance(pickingArrow.transform.position, transform.position) <= reach + .8f;
                if (!input.Active || health.IsIncapacitated || !HasArm || !EmptyHanded || !available || Refusal(picking?.PickupStack ?? new ItemStack { item = ItemId.Arrow, count = 1 }) != null) { FinishPickup(); return; }
                if (Time.time - pickupStarted < duration) return;
                pickupRequested = true;
                if (picking != null)
                {
                    if (field.Request != null) field.Request(picking, pickupPoint, 1);
                    else
                    {
                        var visual = picking.visual;
                        bool ok = field.Use(picking, transform.position, out var reward, ItemId.None, pickupPoint);
                        if (ok) Earn(picking);
                        PickupResult(picking.id, ok ? reward : null, visual);
                    }
                }
                else
                {
                    if (body) body.ShowPickup(pickingArrow.gameObject);
                    pickupReward = new[] { new ItemStack { item = ItemId.Arrow, count = 1 } }; pickupReturnAt = Time.time;
                    ExtractedArrow?.Invoke(pickingArrow.Id); Destroy(pickingArrow.gameObject); pickingArrow = null;
                }
                return;
            }
            if (pickupReturnAt >= 0 && Time.time - pickupReturnAt >= returnTime) FinishPickup(); // overflow is set back down
        }

        /// <summary>A host-confirmed pickup, including a refusal when another player got there first.</summary>
        public void PickupResult(int sourceId, ItemStack[] reward, GameObject visual = null)
        {
            if (!PickingUp || picking == null || picking.id != sourceId) { Give(reward); return; }
            if (reward == null || reward.Length == 0) { FinishPickup(); return; }
            pickupReward = reward; pickupReturnAt = Time.time;
            if (body) body.ShowPickup(visual);
        }

        void FinishPickup()
        {
            var reward = pickupReward; pickupReward = null; pickupActive = pickupRequested = false;
            picking = null; pickingArrow = null; pickupReturnAt = -1; Progress = 0;
            if (body) body.EndPickup();
            ClearHarvest(); harvestEnded = true;
            Give(reward);
        }

        void ClearHarvest() { harvestTarget = null; harvestEnded = false; }

        void SelectHarvestTarget(Vector3 forward, bool mouseHeld, bool gatherHeld)
        {
            if (!(harvestWithMouse ? mouseHeld : gatherHeld)) ClearHarvest();
            if (harvestTarget != null && (!field.WithinReach(harvestTarget, transform.position, EffectiveReach) || !field.sources.Contains(harvestTarget)
                || !CanGather(harvestTarget) || harvestTarget.IsBush && pickingBerries != (harvestTarget.bush.berries > 0)))
            {
                harvestTarget = null; harvestEnded = true;
            }
            // what is looked at wins, so the key does what the tooltip says
            Target = harvestEnded ? null : harvestTarget ?? Looked ?? (LookedArrow ? null : field.Find(transform.position, forward, reach));
            if (harvestTarget != null || Target == null || harvestEnded) return;
            bool mouse = mouseHeld && !HoldingBow && !Cuts(Target);
            if (!(Target.RequiresStrike ? mouse : gatherHeld && CanGather(Target))) return;
            harvestTarget = Target; harvestWithMouse = mouse;
            pickingBerries = Target.IsBush && Target.bush.berries > 0;
            if (Target.RequiresStrike) FaceAttack(forward); else Face(Target.position - transform.position);
        }

        void Face(Vector3 direction) { direction.y = 0; if (direction.sqrMagnitude > .0001f) { facing = Quaternion.LookRotation(direction); turnUntil = Time.time + .35f; } }

void FaceAttack(Vector3 direction) => Face(direction); // every weapon, spear included, turns the body the same way; the Thrust2H clip aims straight ahead

        void Swing() => Throw();

        System.Action toolWork;
        /// <summary>Swings the tool in hand at a place in the fields; <paramref name="land"/> runs, and the tool wears, when it strikes. False while the arms are busy or spent.</summary>
        public bool SwingTool(Vector3 at, System.Action land)
        {
            if (swingAt >= 0 || impactAt >= 0 || Time.time < nextPunch || Time.time < attackUntil || PickingUp || IsTreating || IsEating || Hauling || health.IsIncapacitated) return false;
            ClearHarvest(); Target = null; Face(at - transform.position); Throw();
            if (impactAt < 0) return false;
            punched = null; chopped = null; wrecking = null; toolWork = land;
            return true;
        }
        /// <summary>Turns the body towards something the hands are working on.</summary>
        public void TurnTo(Vector3 at) => Face(at - transform.position);

        float punchDamage; // the swing's damage, for a small animal, which is hit by proximity

        PlayerBuilder builder; BuildingPiece wrecking; Vector3 wreckAt;
        /// <summary>An abandoned structure in view that the tool in hand can break up.</summary>
        BuildingPiece Wreckable
        {
            get
            {
                if (!builder) builder = GetComponent<PlayerBuilder>();
                var piece = builder ? builder.Target : null;
                if (!piece || !piece.state.abandoned || !body || KnowledgeCatalog.WreckingPower(body.Held) == 0) return null;
                wreckAt = builder.AimPoint;
                return piece;
            }
        }

        void Throw()
        {
            toolWork = null;
            // alternate fists, falling back to whichever arm still works; a weapon stays in the hand holding it
            Bind();
            bool tool = body && ItemModels.IsTool(body.Held);
            var arm = tool ? (body.LeadHand == 0 ? BodyPart.LeftArm : BodyPart.RightArm) : body && Items.IsTorch(body.Held) ? (body.LeadHand == 0 ? BodyPart.RightArm : BodyPart.LeftArm) /* the free fist */ : punchArm == 0 ? BodyPart.LeftArm : BodyPart.RightArm;
            if (!health.Functional(arm)) arm = StrongArm();
            int side = arm == BodyPart.LeftArm ? 0 : 1;
            var move = body ? body.MoveFor(side) : WeaponMove.Fist;
            punchDamage = move.damage * (motor ? motor.Strength : 1);
            float speed = WeaponSwing.Speed(health.ArmEffectiveness(arm)); // a weak arm is a slow arm
            nextPunch = Time.time + (move == WeaponMove.Fist ? punchInterval : move.interval) / speed;
            if (!stamina.TryPhysicalAction(arm, move == WeaponMove.Fist ? punchStaminaCost : move.stamina)) return;
            punchArm = side == 0 ? 1 : 0;
            strikingArm = arm; bareFist = move == WeaponMove.Fist; hurtFist = false;
            wrecking = Wreckable;
            bool tree = !wrecking && Target != null && Target.RequiresStrike; // Land() refuses the hit if the reward would not fit
            chopped = !tree && HoldingAxe ? LookedTimber : null; choppedAt = timberPoint;
            if (body) body.Punch(side, (tree || chopped) && HoldingAxe);
            attackUntil = Time.time + move.Duration / speed; landedBlow = false;
            punched = tree ? Target : null; chopping = HoldingAxe && body && side == body.LeadHand; impactAt = Time.time + move.ImpactTime / speed;
        }

        void Land()
        {
            impactAt = -1; var tree = punched; punched = null;
            var wreck = wrecking; wrecking = null; var tilled = toolWork; toolWork = null;
            if (!input.Active || health.IsIncapacitated) return;
            if (tilled != null) { WearHeld(StruckMaterial.Wood); tilled(); return; }
            if (wreck && !landedBlow)
            {
                // the authority takes the damage from the tool it sees in hand
                if (!body || KnowledgeCatalog.WreckingPower(body.Held) == 0 || !BuildingWorld.Instance) return;
                BuildingFx.Hit(wreckAt); wreck.Pulse(); WearHeld(StruckMaterial.Wood);
                BuildingWorld.Instance.Submit(new BuildOp { kind = BuildOpKind.Wreck, piece = wreck.Id, item = body.Held }, transform.position);
                return;
            }
            if (tree == null && chopped)
            {
                // an axe on felled timber: strips the crown or deepens a cut where it landed
                var log = chopped; chopped = null;
                int blows = chopping ? 2 : 1, hits = blows | (body && body.Held == ItemId.StoneAxe ? TimberPiece.StoneBlow : 0);
                float edge = HeldKeen;
                int cut = field.Timber.Dealt(log, choppedAt, hits, edge); // before the blow changes the piece
                if (HoldingAxe && field.Timber.Strike(log, choppedAt, transform.position, hits, edge))
                {
                    for (int i = 0; health.creative && i < 20; i++) field.Timber.Strike(log, choppedAt, transform.position, hits, edge);
                    WearHeld(StruckMaterial.Wood);
                    Earn(Progression.Tool(body.Held));
                    if (cut > 0) Mark(choppedAt, cut);
                }
                return;
            }
            if (tree == null)
            {
                // bodies are hit by the weapon itself (OnStruck); small animals are too small for that
                var prey = animals && !landedBlow ? animals.Target(transform.position, transform.forward, body && (body.Held == ItemId.Spear || body.Held == ItemId.Harpoon) ? 2.3f : EffectiveReach + .3f) : null;
                if (prey)
                {
                    var spot = prey.transform.position + Vector3.up * prey.species.body.hitHeight;
                    float damage = punchDamage * (body && Anatomy.EdgeLife(body.Held) > 0 ? Mathf.Lerp(.6f, 1, HeldKeen) : 1); // as a dull edge on a body
                    float lost = animals.Strike(prey.id, body ? body.Held : ItemId.None, damage, (transform.forward + Vector3.up * .25f) * 2.5f);
                    if (lost >= 0) Mark(spot, lost);
                    if (Creative) animals.Kill(prey.id);
                    HurtPunchingArm(); WearHeld(StruckMaterial.Flesh);
                }
                return;
            }
            if (!field || !field.WithinReach(tree, transform.position, EffectiveReach)) return;
            HurtPunchingArm();
            if (tree.IsStone && (!HoldingAxe || !chopping) || tree.punch && !inventory.CanFit(tree.felled)) return;
            // the face of the trunk or boulder towards the player, at striking height
            var near = transform.position - tree.position; near.y = 0;
            var struck = tree.punch ? StrikePoint(tree) : default;
            var at = struck != default ? struck : tree.position + near.normalized * tree.radius + Vector3.up * (tree.punch ? CampsiteEnvironment.NotchHeight : Mathf.Min(.5f, tree.radius));
            float keen = HeldKeen;
            int dealt = field.Preview(tree, body ? body.Held : ItemId.None, keen);
            Take(tree, struck, keen); // the tool and its edge decide how much one attack takes (TimberRules.Power)
            WearHeld(tree.IsStone ? StruckMaterial.Stone : StruckMaterial.Wood); // stone chips an edge far faster than wood
            if (Creative) for (int i = tree.remaining; i > 0 && tree.remaining > 0; i--) Take(tree, struck); // one blow takes it all
            if (dealt > 0) Mark(at, dealt);
        }

        void Shoot(float draw)
        {
            if (!HoldingBow) return; // put away mid-draw
            var ammo = Items.Ammo(body.Held);
            int slot = 0; while (slot < Inventory.Carry && (inventory.slots[slot].item != ammo || inventory.slots[slot].Empty)) slot++;
            if (slot >= Inventory.Carry || !Creative && !inventory.Take(slot)) return;
            body.ReleaseBow();
            var origin = transform.position + Vector3.up * 1.3f;
            var direction = (AimPoint(origin, ArrowShot.Speed * ArrowShot.Flight) - origin).normalized; // converges on whatever the middle of the screen is over
            // the camera's sway is already in the view; the bloom scatters on top of it. A full draw flies faster and hits harder.
            direction = Spread(direction, Bloom);
            float damage = WeaponMove.For(body.Held).damage * Mathf.Lerp(.35f, 1.2f, draw), speed = Mathf.Lerp(12, ArrowShot.FullSpeed(ammo), draw);
            var arrow=ArrowShot.Fire(this, health, origin, direction, damage, speed, ammo); Shot?.Invoke(arrow.Id,origin,direction,damage,speed);
            if (input.view) input.view.BowRelease(draw);
        }

        void OnStruck(WeaponContact contact)
        {
            var box = contact.hurtbox; var victim = box.Victim;
            if (!input.Active || health.IsIncapacitated || box.owner == health) return;
            // nothing solid may stand between the chest and where the weapon landed
            Vector3 origin = transform.position + Vector3.up * 1.15f, line = contact.point - origin;
            foreach (var obstacle in Physics.RaycastAll(origin, line.normalized, line.magnitude, 1, QueryTriggerInteraction.Ignore))
                if (!obstacle.collider.transform.IsChildOf(transform) && !obstacle.collider.transform.IsChildOf(victim.transform)) return;
            landedBlow = true;
            HurtPunchingArm();
            Blunted(ref contact);
            WearHeld(!box.owner ? StruckMaterial.Flesh : Struck(box));
            Deliver(contact);
        }

        /// <summary>Hands a weapon's or arrow's contact to whoever owns the body, and marks what it really cost them.</summary>
        public void Deliver(WeaponContact c)
        {
            var box = c.hurtbox; bool wasDead = box.Dead;
            float lost = -1; // -1: another machine applies it and reports back (SharedWorld)
            if (box.animal)
            {
                if (!animals) return;
                lost = animals.Strike(box, c.weapon, c.damage, c.point, c.piercing, c.impulse, c.thrown);
                if (c.thrown && !wasDead && lost >= 0) GetComponent<PlayerKnowledge>()?.Discover("concept.projectiles");
                if (Creative) animals.Kill(box.animal.id);
            }
            else if (Hit != null) Hit(box, c.damage, c.weapon, c.point, c.piercing, c.impulse, c.penetration, c.thrown);
            else lost = Combat.Strike(box.owner, box.part, c.weapon, c.damage, c.point, c.piercing, c.impulse, c.penetration, c.thrown);
            if (!wasDead && lost >= 0) Mark(c.point, lost);
        }

        void HurtPunchingArm()
        {
            if (!bareFist || hurtFist) return;
            hurtFist = true;
            health.ApplyImpactDamage(strikingArm, 2);
        }

        /// <summary>The held tool's stack slot, or -1 when the hands hold nothing that wears.</summary>
        int HeldWearing => body && inventory.HeldSlot >= 0 && inventory.slots[inventory.HeldSlot].item == body.Held && Items.CraftDurability(body.Held) > 0 ? inventory.HeldSlot : -1;
        void WearHeld(StruckMaterial struck) { if (!Creative && !bareFist) Anatomy.Wear(inventory, HeldWearing, struck); }

        float HeldKeen => HeldWearing < 0 ? 1 : Anatomy.Sharpness(inventory.slots[HeldWearing]);

        /// <summary>A dull edge hits softer and goes in less; too dull to bite, a point only bruises.</summary>
        void Blunted(ref WeaponContact contact)
        {
            int slot = HeldWearing;
            if (slot < 0 || contact.weapon == ItemId.None || Anatomy.EdgeLife(inventory.slots[slot].item) == 0) return;
            float keen = Anatomy.Sharpness(inventory.slots[slot]);
            contact.damage *= Mathf.Lerp(.6f, 1, keen); contact.penetration *= Mathf.Lerp(.35f, 1, keen);
            if (contact.piercing && contact.penetration < .008f) { contact.weapon = ItemId.None; contact.piercing = false; }
        }

        /// <summary>
        /// What an edge meets on the part struck, from what the victim shows as worn (the wielder cannot see their
        /// inventory): steel wears it as stone, carved wood as wood, any other garment as hide.
        /// </summary>
        static StruckMaterial Struck(BodyPartHitbox box)
        {
            var victim = box.owner.GetComponentInChildren<CharacterPresentation>();
            if (!victim) return StruckMaterial.Flesh;
            int Z(Zone z) => 1 << (int)z;
            int zones = box.part == BodyPart.Head ? Z(Zone.Cranium) | Z(Zone.Face) | Z(Zone.Throat)
                : box.part == BodyPart.Torso ? Z(Zone.Heart) | Z(Zone.Lung) | Z(Zone.Liver) | Z(Zone.Gut) | Z(Zone.Spine) | Z(Zone.Pelvis)
                : AnatomicalHealth.IsLimb(box.part) && box.part <= BodyPart.RightArm ? Z(Zone.UpperArm) | Z(Zone.Forearm) : Z(Zone.Thigh) | Z(Zone.Shin);
            var hardest = StruckMaterial.Flesh;
            foreach (Outfit piece in System.Enum.GetValues(typeof(Outfit)))
            {
                if (piece == Outfit.None || (victim.Worn & piece) == 0) continue;
                var item = CharacterOutfit.ItemOf(piece);
                if ((Anatomy.Covers(item) & zones) == 0) continue;
                var m = Anatomy.MaterialOf(item);
                var struck = m == Anatomy.ArmorMaterial.Steel ? StruckMaterial.Stone : m == Anatomy.ArmorMaterial.Wood ? StruckMaterial.Wood : StruckMaterial.Hide;
                if (struck > hardest) hardest = struck;
            }
            return hardest;
        }

        /// <summary>Puts a fresh edge on the blade in <paramref name="slot"/> against a stone carried in the pack; it costs some of the tool.</summary>
        public bool Sharpen(int slot)
        {
            if (slot < 0 || slot >= Inventory.Size || IsTreating || IsEating || !HasArm || inventory.Count(ItemId.Stone) == 0) return false;
            var s = inventory.slots[slot];
            if (!Anatomy.CanSharpen(s)) return false;
            inventory.Condition(slot, s.craftWear + Anatomy.SharpenCost(s), 0);
            return inventory.slots[slot].dull == 0;
        }

        public bool Creative => health && health.creative;

        public bool HoldingAxe => body && ResourceField.CanBreakStone(body.Held);
        public bool HoldingStoneAxe => body && body.Held == ItemId.StoneAxe;

        void Take(ResourceField.Source source, Vector3 point = default, float keen = 1)
        {
            if (field.Request != null) field.Request(source, point, keen); // the host answers with the reward
            else if (field.Use(source, transform.position, out var reward, body ? body.Held : ItemId.None, point, keen)) { Earn(source, body ? body.Held : ItemId.None); Give(reward); }
        }

        // a guest's own call does nothing: the host counts their experience
        void Earn(ResourceField.Source source, ItemId tool = ItemId.None) => Earn(ResourceField.XpFor(source, tool));
        void Earn(double xp) { if (TryGetComponent(out PlayerKnowledge mind)) mind.Gain(xp); }

        /// <summary>Where the view meets a source's own colliders, or nothing.</summary>
        Vector3 StrikePoint(ResourceField.Source source)
        {
            if (!input.view || source == null || !source.visual) return default;
            var view = input.view.Aim;
            foreach (var hit in Physics.RaycastAll(view, 12, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider.transform.IsChildOf(source.visual.transform)) return hit.point;
            // a near miss still notches at the height looked at, if that is on the trunk
            float along = Vector3.Dot(source.position - view.origin, view.direction);
            return along > 0 ? new Vector3(source.position.x, view.GetPoint(along).y, source.position.z) : default;
        }

        /// <summary>Felled timber the view rests on within reach, if the hands hold something that cuts.</summary>
        public TimberPiece LookedTimber { get; private set; }
        public Vector3 TimberPoint => timberPoint;
        TimberPiece chopped; Vector3 choppedAt, timberPoint;
        /// <summary>With an axe in hand the left mouse cuts timber rather than picking it up.</summary>
        bool Cuts(ResourceField.Source s) => s != null && s.timber && HoldingAxe;

        public void Give(ItemStack[] reward)
        {
            if (reward != null) foreach (var stack in reward)
            {
                if (stack.item != ItemId.Log)
                {
                    // what no longer fits goes back on the ground, so a big stack is never lost
                    if (FoodData.Has(stack.food) || stack.craftWear > 0 || stack.dull > 0) { if (!inventory.Add(stack)) LetGo(stack); continue; }
                    var rest = stack; rest.count = inventory.AddStack(stack);
                    if (rest.count > 0) LetGo(rest);
                    continue;
                }
                for (int i = 0; i < stack.count; i++)
                    if (Hauling || !BothArms || health.IsIncapacitated || stamina.Current <= .01f) field?.DropLog(transform.position + transform.forward, stack.timber);
                    else { inventory.CarryLog(stack.timber); if (body) body.Held = ItemId.Log; }
            }
        }

        /// <summary>Drops one item, or the whole stack, from any slot onto the ground in front.</summary>
        public bool Drop(int slot, int count)
        {
            Bind();
            if (!field || health.IsIncapacitated || PickingUp || IsTreating || IsEating) return false;
            var stack = inventory.Pull(slot, count);
            if (stack.Empty) return false;
            LetGo(stack);
            return true;
        }

        void LetGo(ItemStack stack)
        {
            // meat and carcasses are the food world's: saved, shared and cookable where they fall
            if ((stack.item == ItemId.RawMeat || stack.item == ItemId.Carcass || stack.item == ItemId.SeveredLimb) && FoodData.Has(stack.food) && FoodWorld.Instance)
            { if (PlayerButcher.Local) PlayerButcher.Local.DropFood(stack.food); else inventory.Add(stack); return; }
            if (!field) return;
            // short of a wall, so nothing lands on the far side of it
            var chest = transform.position + Vector3.up;
            float reachOut = .8f;
            foreach (var hit in Physics.RaycastAll(chest, transform.forward, reachOut + .2f, 1, QueryTriggerInteraction.Ignore))
                if (!hit.collider.transform.IsChildOf(transform)) reachOut = Mathf.Min(reachOut, Mathf.Max(0, hit.distance - .2f));
            field.DropStack(stack, chest + transform.forward * reachOut, transform.eulerAngles.y);
        }

        public bool DropLog()
        {
            if (!CarryingLog || !field) return false;
            return ReleaseLog(transform.position + transform.forward * (.65f + inventory.LogDiameter * .5f), false);
        }

        bool ReleaseLog(Vector3 at, bool upright)
        {
            var timber = inventory.CarriedTimber;
            if (!inventory.ReleaseLog()) return false;
            field.DropLog(at, timber, upright);
            if (body) body.Held = ItemId.None;
            return true;
        }

        void OnDisable() { if (IsEating) StopEating(); if (PickingUp) FinishPickup();ClearHarvest(); if (IsTreating) StopTreating(); swingAt = impactAt = -1;punched = null; turnUntil = 0; attackUntil = 0; Target = null; Arrow = null; Looked = null; LookedArrow = null; Progress = 0; Aiming = ThrowAiming = false; throwCharge = 0; Draw = 0; drawing = false; Wobble = 0; if (body) body.BowDraw = -1; }
    }
}

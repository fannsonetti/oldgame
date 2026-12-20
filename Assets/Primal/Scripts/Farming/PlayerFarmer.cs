using System;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// The local player's work in the fields: breaking ground and laying it back with the hoe, planting, watering, and
    /// harvesting by hand or with the sickle. It asks <see cref="FarmWorld"/> for every change.
    /// </summary>
    // before PlayerBuilder, which asks whether the hands are already spoken for
    [DefaultExecutionOrder(-55)]
    public sealed partial class PlayerFarmer : MonoBehaviour, IOriginShift
    {
        /// <summary>The origin moved (see <see cref="IOriginShift"/>): positions kept from earlier frames move with the world.</summary>
        public void OriginMoved(Vector3 by) => jobAt += by;

        const float InteractReach = 3.2f;
        public static PlayerFarmer Local { get; private set; }
        public bool ClaimsInteract { get; private set; }
        public bool ClaimsMouse { get; private set; }
        Inventory inventory; PlayerInteraction hands; LocalPlayerInput input; AnatomicalHealth health; CharacterPresentation body; PlayerBuilder builder;
        BuildingTooltip tip; LineRenderer mark; Material markMaterial;
        // the hand work under way: it finishes when its time is up, and stops if the key is let go
        Action job; Func<bool> jobHeld; Vector3 jobAt; float jobEnds; uint pulling;

        public void Bind(GameplayHud hud, PlayerInteraction interaction, LocalPlayerInput playerInput)
        {
            Local = this; hands = interaction; input = playerInput;
            inventory = GetComponent<Inventory>(); health = GetComponent<AnatomicalHealth>(); builder = GetComponent<PlayerBuilder>();
            tip = new BuildingTooltip(hud.transform);
        }
        void OnDestroy() { if (Local == this) Local = null; if (mark) Destroy(mark.gameObject); if (markMaterial) Destroy(markMaterial); }
        void OnDisable() { ClaimsInteract = ClaimsMouse = false; Rest(); }
        void Rest() { job = null; tip?.Hide(); if (mark) mark.enabled = false; }

        static string Key { get { var key = KeyCode.E; foreach (var b in GameSettings.Data.bindings) if (b.action == "Interact") key = b.key; return SettingsPage.KeyName(key); } }
        /// <summary>Set by checks, to work without a mouse and keyboard.</summary>
        internal static bool PressMouse, PressInteract;
        bool fresh, wasDown;
        static bool Mouse() => PressMouse || Input.GetMouseButton(0);
        static bool Interact() => PressInteract || LocalPlayerInput.Held("Interact");

        void Update()
        {
            ClaimsInteract = ClaimsMouse = false; bool down = Interact(); fresh = down && !wasDown; wasDown = down;
            if (!body) body = GetComponentInChildren<CharacterPresentation>();
            var world = FarmWorld.Instance; var butcher = PlayerButcher.Local;
            bool busy = !world || !body || !input.Active || !input.view || health.IsIncapacitated || hands.Hauling || hands.PickingUp || hands.IsTreating || hands.IsEating
                || hands.buildBusy || hands.HoldingMeasure || builder && (builder.Holding || builder.Target) || butcher && (butcher.ClaimsInteract || butcher.ClaimsMouse || butcher.Target != null)
                || TryGetComponent(out PlayerCarry carry) && (carry.Carrying || carry.CarriedBy || carry.Candidate) || !(health.Functional(BodyPart.LeftArm) || health.Functional(BodyPart.RightArm));
            if (busy) { Rest(); return; }
            if (mark) mark.enabled = false;
            if (!Interact()) pulling = 0;
            if (job != null) { Continue(); return; }

            var held = body.Held; int slot = inventory.HeldSlot;
            bool vessel = held == ItemId.WateringVessel && slot >= 0;
            Aim(world, out var crop, out var wild, out var ground, out bool onGround);
            var soil = onGround ? world.SoilAt(ground) : null; var cell = FarmWorld.CellOf(ground);
            var sown = slot >= 0 && !inventory.Reserved(slot) ? Crop.Planted(held) : null;
            var spot = onGround ? FarmWorld.Row(ground) : default;
            if (onGround) spot = world.Ground(spot.x, spot.z);
            bool plants = sown != null && soil != null && world.CanPlant(sown, spot, out _);
            if (plants && crop != null && (new Vector2(crop.x, crop.z) - new Vector2(ground.x, ground.z)).sqrMagnitude > .04f) crop = null; // the free spot is what is meant

            if (crop == null && wild.key == 0 && Earthwork(held)) return;
            if (crop == null && wild.key == 0 && soil == null && held != ItemId.StoneHoe && !vessel) { tip.Hide(); return; }
            if (crop != null) soil = world.SoilAt(new Vector3(crop.x, 0, crop.z));
            string note = null; bool bad = false;
            if (crop != null) Describe(crop, soil, out note, out bad);
            else if (wild.key != 0) tip.Begin("Wild " + wild.kind.ToString().ToLowerInvariant(), "");
            else if (soil != null) { tip.Begin("Cultivated soil", ""); note = Damp(soil); bad = soil.moisture < FarmWorld.Halt; }
            else tip.Begin(Items.Get(held).name, "");

            // ---- the Interact key belongs to the plant, then to the empty soil under the hoe
            if (crop != null) Tend(world, crop, held);
            else if (wild.key != 0)
            {
                ClaimsInteract = true; tip.Key(Key, "Harvest");
                if (Interact()) Work(wild.at, .9f, Interact, () => world.Submit(new FarmOp { kind = FarmOpKind.HarvestWild, wild = wild.key, position = wild.at }, transform.position));
            }
            else if (soil != null && held == ItemId.StoneHoe)
            {
                ClaimsInteract = true; tip.Key(Key, "Restore the ground");
                if (fresh)
                {
                    if (world.Around(world.Centre(cell), FarmWorld.Cell).Exists(c => FarmWorld.CellOf(new Vector3(c.x, 0, c.z)) == cell)) tip.Say("Clear the plants first");
                    else Swing(world, FarmOpKind.Restore, world.Centre(cell));
                }
            }

            // ---- the left mouse belongs to what is in hand
            if (held == ItemId.StoneHoe && onGround)
            {
                ClaimsMouse = true;
                bool can = world.CanTill(cell, out var why);
                if (soil == null) { Outline(world, cell, can); if (can) tip.Key("LMB", "Cultivate"); else { note = why; bad = true; } }
                if (can && Mouse()) Swing(world, FarmOpKind.Till, world.Centre(cell));
            }
            else if (held == ItemId.StoneHoe) { tip.Hide(); return; }
            else if (sown != null && soil != null && onGround)
            {
                ClaimsMouse = true;
                bool can = world.CanPlant(sown, spot, out var why);
                Ring(world, spot, sown.spacing * .5f, can);
                if (can) tip.Key("LMB", "Plant " + sown.Name.ToLowerInvariant()); else if (crop == null) { note = why; bad = true; }
                if (can && Mouse()) Work(spot, .55f, Mouse, () => Plant(world, sown, held, spot));
            }
            else if (vessel)
            {
                ClaimsMouse = true; int water = inventory.slots[slot].water, most = PlayerInteraction.WaterCapacity(held);
                if (soil != null && water > 0)
                {
                    var at = onGround ? ground : world.Centre(new Vector2Int(soil.x, soil.z));
                    tip.Key("LMB", $"Water the soil ({water}/{most})");
                    if (Mouse()) Work(at + Vector3.up * .6f, .8f, Mouse, () => Pour(world, held, at));
                }
                else if (water < most && PlayerSurvival.WaterAt(transform.position, out _, out _))
                {
                    tip.Key("LMB", "Fill the vessel");
                    if (Input.GetMouseButtonDown(0)) hands.Fill(slot);
                }
                else if (water <= 0) note ??= "Empty: fill it standing in water";
                else if (soil == null && crop == null && wild.key == 0) { tip.Hide(); return; }
            }
            if (note != null) tip.Note(note, bad);
            tip.End();
        }

        static string Damp(SoilRecord s) => s == null ? "The soil is gone" : $"Soil {(s.moisture >= .65f ? "wet" : s.moisture >= FarmWorld.Full ? "moist" : s.moisture >= FarmWorld.Halt ? "drying out: slow growth" : "dry: nothing grows")} · {s.moisture * 100:0}%";

        void Describe(CropRecord c, SoilRecord soil, out string note, out bool bad)
        {
            string state = c.dead ? "Withered" : c.Flowering ? "In seed" : c.Ripe ? "Ripe" : $"{c.Stage switch { CropStage.Seedling => "Seedling", CropStage.Young => "Young", _ => "Nearly grown" }} · {c.growth * 100:0}%";
            tip.Begin(c.Def.Name, state);
            note = Damp(soil); bad = false;
            if (c.dead) note = c.growth >= c.Def.LastGrowth ? "It stood too long" : "It died of thirst";
            else if (c.growth >= c.Def.LastGrowth - .25f) { note = "It will wither soon"; bad = true; }
            else if (c.Ripe && !c.Flowering && c.Def.bloom > 0) note = "Left standing, it flowers and sets seed";
            else if (!c.Ripe && c.thirst > 0) { note = "Dying of thirst · " + note; bad = true; }
            else if (!c.Ripe) bad = soil == null || soil.moisture < FarmWorld.Halt;
        }

        void Tend(FarmWorld world, CropRecord c, ItemId held)
        {
            ClaimsInteract = true; var at = world.Ground(c.x, c.z) + Vector3.up * .1f;
            void Send(FarmOpKind kind) => world.Submit(new FarmOp { kind = kind, id = c.id, position = at, tool = held }, transform.position);
            if (c.Ripe)
            {
                bool reap = held == ItemId.StoneSickle && c.Def.reaped;
                tip.Key(Key, c.Flowering ? "Gather seed" : reap ? "Reap" : "Harvest");
                if (!Interact()) return;
                if (reap) hands.SwingTool(at, () => Send(FarmOpKind.Harvest));
                else Work(at, .9f, Interact, () => Send(FarmOpKind.Harvest));
                return;
            }
            tip.Key(Key, c.dead ? "Clear away" : "Hold to pull up");
            // a growing plant takes a fresh press, so holding the key along a row never uproots what is not ripe
            if (fresh) pulling = c.id;
            if (c.dead ? Interact() : pulling == c.id) Work(at, c.dead ? .5f : 1.3f, Interact, () => Send(FarmOpKind.Clear));
        }

        void Swing(FarmWorld world, FarmOpKind kind, Vector3 at) =>
            hands.SwingTool(at, () => { if (body.Held != ItemId.StoneHoe) return; BuildingFx.Place(at); world.Submit(new FarmOp { kind = kind, position = at, tool = ItemId.StoneHoe }, transform.position); });

        void Plant(FarmWorld world, Crop crop, ItemId item, Vector3 at)
        {
            int slot = inventory.HeldSlot;
            if (slot < 0 || inventory.slots[slot].item != item || inventory.Reserved(slot) || !hands.Creative && !inventory.Take(slot)) return;
            world.Submit(new FarmOp { kind = FarmOpKind.Plant, crop = crop.kind, position = at }, transform.position); // the host hands the seed back if it will not take
        }

        void Pour(FarmWorld world, ItemId item, Vector3 at)
        {
            int slot = inventory.HeldSlot;
            if (slot < 0 || inventory.slots[slot].item != item || inventory.slots[slot].water <= 0) return;
            if (!hands.Creative) { inventory.slots[slot].water--; inventory.Touch(); }
            world.Submit(new FarmOp { kind = FarmOpKind.Water, position = at, tool = item }, transform.position);
        }

        // ------------------------------------------------------------------ hand work
        void Work(Vector3 at, float seconds, Func<bool> held, Action done)
        {
            job = done; jobHeld = held; jobAt = at; jobEnds = Time.time + seconds / Mathf.Max(.2f, health.PhysicalEffectiveness);
            Continue();
        }

        void Continue()
        {
            ClaimsInteract = ClaimsMouse = true; tip.End();
            var flat = jobAt - transform.position; flat.y = 0;
            if (!jobHeld() || flat.magnitude > InteractReach + .5f) { job = null; return; }
            hands.TurnTo(jobAt); body.Gather(jobAt);
            if (Time.time < jobEnds) return;
            var done = job; job = null; pulling = 0; done();
        }

        // ------------------------------------------------------------------ looking
        void Aim(FarmWorld world, out CropRecord crop, out FarmWorld.Wild wild, out Vector3 ground, out bool onGround)
        {
            crop = null; wild = default; ground = default; onGround = false;
            var ray = input.view.Aim;
            float range = Vector3.Distance(ray.origin, transform.position) + InteractReach + 1, stop = range;
            Collider met = null;
            foreach (var h in Physics.RaycastAll(ray, range, ~0, QueryTriggerInteraction.Ignore))
                if (h.distance < stop && !h.collider.transform.IsChildOf(transform)) { stop = h.distance; met = h.collider; ground = h.point; }
            var feet = transform.position;
            bool Within(Vector3 p) { p.y = feet.y; return (p - feet).sqrMagnitude < InteractReach * InteractReach; }
            onGround = met is TerrainCollider && Within(ground);
            float best = .2f;
            // how far the view passes from a plant's stem, from the soil to its top
            bool Closer(Vector3 at, float height)
            {
                if (!Within(at)) return false;
                bool closer = false;
                for (int i = 0; i < 4; i++)
                {
                    var p = at + Vector3.up * (height * i / 3 + .03f); float along = Vector3.Dot(p - ray.origin, ray.direction);
                    if (along < .2f || along > stop + .35f) continue;
                    float off = Vector3.Distance(ray.GetPoint(along), p);
                    if (off < best) { best = off; closer = true; }
                }
                return closer;
            }
            foreach (var c in world.Around(feet, InteractReach)) if (Closer(world.Ground(c.x, c.z), .12f + .45f * Mathf.Min(1, c.growth))) crop = c;
            if (world.View) foreach (var w in world.View.wild) if (Closer(w.at, .45f)) { crop = null; wild = w; }
        }

        // ------------------------------------------------------------------ the mark on the ground
        void Outline(FarmWorld world, Vector2Int cell, bool good)
        {
            Line(16, good);
            for (int i = 0; i < 16; i++)
            {
                float t = i % 4 / 4f; int side = i / 4;
                float x = side == 0 ? t : side == 1 ? 1 : side == 2 ? 1 - t : 0, z = side == 0 ? 0 : side == 1 ? t : side == 2 ? 1 : 1 - t;
                mark.SetPosition(i, world.Ground((cell.x + x) * FarmWorld.Cell, (cell.y + z) * FarmWorld.Cell) + Vector3.up * .05f);
            }
        }
        void Ring(FarmWorld world, Vector3 at, float radius, bool good)
        {
            Line(12, good);
            for (int i = 0; i < 12; i++) { float a = i * Mathf.PI / 6; mark.SetPosition(i, world.Ground(at.x + Mathf.Cos(a) * radius, at.z + Mathf.Sin(a) * radius) + Vector3.up * .05f); }
        }
        void Line(int points, bool good)
        {
            if (!mark)
            {
                mark = new GameObject("Field mark").AddComponent<LineRenderer>();
                markMaterial = new Material(Shader.Find("Primal/PS1 Unlit")); markMaterial.SetFloat("_Cull", 0); mark.sharedMaterial = markMaterial;
                mark.loop = true; mark.widthMultiplier = .018f; mark.receiveShadows = false; mark.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            mark.enabled = true; mark.positionCount = points;
            mark.startColor = mark.endColor = good ? Primal.UI.Theme.Amber : new Color(.7f, .25f, .16f);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// How thick timber must be to count as wood, and how hard it is to cut. Every number can be changed in place; the
    /// thickness limits start from the Wood model (a quarter of a standard log), the rest from the stated attack counts.
    /// </summary>
    public static class TimberRules
    {
        /// <summary>Thicknesses are the side of a square with the piece's cross-section. Under the first is a stick, over the second a log.</summary>
        public static float MinWoodScale = .8f, MaxWoodScale = 1.6f;
        /// <summary>Longer than this and a log is too big to stand and split.</summary>
        public const float MaxSplitLength = .8f;
        /// <summary>The thinnest piece a split may leave behind.</summary>
        public static float MinSplitScale = .4f;
        /// <summary>Thicker than this (metres, as <see cref="Thickness"/>) a piece is too heavy to lift: a giant's rounds are split down first.</summary>
        public static float MaxCarryThickness = .7f;
        /// <summary>Radius at the cutting height of a tree of average thickness.</summary>
        public static float AverageRadius = .28f;
        /// <summary>Effort of that tree, and how it varies with radius: area-like, bounded.</summary>
        public const int AverageEffort = 990;
        public static float EffortExponent = 2, MinEffortScale = .35f, MaxEffortScale = 3;
        /// <summary>Effort of the reference blow the crown of a felled tree is measured in.</summary>
        public const int CrownBlow = 90;
        /// <summary>A stump's share of the effort its standing trunk took; a giant's is smaller.</summary>
        public static float StumpShare = .35f, GiantStumpShare = .11f;
        /// <summary>Shortest piece that can be stood on end.</summary>
        public const float MinStand = .2f;

        static float reference;
        /// <summary>The Wood model's own thickness: the square root of its cross-section box.</summary>
        public static float WoodReference
        {
            get
            {
                if (reference > 0) return reference;
                reference = .0877f;
                try
                {
                    var mesh = ItemModels.Build(ItemId.Wood, new System.Random(1)); var size = mesh.bounds.size;
                    if (size.x > .01f && size.y > .01f) reference = Mathf.Sqrt(size.x * size.y);
                    if (Application.isPlaying) Object.Destroy(mesh); else Object.DestroyImmediate(mesh);
                }
                catch (System.Exception) { /* the model is only a source for the default */ }
                return reference;
            }
        }
        public static float MinWood => WoodReference * MinWoodScale;
        public static float MaxWood => WoodReference * MaxWoodScale;
        public static float MinSplit => WoodReference * MinSplitScale;

        /// <summary>Effective diameter: the trunk's, halved by every split (a half is 1/2, a quarter 1/4).</summary>
        public static float Thickness(float radius, float sweep) => 2 * radius * Mathf.Clamp(sweep, 1, 360) / 360;

        /// <summary>Whether a piece can be split in two, and what each half would be.</summary>
        public static bool Splittable(float length, float thickness, bool split, out ItemId into, out string why)
        {
            into = ItemId.None; why = null;
            var now = Classify(length, thickness, split, out _);
            if (now == ItemId.None || now == ItemId.Stick) { why = now == ItemId.Stick ? "Already a stick" : "Cannot be split"; return false; }
            if (length > MaxSplitLength + .0001f) { why = "Too long to split"; return false; }
            if (thickness / 2 < MinSplit) { why = "Too thin to split"; return false; }
            into = Classify(length, thickness / 2, true, out _);
            return true;
        }

        /// <summary>Length thresholds first (over 2 m is too long, 60 cm to 2 m a log, under 60 cm wood), then thickness: thin is a stick, thick stays a log.</summary>
        public static ItemId Classify(float length, float thickness, bool split, out string why)
        {
            why = null;
            if (length > TimberPiece.MaxLogLength + .0001f) { why = "Too long to carry: cut it into lengths"; return ItemId.None; }
            if (thickness > MaxCarryThickness + .0001f) { why = "Too heavy to lift: split it"; return ItemId.None; }
            if (thickness < MinWood - .0001f) return ItemId.Stick;
            // a slice split from a log is wood at any length; a whole trunk section is wood only when short
            return split || length < TimberPiece.MinLogLength - .0001f ? ItemId.Wood : ItemId.Log;
        }

        /// <summary>Effort to cut through at this radius: thicker takes far more, thinner less.</summary>
        public static int Effort(float radius) =>
            Mathf.RoundToInt(AverageEffort * Mathf.Clamp(Mathf.Pow(Mathf.Max(radius, .01f) / AverageRadius, EffortExponent), MinEffortScale, MaxEffortScale));

        /// <summary>A giant's wood: the same area law with no upper bound, so a trunk ten times as thick takes a hundred times as long.</summary>
        public static int GiantEffort(float radius) =>
            Mathf.RoundToInt(AverageEffort * Mathf.Max(MinEffortScale, Mathf.Pow(Mathf.Max(radius, .01f) / AverageRadius, EffortExponent)));

        /// <summary>How well a tool turns its damage into cut wood: axes far above anything else.</summary>
        public static float Bite(ItemId tool)
        {
            switch (tool)
            {
                case ItemId.StoneAxe: return 4.4f;
                case ItemId.HandAxe: return 4.5f; // lighter than the stone axe: less damage to turn into cut
                case ItemId.AntlerPick: case ItemId.BoneKnife: case ItemId.FlintKnife: return 1.8f;
                case ItemId.SpikedClub: case ItemId.JawboneClub: return 1.4f;
                case ItemId.Club: case ItemId.StoneMaul: return 1.2f;
                case ItemId.Spear: case ItemId.Harpoon: return 1;
                default: return 1.65f; // bare hands, and anything held that is no weapon
            }
        }

        /// <summary>Effort one attack removes: the tool's damage, its bite on wood and how keen it still is (1 keen .. 0 blunt).</summary>
        public static int Power(ItemId tool, float keen = 1)
        {
            var move = WeaponMove.For(tool);
            float damage = move != null && !move.ranged ? move.damage : WeaponMove.Fist.damage;
            return Mathf.Max(1, Mathf.RoundToInt(damage * Bite(tool) * Anatomy.WorkingEdge(tool, keen)));
        }
    }

    /// <summary>Original trunk dimensions and cuts, retained through carrying, dropping and saves.</summary>
    [System.Serializable] public sealed class TimberData
    {
        public float r0, r1, height, y0, y1, scale = 1;
        /// <summary>The slice of the trunk this is: from angle a0, through sweep degrees (0 or 360: the whole trunk).</summary>
        public float a0, sweep;
        public TrunkCut[] cuts;
        /// <summary>Whose wood this is (CutWood.Kinds); empty for a tree without wood textures of its own.</summary>
        public string wood;
        public static TimberData Standard => new TimberData { r0 = .11f, r1 = .11f, height = 1.8f, y1 = 1.8f };
        static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
        public bool Valid => Finite(r0) && Finite(r1) && Finite(height) && Finite(y0) && Finite(y1) && Finite(scale)
            && r0 > 0 && r0 <= 3 && r1 >= 0 && r1 <= 3 && height > 0 && height <= 100 && y0 >= 0 && y1 > y0 && y1 <= height
            && Finite(a0) && Finite(sweep) && sweep >= 0 && sweep <= 360 && (sweep == 0 || sweep >= 5)
            && scale >= .05f && scale <= 10 && Length <= 3.61f && Diameter > 0 && Diameter <= 10 && (cuts == null || cuts.Length <= 64);
        public static TimberData Checked(TimberData data)
        {
            if (data == null || !data.Valid) return Standard;
            if (data.cuts != null) foreach (var c in data.cuts)
                if (!Finite(c.y) || !Finite(c.depth) || !Finite(c.toward.x) || !Finite(c.toward.y) || c.y < data.y0 || c.y > data.y1 || c.depth < 0 || c.depth > 1) return Standard;
            if (!string.IsNullOrEmpty(data.wood) && !CutWood.Known(data.wood)) data.wood = null;
            return data;
        }
        public float Length => (y1 - y0) * scale;
        public float Diameter => 2 * TrunkShape.Radius(r0, r1, height, (y0 + y1) * .5f) * scale;
        public float Sweep => sweep > 0 ? sweep : 360;
        /// <summary>Side of a square with the same cross-section: how thick it is, whole, halved or quartered alike.</summary>
        public float Thickness => TimberRules.Thickness(TrunkShape.Radius(r0, r1, height, (y0 + y1) * .5f) * scale, Sweep);
        /// <summary>The diameter that counts: halved by every split, whatever the slice's real shape.</summary>
        public float EffectiveDiameter => Diameter * Sweep / 360;
        public string Measurements => $"Length: {Length:F2} m · Diameter (middle): {EffectiveDiameter * 100:F1} cm";
        public float Mass
        {
            get
            {
                float a = TrunkShape.Radius(r0, r1, height, y0) * scale, b = TrunkShape.Radius(r0, r1, height, y1) * scale;
                return Mathf.Max(1, Mathf.PI * Length * (a * a + a * b + b * b) / 3 * 800 * Sweep / 360);
            }
        }
        public Mesh Mesh()
        {
            var bark = new MeshBuilder(); var wood = new MeshBuilder(); var ends = new MeshBuilder();
            TrunkShape.Section(bark, wood, r0, r1, height, y0, y1, cuts == null ? new List<TrunkCut>() : new List<TrunkCut>(cuts), a0, Sweep, true, true, ends, CutWood.Known(this.wood));
            var mesh = MeshBuilder.Join("Original timber", bark, wood, ends);
            var v = mesh.vertices;
            for (int i = 0; i < v.Length; i++) v[i] = (v[i] - Vector3.up * ((y0 + y1) * .5f)) * scale;
            mesh.vertices = v; mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>A cut part-way through, as the save keeps it.</summary>
    [System.Serializable] public struct TimberKerf { public int ring, hits; public Vector2 toward; public bool clean; }

    /// <summary>A piece of timber or a stump lying in a generated world, for the save file.</summary>
    [System.Serializable] public sealed class TimberRecord
    {
        public int id; public TimberData data; public Vector3 at; public Quaternion turn;
        /// <summary>On a planet, where this lies (see Planet.PlanetRecords); empty elsewhere.</summary>
        public Primal.Planet.Place place;
        public float crownStart, full;
        public bool stump, upright, giant, settled;
        /// <summary>Its branches were still on, and had leaves. They come back as the sticks and thatch they were worth.</summary>
        public bool crown, leafy;
        /// <summary>Stumps: the id they are struck under, the blows left and what they started with.</summary>
        public int source, left, effort;
        public List<TimberKerf> cutting = new List<TimberKerf>();
    }

    /// <summary>
    /// A length of felled trunk, or a stump, in its trunk's own frame: the mesh spans [y0, y1] up the axis, so a piece cut
    /// from it keeps the same transform and the same surface. A loose piece moves under physics until it lies still on
    /// something, then turns kinematic; only then can it be cut or picked up.
    /// </summary>
    public sealed class TimberPiece : MonoBehaviour, IOriginShift
    {
        /// <summary>The origin moved (see <see cref="IOriginShift"/>): positions kept from earlier frames move with the world.</summary>
        public void OriginMoved(Vector3 by) { restFrom += by; restTo += by; previousA += by; previousB += by; }

        public int id; public TimberYard yard; public bool stump;
        /// <summary>Whose wood (CutWood): its cut ends and split faces show that species' grain.</summary>
        public string species;
        public float r0, r1, height, crownStart, y0, y1;
        /// <summary>A stump's height as cut, before it is beaten down.</summary>
        public float full;
        /// <summary>Finished cuts: the felling notch and through cuts at the ends.</summary>
        public readonly List<TrunkCut> ends = new List<TrunkCut>();
        /// <summary>Cuts in progress, by ring index: blows landed and the side they came from.</summary>
        /// <summary>Effort put in so far, the side it came from, and whether every blow was a stone axe's (a clean, level cut).</summary>
        public readonly Dictionary<int, (int hits, Vector2 toward, bool clean)> cutting = new Dictionary<int, (int, Vector2, bool)>();
        /// <summary>Which slice of the trunk this piece is: from angle a0 through sweep degrees (360: all of it).</summary>
        public float a0, sweep = 360;
        public bool Sector => sweep < 359.5f;
        /// <summary>A kerf cut by a stone axe is the same all round, so the faces it leaves are flat and centred.</summary>
        TrunkCut Kerf(int ring, (int hits, Vector2 toward, bool clean) c) =>
            new TrunkCut { y = ring * TrunkShape.Ring, toward = c.toward, stone = c.clean, depth = Mathf.Min(.9f, .9f * c.hits / Need(ring * TrunkShape.Ring)) };
        public GameObject crown; public int crownHits;
        public Rigidbody body; public HingeJoint hinge;
        public bool Settled { get; private set; }
        public ResourceField.Source pickup;
        MeshFilter filter; CapsuleCollider capsule; SphereCollider ball;
        GameObject untouchedLog;
        MeshFilter[] crownParts; Vector3[][] crownRest; Vector3 crownBase; Quaternion crownRot;
        /// <summary>Radians a second at which the last fibres give.</summary>
        const float Giving = .22f;
        Vector3 fellUp, fellAxis; float still; Collider[] ignored;
        Vector3 restFrom, restTo; Quaternion restFromRot, restToRot; float restBlend = -1;

        public float Scale => transform.lossyScale.x;
        public float Length => (y1 - y0) * Scale;
        public float Radius(float y) => TrunkShape.Radius(r0, r1, height, y);
        public Vector3 Point(float y) => transform.TransformPoint(new Vector3(0, y, 0));
        public Vector3 Centre => Point((y0 + y1) * .5f);
        public TimberData Data
        {
            get
            {
                var cuts = new List<TrunkCut>(ends);
                foreach (var c in cutting) cuts.Add(Kerf(c.Key, c.Value));
                return new TimberData { r0 = r0, r1 = r1, height = height, y0 = y0, y1 = y1, scale = Scale, a0 = a0, sweep = Sector ? sweep : 0, cuts = cuts.ToArray(), wood = species };
            }
        }
        public bool HasCrown => crown;
        /// <summary>Effort a cut at height y takes (see <see cref="TimberRules"/>): thicker wood, far more.</summary>
        public int Need(float y) => giant ? TimberRules.GiantEffort(Radius(y) * Scale) : TimberRules.Effort(Radius(y) * Scale);
        /// <summary>Cut from a notable tree: its wood keeps the giant's effort, and rounds too heavy to stand are split where they lie.</summary>
        public bool giant;
        /// <summary>A round short enough to split and too heavy to stand on end (a giant's, or a thick forest trunk's): the stone axe splits it lying down.</summary>
        public bool SplitsLying => !Upright && !stump && Length <= TimberRules.MaxSplitLength + .0001f && Thickness > TimberRules.MaxCarryThickness;
        public float Thickness => TimberRules.Thickness(Radius((y0 + y1) * .5f) * Scale, sweep);
        public int CrownNeed => TimberRules.CrownBlow * (giant ? Mathf.RoundToInt(height * Scale * 3) : Mathf.Clamp(2 + Mathf.RoundToInt(height * Scale / 4), 3, 6));

        public void Build(Material bark, Material wood)
        {
            filter = gameObject.AddComponent<MeshFilter>();
            gameObject.AddComponent<MeshRenderer>().sharedMaterials = yard ? yard.MaterialsFor(species, 2 * Radius(y0) * Scale) : new[] { bark, wood, wood };
            capsule = gameObject.AddComponent<CapsuleCollider>(); capsule.sharedMaterial = Grip;
            Rebuild();
        }

        static PhysicMaterial grip;
        /// <summary>Bark bites into the ground: a log slides and rolls a little, then stops.</summary>
        static PhysicMaterial Grip => grip ? grip : grip = new PhysicMaterial("Timber") { dynamicFriction = .9f, staticFriction = 1, bounciness = 0, frictionCombine = PhysicMaterialCombine.Maximum, bounceCombine = PhysicMaterialCombine.Minimum };

        void OnCollisionEnter(Collision hit)
        {
            // down on something: the branches and the rough bark drag it to a stop instead of letting a round trunk roll on
            if (body && !hinge && !hit.collider.GetComponentInParent<PlayerMotor>()) { body.angularDrag = 6; body.drag = .6f; }
            PlayerContact(hit, true);
        }
        void PlayerContact(Collision hit, bool impact)
        {
            var health = hit.collider.GetComponentInParent<AnatomicalHealth>();
            if (!body || body.isKinematic || !health || !health.hasStateAuthority || health.IsDead) return;
            foreach (var contact in hit.contacts)
            {
                BodyPartHitbox closest = null; float distance = float.MaxValue;
                foreach (var box in health.GetComponentsInChildren<BodyPartHitbox>())
                {
                    var col = box.GetComponent<Collider>(); if (!col) continue;
                    float d = (col.ClosestPoint(contact.point) - contact.point).sqrMagnitude;
                    if (d < distance) { distance = d; closest = box; }
                }
                if (!closest) continue;
                var key = (health, closest.part);
                Vector3 velocity = lastVelocity + Vector3.Cross(lastAngular, contact.point - body.worldCenterOfMass);
                if (body.GetPointVelocity(contact.point).y < velocity.y) velocity = body.GetPointVelocity(contact.point);
                float speed = velocity.magnitude;
                if (velocity.y > -1.2f || !DirectlyAbove(closest.GetComponent<Collider>().bounds.center, Point(y0), Point(y1))) continue;
                if (impact && speed >= 1.5f && (!struck.TryGetValue(key, out float when) || Time.time - when >= .6f))
                {
                    struck[key] = Time.time;
                    Combat.Strike(health, closest.part, ItemId.None, ImpactDamage(body.mass, speed), contact.point);
                }
            }
        }

        /// <summary>Redraws the surface from the cuts, and fits the collider.</summary>
        public void Rebuild()
        {
            if (untouchedLog)
            {
                untouchedLog.SetActive(false);
                Destroy(untouchedLog);
                untouchedLog = null;
                filter.GetComponent<MeshRenderer>().enabled = true;
            }
            var cuts = new List<TrunkCut>(ends);
            foreach (var pair in cutting) cuts.Add(Kerf(pair.Key, pair.Value));
            var bark = new MeshBuilder(); var wood = new MeshBuilder(); var grain = new MeshBuilder();
            TrunkShape.Section(bark, wood, r0, r1, height, y0, y1, cuts, a0, sweep, !stump, true, grain, CutWood.Known(species));
            var mesh = MeshBuilder.Join(stump ? "Stump" : "Timber", bark, wood, grain);
            if (filter.sharedMesh) Destroy(filter.sharedMesh);
            filter.sharedMesh = mesh;
            float r = Radius((y0 + y1) * .5f);
            capsule.direction = 1; capsule.center = new Vector3(0, (y0 + y1) * .5f, 0);
            capsule.radius = r * .92f; capsule.height = Mathf.Max(y1 - y0, 2 * r);
            // a slice is not round: it is hit and rests on its own shape (a slice of up to a half is convex)
            capsule.enabled = !Sector;
            if (Sector)
            {
                if (!slice) { slice = gameObject.AddComponent<MeshCollider>(); slice.convex = true; slice.sharedMaterial = Grip; }
                slice.sharedMesh = null; slice.sharedMesh = mesh;
            }
        }
        MeshCollider slice;

        internal void ShowUntouchedLog(GameObject visual)
        {
            untouchedLog = visual;
            visual.transform.SetParent(transform, true);
            filter.GetComponent<MeshRenderer>().enabled = false;
            capsule.enabled = false;
        }

        // ------------------------------------------------------------------ the crown, while it is still on
        /// <summary>The crown's meshes are in the tree's frame; <paramref name="treeBase"/> and <paramref name="trunkRot"/> place the trunk in it.</summary>
        public void TakeCrown(GameObject holder, Vector3 treeBase, Quaternion trunkRot, bool rounded)
        {
            crown = holder; crownBase = treeBase; crownRot = trunkRot;
            crownParts = holder.GetComponentsInChildren<MeshFilter>();
            crownRest = new Vector3[crownParts.Length][];
            for (int i = 0; i < crownParts.Length; i++) { var m = crownParts[i].mesh; crownRest[i] = m.vertices; } // private copies
            if (rounded) Ball(); // a broadleaf's crown props the trunk off the ground
        }

        void Ball() { ball = gameObject.AddComponent<SphereCollider>(); ball.center = new Vector3(0, height + .3f, 0); ball.radius = 1.1f; ball.sharedMaterial = Grip; }

        /// <summary>The crown moves to this half of a piece that was cut through.</summary>
        public void AdoptCrown(TimberPiece from)
        {
            crown = from.crown; crownParts = from.crownParts; crownRest = from.crownRest; crownBase = from.crownBase; crownRot = from.crownRot; crownHits = from.crownHits;
            crown.transform.SetParent(transform, true);
            if (from.ball) Ball();
            from.crown = null; from.crownParts = null; from.crownRest = null;
        }

        public bool Leafy { get { if (crownParts != null) foreach (var p in crownParts) if (p && p.name != "Crown") return true; return false; } }

        /// <summary>Draws the branches in toward the trunk as the crown is cut away, 0..1.</summary>
        public void Strip(float k)
        {
            if (!crown) return;
            var inv = Quaternion.Inverse(crownRot);
            for (int i = 0; i < crownParts.Length; i++)
            {
                var rest = crownRest[i]; var moved = new Vector3[rest.Length];
                for (int v = 0; v < rest.Length; v++)
                {
                    var q = inv * (rest[v] - crownBase); q.x *= 1 - .6f * k; q.z *= 1 - .6f * k; q.y -= (q.y - crownStart) * .25f * k;
                    moved[v] = crownBase + crownRot * q;
                }
                var mesh = crownParts[i].sharedMesh; mesh.vertices = moved; mesh.RecalculateNormals(); mesh.RecalculateBounds();
            }
        }

        public void DropCrown()
        {
            if (crownParts != null) foreach (var p in crownParts) if (p) Destroy(p.sharedMesh);
            if (crown) Destroy(crown);
            if (ball) Destroy(ball);
            crown = null; crownParts = null; ball = null;
        }

        // ------------------------------------------------------------------ falling and coming to rest
        public void Fall(float mass, Vector3 pivot, Vector3 axis, IEnumerable<Collider> dodge)
        {
            body = gameObject.AddComponent<Rigidbody>(); body.mass = mass; body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; body.angularDrag = .4f;
            fellUp = transform.up; fellAxis = axis;
            hinge = gameObject.AddComponent<HingeJoint>(); hinge.autoConfigureConnectedAnchor = true;
            hinge.anchor = transform.InverseTransformPoint(pivot); hinge.axis = transform.InverseTransformDirection(axis);
            body.angularVelocity = axis * Giving; // the last fibres give: a slow lean that gravity takes over
            Dodge(dodge);
        }

        /// <summary>Loose again: after a cut, or a support taken from under it.</summary>
        public void Loosen(Vector3 velocity)
        {
            if (!body) { body = gameObject.AddComponent<Rigidbody>(); body.interpolation = RigidbodyInterpolation.Interpolate; }
            body.mass = Data.Mass;
            body.isKinematic = false; body.velocity = velocity; body.angularDrag = 6; body.drag = .6f; body.WakeUp();
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Settled = false; still = 0; restBlend = -1;
        }

        void Dodge(IEnumerable<Collider> colliders)
        {
            var list = new List<Collider>(); var mine = GetComponents<Collider>();
            foreach (var c in colliders) { if (!c) continue; list.Add(c); foreach (var m in mine) Physics.IgnoreCollision(m, c, true); }
            ignored = list.ToArray();
        }

        void FixedUpdate()
        {
            Crush();
            if (!body || body.isKinematic) return;
            if (hinge && Vector3.Angle(transform.up, fellUp) > 28) { Destroy(hinge); hinge = null; } // past the tipping point it leaves the stump
            // one that grew leaning the other way would swing back, find its balance and stand there asleep: the cut keeps giving until it goes
            if (hinge && Vector3.Dot(body.angularVelocity, fellAxis) < Giving) body.angularVelocity = fellAxis * Giving;
            // rolling about its own axis counts by how fast the bark moves: a thin trunk creeping down a slope spins fast and would never stop
            float roll = Vector3.Dot(body.angularVelocity, transform.up), bark = Mathf.Abs(roll) * Radius((y0 + y1) * .5f) * Scale;
            bool calm = !hinge && body.velocity.sqrMagnitude < RestSpeed * RestSpeed && bark < RestSpeed && (body.angularVelocity - roll * transform.up).sqrMagnitude < RestSpin * RestSpin;
            still = calm ? still + Time.fixedDeltaTime : 0;
            if (still > RestTime && Resting()) Settle();
            if (transform.position.y < -1000) Destroy(gameObject);
        }

        readonly Dictionary<(AnatomicalHealth, BodyPart), float> struck = new Dictionary<(AnatomicalHealth, BodyPart), float>();
        readonly HashSet<(AnatomicalHealth, BodyPart)> touching = new HashSet<(AnatomicalHealth, BodyPart)>();
        Vector3 lastVelocity, lastAngular, previousA, previousB; bool sampled;
        public static float ImpactDamage(float mass, float speed) => speed < 1.5f ? 0 : Mathf.Min(150, .5f * mass * speed * speed / 100);
        bool DirectlyAbove(Vector3 point, Vector3 a, Vector3 b)
        {
            Vector3 axis = b - a, flat = Vector3.ProjectOnPlane(axis, Vector3.up);
            float t = flat.sqrMagnitude > .001f ? Mathf.Clamp01(Vector3.Dot(Vector3.ProjectOnPlane(point - a, Vector3.up), flat) / flat.sqrMagnitude) : .5f;
            Vector3 nearest = a + axis * t;
            float width = Mathf.Max(Radius(y0), Radius(y1)) * Scale * .65f + .03f;
            return nearest.y >= point.y && Vector3.ProjectOnPlane(nearest - point, Vector3.up).sqrMagnitude <= width * width;
        }
        void Crush()
        {
            if (!body || stump) return;
            if (body.isKinematic) { sampled = false; lastVelocity = lastAngular = Vector3.zero; return; }
            Vector3 a = Point(y0), b = Point(y1);
            float radius = Mathf.Max(Radius(y0), Radius(y1)) * Scale;
            float inset = Mathf.Min(radius, Length * .5f);
            a += transform.up * inset; b -= transform.up * inset;
            touching.Clear();
            int steps = sampled ? Mathf.Clamp(Mathf.CeilToInt(Mathf.Max((a - previousA).magnitude, (b - previousB).magnitude) / Mathf.Max(.05f, radius)), 1, 32) : 1;
            for (int step = steps; step >= 1; step--)
            {
                Vector3 from = sampled ? Vector3.Lerp(previousA, a, step / (float)steps) : a;
                Vector3 to = sampled ? Vector3.Lerp(previousB, b, step / (float)steps) : b;
                foreach (var col in Physics.OverlapCapsule(from, to, radius, ~0, QueryTriggerInteraction.Collide))
                {
                    var box = col.GetComponent<BodyPartHitbox>();
                    if (!box || !box.owner || !box.owner.hasStateAuthority || box.owner.IsDead || !touching.Add((box.owner, box.part))) continue;
                    var key = (box.owner, box.part); Vector3 point = col.bounds.center;
                    Vector3 velocity = body.isKinematic ? Vector3.zero : body.GetPointVelocity(point);
                    float speed = velocity.magnitude;
                    if (velocity.y > -1.2f || !DirectlyAbove(point, from, to)) continue;
                    if (speed >= 1.5f && (!struck.TryGetValue(key, out float when) || Time.time - when >= .6f))
                    {
                        struck[key] = Time.time;
                        Combat.Strike(box.owner, box.part, ItemId.None, ImpactDamage(body.mass, speed), point, false, velocity.normalized * Mathf.Min(25, body.mass * speed));
                    }
                }
            }
            previousA = a; previousB = b; sampled = true;
            lastVelocity = body.isKinematic ? Vector3.zero : body.velocity; lastAngular = body.isKinematic ? Vector3.zero : body.angularVelocity;
        }

        /// <summary>Something solid lies under its middle: the ground, a rock, another log.</summary>
        bool Resting()
        {
            var at = Centre; float r = Radius((y0 + y1) * .5f) * Scale;
            foreach (var hit in Physics.RaycastAll(at + Vector3.up * .05f, Vector3.down, r + 1.2f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider.attachedRigidbody != body && !hit.collider.GetComponentInParent<PlayerMotor>()) return true;
            return false;
        }

        void Settle()
        {
            body.velocity = body.angularVelocity = Vector3.zero; body.isKinematic = true; body.Sleep(); Settled = true; still = 0;
            if (ignored != null) { var mine = GetComponents<Collider>(); foreach (var c in ignored) if (c) foreach (var m in mine) Physics.IgnoreCollision(m, c, false); ignored = null; }
            yard.Settled(this);
        }

        /// <summary>The host's word on where it came to rest; eased into rather than jumped to.</summary>
        public void RestAt(Vector3 position, Quaternion rotation)
        {
            if (hinge) { Destroy(hinge); hinge = null; }
            if (body) body.isKinematic = true;
            restFrom = transform.position; restFromRot = transform.rotation; restTo = position; restToRot = rotation; restBlend = 0;
            Settled = true;
        }

        void Update()
        {
            if (restBlend >= 0)
            {
                restBlend = Mathf.Min(1, restBlend + Time.deltaTime / .4f); float k = Mathf.SmoothStep(0, 1, restBlend);
                transform.SetPositionAndRotation(Vector3.Lerp(restFrom, restTo, k), Quaternion.Slerp(restFromRot, restToRot, k));
                if (restBlend >= 1) restBlend = -1;
            }
            if (pickup != null && (body && !body.isKinematic || restBlend >= 0)) pickup.position = Centre;
        }

        /// <summary>The point on its axis nearest a view ray.</summary>
        public Vector3 Nearest(Ray view)
        {
            Vector3 a = Point(y0), b = Point(y1), d = b - a; float len = d.magnitude; if (len < 1e-4f) return a; d /= len;
            var w = a - view.origin; float bd = Vector3.Dot(d, view.direction), dd = Vector3.Dot(d, w), vd = Vector3.Dot(view.direction, w), den = 1 - bd * bd;
            float t = den > 1e-5f ? (bd * vd - dd) / den : 0;
            return a + d * Mathf.Clamp(t, 0, len);
        }

        /// <summary>What it is once gathered, by its size: long thick lengths are logs, short ones wood, thin ones sticks.</summary>
        public bool Collectable(out ItemId item, out int count, out string why)
        {
            item = Resource(y0, y1, HasCrown, out why);
            count = item == ItemId.None ? 0 : 1;
            return count == 1;
        }

        public const float MinLogLength = .6f, MaxLogLength = 2f;
        public bool Upright { get; internal set; }
        /// <summary>The stone axe's bit in the blow count sent with a cut: only it splits, and only it leaves clean faces.</summary>
        public const int StoneBlow = 4;
        /// <summary>Below both speeds (m/s, rad/s) for this long, a resting piece is stopped rather than left to creep.</summary>
        public const float RestSpeed = .35f, RestSpin = 1, RestTime = .4f;

        // Preview and collection share these exact thresholds. One separated object is always one item.
        public ItemId Resource(float a, float b, bool hasCrown, out string why)
        {
            why = null;
            if (stump) return ItemId.None;
            if (hasCrown) { why = "Cut the branches off first"; return ItemId.None; }
            return TimberRules.Classify((b - a) * Scale, TimberRules.Thickness(Radius((a + b) * .5f) * Scale, sweep), Sector, out why);
        }

        /// <summary>
        /// A piece standing on end can be split in two equal slices along its length, if it is not already a stick and
        /// each slice would still be thick enough to be one. <paramref name="into"/> is what each slice would be.
        /// </summary>
        public bool CanSplit(out ItemId into, out string why)
        {
            into = ItemId.None; why = null;
            if (stump || !Upright && !SplitsLying || HasCrown) { why = "Cannot be split"; return false; }
            return TimberRules.Splittable(Length, Thickness, Sector, out into, out why);
        }

        public string Describe(float a, float b, bool hasCrown)
        {
            return SectionName(a, b, hasCrown) + " · " + ((b - a) * Scale).ToString("F1") + " m";
        }

        public string SectionName(float a, float b, bool hasCrown)
        {
            var item = Resource(a, b, hasCrown, out _);
            return item == ItemId.None ? "Trunk" : Items.Get(item).name;
        }

        public string Description => Describe(y0, y1, HasCrown);
        public bool StripsCrown(float y) => HasCrown && y >= crownStart - .25f;
        public bool CutPosition(float y, out float at)
        {
            at = Mathf.RoundToInt(y / TrunkShape.Ring) * TrunkShape.Ring;
            return !float.IsNaN(y) && !float.IsInfinity(y) && at >= y0 + .3f && at <= y1 - .3f;
        }

        public bool PreviewCut(float y, out float at, out string result)
        {
            at = 0; result = null;
            if (stump || !Settled || StripsCrown(y) || !CutPosition(y, out at)) return false;
            result = SectionName(y0, at, false) + " + " + SectionName(at, y1, HasCrown);
            return true;
        }

        /// <summary>Each shave takes this much off the end nearest the blow, down to twice this length.</summary>
        public const float ShaveLength = .1f;
        /// <summary>Too near an end to cut, but long enough to shave: a loose, settled, bare piece.</summary>
        public bool CanShave => !stump && Settled && !HasCrown && Length >= 2 * ShaveLength - .0001f;

        void OnDestroy()
        {
            if (filter && filter.sharedMesh) Destroy(filter.sharedMesh);
            DropCrown();
            if (yard) yard.Forget(this);
        }
    }

    /// <summary>
    /// Felled timber: the stump left standing, the falling top, and every piece cut from it. Pieces get ids from one counter
    /// that advances the same way on every machine, because every machine applies the same cuts in the host's order.
    /// </summary>
    public sealed class TimberYard : MonoBehaviour
    {
        public const int FirstId = 1500000000;
        public ResourceField field;
        public readonly Dictionary<int, TimberPiece> pieces = new Dictionary<int, TimberPiece>();
        readonly HashSet<int> natural = new HashSet<int>();
        int nextId = FirstId;
        Material bark, wood;
        /// <summary>Set on guests: cuts go to the host instead of running here.</summary>
        public System.Action<int, float, Vector2, int, float> Request;
        /// <summary>Raised where cuts are decided, after one is applied; and when a piece comes to rest there.</summary>
        public event System.Action<int, float, Vector2, int, float> Cut;
        public event System.Action<TimberPiece> Rested;
        bool Authority => Request == null;

        public Material[] CarryMaterials => MaterialsFor(null);
        /// <summary>Bark, split grain and end grain for timber of this data's species.</summary>
        public Material[] CarryMaterialsFor(TimberData data) => data == null ? MaterialsFor(null) : MaterialsFor(data.wood, 2 * TrunkShape.Radius(data.r0, data.r1, data.height, data.y0) * data.scale);
        Material genericEnds;
        /// <summary>Bark, split grain and end grain, the submeshes of every piece and carried log, for a species (CutWood) or none.</summary>
        /// <param name="across">How thick the piece is at its thick end, in metres: it picks the size of its end picture (CutWood.Felled).</param>
        public Material[] MaterialsFor(string species, float across = 0)
        {
            Materials();
            var own = CutWood.Felled(species, wood, across);
            if (own != null) return new[] { CutWood.FelledBark(species) ?? bark, own[0], own[1] };
            if (!genericEnds) genericEnds = new Material(wood) { name = "Cut ends", mainTextureScale = new Vector2(3, 4) }; // ends now span the texture once
            return new[] { bark, wood, genericEnds };
        }
        public void Materials()
        {
            if (bark) return;
            var env = FindObjectOfType<CampsiteEnvironment>();
            bark = new Material(env.BarkMaterial) { name = "Felled bark" }; bark.SetFloat("_Wind", 0); bark.enableInstancing = false;
            wood = ResourceField.WoodMaterial(env.BarkMaterial);
        }

        TimberPiece Piece(string name, Transform frame, float scale, float r0, float r1, float height, float crownStart, float y0, float y1, bool stump)
        {
            Materials();
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(frame.position, frame.rotation); go.transform.localScale = Vector3.one * scale;
            var p = go.AddComponent<TimberPiece>(); p.id = nextId++; p.yard = this; p.stump = stump;
            p.r0 = r0; p.r1 = r1; p.height = height; p.crownStart = crownStart; p.y0 = y0; p.y1 = y1;
            pieces[p.id] = p;
            return p;
        }

        /// <summary>Promote a scattered trunk or stump to the same working timber as a felled tree.</summary>
        public void Natural(int id, Vector3 position, Quaternion rotation, float scale, GameObject prototype, bool stump)
        {
            if (!natural.Add(id)) return;
            var shape = prototype.GetComponent<CapsuleCollider>();
            float radius = shape.radius, length = stump ? shape.height : Mathf.Max(shape.height, shape.radius * 2);
            var axis = stump ? rotation : rotation * Quaternion.Euler(0, 0, -90);
            var centre = position + rotation * (shape.center * scale);
            var frame = new GameObject("Natural timber frame").transform;
            frame.SetPositionAndRotation(centre - axis * Vector3.up * (length * scale * .5f), axis);
            int counter = nextId;
            var p = Piece(stump ? "Stump" : "Fallen tree", frame, scale, radius, radius * .8f, length, length, 0, length, stump);
            pieces.Remove(p.id); nextId = counter; p.id = id; pieces[id] = p;
            p.full = length; p.Build(bark, wood);
            var visual = Instantiate(prototype, position, rotation);
            visual.transform.localScale = Vector3.one * scale;
            visual.SetActive(true);
            p.ShowUntouchedLog(visual);
            if (stump)
            {
                int hits = Mathf.RoundToInt(TimberRules.Effort(radius * scale) * TimberRules.StumpShare);
                field.sources.Add(new ResourceField.Source { id = id, position = position, radius = radius * scale, item = ItemId.Wood,
                    remaining = hits, yield = hits, verb = "Break", label = "Stump", visual = p.gameObject, punch = true, timber = p, felled = new ItemStack[0] });
            }
            else { p.Loosen(Vector3.zero); p.RestAt(p.transform.position, p.transform.rotation); Offer(p); }
            Destroy(frame.gameObject);
        }

        public void Adopt(LandmarkLog log)
        {
            int id = log.sourceId;
            if (!natural.Add(id)) return;
            Vector3 start = log.transform.TransformPoint(log.start);
            Vector3 end = log.transform.TransformPoint(log.end);
            float scale = log.transform.lossyScale.x, length = Vector3.Distance(start, end) / scale;
            var frame = new GameObject("Landmark timber frame").transform;
            frame.SetPositionAndRotation(start, Quaternion.FromToRotation(Vector3.up, end - start));
            var p = Fixed(id, () => Piece(log.name, frame, scale, log.r0, log.r1, length, length, 0, length, false));
            p.Build(bark, wood);
            p.ShowUntouchedLog(log.gameObject);
            p.RestAt(start, frame.rotation);
            Offer(p);
            Destroy(frame.gameObject);
        }

        /// <summary>The notch has gone deep enough: leave the stump, and let the top go over toward the notch.</summary>
        public void Fell(ResourceField.Source tree, TrunkShape shape, TrunkCut notch, bool clean = false)
        {
            // the faces keep exactly the deformation the chopping made
            var face = notch;
            var root = tree.visual.transform; float scale = root.lossyScale.x;
            TreeLod.Strip(root);
            foreach (var c in root.GetComponentsInChildren<Collider>()) c.enabled = false;
            var frame = new GameObject("Trunk frame").transform;
            frame.SetPositionAndRotation(root.TransformPoint(shape.basePos), root.rotation * shape.rot);

            // a notable tree's two pieces take ids of their own (see LandmarkWorld.StumpId) so a saved felling restores identically everywhere
            bool giant = tree.landmark != null;
            var kind = CutWood.Of(root.Find("Tree Bark") ? root.Find("Tree Bark").GetComponent<Renderer>().sharedMaterial : null);
            var stump = giant ? Fixed(LandmarkWorld.StumpId(tree.id), () => Piece("Stump", frame, scale, shape.r0, shape.r1, shape.height, shape.crownStart, 0, notch.y, true))
                : Piece("Stump", frame, scale, shape.r0, shape.r1, shape.height, shape.crownStart, 0, notch.y, true);
            stump.species = kind; stump.giant = giant; stump.ends.Add(face); stump.full = notch.y; stump.Build(bark, wood);
            var top = giant ? Fixed(LandmarkWorld.TopId(tree.id), () => Piece("Felled " + root.name, frame, scale, shape.r0, shape.r1, shape.height, shape.crownStart, notch.y, shape.height, false))
                : Piece("Felled tree", frame, scale, shape.r0, shape.r1, shape.height, shape.crownStart, notch.y, shape.height, false);
            top.species = kind; top.giant = giant; top.ends.Add(face); top.Build(bark, wood);

            // the crown and the branches growing from the trunk go with the top
            var crown = new GameObject("Crown").transform; crown.SetParent(root, false);
            var barkPart = root.Find("Tree Bark");
            if (barkPart)
            {
                crown.gameObject.AddComponent<MeshFilter>().sharedMesh = Branches(barkPart.GetComponent<MeshFilter>().sharedMesh, shape.trunkVerts);
                crown.gameObject.AddComponent<MeshRenderer>().sharedMaterial = bark;
            }
            var roots = root.Find("Stump Roots"); if (roots) roots.SetParent(stump.transform, true); // a notable tree's root flare stays with its stump
            CapRoots(stump, RootTop(notch)); // the roots the notch went through go with the top
            for (int i = root.childCount - 1; i >= 0; i--) { var child = root.GetChild(i); if (child != barkPart && child != crown) child.SetParent(crown, true); }
            crown.SetParent(top.transform, true);
            top.TakeCrown(crown.gameObject, shape.basePos, shape.rot, shape.crownStart >= shape.height * .9f);

            float r = shape.Radius(notch.y) * scale; var toward = frame.rotation * new Vector3(notch.toward.x, 0, notch.toward.y);
            var pivot = frame.TransformPoint(new Vector3(notch.toward.x, 0, notch.toward.y) * shape.Radius(notch.y) * (1 - notch.depth) + Vector3.up * notch.y);
            float mass = top.Data.Mass;
            var dodge = new List<Collider>(stump.GetComponents<Collider>());
            top.Fall(mass, pivot, Vector3.Cross(frame.up, toward).normalized, dodge);

            Destroy(frame.gameObject); Destroy(root.gameObject);
            // the stump stays a strikable source under the tree's own id
            int hits = Mathf.Max(1, Mathf.RoundToInt(tree.yield * (giant ? TimberRules.GiantStumpShare : TimberRules.StumpShare)));
            field.sources.Add(new ResourceField.Source
            {
                id = tree.id, position = tree.position, radius = tree.radius, item = ItemId.Wood, remaining = hits, yield = hits,
                verb = "Break", label = giant ? tree.label + " stump" : "Stump", visual = stump.gameObject, punch = true, timber = stump, felled = new ItemStack[0],
                landmark = tree.landmark,
            });
        }

        /// <summary>The bark mesh's branches only: everything after the trunk, which a notch never moves.</summary>
        static Mesh Branches(Mesh bark, int trunkVerts)
        {
            var v = bark.vertices; var n = bark.normals; var uv = bark.uv; var c = bark.colors;
            var map = new Dictionary<int, int>(); var verts = new List<Vector3>(); var normals = new List<Vector3>(); var uvs = new List<Vector2>(); var colors = new List<Color>(); var tris = new List<int>();
            var source = new List<int>(); for (int s = 0; s < bark.subMeshCount; s++) source.AddRange(bark.GetTriangles(s));
            for (int t = 0; t + 2 < source.Count; t += 3)
            {
                if (source[t] < trunkVerts || source[t + 1] < trunkVerts || source[t + 2] < trunkVerts) continue;
                for (int k = 0; k < 3; k++)
                {
                    int i = source[t + k];
                    if (!map.TryGetValue(i, out int j)) { j = map[i] = verts.Count; verts.Add(v[i]); normals.Add(n[i]); uvs.Add(uv.Length > i ? uv[i] : Vector2.zero); colors.Add(c.Length > i ? c[i] : Color.white); }
                    tris.Add(j);
                }
            }
            var mesh = new Mesh { name = "Branches" }; mesh.SetVertices(verts); mesh.SetNormals(normals); mesh.SetUVs(0, uvs); mesh.SetColors(colors); mesh.SetTriangles(tris, 0);
            return mesh;
        }

        public void Forget(TimberPiece p)
        {
            if (pieces.TryGetValue(p.id, out var known) && known == p) pieces.Remove(p.id);
            if (p.pickup != null && field) field.sources.Remove(p.pickup);
        }

        public bool StandPosition(Vector3 at, TimberData data, out Vector3 bottom)
        {
            bottom = at;
            if (!Finite(at) || data.Length < TimberRules.MinStand - .0001f || !TimberRules.Splittable(data.Length, data.Thickness, data.Sweep < 359.5f, out _, out _)) return false;
            if (!Physics.Raycast(at + Vector3.up * .65f, Vector3.down, out var hit, 1.9f, ~0, QueryTriggerInteraction.Ignore)
                || hit.normal.y < .85f || hit.collider.GetComponentInParent<PlayerMotor>() || hit.collider.GetComponentInParent<TimberPiece>()) return false;
            bottom.y = hit.point.y;
            float radius = Mathf.Max(data.r0, data.r1) * data.scale;
            var half = new Vector3(radius, data.Length * .5f - .025f, radius);
            return !Physics.CheckBox(bottom + Vector3.up * (data.Length * .5f + .025f), half, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        }

        /// <summary>A log let go lying down starts this far over the point it is dropped at.</summary>
        public const float DropHeight = .8f;
        public void Drop(int id, Vector3 at, TimberData data, bool upright = false)
        {
            Materials();
            var frame = new GameObject("Dropped timber frame").transform;
            var rotation = upright ? Quaternion.identity : Quaternion.FromToRotation(Vector3.up, Vector3.right);
            float pivot = upright ? data.y0 : (data.y0 + data.y1) * .5f;
            frame.SetPositionAndRotation(at + Vector3.up * (upright ? 0 : DropHeight) - rotation * Vector3.up * (pivot * data.scale), rotation);
            // Dropping is not a cut: it must not consume deterministic cut IDs on just one machine.
            int counter = nextId;
            var p = Piece("Dropped log", frame, data.scale, data.r0, data.r1, data.height, data.height, data.y0, data.y1, false);
            pieces.Remove(p.id); nextId = counter; p.id = id; pieces[id] = p;
            if (data.cuts != null) p.ends.AddRange(data.cuts);
            p.a0 = data.a0; p.sweep = data.Sweep; p.species = data.wood;
            p.Build(bark, wood);
            p.Upright = upright;
            if (upright) { p.RestAt(p.transform.position, p.transform.rotation); Offer(p); }
            else p.Loosen(Vector3.zero);
            Destroy(frame.gameObject);
        }

        // ------------------------------------------------------------------ resting, and what can be gathered
        public void Settled(TimberPiece p)
        {
            Offer(p);
            if (Authority) Rested?.Invoke(p);
        }

        /// <summary>A guest: the host says where a piece lies.</summary>
        public void Rest(int id, Vector3 position, Quaternion rotation)
        {
            if (!pieces.TryGetValue(id, out var p) || !Finite(position)) return;
            p.RestAt(position, Quaternion.Normalize(rotation)); Offer(p);
        }

        /// <summary>Planets: a piece that has come round the planet since it was dropped moves to its nearest copy, with its pickup or stump.</summary>
        public void Recopy()
        {
            foreach (var p in pieces.Values)
            {
                if (!p || !World.Current.Recopy(p.transform.position, out var m)) continue;
                var was = p.transform.position;
                p.transform.SetPositionAndRotation(m.to, m.Rotation(p.transform.rotation));
                p.OriginMoved(m.to - was);
                foreach (var s in field.sources) if (s.timber == p) s.position = m.Point(s.position);
            }
        }

        /// <summary>The ground was worked: a stump goes with it; a trunk or log over it loses its rest and falls again, where the authority decides.</summary>
        internal void Reworked(System.Func<Vector3, float> by, System.Func<Vector3, float, bool> near)
        {
            foreach (var p in new List<TimberPiece>(pieces.Values))
            {
                if (!p || !near(p.Centre, p.Length * .5f + .5f)) continue;
                var foot = p.stump ? p.Point(p.y0) : p.Centre; float up = by(foot);
                if (p.stump)
                {
                    if (up == 0) continue; p.transform.position += Vector3.up * up; p.OriginMoved(Vector3.up * up);
                    foreach (var s in field.sources) if (s.timber == p) s.position += Vector3.up * up;
                    if (Authority) Rested?.Invoke(p); continue;
                }
                if (!p.Settled || !Authority || p.Upright) continue;
                if (up > 0) p.transform.position += Vector3.up * up; p.Loosen(Vector3.zero);
            }
        }

        /// <summary>A piece's pickup, offering it now if it has not come to rest here yet.</summary>
        public ResourceField.Source Pickup(int id) { if (!pieces.TryGetValue(id, out var p)) return null; Offer(p); return p.pickup; }

        /// <summary>A piece small enough to carry becomes a pickup under its own id.</summary>
        void Offer(TimberPiece p)
        {
            if (p.pickup != null || !p.Collectable(out var item, out int count, out _)) return;
            p.pickup = new ResourceField.Source
            {
                id = p.id, position = p.Centre, radius = Mathf.Max(.3f, p.Length * .45f), item = item, remaining = count, yield = count,
                gatherTime = item == ItemId.Log ? 1.1f : .65f, verb = "Pick up", label = Items.Get(item).name, visual = p.gameObject, timber = p,
            };
            field.sources.Add(p.pickup);
        }

        // ------------------------------------------------------------------ the save file
        public int NextId => nextId;
        /// <summary>Scattered trunks and stumps that were cut up or carried off; they must not lie there again.</summary>
        public IEnumerable<int> NaturalGone { get { foreach (int id in natural) if (!pieces.ContainsKey(id)) yield return id; } }

        /// <summary>Every piece that is not simply lying where the world put it. Landmarks keep their own (LandmarkWorld).</summary>
        public List<TimberRecord> Capture()
        {
            var list = new List<TimberRecord>(); var stumps = new Dictionary<TimberPiece, ResourceField.Source>();
            foreach (var s in field.sources) if (s.IsStump) stumps[s.timber] = s;
            foreach (var p in pieces.Values)
            {
                if (!p || field.Landmarks && field.Landmarks.Owns(p.id)) continue;
                if (natural.Contains(p.id) && p.cutting.Count == 0 && p.y0 <= 0 && p.y1 >= (p.stump ? p.full : p.height)) continue;
                var data = p.Data; data.cuts = p.ends.ToArray();
                var r = new TimberRecord { id = p.id, data = data, at = p.transform.position, turn = p.transform.rotation, crownStart = p.crownStart, full = p.full, stump = p.stump,
                    upright = p.Upright, giant = p.giant, settled = p.Settled, crown = p.HasCrown, leafy = p.HasCrown && p.Leafy };
                foreach (var c in p.cutting) r.cutting.Add(new TimberKerf { ring = c.Key, hits = c.Value.hits, toward = c.Value.toward, clean = c.Value.clean });
                if (p.stump) { if (!stumps.TryGetValue(p, out var s)) continue; r.source = s.id; r.left = s.remaining; r.effort = s.yield; }
                list.Add(r);
            }
            return list;
        }

        /// <summary>Puts saved timber back, in the same order and with the same ids on every machine of a shared world.</summary>
        public void Restore(List<TimberRecord> saved, int next)
        {
            nextId = Mathf.Max(nextId, next);
            if (saved == null) return;
            foreach (var r in saved)
            {
                var d = r?.data; if (d == null || d.r0 <= 0 || d.height <= 0 || d.y1 <= d.y0 || !Finite(r.at) || pieces.ContainsKey(r.id)) continue;
                var frame = new GameObject("Saved timber frame").transform; frame.SetPositionAndRotation(r.at, Quaternion.Normalize(r.turn));
                var p = Fixed(r.id, () => Piece(r.stump ? "Stump" : "Timber", frame, d.scale, d.r0, d.r1, d.height, r.crownStart, d.y0, d.y1, r.stump));
                Destroy(frame.gameObject);
                if (r.id > 0 && r.id < FirstId) natural.Add(r.id);
                p.species = d.wood; p.full = r.full; p.giant = r.giant; p.Upright = r.upright; p.a0 = d.a0; p.sweep = d.Sweep;
                if (d.cuts != null) p.ends.AddRange(d.cuts);
                if (r.cutting != null) foreach (var c in r.cutting) p.cutting[c.ring] = (c.hits, c.toward, c.clean);
                p.Build(bark, wood);
                if (r.stump)
                    field.sources.Add(new ResourceField.Source { id = r.source, position = r.at, radius = p.Radius(0) * d.scale, item = ItemId.Wood, remaining = Mathf.Max(1, r.left), yield = Mathf.Max(1, r.effort),
                        verb = "Break", label = "Stump", visual = p.gameObject, punch = true, timber = p, felled = new ItemStack[0] });
                else
                {
                    if (r.crown) Strew(p, r.leafy);
                    if (r.settled) { p.Loosen(Vector3.zero); p.RestAt(p.transform.position, p.transform.rotation); Offer(p); } else p.Loosen(Vector3.zero);
                }
            }
        }

        // ------------------------------------------------------------------ cutting
        /// <summary>The loose timber (not a stump) the view rests on within reach, and where.</summary>
        public TimberPiece Aimed(Ray view, Vector3 origin, float reach, out Vector3 point)
        {
            point = default; TimberPiece found = null; float best = float.MaxValue;
            foreach (var hit in Physics.RaycastAll(view, 12, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.distance >= best || hit.collider.GetComponentInParent<PlayerMotor>()) continue;
                best = hit.distance; found = hit.collider.GetComponentInParent<TimberPiece>(); point = hit.point;
            }
            if (!found || found.stump) return null;
            var flat = point - origin; flat.y = 0;
            return flat.magnitude <= reach + .9f && Mathf.Abs(point.y - origin.y) < 2.2f ? found : null;
        }

        /// <summary>This player's blow landed on a piece at a point. Returns false if it can not be worked yet.</summary>
        public bool Strike(TimberPiece p, Vector3 point, Vector3 from, int hits, float keen = 1)
        {
            if (!p || !p.Settled) return false;
            if ((p.Upright || p.SplitsLying) && (hits & TimberPiece.StoneBlow) == 0) return false; // only the stone axe splits
            var local = p.transform.InverseTransformPoint(point);
            var side = p.transform.InverseTransformDirection(from + Vector3.up - point); var toward = new Vector2(side.x, side.z);
            toward = toward.sqrMagnitude > 1e-4f ? toward.normalized : Vector2.right;
            if (Request != null) Request(p.id, local.y, toward, hits, keen);
            else Apply(p.id, local.y, toward, hits, keen);
            return true;
        }

        // a lead-hand blow (2) is the full attack, the other hand's (1) half of it
        static int Amount(bool stone, int hits, float keen) => TimberRules.Power(stone ? ItemId.StoneAxe : ItemId.HandAxe, keen) * Mathf.Clamp(hits & 3, 1, 2) / 2;

        /// <summary>The effort a blow at <paramref name="point"/> is about to put into a piece; 0 for a split or a shave. Ask before <see cref="Strike"/>.</summary>
        public int Dealt(TimberPiece p, Vector3 point, int hits, float keen)
        {
            if (!p || !p.Settled || p.Upright || p.SplitsLying) return 0;
            float y = p.transform.InverseTransformPoint(point).y; int amount = Amount((hits & TimberPiece.StoneBlow) != 0, hits, keen);
            if (p.StripsCrown(y)) return Mathf.Clamp(p.CrownNeed - p.crownHits, 0, amount);
            if (!p.CutPosition(y, out float at)) return 0;
            p.cutting.TryGetValue(Mathf.RoundToInt(at / TrunkShape.Ring), out var cut);
            return Mathf.Clamp(p.Need(at) - cut.hits, 0, amount);
        }

        /// <summary>A blow on piece <paramref name="id"/> at height y: strips the crown, deepens a cut, or cuts through.</summary>
        public bool Apply(int id, float y, Vector2 toward, int hits, float keen = 1)
        {
            if (!pieces.TryGetValue(id, out var p) || p.stump || float.IsNaN(y) || float.IsNaN(toward.x) || float.IsNaN(toward.y)) return false;
            if (Authority && !p.Settled) return false;
            bool stone = (hits & TimberPiece.StoneBlow) != 0; int sent = hits;
            hits = Mathf.Clamp(hits & 3, 1, 2); toward = toward.sqrMagnitude > 1e-4f ? toward.normalized : Vector2.right;
            if (p.Upright || p.SplitsLying)
            {
                // the same on every machine: the piece turns into its two slices where it stands
                if (!stone || !p.CanSplit(out _, out _)) return false;
                SplitLengthwise(p, toward);
                Raise(id, y, toward, sent, keen);
                return true;
            }
            if (p.StripsCrown(y))
            {
                p.crownHits += Amount(stone, hits, keen);
                if (p.crownHits >= p.CrownNeed) Delimb(p); else p.Strip(p.crownHits / (float)p.CrownNeed);
                Raise(id, y, toward, sent, keen); return true;
            }
            if (!p.CutPosition(y, out float at))
            {
                if (!p.CanShave) return false;
                Shave(p, y); Raise(id, y, toward, sent, keen); return true;
            }
            int ring = Mathf.RoundToInt(at / TrunkShape.Ring);
            bool fresh = !p.cutting.TryGetValue(ring, out var cut);
            cut.hits += Amount(stone, hits, keen);
            if (cut.toward == default) cut.toward = toward;
            cut.clean = (fresh || cut.clean) && stone;
            p.cutting[ring] = cut;
            if (cut.hits >= p.Need(at)) Split(p, ring); else p.Rebuild();
            Raise(id, y, toward, sent, keen);
            return true;
        }

        /// <summary>
        /// A piece standing on end splits down its length into two equal slices. A whole trunk splits along the line the
        /// blow came from; a slice splits through its middle, so halves give quarters and quarters give eighths. Each slice
        /// keeps the original's dimensions, bark and surface, stays upright, and eases apart from the other.
        /// </summary>
        void SplitLengthwise(TimberPiece p, Vector2 toward)
        {
            float start = p.Sector ? p.a0 : Mathf.Round(Mathf.Atan2(toward.y, toward.x) * Mathf.Rad2Deg / 15) * 15, half = p.sweep / 2;
            var position = p.transform.position; var rotation = p.transform.rotation;
            float gap = Mathf.Clamp(p.Radius((p.y0 + p.y1) * .5f) * p.Scale * .2f, .01f, .04f);
            BuildingFx.Hit(p.Point(p.y1));
            var slices = new TimberPiece[2];
            for (int i = 0; i < 2; i++)
            {
                var slice = Piece("Timber", p.transform, p.Scale, p.r0, p.r1, p.height, p.crownStart, p.y0, p.y1, false);
                slice.a0 = Mathf.Repeat(start + i * half, 360); slice.sweep = half;
                slice.ends.AddRange(p.ends);
                slice.Build(bark, wood);
                slice.Upright = p.Upright; slice.giant = p.giant; slice.species = p.species;
                float middle = (slice.a0 + half * .5f) * Mathf.Deg2Rad;
                slice.RestAt(position + p.transform.TransformDirection(new Vector3(Mathf.Cos(middle), 0, Mathf.Sin(middle))) * gap, rotation);
                slices[i] = slice;
            }
            Retire(p);
            foreach (var slice in slices) Offer(slice);
        }

        void Raise(int id, float y, Vector2 toward, int hits, float keen) { if (Authority) Cut?.Invoke(id, y, toward, hits, keen); }

        void Split(TimberPiece p, int ring)
        {
            float at = ring * TrunkShape.Ring; var through = p.cutting[ring]; p.cutting.Remove(ring);
            // a hand axe tears the end into a slanted bite; a stone axe leaves both faces flat, square to the trunk and centred on it
            var end = new TrunkCut { y = at, toward = through.toward, depth = .9f, stone = through.clean }; // the same bite the chopping left
            TimberPiece Half(float a, float b)
            {
                var half = Piece("Timber", p.transform, p.Scale, p.r0, p.r1, p.height, p.crownStart, a, b, false);
                half.a0 = p.a0; half.sweep = p.sweep; half.giant = p.giant; half.species = p.species;
                foreach (var e in p.ends) if (e.y >= a - .01f && e.y <= b + .01f) half.ends.Add(e);
                half.ends.Add(end);
                foreach (var c in p.cutting) { float y = c.Key * TrunkShape.Ring; if (y > a && y < b) half.cutting[c.Key] = c.Value; }
                half.Build(bark, wood);
                return half;
            }
            var low = Half(p.y0, at); var high = Half(at, p.y1);
            if (p.crown) high.AdoptCrown(p);
            low.Loosen(Vector3.zero); high.Loosen(Vector3.zero);
            BuildingFx.Hit(p.Point(at));
            Retire(p);
        }

        /// <summary>Too near an end to cut: 10 cm comes off the end nearest the blow, and the chips drop as thatch.</summary>
        void Shave(TimberPiece p, float y)
        {
            float step = TimberPiece.ShaveLength / p.Scale;
            bool top = y > (p.y0 + p.y1) * .5f;
            if (top) p.y1 -= step; else p.y0 += step;
            // cuts outside the new length would fail Data.Valid and reset the saved piece, so they go
            p.ends.RemoveAll(c => c.y < p.y0 || c.y > p.y1);
            foreach (var ring in new List<int>(p.cutting.Keys)) { float at = ring * TrunkShape.Ring; if (at < p.y0 || at > p.y1) p.cutting.Remove(ring); }
            Loose(ItemId.Thatch, p.Point(top ? p.y1 : p.y0) + Vector3.up * .05f, p.id % 360, 1);
            p.Rebuild();
            if (p.pickup != null) { field.sources.Remove(p.pickup); p.pickup = null; }
            Offer(p);
        }

        /// <summary>Gone now, not at the end of the frame: a second blow in the same frame must not find it.</summary>
        void Retire(TimberPiece p)
        {
            Forget(p); p.gameObject.SetActive(false); Destroy(p.gameObject);
            Retired?.Invoke(p.id);
        }

        /// <summary>A piece taken out of the world whole (a landmark's leftovers when it grows back, or a saved one long gone).</summary>
        public void Remove(int id) { if (pieces.TryGetValue(id, out var p) && p) Retire(p); natural.Remove(id); }
        /// <summary>A piece was cut through, split, broken or removed: its id is gone for good.</summary>
        public event System.Action<int> Retired;

        /// <summary>Runs <paramref name="make"/> but gives the piece a fixed id instead of the next one, so loading a saved landmark
        /// on any machine never shifts the ids every machine hands out for cuts.</summary>
        TimberPiece Fixed(int id, System.Func<TimberPiece> make)
        {
            int counter = nextId; var p = make();
            pieces.Remove(p.id); nextId = counter; p.id = id; pieces[id] = p;
            return p;
        }

        /// <summary>The crown is cut away: what was branches lies around as sticks, what was leaves as thatch.</summary>
        void Delimb(TimberPiece p)
        {
            bool leafy = p.Leafy; p.DropCrown(); p.crownHits = 0;
            Strew(p, leafy);
            BuildingFx.Hit(p.Point(p.crownStart));
            p.Rebuild(); Offer(p);
        }

        void Strew(TimberPiece p, bool leafy)
        {
            float length = (p.height - p.crownStart) * p.Scale;
            int sticks = p.giant ? Mathf.Clamp(Mathf.RoundToInt(length * 2), 10, 40) : Mathf.Clamp(Mathf.RoundToInt(length), 4, 10);
            int thatch = !leafy ? 0 : p.giant ? Mathf.Clamp(Mathf.RoundToInt(length * 1.5f), 8, 30) : Mathf.Clamp(Mathf.RoundToInt(length * .6f), 2, 8);
            var rng = new System.Random(p.id);
            var side = Vector3.Cross(p.transform.up, Vector3.up); if (side.sqrMagnitude < .01f) side = Vector3.right; side.Normalize();
            for (int i = 0; i < sticks + (thatch > 0 ? 2 : 0); i++)
            {
                bool bundle = i >= sticks; float along = Mathf.Lerp(p.crownStart, p.height, (float)rng.NextDouble());
                var at = p.Point(along) + side * ((float)rng.NextDouble() * 2.4f - 1.2f);
                Loose(bundle ? ItemId.Thatch : ItemId.Stick, at, (float)rng.NextDouble() * 360, bundle ? Mathf.CeilToInt(thatch / 2f) : 1);
            }
        }

        // ------------------------------------------------------------------ stumps
        /// <summary>A blow on a stump (its source already counted): it is beaten down, and the last blow leaves it as wood.</summary>
        public void HitStump(ResourceField.Source s)
        {
            var p = s.timber; if (!p) return;
            if (s.remaining > 0)
            {
                float k = 1 - s.remaining / (float)s.yield, top = Mathf.Max(.15f, p.full * (1 - .7f * k));
                var notch = p.ends.Count > 0 ? p.ends[0] : default;
                p.y1 = top; p.ends.Clear(); p.ends.Add(new TrunkCut { y = top, toward = notch.toward == default ? Vector2.right : notch.toward, depth = notch.depth * (1 - k) });
                p.Rebuild(); CapRoots(p, RootTop(p.ends[0])); BuildingFx.Hit(p.Point(top));
                return;
            }
            field.sources.Remove(s);
            Loose(ItemId.Wood, p.Point(0) + Vector3.up * .1f, p.id % 360, p.giant ? Mathf.Clamp(Mathf.RoundToInt(p.Radius(0) * p.Scale * 10), 6, 24) : 2);
            Retire(p);
        }

        /// <summary>How high a stump's root flare may reach under its top cut: the bottom of the cut's band, which the V reaches
        /// down to on its side, so no root ever stands above the wood (a flat cut's own height).</summary>
        static float RootTop(TrunkCut top) => top.depth > 0 ? top.y - TrunkShape.HalfWidth * (top.stone ? .8f : 1) : top.y;

        /// <summary>Cuts a stump's root flare off flat <paramref name="y"/> up its axis: PS1 Lit drops what is above (PRIMAL_NOTCH,
        /// _NotchCap) and shows the roots' cut face on the same end picture the notch showed, with the rings where they were.</summary>
        static void CapRoots(TimberPiece stump, float y)
        {
            var roots = stump.transform.Find("Stump Roots"); var r = roots ? roots.GetComponent<MeshRenderer>() : null; if (!r) return;
            var mats = r.sharedMaterials; Material m = null;
            foreach (var x in mats) if (x && x.IsKeywordEnabled("PRIMAL_NOTCH")) m = x;
            if (!m && mats.Length > 0 && mats[0])
            {
                // never notched (a restored or scattered stump): its own copy, laid on the stump's axis
                var bark = mats[0]; float across = 2 * stump.Radius(y) * stump.Scale;
                m = ResourceField.Notched(bark, across, out float span);
                for (int i = 0; i < mats.Length; i++) if (mats[i] == bark) mats[i] = m;
                r.sharedMaterials = mats;
                var t = stump.transform;
                m.SetVector("_NotchU", t.up); m.SetVector("_NotchZ", t.forward);
                Vector4 x0 = t.right; x0.w = 1 / (across * span); m.SetVector("_NotchX", x0);
            }
            if (!m) return;
            m.SetVector("_NotchO", stump.Point(Mathf.Max(0, y)));
            m.SetVector("_NotchCap", new Vector4(0, 1, 0, 0));
        }

        // ------------------------------------------------------------------ loose things that came off it
        readonly Dictionary<ItemId, Mesh> looseMeshes = new Dictionary<ItemId, Mesh>();
        void Loose(ItemId item, Vector3 at, float yaw, int count)
        {
            if (!looseMeshes.TryGetValue(item, out var mesh)) looseMeshes[item] = mesh = ItemModels.Build(item, new System.Random(7 + (int)item));
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("Loose " + Items.Get(item).name.ToLowerInvariant(), typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(transform, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh; go.GetComponent<MeshRenderer>().sharedMaterial = ItemModels.HeldMaterial(item);
                var position = at + Quaternion.Euler(0, yaw, 0) * Vector3.right * ((i - (count - 1) * .5f) * .25f);
                if (Ground(position, out float y)) position.y = y;
                go.transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw + i * 17, 0));
                field.Remember(nextId, item, position, yaw + i * 17);
                field.sources.Add(new ResourceField.Source { id = nextId++, position = position, radius = .3f, item = item, remaining = 1, yield = 1, gatherTime = .65f, verb = "Pick up", label = Items.Get(item).name, visual = go });
            }
        }

        static bool Ground(Vector3 at, out float height)
        {
            height = float.NegativeInfinity; bool any = false;
            foreach (var hit in Physics.RaycastAll(at + Vector3.up * 3, Vector3.down, 8, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<TimberPiece>() || hit.collider.GetComponentInParent<PlayerMotor>()) continue;
                if (hit.point.y > height) { height = hit.point.y; any = true; }
            }
            return any;
        }

        static bool Finite(Vector3 v) => !float.IsNaN(v.x + v.y + v.z) && !float.IsInfinity(v.x + v.y + v.z);
    }
}

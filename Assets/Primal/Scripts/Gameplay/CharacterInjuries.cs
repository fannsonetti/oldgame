using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// What the wounds in <see cref="AnatomicalHealth"/> look like: per-part bruise and blood decals, stab holes and
    /// severed limbs cut into a per-character copy of the body mesh, blood spurts and the bandaging pose.
    /// </summary>
    public sealed partial class CharacterPresentation
    {
        // metres: opening of a stab hole (centre to rim), its depth, and one repeat of the flesh texture
        const float HoleRadius = .05f, HoleDepth = .035f, FleshTile = .12f, Pulse = .75f;
        // the bone each limb comes off at, indexed by BodyPart - LeftArm. Legs part at the knee, clear of the loincloth.
        static readonly string[] CutBones = { "UpperArm.L", "UpperArm.R", "LowerLeg.L", "LowerLeg.R" };

        /// <summary>Body part being bandaged (-1 none): drives the applying animation.</summary>
        public int Treating { get; set; } = -1;
        /// <summary>The body as currently cut, and the pieces lying on the ground.</summary>
        public SkinnedMeshRenderer Body => body;
        public Mesh IntactBody => intact;
        /// <summary>Limbs this body has lost since it was last whole; the pieces themselves belong to the food world.</summary>
        public int SeveredPieces { get; private set; }
        /// <summary>Whose body this is, written on what comes off it.</summary>
        [System.NonSerialized] public string playerName;

        SkinnedMeshRenderer body;
        Mesh intact, wounded;
        Material flesh;
        int[] triangleLimb, trianglePart;
        int shownWounds, shownSevered;
        float treatWeight, nextPulse;
        int treatPart;
        ParticleSystem spray; Material sprayMaterial;
                readonly List<Spurt> spurts = new List<Spurt>();
        readonly List<Collider> hitboxes = new List<Collider>();
        // per body part, in the body mesh's rest space: centre + half length, band axis, then soaked blood + dirt
        readonly Vector4[] bandageA = new Vector4[6], bandageB = new Vector4[6], bandageC = new Vector4[6];
        float bandageUnit;
        struct Spurt { public BodyPart part; public Transform bone; public Vector3 point, direction; public int drops; }

        void InitInjuries()
        {
            body = GetComponentInChildren<SkinnedMeshRenderer>(); if (!body) return;
            intact = body.sharedMesh;
            var weights = intact.boneWeights; var triangles = intact.triangles; var rig = body.bones;
            trianglePart = new int[triangles.Length / 3];
            triangleLimb = LimbTriangles(intact, rig, bones);
            for (int t = 0; t < trianglePart.Length; t++) trianglePart[t] = AnatomyGraphic.Classify(rig[weights[triangles[t * 3]].boneIndex0]);
        }

        bool[] Chain(int limb) => ChainOf(body.bones, bones, limb);

        static bool[] ChainOf(Transform[] rig, Dictionary<string, Transform> bones, int limb)
        {
            var chain = new bool[rig.Length];
            if (bones.TryGetValue(CutBones[limb], out var root)) for (int i = 0; i < rig.Length; i++) chain[i] = rig[i].IsChildOf(root);
            return chain;
        }

        // which limb each triangle comes away with, -1 for the trunk
        static int[] LimbTriangles(Mesh mesh, Transform[] rig, Dictionary<string, Transform> bones)
        {
            var weights = mesh.boneWeights; var triangles = mesh.triangles;
            var on = new int[triangles.Length / 3];
            for (int t = 0; t < on.Length; t++) on[t] = -1;
            for (int limb = 0; limb < 4; limb++)
            {
                var chain = ChainOf(rig, bones, limb);
                for (int t = 0; t < on.Length; t++)
                {
                    int inside = 0;
                    for (int k = 0; k < 3; k++) if (ChainWeight(weights[triangles[t * 3 + k]], chain) > .5f) inside++;
                    if (inside >= 2) on[t] = limb;
                }
            }
            return on;
        }

        // ---------- aiming ----------

        /// <summary>The wound entry point for a weapon hit: stabs the body triangle of <paramref name="part"/> nearest the point.</summary>
        public void StabAt(BodyPart part, Vector3 worldPoint, float damage = 25)
        {
            int best = -1; float nearest = float.MaxValue;
            foreach(var mark in health.Marks) if(mark.kind==2 && mark.triangle<trianglePart.Length && trianglePart[mark.triangle]==(int)part) best=mark.triangle;
            if(best>=0){health.Stab(part,best,damage);return;}
            ForTriangles(part, (t, centre, normal) => { float d = (centre - worldPoint).sqrMagnitude; if (d < nearest) { nearest = d; best = t; } });
            health.Stab(part, best, damage); // -1, a body with no matching triangle, still wounds but shows no hole
        }

        /// <summary>
        /// Which anatomical zone of <paramref name="part"/> a world point lies in, measured along the part's own bones and
        /// against the body's facing: jaw from skull, heart from lung, thigh from shin.
        /// </summary>
        public Zone ZoneAt(BodyPart part, Vector3 point)
        {
            var facing = motor ? motor.transform : transform;
            float Along(string from, string to, out Vector3 off)
            {
                off = default;
                if (!bones.TryGetValue(from, out var a) || !bones.TryGetValue(to, out var b)) return float.NaN;
                var start = a.position; var axis = b.position - start;
                float t = Vector3.Dot(point - start, axis) / Mathf.Max(1e-4f, axis.sqrMagnitude);
                off = point - (start + axis * Mathf.Clamp01(t)); return t;
            }
            switch (part)
            {
                case BodyPart.Head:
                {
                    if (!bones.TryGetValue("Head", out var skull)) return Anatomy.DefaultZone(part);
                    var off = point - skull.position; // the head hitbox rises .26 m straight up from the head bone
                    return off.y < .09f && Vector3.Dot(off, facing.forward) > .02f ? Zone.Face : Zone.Cranium;
                }
                case BodyPart.Torso:
                {
                    float t = Along("Hips", "Neck", out var off);
                    if (float.IsNaN(t)) return Anatomy.DefaultZone(part);
                    float front = Vector3.Dot(off, facing.forward), side = Vector3.Dot(off, facing.right); // side < 0: the body's left
                    if (t > .88f) return front < -.03f ? Zone.Spine : Zone.Throat;
                    if (t > .15f && front < -.04f && Mathf.Abs(side) < .05f) return Zone.Spine;
                    if (t > .5f) return side > -.09f && side < .03f && front > -.02f ? Zone.Heart : Zone.Lung;
                    if (t > .25f) return side > .02f ? Zone.Liver : Zone.Gut;
                    return Zone.Pelvis;
                }
                default:
                {
                    string s = part == BodyPart.LeftArm || part == BodyPart.LeftLeg ? ".L" : ".R";
                    bool arm = part <= BodyPart.RightArm;
                    float t = arm ? Along("UpperArm" + s, "LowerArm" + s, out _) : Along("UpperLeg" + s, "LowerLeg" + s, out _);
                    if (float.IsNaN(t)) return Anatomy.DefaultZone(part);
                    return arm ? (t > 1 ? Zone.Forearm : Zone.UpperArm) : (t > 1 ? Zone.Shin : Zone.Thigh);
                }
            }
        }

        /// <summary>Stabs a random, reasonably large triangle on the front of the part (console and checks).</summary>
        public void StabRandom(BodyPart part)
        {
            var front = new List<int>(); var any = new List<int>();
            ForTriangles(part, (t, centre, normal) =>
            {
                if (normal.magnitude < .004f) return; // slivers make invisible holes
                any.Add(t); if (Vector3.Dot(normal.normalized, motor.transform.forward) > .6f) front.Add(t);
            });
            var from = front.Count > 0 ? front : any;
            if (from.Count > 0) health.Stab(part, from[Random.Range(0, from.Count)]);
        }

        // triangles of the intact body in the current pose: index, world centre, normal scaled by twice the area
        void ForTriangles(BodyPart part, System.Action<int, Vector3, Vector3> each)
        {
            if (!body) return;
            var baked = Posed(intact);
            var v = baked.vertices; var triangles = intact.triangles; var toWorld = body.transform.localToWorldMatrix;
            for (int t = 0; t < trianglePart.Length; t++)
            {
                if (trianglePart[t] != (int)part) continue;
                Vector3 a = toWorld.MultiplyPoint3x4(v[triangles[t * 3]]), b = toWorld.MultiplyPoint3x4(v[triangles[t * 3 + 1]]), c = toWorld.MultiplyPoint3x4(v[triangles[t * 3 + 2]]);
                each(t, (a + b + c) / 3, Vector3.Cross(b - a, c - a));
            }
            Destroy(baked);
        }

        // bakes any mesh in the body's current pose on a throwaway renderer: swapping the visible one's mesh back and forth
        // within a frame leaves its GPU skinning buffers mismatched
        Mesh Posed(Mesh mesh)
        {
            var go = new GameObject("Pose bake", typeof(SkinnedMeshRenderer)); go.transform.SetParent(body.transform, false);
            var renderer = go.GetComponent<SkinnedMeshRenderer>(); renderer.sharedMesh = mesh; renderer.bones = body.bones;
            for (int s = 0; s < mesh.blendShapeCount; s++)
            {
                int own = body.sharedMesh == mesh ? s : body.sharedMesh.GetBlendShapeIndex(mesh.GetBlendShapeName(s)); // a wounded copy carries fewer
                if (own >= 0) renderer.SetBlendShapeWeight(s, body.GetBlendShapeWeight(own));
            }
            var baked = new Mesh(); renderer.BakeMesh(baked, true); go.SetActive(false); Destroy(go);
            return baked;
        }

        /// <summary>The body part drawn nearest a 0..1 viewport point of <paramref name="view"/>; false when the point misses.</summary>
        public bool PartAt(Camera view, Vector2 point, out BodyPart part)
        {
            part = default; float best = .07f; bool found = false; BodyPart hit = default;
            Vector2 Screen(Vector3 world) { var p = view.WorldToViewportPoint(world); return new Vector2(p.x * view.aspect, p.y); }
            var at = new Vector2(point.x * view.aspect, point.y);
            void Segment(BodyPart candidate, string from, string to, float radius, float extend = 0)
            {
                if (!bones.TryGetValue(from, out var a) || !bones.TryGetValue(to, out var b)) return;
                Vector2 p = Screen(a.position), q = Screen(b.position + Vector3.up * extend), d = q - p;
                float along = Mathf.Clamp01(Vector2.Dot(at - p, d) / Mathf.Max(1e-6f, d.sqrMagnitude));
                float distance = Vector2.Distance(at, p + d * along) - radius; // thicker parts reach further
                if (distance < best) { best = distance; hit = candidate; found = true; }
            }
            Segment(BodyPart.Head, "Head", "Head", .03f, .18f);
            Segment(BodyPart.Torso, "Hips", "Neck", .045f);
            for (int i = 0; i < 2; i++)
            {
                string side = i == 0 ? ".L" : ".R";
                var arm = i == 0 ? BodyPart.LeftArm : BodyPart.RightArm; var leg = i == 0 ? BodyPart.LeftLeg : BodyPart.RightLeg;
                if (health.Severed(arm)) Segment(arm, "Shoulder" + side, "UpperArm" + side, .02f);
                else { Segment(arm, "UpperArm" + side, "LowerArm" + side, .005f); Segment(arm, "LowerArm" + side, "Hand" + side, .005f); }
                Segment(leg, "UpperLeg" + side, "LowerLeg" + side, .01f);
                if (!health.Severed(leg)) Segment(leg, "LowerLeg" + side, "Foot" + side, .01f);
            }
            part = hit; return found;
        }

        // ---------- bandaging pose ----------

        // legs are reached by stooping, the same way as gathering
        void TreatStance(float dt)
        {
            if (Treating >= 0) treatPart = Treating;
            treatWeight = Mathf.MoveTowards(treatWeight, Treating >= 0 && !health.IsDead ? 1 : 0, dt * 5);
            if (Treating >= (int)BodyPart.LeftLeg && bones.TryGetValue(Treating == (int)BodyPart.LeftLeg ? "LowerLeg.L" : "LowerLeg.R", out var knee)) Gather(knee.position + motor.transform.forward * .1f);
        }

        // the free hands circle the wound, winding the strip around it; a hurt arm is held across the chest
        Vector3 TreatGoal(int index, Vector3 forward, Vector3 right)
        {
            var part = (BodyPart)treatPart;
            Vector3 Bone(string name) => bones.TryGetValue(name, out var t) ? t.position : motor.transform.position + Vector3.up;
            Vector3 held = Bone("Chest") + forward * .3f - Vector3.up * .08f;
            Vector3 point;
            if (part == BodyPart.Head) point = Bone("Head") + forward * .14f + Vector3.up * .08f;
            else if (part == BodyPart.Torso) point = Bone("Spine") + forward * .2f;
            else if (part >= BodyPart.LeftLeg) point = Bone(part == BodyPart.LeftLeg ? "LowerLeg.L" : "LowerLeg.R") + forward * .1f;
            else
            {
                bool mine = index == (part == BodyPart.LeftArm ? 0 : 1);
                if (health.Severed(part)) point = Bone(part == BodyPart.LeftArm ? "UpperArm.L" : "UpperArm.R") + forward * .12f;
                else if (mine) return held;
                else point = held;
            }
            float phase = Time.time * 9 + index * Mathf.PI;
            return point + right * (Mathf.Cos(phase) * .12f) + Vector3.up * (Mathf.Sin(phase) * .09f);
        }

        // ---------- looks ----------

        void ShowInjuries()
        {
            if (!body || !ownedMaterial) return;
            Vector4 Upper(System.Func<BodyPart, float> of) => new Vector4(of(BodyPart.Head), of(BodyPart.Torso), of(BodyPart.LeftArm), of(BodyPart.RightArm));
            Vector4 Legs(System.Func<BodyPart, float> of) => new Vector4(of(BodyPart.LeftLeg), of(BodyPart.RightLeg), 0, 0);
            ownedMaterial.SetVector("_Bruise1", Upper(health.Bruising)); ownedMaterial.SetVector("_Bruise2", Legs(health.Bruising));
            ownedMaterial.SetVector("_Blood1", Upper(health.Blood)); ownedMaterial.SetVector("_Blood2", Legs(health.Blood));
            if (shownWounds != health.WoundVersion) { shownWounds = health.WoundVersion; RebuildBody(); }
            for (int p = 0; p < 6; p++) bandageC[p] = new Vector4(health.BandageBlood((BodyPart)p), health.BandageDirt((BodyPart)p));
            ShowBandages(ownedMaterial); if (flesh) ShowBandages(flesh);
            Bleed();
        }

        void RebuildBody()
        {
            int severed = 0;
            for (int limb = 0; limb < 4; limb++) if (health.Severed(BodyPart.LeftArm + limb)) severed |= 1 << limb;
            if ((shownSevered & ~severed) != 0) { SeveredPieces = 0; shownSevered = 0; }
            spurts.Clear();
            // drop the new pieces first: they are baked from the mesh in the current pose
            for (int limb = 0; limb < 4; limb++) if ((severed & ~shownSevered & 1 << limb) != 0 && !health.LostEarlier(BodyPart.LeftArm + limb)) DropPiece(limb);
            shownSevered = severed;
            foreach (var hitbox in hitboxes)
            {
                bool gone = false;
                for (int limb = 0; limb < 4; limb++) gone |= (severed & 1 << limb) != 0 && bones.TryGetValue(CutBones[limb], out var root) && hitbox.transform.IsChildOf(root);
                hitbox.enabled = !gone;
            }
            CutClothes();
            var previous = wounded; wounded = null;
            PlaceBandages();
            // a bandage needs the rest-space coordinates only a per-character copy carries
            if (severed == 0 && health.Stabs.Count == 0 && !health.AnyBandaged) { body.sharedMesh = intact; body.sharedMaterials = new[] { ownedMaterial }; }
            else
            {
                var surgery = new Surgery(this);
                for (int t = 0; t < triangleLimb.Length; t++)
                    if (triangleLimb[t] < 0 || (severed & 1 << triangleLimb[t]) == 0) surgery.Add(t, spurts);
                for (int limb = 0; limb < 4; limb++) if ((severed & 1 << limb) != 0) surgery.Stump(limb, spurts);
                surgery.Wrap(p => p >= 0 && p < 6 && bandageA[p].w > 0);
                wounded = surgery.Build(intact.name + " wounded");
                body.sharedMesh = wounded; body.sharedMaterials = new[] { ownedMaterial, Flesh() };
            }
            RebuildContactMarks();
            if (previous) Destroy(previous);
            nextPulse = 0;
        }

// the bone chain a part's bandage can wrap around, joint to joint
        static readonly string[][] BandBones =
        {
            new[] { "Neck", "Head" }, new[] { "Hips", "Neck" },
            new[] { "UpperArm.L", "LowerArm.L", "Hand.L" }, new[] { "UpperArm.R", "LowerArm.R", "Hand.R" },
            new[] { "UpperLeg.L", "LowerLeg.L", "Foot.L" }, new[] { "UpperLeg.R", "LowerLeg.R", "Foot.R" },
        };

        // Each bandage wraps the whole part. Its turns follow the bone segment nearest the wounds, and blood spreads from
        // them toward the far end of the part. The shader draws it from the mesh's rest-space coordinates, so it bends
        // with the skin in every pose.
        void PlaceBandages()
        {
            bandageUnit = 1 / Mathf.Max(1e-5f, Mathf.Abs(body.transform.lossyScale.x)); // mesh units per metre
            var rig = body.bones; var v = intact.vertices; var triangles = intact.triangles;
            bool Joint(string name, out Vector3 at)
            {
                at = default; if (!bones.TryGetValue(name, out var bone)) return false;
                int i = System.Array.IndexOf(rig, bone); if (i < 0) return false;
                at = intact.bindposes[i].inverse.MultiplyPoint3x4(Vector3.zero); return true;
            }
            Vector3 On(int t, Vector3 bary) => v[triangles[t * 3]] * bary.x + v[triangles[t * 3 + 1]] * bary.y + v[triangles[t * 3 + 2]] * bary.z;
            for (int p = 0; p < 6; p++)
            {
                bandageA[p] = bandageB[p] = default;
                var part = (BodyPart)p; if (!health.Bandaged(part)) continue;
                var wounds = new List<Vector3>();
                foreach (var mark in health.Marks) if (mark.kind > 0 && mark.triangle < trianglePart.Length && trianglePart[mark.triangle] == p) wounds.Add(On(mark.triangle, mark.barycentric));
                foreach (int t in health.Stabs) if (t < trianglePart.Length && trianglePart[t] == p) wounds.Add(On(t, Vector3.one / 3));
                if (health.Severed(part) && Joint(CutBones[p - 2], out var stump)) { wounds.Clear(); wounds.Add(stump); }
                var chain = BandBones[p]; Vector3 centre = Vector3.zero, axis = Vector3.up; float nearest = float.MaxValue; bool found = false;
                foreach (var w in wounds) centre += w;
                if (wounds.Count > 0) centre /= wounds.Count;
                // a wound with no known spot: the middle of the part, clear of the loincloth on a leg
                else if (Joint(chain[0], out var first) && Joint(chain[chain.Length - 1], out var last)) { centre = (first + last) / 2; wounds.Add(centre); }
                for (int s = 0; s + 1 < chain.Length; s++)
                {
                    if (!Joint(chain[s], out var a) || !Joint(chain[s + 1], out var b)) continue;
                    var d = b - a; var closest = a + d * Mathf.Clamp01(Vector3.Dot(centre - a, d) / Mathf.Max(1e-12f, d.sqrMagnitude));
                    float distance = (centre - closest).sqrMagnitude;
                    if (distance < nearest) { nearest = distance; axis = d.normalized; found = true; }
                }
                if (!found) continue;
                // reach: from the wound centre to the part's farthest joint, so a full soak stains it end to end
                float reach = .05f * bandageUnit; foreach (var joint in chain) if (Joint(joint, out var j)) reach = Mathf.Max(reach, (j - centre).magnitude);
                bandageA[p] = new Vector4(centre.x, centre.y, centre.z, reach);
                bandageB[p] = axis;
            }
        }

        void ShowBandages(Material m)
        {
            m.SetFloat("_BandageOn", health.AnyBandaged ? 1 : 0);
            if (!health.AnyBandaged) return;
            m.SetFloat("_BandageUnit", bandageUnit);
            m.SetVectorArray("_BandageA", bandageA); m.SetVectorArray("_BandageB", bandageB); m.SetVectorArray("_BandageC", bandageC);
        }

// garments lose whatever sat on a severed limb, and get it back when the body is whole again
        void CutClothes()
        {
            if (!body) return;
            var holes = StabPoints();
            foreach (var garment in body.GetComponentsInChildren<Garment>(true))
            {
                // the loincloth is its own mesh with its own bone order: it is pierced, not trimmed by limb
                var cut = shownSevered == 0 || !garment.sameRig ? null : Trim(garment.intact, limb => (shownSevered & 1 << limb) == 0, "Cut ");
                if (holes.Count > 0) { var pierced = Pierce(cut ? cut : garment.intact, holes); if (cut) Destroy(cut); cut = pierced; }
                garment.Wear(cut);
            }
        }

        // where each stab entered, in the body mesh's own space: the same space the garments are modelled in
        List<Vector3> StabPoints()
        {
            var points = new List<Vector3>();
            if (!body || health.Stabs.Count == 0) return points;
            var v = intact.vertices; var triangles = intact.triangles;
            foreach (int t in health.Stabs)
            {
                if (t * 3 + 2 >= triangles.Length) continue;
                Vector3 bary = Vector3.one / 3; foreach (var mark in health.Marks) if (mark.kind == 2 && mark.triangle == t) bary = mark.barycentric;
                points.Add(v[triangles[t * 3]] * bary.x + v[triangles[t * 3 + 1]] * bary.y + v[triangles[t * 3 + 2]] * bary.z);
            }
            return points;
        }

        // a copy of a garment with a torn hole at each stab: triangles within a little more than the wound's radius are gone
        Mesh Pierce(Mesh garment, List<Vector3> holes)
        {
            float radius = HoleRadius * 1.6f / Mathf.Max(1e-5f, Mathf.Abs(body.transform.lossyScale.x)); // metres to mesh units
            var v = garment.vertices; var triangles = garment.triangles; var kept = new List<int>();
            bool Near(Vector3 p) { foreach (var h in holes) if ((p - h).sqrMagnitude < radius * radius) return true; return false; }
            for (int t = 0; t < triangles.Length; t += 3)
            {
                Vector3 a = v[triangles[t]], b = v[triangles[t + 1]], c = v[triangles[t + 2]];
                if (Near((a + b + c) / 3) || Near(a) || Near(b) || Near(c) || Near((a + b) / 2) || Near((b + c) / 2) || Near((c + a) / 2)) continue;
                kept.Add(triangles[t]); kept.Add(triangles[t + 1]); kept.Add(triangles[t + 2]);
            }
            var copy = Instantiate(garment); copy.name = "Torn " + garment.name; copy.SetTriangles(kept, 0);
            return copy;
        }

        // a copy of a garment keeping the triangles whose limb (-1: none) passes
        Mesh Trim(Mesh garment, System.Func<int, bool> keepLimb, string prefix, bool keepBody = true)
        {
            var weights = garment.boneWeights; var triangles = garment.triangles; var kept = new List<int>();
            var chains = new[] { Chain(0), Chain(1), Chain(2), Chain(3) };
            for (int t = 0; t < triangles.Length; t += 3)
            {
                int on = -1;
                for (int limb = 0; limb < 4 && on < 0; limb++)
                {
                    int inside = 0;
                    for (int k = 0; k < 3; k++) if (ChainWeight(weights[triangles[t + k]], chains[limb]) > .5f) inside++;
                    if (inside >= 2) on = limb;
                }
                if (on < 0 ? keepBody : keepLimb(on)) { kept.Add(triangles[t]); kept.Add(triangles[t + 1]); kept.Add(triangles[t + 2]); }
            }
            var copy = Instantiate(garment); copy.name = prefix + garment.name; copy.SetTriangles(kept, 0);
            return copy;
        }

        static float ChainWeight(BoneWeight w, bool[] chain) =>
            (chain[w.boneIndex0] ? w.weight0 : 0) + (chain[w.boneIndex1] ? w.weight1 : 0) + (chain[w.boneIndex2] ? w.weight2 : 0) + (chain[w.boneIndex3] ? w.weight3 : 0);

        Material Flesh()
        {
            if (flesh) return flesh;
            flesh = new Material(ownedMaterial.shader) { name = "Flesh", mainTexture = Resources.Load<Texture2D>("Characters/Layers/flesh") };
            flesh.SetFloat("_ActorDetail", 1); flesh.SetFloat("_Cull", 0);
            return flesh;
        }

        // the piece becomes the world's: one record, owned by the authority, picked up and put down like meat
        void DropPiece(int limb)
        {
            SeveredPieces++;
            var world = FoodWorld.Instance;
            if (!world || !bones.TryGetValue(CutBones[limb], out var root) || !bones.TryGetValue(LimbEnds[limb], out var end)) return;
            var part = BodyPart.LeftArm + limb;
            var stabs = new List<int>();
            foreach (int t in health.Stabs) if (t < triangleLimb.Length && triangleLimb[t] == limb) stabs.Add(t);
            var data = FoodData.Severed(limb, motor.GetComponent<BruiserBody>() ? FoodData.BruiserBodyKind : (int)kind, look.Code, (int)Worn, playerName);
            data.bruise = health.Bruising(part); data.stain = Mathf.Max(.6f, health.Blood(part)); data.stabs = stabs.ToArray();
            var centre = (root.position + end.position) * .5f;
            var away = Vector3.ProjectOnPlane(centre - motor.transform.position, Vector3.up).normalized;
            world.Dismember(data, centre, Quaternion.FromToRotation(Vector3.right, end.position - root.position), motor.ActualVelocity + away * 1.1f + Vector3.up);
        }

        // ---------- a limb on its own: rebuilt from its data alone, so every machine and every save shows the same one ----------
        static readonly string[] LimbEnds = { "Hand.L", "Hand.R", "Foot.L", "Foot.R" };
        public sealed class LimbModel
        {
            /// <summary>Centred, lying along x with the cut end at -x. Submesh 0 skin, 1 flesh. Never modify: copy it.</summary>
            public Mesh mesh;
            public Material skin, flesh;
            public readonly List<(Mesh mesh, Outfit piece)> clothes = new List<(Mesh, Outfit)>();
        }
        // ponytail: kept until the game quits, one small mesh set per limb ever severed
        static readonly Dictionary<string, LimbModel> limbModels = new Dictionary<string, LimbModel>();

        public static LimbModel Limb(FoodData d)
        {
            string key = d.limb + ":" + d.body + ":" + d.look + ":" + d.worn + ":" + (int)(d.bruise * 8) + ":" + (int)(d.stain * 8) + ":" + string.Join(",", d.stabs ?? System.Array.Empty<int>());
            if (limbModels.TryGetValue(key, out var made) && made.mesh) return made;
            int limb = d.limb - 1; bool brute = d.body == FoodData.BruiserBodyKind;
            var kind = (CharacterKind)(brute ? 0 : d.body); var look = CharacterAppearance.FromCode(d.look);
            var prefab = Resources.Load<GameObject>(brute ? "Bruiser/Bruiser" : "Characters/Bodies/" + look.BodyName(kind));
            SkinnedMeshRenderer renderer = null;
            foreach (var r in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (!renderer || r.name == "Bruiser_Body") renderer = r;
            var intact = renderer.sharedMesh; var rig = renderer.bones;
            var bones = new Dictionary<string, Transform>(); foreach (var t in prefab.GetComponentsInChildren<Transform>(true)) bones[t.name] = t;
            var on = LimbTriangles(intact, rig, bones);
            var stabs = new List<ushort>(); foreach (int t in d.stabs ?? System.Array.Empty<int>()) if (t >= 0 && t < on.Length) stabs.Add((ushort)t);
            var toWorld = renderer.transform.localToWorldMatrix;
            var surgery = new Surgery(new Subject { intact = intact, scale = renderer.transform.lossyScale.x, stabs = stabs, triangleLimb = on, rig = rig, bones = bones });
            for (int t = 0; t < on.Length; t++) if (on[t] == limb) surgery.Add(t, null);
            surgery.Cap(limb, true);
            var source = surgery.Build("Severed source");

            // bind pose, in metres, turned so the limb runs along +x
            Vector3 Joint(string name) => toWorld.MultiplyPoint3x4(intact.bindposes[System.Array.IndexOf(rig, bones[name])].inverse.MultiplyPoint3x4(Vector3.zero));
            var turn = Quaternion.FromToRotation((Joint(LimbEnds[limb]) - Joint(CutBones[limb])).normalized, Vector3.right);
            Vector3 Lay(Vector3 p) => turn * toWorld.MultiplyPoint3x4(p);

            var from = source.vertices; var normals = source.normals; var uv = source.uv;
            var map = new Dictionary<int, int>(); var v = new List<Vector3>(); var n = new List<Vector3>(); var u = new List<Vector2>();
            var subs = new int[2][];
            for (int s = 0; s < 2; s++)
            {
                var triangles = source.GetTriangles(s);
                for (int i = 0; i < triangles.Length; i++)
                {
                    int old = triangles[i];
                    if (!map.TryGetValue(old, out int index)) { map[old] = index = v.Count; v.Add(Lay(from[old])); n.Add((turn * toWorld.MultiplyVector(normals[old])).normalized); u.Add(uv[old]); }
                    triangles[i] = index;
                }
                subs[s] = triangles;
            }
            var bounds = new Bounds(v[0], Vector3.zero); foreach (var p in v) bounds.Encapsulate(p);
            for (int i = 0; i < v.Count; i++) v[i] -= bounds.center;
            var mesh = new Mesh { name = "Severed " + CutBones[limb], subMeshCount = 2 };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, u);
            var white = new Color[v.Count]; for (int i = 0; i < white.Length; i++) white[i] = Color.white; mesh.colors = white;
            mesh.SetTriangles(subs[0], 0); mesh.SetTriangles(subs[1], 1); mesh.RecalculateBounds();
            Destroy(source);

            var env = FindObjectOfType<CampsiteEnvironment>();
            var shader = env && env.litShader ? env.litShader : Shader.Find("Primal/PS1 Lit");
            var skin = new Material(shader) { name = "Severed skin" };
            if (brute) skin.mainTexture = Resources.Load<Texture2D>("Bruiser/bruiser_tex"); else look.Apply(skin, kind);
            skin.SetFloat("_ActorDetail", 1);
            Vector4 arms = default, legs = default, armBlood = default, legBlood = default;
            if (limb < 2) { arms[2 + limb] = d.bruise; armBlood[2 + limb] = d.stain; } else { legs[limb - 2] = d.bruise; legBlood[limb - 2] = d.stain; }
            skin.SetVector("_Bruise1", arms); skin.SetVector("_Bruise2", legs); skin.SetVector("_Blood1", armBlood); skin.SetVector("_Blood2", legBlood);
            var meat = new Material(shader) { name = "Severed flesh", mainTexture = Resources.Load<Texture2D>("Characters/Layers/flesh") };
            meat.SetFloat("_ActorDetail", 1); meat.SetFloat("_Cull", 0);
            var model = new LimbModel { mesh = mesh, skin = skin, flesh = meat };

            // what it was wearing stays on it (contact-mark decals do not: ponytail, add if anyone misses them)
            var chain = ChainOf(rig, bones, limb);
            foreach (Outfit piece in System.Enum.GetValues(typeof(Outfit)))
            {
                if (brute || piece == Outfit.None || piece == Outfit.Loincloth || (d.worn & (long)piece) == 0) continue;
                var garment = ClothingArt.Garment(look.BodyName(kind), piece); if (!garment) continue;
                var weights = garment.boneWeights; var triangles = garment.triangles; var at = garment.vertices; var facing = garment.normals; var colors = garment.colors; var coords = garment.uv;
                var kept = new Dictionary<int, int>(); var gv = new List<Vector3>(); var gn = new List<Vector3>(); var gc = new List<Color>(); var gu = new List<Vector2>(); var list = new List<int>();
                for (int t = 0; t < triangles.Length; t += 3)
                {
                    int inside = 0; for (int k = 0; k < 3; k++) if (ChainWeight(weights[triangles[t + k]], chain) > .5f) inside++;
                    if (inside < 3) continue; // only cloth wholly on the limb: straddling triangles stick out past the cut as slivers
                    for (int k = 0; k < 3; k++)
                    {
                        int old = triangles[t + k];
                        if (!kept.TryGetValue(old, out int index))
                        {
                            kept[old] = index = gv.Count; gv.Add(Lay(at[old]) - bounds.center); gn.Add((turn * toWorld.MultiplyVector(facing[old])).normalized);
                            gc.Add(old < colors.Length ? colors[old] : Color.white); gu.Add(old < coords.Length ? coords[old] : Vector2.zero);
                        }
                        list.Add(index);
                    }
                }
                if (list.Count == 0) continue;
                var cloth = new Mesh { name = "Severed " + piece };
                cloth.SetVertices(gv); cloth.SetNormals(gn); cloth.SetColors(gc); cloth.SetUVs(0, gu); cloth.SetTriangles(list, 0); cloth.RecalculateBounds();
                model.clothes.Add((cloth, piece));
            }
            return limbModels[key] = model;
        }

        // heartbeat pulses from every open stump and hole, until bandaged
        void Bleed()
        {
            if (spurts.Count == 0 || Time.time < nextPulse || health.IsDead) return;
            nextPulse = Time.time + Pulse;
            foreach (var s in spurts)
            {
                float strength = health.Bleeding(s.part); if (strength <= 0 || !s.bone) continue;
                if (!spray) CreateSpray();
                Vector3 from = s.bone.TransformPoint(s.point), out_ = s.bone.TransformDirection(s.direction).normalized;
                for (int i = 0; i < Mathf.CeilToInt(s.drops * strength); i++)
                    spray.Emit(new ParticleSystem.EmitParams
                    {
                        position = from, velocity = (out_ + Random.insideUnitSphere * .25f + Vector3.up * .25f) * Random.Range(.5f, 1.8f) + motor.ActualVelocity,
                        startSize = Random.Range(.018f, .04f), startLifetime = Random.Range(.35f, .7f), startColor = new Color(Random.Range(.35f, .55f), .01f, .01f)
                    }, 1);
            }
        }

        void CreateSpray()
        {
            spray = new GameObject("Blood spray").AddComponent<ParticleSystem>();
            var main = spray.main; main.playOnAwake = false; main.simulationSpace = ParticleSystemSimulationSpace.World; main.gravityModifier = 1; main.maxParticles = 400;
            var emission = spray.emission; emission.enabled = false;
            var shape = spray.shape; shape.enabled = false;
            var env = FindObjectOfType<CampsiteEnvironment>();
            sprayMaterial = new Material(env && env.unlitShader ? env.unlitShader : Shader.Find("Primal/PS1 Unlit"));
            sprayMaterial.SetFloat("_Cull", 0); sprayMaterial.SetFloat("_FogScale", 1);
            spray.GetComponent<ParticleSystemRenderer>().sharedMaterial = sprayMaterial;
            spray.Play();
        }

        void DestroyInjuries()
        {
            ClearContactMarks();
            if(bruiseMaterial)Destroy(bruiseMaterial);if(cutMaterial)Destroy(cutMaterial);
            if (wounded) Destroy(wounded);
            if (flesh) Destroy(flesh);
            if (spray) Destroy(spray.gameObject);
            if (sprayMaterial) Destroy(sprayMaterial);
        }

        // The wounded copy only needs the shapes that show: copying all fifty body morphs would cost megabytes per wound.
        int[] ShapesInUse()
        {
            var used = new List<int>();
            for (int s = 0; s < intact.blendShapeCount; s++)
            {
                string name = intact.GetBlendShapeName(s); int own = body.sharedMesh.GetBlendShapeIndex(name);
                if (name.StartsWith("Fist") || own >= 0 && body.GetBlendShapeWeight(own) != 0) used.Add(s);
            }
            return used.ToArray();
        }

        /// <summary>What surgery needs to know about a body.</summary>
        sealed class Subject
        {
            public Mesh intact; public float scale; public IReadOnlyList<ushort> stabs; public IReadOnlyList<AnatomicalHealth.ContactMark> marks;
            public int[] triangleLimb, trianglePart, shapes; public Transform[] rig; public Dictionary<string, Transform> bones;
        }

        /// <summary>A copy of the intact body being cut: submesh 0 keeps the skin, submesh 1 shows flesh.</summary>
        sealed class Surgery
        {
            readonly Subject owner;
            readonly int[] source;
            readonly Vector3[] basePositions;
            readonly List<Vector3> v, n; readonly List<Vector4> tangents; readonly List<Vector2> uv; readonly List<BoneWeight> weights;
            // blend shapes in use as per-vertex deltas, so new vertices can follow them
            readonly List<Vector3>[] shapeV, shapeN, shapeT; readonly int[] shapes;
            readonly List<int> skin = new List<int>(), raw = new List<int>();
            // per vertex: 0 for skin (the shader reads its part from the region map), part + 1 for flesh, which has no such map
            readonly List<float> region = new List<float>(); int rawPart;
            readonly float unit; // mesh units per metre

            public Surgery(CharacterPresentation p) : this(new Subject { intact = p.intact, scale = p.body.transform.lossyScale.x, stabs = p.health.Stabs, marks = p.health.Marks, triangleLimb = p.triangleLimb, trianglePart = p.trianglePart, rig = p.body.bones, bones = p.bones, shapes = p.ShapesInUse() }) { }

            public Surgery(Subject subject)
            {
                owner = subject; var m = owner.intact;
                source = m.triangles; basePositions = m.vertices;
                v = new List<Vector3>(basePositions); n = new List<Vector3>(m.normals); uv = new List<Vector2>(m.uv); tangents = new List<Vector4>(m.tangents); weights = new List<BoneWeight>(m.boneWeights);
                shapes = owner.shapes ?? System.Array.Empty<int>(); shapeV = new List<Vector3>[shapes.Length]; shapeN = new List<Vector3>[shapes.Length]; shapeT = new List<Vector3>[shapes.Length];
                for (int s = 0; s < shapes.Length; s++)
                {
                    var dv = new Vector3[m.vertexCount]; var dn = new Vector3[m.vertexCount]; var dt = new Vector3[m.vertexCount];
                    m.GetBlendShapeFrameVertices(shapes[s], 0, dv, dn, dt);
                    shapeV[s] = new List<Vector3>(dv); shapeN[s] = new List<Vector3>(dn); shapeT[s] = new List<Vector3>(dt);
                }
                unit = 1 / Mathf.Max(1e-5f, Mathf.Abs(owner.scale));
                region.AddRange(new float[m.vertexCount]);
            }

            public bool Empty => skin.Count == 0;

            /// <summary>Copies one source triangle, opening a hole in it if it has been stabbed.</summary>
            public void Add(int t, List<Spurt> spurts)
            {
                int a = source[t * 3], b = source[t * 3 + 1], c = source[t * 3 + 2];
                bool stabbed = false; foreach (var s in owner.stabs) stabbed |= s == t;
                if (!stabbed) { skin.Add(a); skin.Add(b); skin.Add(c); return; }

                // subdivide: a rim shrunk towards the middle, and one vertex pushed into the body
                var corners = new[] { a, b, c };
                Vector3 bary=Vector3.one/3;if(owner.marks!=null)foreach(var mark in owner.marks)if(mark.kind==2&&mark.triangle==t)bary=mark.barycentric;
                Vector3 middle = v[a]*bary.x+v[b]*bary.y+v[c]*bary.z, outward = Unit(Vector3.Cross(v[b] - v[a], v[c] - v[a]));
                float reach = (Vector3.Distance(middle, v[a]) + Vector3.Distance(middle, v[b]) + Vector3.Distance(middle, v[c])) / 3;
                float s2 = Mathf.Clamp(HoleRadius * unit / Mathf.Max(1e-9f, reach), .15f, .8f);
                var rim = new int[3];
                for (int k = 0; k < 3; k++)
                {
                    var mix = bary * (1 - s2); mix[k] += s2;
                    rim[k] = Blend(corners, mix);
                }
                for (int k = 0; k < 3; k++)
                {
                    int next = (k + 1) % 3;
                    skin.AddRange(new[] { corners[k], corners[next], rim[next], corners[k], rim[next], rim[k] });
                }
                int deep = Blend(corners, bary);
                rawPart = owner.trianglePart != null ? owner.trianglePart[t] + 1 : 0;
                v[deep] = middle - outward * Mathf.Min(HoleDepth * unit, reach * s2);
                for (int k = 0; k < 3; k++) Raw(rim[k], rim[(k + 1) % 3], deep, outward);
                if (spurts != null)
                {
                    var w = weights[deep];
                    spurts.Add(Spray((BodyPart)owner.trianglePart[t], w.boneIndex0, middle, outward, 7));
                }
            }

            /// <summary>Closes the body where a limb came off. Stump vertices stop following the missing bones.</summary>
            public void Stump(int limb, List<Spurt> spurts)
            {
                if (!owner.bones.TryGetValue(CutBones[limb], out var root)) return;
                var rig = owner.rig; var chain = ChainOf(rig, owner.bones, limb);
                int parent = System.Array.IndexOf(rig, root.parent); if (parent < 0) return;
                for (int i = 0; i < weights.Count; i++)
                {
                    var w = weights[i];
                    if (chain[w.boneIndex0]) w.boneIndex0 = parent;
                    if (chain[w.boneIndex1]) w.boneIndex1 = parent;
                    if (chain[w.boneIndex2]) w.boneIndex2 = parent;
                    if (chain[w.boneIndex3]) w.boneIndex3 = parent;
                    weights[i] = w;
                }
                var cut = Cap(limb, false);
                if (spurts == null || cut.count == 0) return;
                spurts.Add(Spray(BodyPart.LeftArm + limb, parent, cut.centre, cut.outward, 18));
            }

            Spurt Spray(BodyPart part, int bone, Vector3 point, Vector3 direction, int drops)
            {
                var bind = owner.intact.bindposes[bone];
                return new Spurt { part = part, bone = owner.rig[bone], point = bind.MultiplyPoint3x4(point), direction = bind.MultiplyVector(direction), drops = drops };
            }

            /// <summary>Fans flesh over each open loop left by the cut, facing the limb (stump) or the body (severed piece).</summary>
            public (Vector3 centre, Vector3 outward, int count) Cap(int limb, bool severedSide)
            {
                rawPart = (int)BodyPart.LeftArm + limb + 1;
                // hard edges duplicate vertices, so edges are matched by position
                Vector3Int Key(int i) => Vector3Int.RoundToInt(basePositions[i] / unit * 10000); // tenths of a millimetre
                var outside = new HashSet<(Vector3Int, Vector3Int)>();
                for (int i = 0; i < source.Length; i++)
                    if (owner.triangleLimb[i / 3] != limb) outside.Add((Key(source[i]), Key(source[i / 3 * 3 + (i + 1) % 3])));
                var edges = new List<(int a, int b)>(); // as wound on the limb's triangles
                Vector3 limbCentre = Vector3.zero; int limbCount = 0;
                for (int i = 0; i < source.Length; i++)
                {
                    if (owner.triangleLimb[i / 3] != limb) continue;
                    int a = source[i], b = source[i / 3 * 3 + (i + 1) % 3];
                    limbCentre += basePositions[a]; limbCount++;
                    if (outside.Contains((Key(b), Key(a)))) edges.Add((a, b));
                }
                if (edges.Count == 0) return default;
                limbCentre /= limbCount;

                // group the edges into connected loops
                var group = new Dictionary<Vector3Int, Vector3Int>();
                Vector3Int Find(Vector3Int k) { while (group.TryGetValue(k, out var up) && up != k) k = up; return k; }
                foreach (var e in edges)
                {
                    Vector3Int a = Key(e.a), b = Key(e.b);
                    if (!group.ContainsKey(a)) group[a] = a; if (!group.ContainsKey(b)) group[b] = b;
                    group[Find(a)] = Find(b);
                }
                var loops = new Dictionary<Vector3Int, List<(int a, int b)>>();
                foreach (var e in edges) { var id = Find(Key(e.a)); if (!loops.TryGetValue(id, out var list)) loops[id] = list = new List<(int, int)>(); list.Add(e); }

                Vector3 total = Vector3.zero;
                int carrier = owner.bones.TryGetValue(CutBones[limb], out var cutBone) ? System.Array.IndexOf(owner.rig, severedSide ? cutBone : cutBone.parent) : -1;
                foreach (var loop in loops.Values) Level(loop, limbCentre, Key, carrier, limb, severedSide);
                foreach (var loop in loops.Values)
                {
                    Vector3 centre = Vector3.zero; foreach (var e in loop) centre += v[e.a] + v[e.b]; centre /= loop.Count * 2;
                    total += centre * loop.Count;
                    Vector3 facing = Unit(severedSide ? centre - limbCentre : limbCentre - centre);
                    foreach (var e in loop)
                    {
                        int middle = Copy(e.a); v[middle] = centre;
                        for (int s = 0; s < shapeV.Length; s++) shapeV[s][middle] = shapeN[s][middle] = shapeT[s][middle] = Vector3.zero;
                        if (severedSide) Raw(e.b, e.a, middle, facing); else Raw(e.a, e.b, middle, facing);
                    }
                }
                total /= edges.Count;
                return (total, Unit(limbCentre - total), edges.Count);
            }

            // The cut follows the mesh's own triangle edges, which saw-tooth. Flatten its rim onto one plane across the
            // limb, round off the outline, and let one bone carry it all so it stays flat in every pose.
            void Level(List<(int a, int b)> loop, Vector3 limbCentre, System.Func<int, Vector3Int> key, int bone, int limb, bool severedSide)
            {
                var ring = new Dictionary<Vector3Int, Vector3>(); var next = new Dictionary<Vector3Int, List<Vector3Int>>();
                foreach (var e in loop)
                {
                    Vector3Int a = key(e.a), b = key(e.b); ring[a] = v[e.a]; ring[b] = v[e.b];
                    if (!next.ContainsKey(a)) next[a] = new List<Vector3Int>(); if (!next.ContainsKey(b)) next[b] = new List<Vector3Int>();
                    next[a].Add(b); next[b].Add(a);
                }
                Vector3 centre = Vector3.zero; foreach (var p in ring.Values) centre += p; centre /= ring.Count;
                Vector3 axis = Unit(limbCentre - centre);
                var keys = new List<Vector3Int>(ring.Keys);
                foreach (var k in keys) ring[k] -= axis * Vector3.Dot(ring[k] - centre, axis);
                for (int pass = 0; pass < 3; pass++)
                {
                    var smoothed = new Dictionary<Vector3Int, Vector3>();
                    foreach (var k in keys) { Vector3 sum = Vector3.zero; foreach (var other in next[k]) sum += ring[other]; smoothed[k] = Vector3.Lerp(ring[k], sum / next[k].Count, .5f); }
                    // smoothing shrinks a ring: give it back its girth
                    float was = 0, now = 0; foreach (var k in keys) { was += (ring[k] - centre).magnitude; now += (smoothed[k] - centre).magnitude; }
                    foreach (var k in keys) ring[k] = centre + (smoothed[k] - centre) * (now > 0 ? was / now : 1);
                }
                // neighbouring skin that now pokes past the cut is pressed back to it, or it shows as teeth around the rim
                var pressed = new Dictionary<Vector3Int, Vector3>();
                for (int t = 0; t < source.Length; t += 3)
                {
                    if ((owner.triangleLimb[t / 3] == limb) != severedSide) continue;
                    if (!ring.ContainsKey(key(source[t])) && !ring.ContainsKey(key(source[t + 1])) && !ring.ContainsKey(key(source[t + 2]))) continue;
                    for (int k = 0; k < 3; k++)
                    {
                        int i = source[t + k]; float past = Vector3.Dot(v[i] - centre, axis);
                        if (!ring.ContainsKey(key(i)) && (severedSide ? past < 0 : past > 0)) pressed[key(i)] = v[i] - axis * past;
                    }
                }
                // every copy of a moved vertex (skin, flesh, hard edges) moves together, or the surface cracks open
                for (int i = 0; i < basePositions.Length; i++)
                {
                    if (ring.TryGetValue(key(i), out var to))
                    {
                        v[i] = to;
                        if (bone >= 0) weights[i] = new BoneWeight { boneIndex0 = bone, weight0 = 1 };
                    }
                    else if (pressed.TryGetValue(key(i), out to)) v[i] = to;
                }
            }

            // Vector3.normalized rounds to zero at the size of this mesh's units
            static Vector3 Unit(Vector3 d) { float length = d.magnitude; return length > 0 ? d / length : Vector3.up; }

            // one flat flesh triangle with its own vertices and a tiling planar UV
            void Raw(int a, int b, int c, Vector3 facing)
            {
                var across = Unit(Vector3.Cross(facing, Mathf.Abs(facing.y) < .9f ? Vector3.up : Vector3.right)); var up = Vector3.Cross(facing, across);
                var normal = Unit(Vector3.Cross(v[b] - v[a], v[c] - v[a]));
                if (Vector3.Dot(normal, facing) < 0) normal = -normal;
                foreach (int old in new[] { a, b, c })
                {
                    int i = Copy(old); n[i] = normal; region[i] = rawPart;
                    uv[i] = new Vector2(Vector3.Dot(v[i], across), Vector3.Dot(v[i], up)) / (FleshTile * unit);
                    raw.Add(i);
                }
            }

            int Copy(int i)
            {
                v.Add(v[i]); n.Add(n[i]); uv.Add(uv[i]); weights.Add(weights[i]); region.Add(0);
                if (tangents.Count > 0) tangents.Add(tangents[i]);
                for (int s = 0; s < shapeV.Length; s++) { shapeV[s].Add(shapeV[s][i]); shapeN[s].Add(shapeN[s][i]); shapeT[s].Add(shapeT[s][i]); }
                return v.Count - 1;
            }

            // a new vertex inside a triangle: everything interpolated, skin weights mixed so it deforms with its surface
            int Blend(int[] c, Vector3 mix)
            {
                int i = Copy(c[0]);
                v[i] = v[c[0]] * mix.x + v[c[1]] * mix.y + v[c[2]] * mix.z;
                n[i] = (n[c[0]] * mix.x + n[c[1]] * mix.y + n[c[2]] * mix.z).normalized;
                uv[i] = uv[c[0]] * mix.x + uv[c[1]] * mix.y + uv[c[2]] * mix.z;
                for (int s = 0; s < shapeV.Length; s++)
                    foreach (var list in new[] { shapeV[s], shapeN[s], shapeT[s] }) list[i] = list[c[0]] * mix.x + list[c[1]] * mix.y + list[c[2]] * mix.z;
                var sum = new Dictionary<int, float>();
                for (int k = 0; k < 3; k++)
                {
                    var w = weights[c[k]];
                    void Take(int bone, float amount) { sum.TryGetValue(bone, out float had); sum[bone] = had + amount * mix[k]; }
                    Take(w.boneIndex0, w.weight0); Take(w.boneIndex1, w.weight1); Take(w.boneIndex2, w.weight2); Take(w.boneIndex3, w.weight3);
                }
                var best = new List<KeyValuePair<int, float>>(sum); best.Sort((x, y) => y.Value.CompareTo(x.Value));
                while (best.Count < 4) best.Add(default);
                float all = best[0].Value + best[1].Value + best[2].Value + best[3].Value;
                weights[i] = new BoneWeight
                {
                    boneIndex0 = best[0].Key, weight0 = best[0].Value / all, boneIndex1 = best[1].Key, weight1 = best[1].Value / all,
                    boneIndex2 = best[2].Key, weight2 = best[2].Value / all, boneIndex3 = best[3].Key, weight3 = best[3].Value / all
                };
                return i;
            }

            /// <summary>
            /// Lifts the skin of each wrapped part a few lumpy millimetres, so the bandage stands off the body like cloth.
            /// Offsets depend on position alone, so the split vertices of the flat-shaded body move together and never crack.
            /// </summary>
            public void Wrap(System.Func<int, bool> wrapped)
            {
                lift = new Vector3[v.Count]; bool any = false;
                var push = new Dictionary<Vector3Int, Vector3>();
                Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p / unit * 10000);
                for (int i = 0; i < v.Count; i++)
                    if (wrapped(AnatomyGraphic.Classify(owner.rig[weights[i].boneIndex0]))) { var k = Key(v[i]); push.TryGetValue(k, out var sum); push[k] = sum + n[i]; any = true; }
                if (!any) { lift = null; return; }
                for (int i = 0; i < v.Count; i++)
                {
                    var k = Key(v[i]); if (!push.TryGetValue(k, out var dir)) continue;
                    var cell = Vector3Int.FloorToInt(v[i] / (unit * .025f)); // 2.5 cm lumps: thicker where turns pile up
                    float lump = Mathf.Abs(Mathf.Sin(cell.x * 12.9898f + cell.y * 78.233f + cell.z * 37.719f) * 43758.5453f) % 1;
                    lift[i] = Unit(dir) * (WrapLift + lump * WrapLump) * unit;
                }
            }
            Vector3[] lift;
            const float WrapLift = .004f, WrapLump = .0035f; // metres off the skin; stays under the 8 mm of the closest garments (ClothingArt.Under)

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
                // uv2: the rest-space position and flesh part, where the shader wraps bandages
                // w: 2 on skin, part + 3 on flesh, so a mesh without this channel (reads 0 or 1) is never bandaged
                var rest = new List<Vector4>(v.Count); for (int i = 0; i < v.Count; i++) rest.Add(new Vector4(v[i].x, v[i].y, v[i].z, region[i] + 2));
                mesh.SetUVs(2, rest);
                if (lift != null) for (int i = 0; i < lift.Length; i++) v[i] += lift[i];
                mesh.SetVertices(v); // after rest: the pattern stays put while the cloth stands off the skin
                if (tangents.Count > 0) mesh.SetTangents(tangents); // same vertex layout as the intact body
                mesh.boneWeights = weights.ToArray(); mesh.bindposes = owner.intact.bindposes;
                mesh.subMeshCount = 2; mesh.SetTriangles(skin, 0); mesh.SetTriangles(raw, 1);
                for (int s = 0; s < shapeV.Length; s++)
                    mesh.AddBlendShapeFrame(owner.intact.GetBlendShapeName(shapes[s]), owner.intact.GetBlendShapeFrameWeight(shapes[s], 0), shapeV[s].ToArray(), shapeN[s].ToArray(), shapeT[s].ToArray());
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}

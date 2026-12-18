using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// A carcass or cut in the world. A carcass is its cut parts as jointed rigidbodies (the furred hide skinned over the
    /// same bones), so it hangs, lies and flops as one body, and each part can be targeted and taken off. It can be held
    /// rigid (on the spit, on a shoulder) or left to physics until it comes to rest, when it is frozen where it lies.
    /// </summary>
    public sealed class FoodBody : MonoBehaviour, IOriginShift
    {
        /// <summary>The origin moved (see <see cref="IOriginShift"/>): positions kept from earlier frames move with the world.</summary>
        public void OriginMoved(Vector3 by) { foreach (var p in parts) { p.tip += by; p.was += by; } }

        public const float SettleSpeed = .07f, SettleSpin = .8f, SettleTime = .6f, Timeout = 9;
        public FoodData food;
        /// <summary>The record this shows, or 0.</summary>
        [System.NonSerialized] public uint record;
        public bool Simulating { get; private set; }
        public bool Settled { get; private set; }

        sealed class Part
        {
            public int index; public Transform t; public Rigidbody body; public MeshCollider collider; public Mesh mesh; public MeshRenderer view;
            public Vector3 pivot, centre;   // model frame
            public Vector3 tip, speed, was; public bool swinging; public Quaternion hang;   // carried: the limb's loose end
        }
        readonly List<Part> parts = new List<Part>();
        SkinnedMeshRenderer fur, bare; Mesh furMesh, bareMesh; int[] furPart, barePart;   // the hide (feathers on a bird), and a bird's plucked skin
        float elapsed, still; int highlighted;
        sealed class Skinning { public Mesh mesh; public int[] part; }
        static readonly Dictionary<string, Skinning> hides = new Dictionary<string, Skinning>();
        static readonly Dictionary<string, Vector3[]> pivots = new Dictionary<string, Vector3[]>();
        static PhysicMaterial limp;

        public static FoodBody Create(FoodData food, Transform parent)
        {
            var go = new GameObject(food.Name) { layer = 2 }; go.transform.SetParent(parent, false);
            var body = go.AddComponent<FoodBody>(); body.food = food;
            if (food.Whole) body.BuildCarcass(); else body.BuildCut();
            body.Paint(); body.Show();
            return body;
        }

        void BuildCut()
        {
            if (food.IsLimb) { BuildLimb(); return; }
            var mesh = FoodLook.CutMesh(food);
            Add(0, mesh, Vector3.zero, Vector3.zero, FoodLook.Meat(food), Mathf.Max(.2f, food.TotalMeat));
        }

        // the very limb that came off: its owner's skin, wounds and what it wore
        void BuildLimb()
        {
            var model = CharacterPresentation.Limb(food);
            Add(0, Instantiate(model.mesh), Vector3.zero, Vector3.zero, model.skin, 3);
            var part = parts[0];
            part.view.sharedMaterials = new[] { model.skin, model.flesh };
            foreach (var (mesh, piece) in model.clothes)
            {
                var worn = new GameObject(piece.ToString(), typeof(MeshFilter), typeof(MeshRenderer)) { layer = 2 };
                worn.transform.SetParent(part.t, false);
                worn.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = worn.GetComponent<MeshRenderer>(); renderer.sharedMaterial = model.skin;
                var block = new MaterialPropertyBlock(); block.SetFloat("_Cloth", 1); block.SetTexture("_ClothTex", ClothingArt.Cloth(piece)); renderer.SetPropertyBlock(block);
            }
        }

        void BuildCarcass()
        {
            var c = food.Config;
            var at = Pivots(c);
            float total = 0; foreach (var p in c.parts) total += p.meat + .5f;
            for (int i = 0; i < c.parts.Length; i++)
            {
                if (food.Removed(i)) continue;
                var model = FoodLook.Part(c, c.parts[i].name);
                var mesh = Instantiate(model.mesh);
                var v = mesh.vertices; for (int k = 0; k < v.Length; k++) v[k] -= at[i];
                mesh.vertices = v; mesh.RecalculateBounds();
                Add(i, mesh, at[i], model.centre, FoodLook.Meat(food), c.weight * (c.parts[i].meat + .5f) / total);
            }
            if (!food.skinned && !food.plucked) fur = BuildHide(c, at, food.HideModel, food.HideTexture, out furMesh, out furPart);
            if (c.Pluckable && (!food.skinned || food.removed == 0)) bare = BuildHide(c, at, c.pluckedModel, c.pluckedTexture, out bareMesh, out barePart);
        }

        // Each part turns about where it was cut from the part it hangs on: the middle of the shared seam.
        static Vector3[] Pivots(CarcassConfig c)
        {
            if (pivots.TryGetValue(c.skinnedModel, out var cached)) return cached;
            var at = new Vector3[c.parts.Length];
            for (int i = 0; i < at.Length; i++)
            {
                var own = FoodLook.Part(c, c.parts[i].name); at[i] = own.centre;
                int parent = c.Part(c.parts[i].attach); if (parent < 0) continue;
                var mine = own.mesh.vertices; var theirs = FoodLook.Part(c, c.parts[parent].name).mesh.vertices;
                var near = new float[mine.Length]; float least = float.MaxValue;
                for (int a = 0; a < mine.Length; a++)
                {
                    float d = float.MaxValue; foreach (var b in theirs) d = Mathf.Min(d, (mine[a] - b).sqrMagnitude);
                    near[a] = Mathf.Sqrt(d); least = Mathf.Min(least, near[a]);
                }
                var sum = Vector3.zero; int n = 0;
                for (int a = 0; a < mine.Length; a++) if (near[a] < least + .025f) { sum += mine[a]; n++; }
                at[i] = sum / n;
            }
            return pivots[c.skinnedModel] = at;
        }

        // The furred carcass is the same surface as the parts, so every vertex follows the part it lies on, blended at seams.
        SkinnedMeshRenderer BuildHide(CarcassConfig c, Vector3[] at, string model, string texture, out Mesh made, out int[] owners)
        {
            if (!hides.TryGetValue(model, out var hide) || !hide.mesh)
            {
                var source = FoodLook.Model(model)[0].mesh;
                var mesh = Instantiate(source); var v = mesh.vertices;
                var clouds = new Vector3[c.parts.Length][];
                for (int i = 0; i < clouds.Length; i++) clouds[i] = FoodLook.Part(c, c.parts[i].name).mesh.vertices;
                var weights = new BoneWeight[v.Length]; var owner = new int[v.Length]; var near = new float[clouds.Length];
                float blend = c.hauled ? .07f : .025f;
                for (int k = 0; k < v.Length; k++)
                {
                    int first = 0, second = -1;
                    for (int i = 0; i < clouds.Length; i++)
                    {
                        float d = float.MaxValue; foreach (var p in clouds[i]) d = Mathf.Min(d, (v[k] - p).sqrMagnitude);
                        near[i] = Mathf.Sqrt(d); if (near[i] < near[first]) first = i;
                    }
                    for (int i = 0; i < clouds.Length; i++) if (i != first && (second < 0 || near[i] < near[second])) second = i;
                    float w = second < 0 ? 0 : Mathf.Clamp01(.5f * (1 - (near[second] - near[first]) / blend));
                    weights[k] = new BoneWeight { boneIndex0 = first, weight0 = 1 - w, boneIndex1 = Mathf.Max(0, second), weight1 = w };
                    owner[k] = first;
                }
                var bind = new Matrix4x4[at.Length]; for (int i = 0; i < at.Length; i++) bind[i] = Matrix4x4.Translate(-at[i]);
                mesh.boneWeights = weights; mesh.bindposes = bind;
                hides[model] = hide = new Skinning { mesh = mesh, part = owner };
            }
            owners = hide.part; made = Instantiate(hide.mesh);
            var go = new GameObject("Hide") { layer = 2 }; go.transform.SetParent(transform, false);
            var skin = go.AddComponent<SkinnedMeshRenderer>();
            var bones = new Transform[c.parts.Length];
            foreach (var p in parts) bones[p.index] = p.t;
            for (int i = 0; i < bones.Length; i++) if (!bones[i]) bones[i] = transform;
            skin.bones = bones; skin.sharedMesh = made; skin.rootBone = parts[0].t; skin.updateWhenOffscreen = true;
            skin.sharedMaterial = FoodLook.Fur(texture);
            return skin;
        }

        void Add(int index, Mesh mesh, Vector3 pivot, Vector3 centre, Material material, float mass)
        {
            var go = new GameObject("Part " + index, typeof(MeshFilter), typeof(MeshRenderer)) { layer = 2 };
            go.transform.SetParent(transform, false); go.transform.localPosition = pivot;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var view = go.GetComponent<MeshRenderer>(); view.sharedMaterial = material;
            if (!limp) limp = new PhysicMaterial("Limp meat") { dynamicFriction = .9f, staticFriction = 1, frictionCombine = PhysicMaterialCombine.Maximum, bounceCombine = PhysicMaterialCombine.Minimum };
            var collider = go.AddComponent<MeshCollider>(); collider.convex = true; collider.sharedMesh = mesh; collider.sharedMaterial = limp; collider.isTrigger = true;
            var body = go.AddComponent<Rigidbody>(); body.isKinematic = true; body.mass = Mathf.Max(.15f, mass);
            foreach (var other in parts) Physics.IgnoreCollision(collider, other.collider);
            parts.Add(new Part { index = index, t = go.transform, body = body, collider = collider, mesh = mesh, view = view, pivot = pivot, centre = centre });
        }

        // ------------------------------------------------------------------ posing
        /// <summary>The model's own pose; limp > 0 lets the limbs and head hang toward <paramref name="down"/> (model frame).</summary>
        public void Rigid(float slack = 0, Vector3 down = default)
        {
            Stop();
            var c = food.Config;
            foreach (var p in parts)
            {
                var turn = Quaternion.identity;
                if (slack > 0 && food.Whole && c.parts[p.index].swing >= 30)
                    turn = Quaternion.Slerp(turn, Quaternion.FromToRotation((p.centre - p.pivot).normalized, down.normalized), slack);
                p.t.localPosition = p.pivot; p.t.localRotation = turn; p.hang = turn; p.swinging = false;
            }
            Settled = true;
        }

        // ponytail: fixed angles, and the tail root measured on the wolf mesh (the only hauled animal); move to CarcassConfig with a second one
        const float HeadDroop = 40, TailDroop = 65, TailRoot = -.5f, TailBend = .14f;

        /// <summary>How far the trunk's middle is above where the wolf's lies (carrying was fitted to it): some models stand on their origin.</summary>
        public float TrunkHeight { get { var trunk = parts.Find(p => p.index == 0); return trunk == null ? 0 : trunk.centre.y + .085f; } }

        /// <summary>A held carcass's head and tail fall. Call once, after <see cref="Rigid"/>, on a body made for carrying.</summary>
        public void Droop()
        {
            var c = food.Config; int head = c.Part("Head");
            foreach (var p in parts)
            {
                if (p.index == head) p.t.localRotation = Quaternion.Euler(HeadDroop, 0, 0);
                else if (p.index == 0) BendTail(p.mesh, p.pivot, null);   // the tail is part of the trunk's mesh
            }
            if (fur) BendTail(furMesh, Vector3.zero, furPart);
            if (bare) BendTail(bareMesh, Vector3.zero, barePart);
        }

        // curls everything behind the root down, easing in over the first bit so the rump does not crease
        static void BendTail(Mesh mesh, Vector3 offset, int[] owner)
        {
            var v = mesh.vertices; var n = mesh.normals;
            float height = 0; int count = 0;
            for (int i = 0; i < v.Length; i++)
                if ((owner == null || owner[i] == 0) && Mathf.Abs(v[i].z + offset.z - TailRoot) < .06f) { height += v[i].y + offset.y; count++; }
            if (count == 0) return;
            var root = new Vector3(0, height / count, TailRoot) - offset;
            for (int i = 0; i < v.Length; i++)
            {
                float behind = root.z - v[i].z;
                if (behind <= 0 || owner != null && owner[i] != 0) continue;
                var turn = Quaternion.Euler(-TailDroop * Mathf.SmoothStep(0, 1, behind / TailBend), 0, 0);
                v[i] = root + turn * (v[i] - root); n[i] = turn * n[i];
            }
            mesh.vertices = v; mesh.normals = n; mesh.RecalculateBounds();
        }

        /// <summary>
        /// One step of a dead limb's loose end: it falls, follows its pivot, loses its swing to the flesh, stays within
        /// <paramref name="limit"/> degrees of <paramref name="rest"/> and out of the carrier's trunk (a capsule). World space.
        /// </summary>
        public static Vector3 Dangle(Vector3 pivot, Vector3 pivotSpeed, Vector3 tip, ref Vector3 speed, Vector3 rest, float length, float limit, float dt, Vector3 low, Vector3 high, float radius)
        {
            speed += Physics.gravity * dt;
            speed = pivotSpeed + (speed - pivotSpeed) * Mathf.Exp(-5 * dt);
            var way = Vector3.RotateTowards(rest, tip + speed * dt - pivot, limit * Mathf.Deg2Rad, 0).normalized;
            way = Vector3.Slerp(way, rest, 1 - Mathf.Exp(-3 * dt));   // stiffness of the joint itself, so it never keeps rocking
            var next = pivot + way * length;
            var spine = high - low;
            var near = low + spine * Mathf.Clamp01(Vector3.Dot(next - low, spine) / Mathf.Max(1e-5f, spine.sqrMagnitude));
            if ((next - near).sqrMagnitude < radius * radius) next = pivot + (near + (next - near).normalized * radius - pivot).normalized * length;
            speed = (next - tip) / dt;
            return next;
        }

        // ponytail: legs only, one segment each (the model has no knee); head and trunk stay rigid
        /// <summary>Lets a carried carcass's legs hang and sway. Call every frame after the body has been placed.</summary>
        public void Sway(float dt, Vector3 low, Vector3 high, float radius)
        {
            if (!food.Whole || dt <= 0) return;
            var c = food.Config; float step = Mathf.Min(dt, 1f / 30);
            foreach (var p in parts)
            {
                if (c.parts[p.index].swing < 30) continue;
                var along = p.centre - p.pivot; float length = along.magnitude * 1.3f;
                var pivot = transform.TransformPoint(p.pivot);
                var rest = transform.rotation * (p.hang * along.normalized);
                if (!p.swinging || (pivot - p.was).sqrMagnitude > .25f) { p.swinging = true; p.tip = pivot + rest * length; p.speed = Vector3.zero; p.was = pivot; }
                p.tip = Dangle(pivot, (pivot - p.was) / dt, p.tip, ref p.speed, rest, length, c.parts[p.index].swing * .6f, step, low, high, radius);
                p.was = pivot;
                p.t.rotation = Quaternion.FromToRotation(rest, p.tip - pivot) * transform.rotation * p.hang;
            }
        }

        
/// <summary>
        /// Gives the body to physics from where it is posed now. Secured parts (the hocks on a skinning frame) stay put.
        /// Joints are measured from the model pose, so call it in that pose; <see cref="Restore"/> may follow.
        /// </summary>
        public void Ragdoll(bool hung)
        {
            Settled = false; Simulating = true; elapsed = still = 0;
            var c = food.Config;
            Physics.SyncTransforms();
            foreach (var p in parts)
            {
                bool tied = hung && food.Whole && c.parts[p.index].secured;
                p.collider.isTrigger = tied;   // tied limbs lie against the frame without being pushed off it
                var b = p.body;
                b.isKinematic = tied; b.drag = .3f; b.angularDrag = 3; b.maxDepenetrationVelocity = 1; b.maxAngularVelocity = 12;
                b.solverIterations = 14; b.solverVelocityIterations = 6; b.interpolation = RigidbodyInterpolation.Interpolate;
                b.inertiaTensor = Vector3.Max(b.inertiaTensor, Vector3.one * (b.mass * .003f));
            }
            if (!food.Whole) return;
            foreach (var p in parts)
            {
                var config = c.parts[p.index]; int up = c.Part(config.attach);
                var parent = parts.Find(q => q.index == up); if (parent == null) continue;
                var joint = p.t.gameObject.AddComponent<CharacterJoint>(); joint.connectedBody = parent.body; joint.anchor = Vector3.zero;
                joint.enableProjection = true; joint.projectionDistance = .01f; joint.projectionAngle = 8;
                var along = (p.centre - p.pivot).normalized; if (along.sqrMagnitude < .5f) along = Vector3.forward;
                joint.axis = along; joint.swingAxis = Vector3.Cross(along, Mathf.Abs(along.y) > .9f ? Vector3.right : Vector3.up).normalized;
                joint.lowTwistLimit = new SoftJointLimit { limit = -config.twist }; joint.highTwistLimit = new SoftJointLimit { limit = config.twist };
                joint.swing1Limit = new SoftJointLimit { limit = config.swing }; joint.swing2Limit = new SoftJointLimit { limit = config.swing };
            }
        }

        /// <summary>Starts every free part moving (a body thrown down or knocked).</summary>
        public void Push(Vector3 velocity) { foreach (var p in parts) if (!p.body.isKinematic) p.body.velocity = velocity; }

        void Stop()
        {
            Simulating = false;
            foreach (var j in GetComponentsInChildren<Joint>()) Destroy(j);
            foreach (var p in parts) { p.body.interpolation = RigidbodyInterpolation.None; p.body.isKinematic = true; p.collider.isTrigger = true; }
        }

        void FixedUpdate()
        {
            if (!Simulating) return;
            elapsed += Time.fixedDeltaTime;
            bool calm = true;
            foreach (var p in parts)
            {
                if (p.body.isKinematic) continue;
                // slack flesh soaks up the swing: after a few seconds the damping rises so it cannot rock for ever
                float stiff = Mathf.Clamp01((elapsed - 3) / 3);
                p.body.drag = Mathf.Lerp(.3f, 3, stiff); p.body.angularDrag = Mathf.Lerp(3, 12, stiff);
                calm &= p.body.velocity.sqrMagnitude < SettleSpeed * SettleSpeed && p.body.angularVelocity.sqrMagnitude < SettleSpin * SettleSpin;
            }
            still = calm ? still + Time.fixedDeltaTime : 0;
            if (elapsed > Timeout || elapsed > .8f && still >= SettleTime) { Stop(); Settled = true; }
        }

        /// <summary>World poses of every config part (a removed part keeps zeroes), for saving and sharing.</summary>
        public void Capture(out Vector3[] at, out Quaternion[] turn)
        {
            int n = food.Whole ? food.Config.parts.Length : 1; at = new Vector3[n]; turn = new Quaternion[n];
            foreach (var p in parts) { at[p.index] = p.t.position; turn[p.index] = p.t.rotation; }
        }

        /// <summary>Puts the parts where they were saved. Settled: and freezes them there.</summary>
        public bool Restore(Vector3[] at, Quaternion[] turn, bool settled)
        {
            if (at == null || turn == null || turn.Length != at.Length || at.Length != (food.Whole ? food.Config.parts.Length : 1)) return false;
            if (settled) Stop();
            foreach (var p in parts) { p.t.SetPositionAndRotation(at[p.index], turn[p.index]); p.body.position = at[p.index]; p.body.rotation = turn[p.index]; }
            if (settled) Settled = true;
            return true;
        }

        // ------------------------------------------------------------------ looks
        public void Paint()
        {
            foreach (var p in parts)
            {
                if (!food.Whole) continue;   // a cut's mesh is painted as it is made, and remade as it changes
                var colours = p.mesh.colors; var normals = p.mesh.normals;
                for (int i = 0; i < colours.Length; i++) FoodLook.Paint(colours, normals, i, food.cooking[p.index], false);
                p.mesh.colors = colours;
            }
            if (food.IsLimb) FoodLook.PaintSkin(parts[0].mesh, food.cooking[0]);
            else if (!food.Whole) FoodLook.PaintCut(food, parts[0].mesh);
            PaintHide(furMesh, furPart); PaintHide(bareMesh, barePart);
        }

        void PaintHide(Mesh mesh, int[] owner)
        {
            if (!mesh) return;
            var colours = mesh.colors; var normals = mesh.normals;
            for (int i = 0; i < colours.Length; i++) FoodLook.Paint(colours, normals, i, food.cooking[owner[i]], true);
            mesh.colors = colours;
        }

        /// <summary>
        /// Whole: fur. Skinned: meat. In between, the hide is peeled down from the hocks: meat above the cut line, fur below.
        /// A bird is plucked the same way first: plucked skin above the line, feathers below; then that skin is the hide.
        /// </summary>
        public void Show()
        {
            bool plucking = bare && !food.plucked;
            var hide = plucking ? fur : bare ? bare : fur; var under = plucking ? bare : null;
            float peel = plucking ? food.pluck : food.skin;
            if (fur) fur.enabled = false;
            if (bare) bare.enabled = false;
            bool off = food.skinned && !bare;   // a plucked bird keeps its skin until the first cut
            if (hide) hide.enabled = !off;
            bool peeling = hide && !food.skinned && peel > 0;
            var fb = new MaterialPropertyBlock(); var mb = new MaterialPropertyBlock(); var ub = new MaterialPropertyBlock();
            if (peeling)
            {
                var b = Bounds; float line = Mathf.Lerp(b.max.y, b.min.y, peel);
                fb.SetVector("_RevealPlane", new Vector4(0, -1, 0, line)); (under ? ub : mb).SetVector("_RevealPlane", new Vector4(0, 1, 0, -line));
            }
            if (hide) hide.SetPropertyBlock(fb);
            if (under) { under.enabled = peeling; under.SetPropertyBlock(ub); }
            foreach (var p in parts)
            {
                p.view.enabled = !hide || off || peeling && !under;
                if ((highlighted & 1 << p.index) != 0) mb.SetColor("_Emission", new Color(.2f, .13f, .03f)); else mb.SetColor("_Emission", Color.black);
                p.view.SetPropertyBlock(mb);
            }
        }

        /// <summary>Warms the parts the knife would take (a bit each; 0: none).</summary>
        public void Highlight(int mask) { if (mask != highlighted) { highlighted = mask; Show(); } }

        public Bounds Bounds
        {
            get
            {
                // from the meshes, not the renderers: a hidden renderer's bounds are not kept up to date
                var b = new Bounds(parts[0].t.TransformPoint(parts[0].mesh.bounds.center), Vector3.zero);
                foreach (var p in parts)
                {
                    var m = p.mesh.bounds;
                    for (int i = 0; i < 8; i++) b.Encapsulate(p.t.TransformPoint(m.center + Vector3.Scale(m.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2 & 1) * 2 - 1))));
                }
                return b;
            }
        }

        /// <summary>The part whose surface a ray meets first, or -1. The meshes, not the colliders: a hull spans the gaps between limbs.</summary>
        public int PartAt(Ray ray, out float distance)
        {
            int found = -1; distance = float.MaxValue;
            foreach (var p in parts)
            {
                var from = p.t.InverseTransformPoint(ray.origin); var along = p.t.InverseTransformDirection(ray.direction);
                if (!p.mesh.bounds.IntersectRay(new Ray(from, along))) continue;
                var v = p.mesh.vertices; var tri = p.mesh.triangles;
                for (int i = 0; i < tri.Length; i += 3)
                {
                    // Moller-Trumbore, either face
                    var a = v[tri[i]]; var e1 = v[tri[i + 1]] - a; var e2 = v[tri[i + 2]] - a;
                    var h = Vector3.Cross(along, e2); float det = Vector3.Dot(e1, h); if (Mathf.Abs(det) < 1e-9f) continue;
                    var s = from - a; float u = Vector3.Dot(s, h) / det; if (u < 0 || u > 1) continue;
                    var q = Vector3.Cross(s, e1); float w = Vector3.Dot(along, q) / det; if (w < 0 || u + w > 1) continue;
                    float t = Vector3.Dot(e2, q) / det; if (t > 0 && t < distance) { distance = t; found = p.index; }
                }
            }
            return found;
        }

        internal bool PickupAt(Ray ray, out float distance)
        {
            distance = 0;
            if (food.Whole || food.IsLimb) return false;
            var p = parts[0];
            var bounds = p.mesh.bounds;
            const float minimum = .14f;
            var size = bounds.size;
            if (size.x >= minimum && size.y >= minimum && size.z >= minimum) return false;
            // Aim assistance in the cut's own frame, so it follows the meat even while rolling.
            bounds.size = Vector3.Max(size + Vector3.one * .04f, Vector3.one * minimum);
            return bounds.IntersectRay(new Ray(p.t.InverseTransformPoint(ray.origin), p.t.InverseTransformDirection(ray.direction)), out distance);
        }

        void OnDestroy() { foreach (var p in parts) Destroy(p.mesh); if (furMesh) Destroy(furMesh); if (bareMesh) Destroy(bareMesh); }
    }
}

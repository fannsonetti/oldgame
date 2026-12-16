using Primal.Gameplay;
using System.Collections.Generic;
using UnityEngine;

namespace Primal
{
    /// <summary>
    /// Places the lobby's survivors in the menu camp, each at a station of their own (see CampSeating): just the local player on the
    /// main menu, everyone connected in a world lobby. Survivors who are not in the lobby are not shown. Bodies are the game's own
    /// (Resources/Characters/Bodies): seated ones take the sitting pose, the others play the game's baked clips (CampActivityPose).
    /// </summary>
    public class CharacterShowcase : MonoBehaviour
    {
        [System.Serializable]
        public class Entry
        {
            public string displayName;
            [Tooltip("Turns the body to face along its anchor (the body exports face -Z, so 180).")]
            public GameObject model;       // used by the gameplay session; the menu loads bodies from Resources
            public Texture2D texture;
            public float yawOffset;
        }

        public struct Sitter
        {
            public string id, name;
            public CharacterKind character;
            public CharacterAppearance appearance;
            public bool present;
            public Outfit? worn;          // null: a new survivor's starting clothes
            public Outfit Showing => worn ?? CharacterOutfit.For(character);
        }

        sealed class Seated
        {
            public GameObject anchor;
            public Material material;
            public CharacterKind character;
            public CharacterAppearance appearance;
            public bool present;
            public Outfit worn;
        }

        public Entry[] characters;        // index = CharacterKind
        public Shader shader;
        [Tooltip("Soft key light on the local character while the camera is zoomed in for character selection.")]
        public Light previewFill;
        static float BedTop { get { var bed = BuildingDefinition.Find("bed"); return bed ? bed.LocalBounds.max.y : .2f; } }

        readonly Dictionary<string, Seated> party = new Dictionary<string, Seated>();
        bool editing;
        // Sticky seats: a member keeps their log while in the roster.
        readonly Dictionary<string, int> seats = new Dictionary<string, int>();
        public int SeatedCount => party.Count;
        public int PresentCount { get { int n = 0; foreach (var s in party.Values) if (s.present) n++; return n; } }

        public int Count => characters?.Length ?? 0;
        public string NameOf(int i) => characters[Mathf.Clamp(i, 0, Count - 1)].displayName;

        void Awake() { if (previewFill) previewFill.enabled = false; }
        void OnDestroy() { foreach (var s in party.Values) if (s.material) Destroy(s.material); }

        public void SetFocus(bool on)
        {
            editing = on;
            foreach (var pose in GetComponentsInChildren<SeatedPreviewPose>()) pose.SetEditing(on);
            if (!previewFill) return;
            previewFill.enabled = on;
            previewFill.transform.position = CampSeating.Position(0) + CampSeating.Rotation(0) * new Vector3(-.8f, 1.5f, 1.2f);
        }

        /// <summary>The first sitter takes seat 0 (the local player). Connected players are seated before absent ones.</summary>
        public void Show(IList<Sitter> roster)
        {
            var order = new List<Sitter>(roster.Count);
            foreach (var s in roster) if (s.present) order.Add(s); // only players in the lobby appear in camp
            var assigned = Assign(order);

            var gone = new List<string>();
            foreach (var id in party.Keys) if (!assigned.ContainsKey(id)) gone.Add(id);
            foreach (var id in gone) Remove(id);

            foreach (var sitter in order)
            {
                if (!assigned.TryGetValue(sitter.id, out int seat)) continue; // more survivors than logs
                Vector3 position = CampSeating.Position(seat); var rotation = CampSeating.Rotation(seat);
                if (party.TryGetValue(sitter.id, out var old) && old.character == sitter.character && old.present == sitter.present && old.appearance.Code == sitter.appearance.Code && old.worn == sitter.Showing)
                {
                    var motion = old.anchor.GetComponent<PartySeatMotion>(); motion.position = position; motion.rotation = rotation;
                    continue;
                }
                Remove(sitter.id);
                var anchor = new GameObject("Seat " + sitter.id).transform;
                anchor.SetParent(transform, false); anchor.SetPositionAndRotation(position, rotation);
                anchor.gameObject.AddComponent<PartySeatMotion>();
                var body = Spawn(seat, anchor, sitter, out var material);
                if (!body) { Destroy(anchor.gameObject); continue; }
                if (CampSeating.Activity(seat) == CampActivity.Sit) Hold(body, anchor, seat);
                party[sitter.id] = new Seated { anchor = anchor.gameObject, material = material, character = sitter.character, appearance = sitter.appearance, present = sitter.present, worn = sitter.Showing };
            }
        }

        Dictionary<string, int> Assign(List<Sitter> order)
        {
            var live = new HashSet<string>(); foreach (var s in order) live.Add(s.id);
            var stale = new List<string>(); foreach (var id in seats.Keys) if (!live.Contains(id)) stale.Add(id);
            foreach (var id in stale) seats.Remove(id);
            var result = new Dictionary<string, int>(); var taken = new HashSet<int>();
            if (order.Count > 0) { result[order[0].id] = 0; taken.Add(0); }
            for (int i = 1; i < order.Count; i++)
            {
                var id = order[i].id;
                if (!seats.TryGetValue(id, out int seat) || taken.Contains(seat))
                {
                    seat = -1;
                    // prefer a log nobody else remembers, so newcomers take additional seats
                    foreach (int s in CampSeating.FillOrder) if (seat < 0 && s != 0 && !taken.Contains(s) && !seats.ContainsValue(s)) seat = s;
                    foreach (int s in CampSeating.FillOrder) if (seat < 0 && s != 0 && !taken.Contains(s)) seat = s;
                }
                if (seat < 0) continue;
                result[id] = seat; taken.Add(seat);
            }
            foreach (var pair in result) seats[pair.Key] = pair.Value;
            return result;
        }

        void Remove(string id)
        {
            if (!party.TryGetValue(id, out var s)) return;
            if (s.anchor) { s.anchor.SetActive(false); Destroy(s.anchor); }
            if (s.material) Destroy(s.material);
            party.Remove(id);
        }

        [System.Serializable]
        public class HeldProp
        {
            public ItemId item;
            [Tooltip("Direction the item's +Y points, in seat space (+Z = towards the fire).")]
            public Vector3 aim = Vector3.up;
        }
        [Tooltip("Item held in the right hand by a seated survivor, by seat index (the game's own item model).")]
        public HeldProp[] seatProps;

        void Hold(GameObject body, Transform anchor, int seat)
        {
            if (seatProps == null || seat >= seatProps.Length || seatProps[seat].item == ItemId.None) return;
            var mesh = ItemModels.Build(seatProps[seat].item, new System.Random(7 + (int)seatProps[seat].item));
            if (!mesh) return;
            Transform hand = null, arm = null;
            foreach (var t in body.GetComponentsInChildren<Transform>())
            {
                if (t.name == "Hand.R") hand = t;
                else if (t.name == "LowerArm.R") arm = t;
            }
            if (!hand || !arm) return;
            var p = new GameObject("Held " + seatProps[seat].item, typeof(MeshFilter), typeof(MeshRenderer)); // world scale; bones carry the FBX unit scale
            p.GetComponent<MeshFilter>().sharedMesh = mesh;
            p.GetComponent<MeshRenderer>().sharedMaterial = ItemModels.HeldMaterial(seatProps[seat].item);
            p.transform.position = hand.position + (hand.position - arm.position).normalized * .07f; // in the palm
            p.transform.rotation = Quaternion.FromToRotation(Vector3.up, anchor.rotation * seatProps[seat].aim.normalized);
            p.transform.SetParent(hand, true);
        }

        static readonly ItemId[] stationTools = { ItemId.None, ItemId.None, ItemId.WoodHammer, ItemId.StoneAxe, ItemId.None };

        GameObject Spawn(int seat, Transform anchor, Sitter sitter, out Material mat)
        {
            mat = null;
            int index = Mathf.Clamp((int)sitter.character, 0, Mathf.Max(0, Count - 1));
            if (Count == 0 || !shader) return null;
            var e = characters[index];
            var model = sitter.appearance.Model(sitter.character, null);
            if (!model) { Debug.LogError($"[Primal] No body {sitter.appearance.BodyName(sitter.character)} in Resources/Characters/Bodies."); return null; }
            var go = Instantiate(model, anchor.position, anchor.rotation * Quaternion.Euler(0, e.yawOffset, 0), anchor);
            go.name = sitter.name;
            var activity = CampSeating.Activity(seat);
            SeatedPreviewPose pose = null;
            if (activity == CampActivity.Sit) { pose = go.AddComponent<SeatedPreviewPose>(); pose.Initialize(anchor, editing); }
            else
            {
                float bedTop = activity == CampActivity.Sleep ? BedTop : 0;
                go.AddComponent<CampActivityPose>().Initialize(sitter.appearance.BodyName(sitter.character), sitter.character == CharacterKind.Cavewoman, activity, stationTools[Mathf.Clamp(seat, 0, 4)], bedTop, seat * 1.7f);
            }
            mat = new Material(shader) { name = e.displayName };
            sitter.appearance.Apply(mat, sitter.character);
            mat.SetFloat("_ActorDetail", 1);
            if (!sitter.present) { mat.SetFloat("_Desaturate", .6f); mat.color = new Color(.76f, .78f, .84f); }
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int m = 0; m < mats.Length; m++) mats[m] = mat;
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
            }
            CharacterOutfit.Show(go.GetComponentInChildren<SkinnedMeshRenderer>(), mat, sitter.character, sitter.appearance, sitter.Showing);
            if (pose) foreach (var anim in go.GetComponentsInChildren<Animation>()) anim.enabled = false; // seated: the pose component poses the bind pose
            return go;
        }
    }

    public sealed class SeatedPreviewPose : MonoBehaviour
    {
        readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
        readonly Dictionary<Transform, Quaternion> rotations = new Dictionary<Transform, Quaternion>();
        readonly Dictionary<Transform, Vector3> positions = new Dictionary<Transform, Vector3>();
        Transform seat;
        bool fallback, editing, stable;
        float hipHeight = .52f;
        public bool UsesBindPose => stable;
        public void Initialize(Transform anchor, bool focus)
        {
            seat = anchor;
            editing = focus;
            var renderer = GetComponentInChildren<SkinnedMeshRenderer>();
            stable = renderer && renderer.sharedMesh.name.Contains("_Body_");
            if (stable)
            {
                // The FBX default transforms contain an animation frame, not the mesh's bind pose.
                var bind = renderer.sharedMesh.bindposes;
                var world = new Matrix4x4[bind.Length];
                for (int i = 0; i < bind.Length; i++) world[i] = renderer.transform.localToWorldMatrix * bind[i].inverse;
                for (int i = 0; i < bind.Length; i++)
                {
                    renderer.bones[i].SetPositionAndRotation(world[i].GetColumn(3), world[i].rotation);
                }
            }
            foreach (var bone in GetComponentsInChildren<Transform>())
            { bones[bone.name] = bone; rotations[bone] = bone.localRotation; positions[bone] = bone.localPosition; }
            if (bones.TryGetValue("Hips", out var hips) && bones.TryGetValue("UpperLeg.L", out var upper)
                && bones.TryGetValue("LowerLeg.L", out var lower) && bones.TryGetValue("Foot.L", out var foot))
                hipHeight = .06f + Vector3.Distance(lower.position, foot.position) * .965f
                    + Vector3.Distance(upper.position, lower.position) * .08f + hips.position.y - upper.position.y;
            if (bones.TryGetValue("UpperLeg.L", out var thigh) && bones.TryGetValue("LowerLeg.L", out var knee))
                fallback = Vector3.Dot((knee.position - thigh.position).normalized, Vector3.down) > .8f;
            Apply();
        }
        public void SetEditing(bool on) { editing = on; Apply(); }
        void LateUpdate() => Apply();
        void Aim(string from, string to, Vector3 direction)
        {
            if (!bones.TryGetValue(from, out var bone) || !bones.TryGetValue(to, out var child)) return;
            bone.rotation = Quaternion.FromToRotation(child.position - bone.position, seat.rotation * direction) * bone.rotation;
        }
        void Apply()
        {
            if (editing || stable)
                foreach (var bone in rotations.Keys)
                { bone.localRotation = rotations[bone]; bone.localPosition = positions[bone]; }
            if (!fallback && bones.TryGetValue("UpperLeg.L", out var thigh) && bones.TryGetValue("LowerLeg.L", out var knee))
                fallback = Vector3.Dot((knee.position - thigh.position).normalized, Vector3.down) > .8f;
            if ((!fallback && !editing && !stable) || !seat || !bones.TryGetValue("Hips", out var hips)) return;
            hips.position = seat.position + Vector3.up * hipHeight - seat.forward * .03f;
            for (int i = 0; i < 2; i++)
            {
                string side = i == 0 ? ".L" : ".R"; float sign = i == 0 ? -1 : 1;
                Aim("Shoulder" + side, "UpperArm" + side, new Vector3(sign, -.10f, .06f));
                Aim("UpperLeg" + side, "LowerLeg" + side, new Vector3(sign * .12f, -.08f, 1));
                Aim("LowerLeg" + side, "Foot" + side, new Vector3(sign * .03f, -1, .28f));
                Aim("Foot" + side, "Toes" + side, new Vector3(0, -.25f, 1));
                Aim("UpperArm" + side, "LowerArm" + side, new Vector3(sign * .12f, -1, .35f));
                Aim("LowerArm" + side, "Hand" + side, new Vector3(-sign * .18f, -.40f, 1));
            }
        }
    }
}

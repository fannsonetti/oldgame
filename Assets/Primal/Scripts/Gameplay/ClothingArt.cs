using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// 3D clothing built at runtime as a shell over the bare body: the body's triangles are cut along straight planes,
    /// pushed outward and skinned with the weights they came from, so one rule fits both sexes and every shape.
    /// Each piece has its own small hide texture, wrapped around the torso and limbs.
    /// An item's model is that same shell (the loincloth is its own modelled mesh).
    /// </summary>
    public static class ClothingArt
    {
        /// <summary>Body blend shape that draws the small separate body details inside the hips (added on import).</summary>
        public const string Tuck = "Tuck";
        const float ModelSize = .32f; // largest side of the item as carried
        const float Under = .008f, Over = .017f, Raised = .004f; // metres off the skin; bands sit proud of their garment
        const int Tile = 64; const float TilesPerMetre = 1.25f;
        const float Band = .6f, Edge = .45f; // shade of the trim and of the cut edges

        static readonly Dictionary<(string, Outfit), Mesh> garments = new Dictionary<(string, Outfit), Mesh>();
        static readonly Dictionary<Outfit, Texture2D> textures = new Dictionary<Outfit, Texture2D>();
        static Texture2D loincloth;

        public static bool IsClothing(ItemId id) => id != ItemId.None && Items.Get(id).kind == "Clothing";

        public static Texture2D ItemTexture(ItemId id) =>
            id != ItemId.Loincloth ? Cloth(CharacterOutfit.PieceOf(id)) : loincloth ? loincloth : loincloth = Skin();

        /// <summary>The garment as worn on one body shape, skinned to that body's bones. Shared: do not destroy.</summary>
        public static Mesh Garment(string bodyName, Outfit piece)
        {
            if (garments.TryGetValue((bodyName, piece), out var cached) && cached) return cached;
            var body = Body(bodyName);
            if (!body) { Debug.LogError("[Primal] Missing body for clothing: " + bodyName); return null; }
            return garments[(bodyName, piece)] = CharacterOutfit.Modelled(piece, out var set, out var name) ? Armor(body, bodyName, set, name) : Tailor(body, bodyName, piece);
        }

        // ---------- modelled armour ----------

        const string ArmorPath = "Characters/Armor/";

        /// <summary>
        /// A modelled piece (Modeling/Clothing/*_pieces.py), exported once per body with that body's own rig: the same
        /// armature, so one matrix takes its mesh into the body's mesh space and its bones map over by name.
        /// </summary>
        static Mesh Armor(SkinnedMeshRenderer body, string bodyName, string set, string mesh)
        {
            var prefab = Resources.Load<GameObject>(ArmorPath + set + "_" + bodyName);
            var names = Array.ConvertAll(body.bones, b => b.name);
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear; // vertex colours are not converted for us
            var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var colors = new List<Color>(); var uvs = new List<Vector2>();
            var weights = new List<BoneWeight>(); var triangles = new List<int>();
            foreach (var part in mesh.Split('+')) // "A+B": several modelled meshes drawn as one piece
            {
                string suffix = "_" + part;
                var source = prefab ? Array.Find(prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true), r => r.name.EndsWith(suffix)) : null;
                if (!source || !source.sharedMesh || !source.sharedMesh.isReadable) { Debug.LogError("[Primal] Missing armour mesh " + bodyName + suffix); return null; }
                var map = new int[source.bones.Length];
                for (int i = 0; i < map.Length; i++)
                    if ((map[i] = Array.IndexOf(names, source.bones[i].name)) < 0) { Debug.LogError("[Primal] " + bodyName + suffix + " needs a bone the body lacks: " + source.bones[i].name); return null; }
                var from = source.sharedMesh; int hips = Array.FindIndex(source.bones, b => b.name == "Hips");
                if (hips < 0) { Debug.LogError("[Primal] " + bodyName + suffix + " is not skinned to the hips"); return null; }
                var toBody = body.sharedMesh.bindposes[map[hips]].inverse * from.bindposes[hips];
                var v = from.vertices; var n = from.normals; var c = from.colors; var w = from.boneWeights; int first = vertices.Count;
                for (int i = 0; i < v.Length; i++)
                {
                    v[i] = toBody.MultiplyPoint3x4(v[i]);
                    if (i < n.Length) n[i] = toBody.MultiplyVector(n[i]).normalized;
                    var bw = w[i];
                    bw.boneIndex0 = map[bw.boneIndex0]; bw.boneIndex1 = map[bw.boneIndex1]; bw.boneIndex2 = map[bw.boneIndex2]; bw.boneIndex3 = map[bw.boneIndex3];
                    w[i] = bw;
                }
                if (c.Length != v.Length) c = Enumerable.Repeat(Color.white, v.Length).ToArray();
                else if (linear) for (int i = 0; i < c.Length; i++) { var lin = c[i].linear; lin.a = 1; c[i] = lin; }
                vertices.AddRange(v); normals.AddRange(n); colors.AddRange(c); uvs.AddRange(from.uv); weights.AddRange(w);
                for (int s = 0; s < from.subMeshCount; s++) foreach (int t in from.GetTriangles(s)) triangles.Add(t + first);
            }
            var result = new Mesh { name = bodyName + " " + mesh };
            result.indexFormat = vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            result.SetVertices(vertices); result.SetNormals(normals); result.SetColors(colors); result.SetUVs(0, uvs);
            result.boneWeights = weights.ToArray(); result.bindposes = body.sharedMesh.bindposes; result.SetTriangles(triangles, 0);
            result.RecalculateBounds();
            return result;
        }

        /// <summary>A fresh mesh of the garment: centred, standing on the origin, front toward -z. Callers own it.</summary>
        public static Mesh Model(ItemId id)
        {
            string bodyName = id == ItemId.HideDress ? "Female_Body_Avg" : "Male_Body_Avg";
            var body = Body(id == ItemId.Loincloth ? "Loincloth_" + bodyName : bodyName);
            var source = !body ? null : id == ItemId.Loincloth ? body.sharedMesh : Garment(bodyName, CharacterOutfit.PieceOf(id));
            if (!source) { Debug.LogError("[Primal] Missing clothing model " + id); return new Mesh { name = id.ToString() }; }

            var matrix = body.transform.localToWorldMatrix;
            var vertices = source.vertices; var normals = source.normals; var uv = source.uv; var colors = source.colors; var triangles = new List<int>(source.triangles);
            if (Items.Get(id).wear == Wear.Hands || Items.Get(id).wear == Wear.Neck) // one of the pair: it sits an arm span apart and would draw as two specks
                for (int i = triangles.Count - 3; i >= 0; i -= 3)
                    if (matrix.MultiplyPoint3x4(vertices[triangles[i]]).x < 0) triangles.RemoveRange(i, 3);
            var bodyRig = Body(bodyName);
            var turn = Quaternion.Euler(0, Front(bodyRig) > 0 ? 180 : 0, 0);
            var map = new Dictionary<int, int>(); var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<Vector2>(); var c = new List<Color>();
            for (int i = 0; i < triangles.Count; i++)
            {
                int old = triangles[i];
                if (!map.TryGetValue(old, out int index))
                {
                    map[old] = index = v.Count;
                    v.Add(turn * matrix.MultiplyPoint3x4(vertices[old])); n.Add(turn * matrix.MultiplyVector(normals[old]).normalized);
                    t.Add(old < uv.Length ? uv[old] : Vector2.zero); c.Add(old < colors.Length && id != ItemId.Loincloth ? colors[old] : Color.white);
                }
                triangles[i] = index;
            }
            var bounds = new Bounds(v[0], Vector3.zero);
            foreach (var p in v) bounds.Encapsulate(p);
            float scale = ModelSize / Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            for (int i = 0; i < v.Count; i++) v[i] = (v[i] - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z)) * scale;
            var result = new Mesh { name = id.ToString() };
            result.SetVertices(v); result.SetNormals(n); result.SetUVs(0, t); result.SetColors(c); result.SetTriangles(triangles, 0);
            return result;
        }

        static SkinnedMeshRenderer Body(string name)
        {
            var prefab = Resources.Load<GameObject>("Characters/Bodies/" + name);
            return prefab ? prefab.GetComponentInChildren<SkinnedMeshRenderer>() : null;
        }

        static Vector3 Joint(SkinnedMeshRenderer r, string bone)
        {
            int i = Array.FindIndex(r.bones, b => b.name == bone);
            return i < 0 ? Vector3.zero : r.transform.localToWorldMatrix.MultiplyPoint3x4(r.sharedMesh.bindposes[i].inverse.MultiplyPoint3x4(Vector3.zero));
        }

        static float Front(SkinnedMeshRenderer r) => Mathf.Sign(Joint(r, "Toes.L").z - Joint(r, "Foot.L").z);

        // ---------- patterns ----------

        /// <summary>One cut of cloth: which bones' skin it covers, the planes that trim it (kept where all are >= 0), and its shade.</summary>
        sealed class Panel
        {
            public string[] bones; public Func<Vector3, float>[] cuts; public float off, shade;
        }

        static List<Panel> Pattern(SkinnedMeshRenderer body, string bodyName, Outfit piece, float crown)
        {
            var panels = new List<Panel>();
            Vector3 J(string bone) => Joint(body, bone);
            // everything on the legs and torso meets at the top of this shape's loincloth
            float waist = Waist(bodyName);
            // a garment from low to high, with a darker band along each edge that has a width
            void Tube(string[] bones, Func<Vector3, float> along, float low, float high, float off, float lowBand, float highBand, params Func<Vector3, float>[] sides)
            {
                void Cut(float from, float to, float lift, float shade)
                {
                    var cuts = new List<Func<Vector3, float>>(sides) { p => along(p) - from, p => to - along(p) };
                    panels.Add(new Panel { bones = bones, cuts = cuts.ToArray(), off = off + lift, shade = shade });
                }
                Cut(low, high, 0, 1);
                if (lowBand > 0) Cut(low, low + lowBand, Raised, Band);
                if (highBand > 0) Cut(high - highBand, high, Raised, Band);
            }
            var torso = new[] { "Hips", "Spine", "Chest", "Neck", "Shoulder", "UpperArm", "UpperLeg" };
            float neck = J("Neck").y, armX = Mathf.Abs(J("UpperArm.L").x), hem = waist - .035f;
            switch (piece)
            {
                case Outfit.WoolTunic: // cut like the hide shirt
                case Outfit.HideVest: // a shirt: the whole torso up to the neck, and short sleeves over the shoulders
                    float collar = neck + .015f;
                    Tube(torso, p => p.y, hem, collar, Over, .035f, .03f, p => armX - Mathf.Abs(p.x));
                    foreach (var side in new[] { ".L", ".R" })
                    {
                        Vector3 shoulder = J("UpperArm" + side), axis = J("LowerArm" + side) - shoulder;
                        float length = axis.magnitude, sign = Mathf.Sign(shoulder.x); axis /= length;
                        Tube(new[] { "Chest", "Neck", "Shoulder", "UpperArm" }, p => Vector3.Dot(p - shoulder, axis), -1, length * .62f, Over, 0, .035f,
                            p => p.x * sign - armX, p => collar - p.y);
                    }
                    break;
                case Outfit.HideDress:
                    // one shoulder: the neckline climbs from under one arm up over the other shoulder
                    float underarm = J("UpperArm.L").y - .11f, slope = (neck - .02f - underarm) / (armX * 1.5f);
                    Func<Vector3, float> line = p => underarm + (p.x + armX) * slope - p.y;
                    Tube(torso, p => p.y, hem, neck - .02f, Over, .035f, .035f, p => armX + .005f - Mathf.Abs(p.x), line);
                    panels.Add(new Panel { bones = torso, off = Over + Raised, shade = Band,
                        cuts = new Func<Vector3, float>[] { line, p => .04f - line(p), p => armX + .005f - Mathf.Abs(p.x), p => p.y - hem } });
                    break;
                case Outfit.Leggings:
                    Tube(new[] { "Hips", "Spine", "UpperLeg", "LowerLeg", "Foot" }, p => p.y, J("Foot.L").y + .09f, waist, Under, .03f, .03f);
                    break;
                case Outfit.HideBoots:
                    Tube(new[] { "LowerLeg", "Foot", "Toes" }, p => p.y, -1, J("Foot.L").y + .22f, Over, 0, 0);
                    Tube(new[] { "LowerLeg", "Foot" }, p => p.y, J("Foot.L").y + .18f, J("Foot.L").y + .225f, Over + Raised, .045f, 0);
                    break;
                case Outfit.HandWraps:
                    foreach (var side in new[] { ".L", ".R" })
                    {
                        Vector3 elbow = J("LowerArm" + side), axis = J("Hand" + side) - elbow;
                        float length = axis.magnitude, sign = Mathf.Sign(elbow.x); axis /= length;
                        Tube(new[] { "LowerArm", "Hand" }, p => Vector3.Dot(p - elbow, axis), length * .45f, length, Under, .03f, .03f, p => p.x * sign);
                    }
                    break;
                case Outfit.Headband:
                    Tube(new[] { "Head", "Neck" }, p => p.y, crown - .085f, crown - .045f, .012f, 0, 0);
                    break;
            }
            return panels;
        }

        // the top of this shape's loincloth
        static float Waist(string bodyName)
        {
            var cloth = Body("Loincloth_" + bodyName);
            if (!cloth) return Joint(Body(bodyName), "Hips").y + .06f;
            float top = 0; var m = cloth.transform.localToWorldMatrix;
            foreach (var p in cloth.sharedMesh.vertices) top = Mathf.Max(top, m.MultiplyPoint3x4(p).y);
            return top;
        }

        // ---------- tailoring ----------

        struct Point { public Vector3 at, lift, normal; public BoneWeight weight; }

        static Mesh Tailor(SkinnedMeshRenderer body, string bodyName, Outfit piece)
        {
            var mesh = body.sharedMesh; var matrix = body.transform.localToWorldMatrix; var back = matrix.inverse;
            var vertices = mesh.vertices; var normals = mesh.normals; var tris = mesh.triangles; var weights = mesh.boneWeights;
            var names = Array.ConvertAll(body.bones, b => b.name);
            float crown = 0;
            for (int i = 0; i < vertices.Length; i++) { vertices[i] = matrix.MultiplyPoint3x4(vertices[i]); crown = Mathf.Max(crown, vertices[i].y); }
            // the flat-shaded body splits its vertices; pushing them out along a shared normal keeps the shell closed
            var smooth = new Dictionary<Vector3Int, Vector3>();
            for (int i = 0; i < vertices.Length; i++)
            {
                var key = Key(vertices[i]); smooth.TryGetValue(key, out var sum);
                smooth[key] = sum + matrix.MultiplyVector(normals[i]).normalized;
            }
            // the tucked-away body details get no cloth of their own
            var detail = new Vector3[mesh.vertexCount]; int tuck = mesh.GetBlendShapeIndex(Tuck);
            if (tuck >= 0) mesh.GetBlendShapeFrameVertices(tuck, 0, detail, null, null);
            var hair = piece != Outfit.Headband && bodyName.StartsWith("Female") ? Hair(bodyName, mesh.uv, tris) : null; // only long hair lies over clothes

            var v = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var u = new List<Vector2>(); var w = new List<BoneWeight>(); var t = new List<int>();
            float front = Front(body), armX = Mathf.Abs(Joint(body, "UpperArm.L").x);
            // texture coordinates run around and along whichever of the torso, arm or leg the triangle belongs to
            Func<Vector3, Vector2> Wrapping(string bone, Vector3 centre)
            {
                string side = centre.x * Joint(body, "Hand.L").x > 0 ? ".L" : ".R";
                bool arm = (bone.Contains("Arm") || bone.StartsWith("Hand")) && Mathf.Abs(centre.x) > armX;
                bool leg = bone.Contains("Leg") || bone.StartsWith("Foot") || bone.StartsWith("Toes");
                Vector3 origin = arm ? Joint(body, "UpperArm" + side) : leg ? Joint(body, "UpperLeg" + side) : new Vector3(0, 0, Joint(body, "Spine").z);
                Vector3 axis = arm ? (Joint(body, "Hand" + side) - origin).normalized : Vector3.up;
                float repeats = arm || leg ? .5f : 1;
                Vector3 ahead = Vector3.ProjectOnPlane(Vector3.forward * front, axis).normalized, across = Vector3.Cross(axis, ahead);
                float Around(Vector3 p) => Mathf.Atan2(Vector3.Dot(p - origin, across), Vector3.Dot(p - origin, ahead)) / (2 * Mathf.PI) * repeats;
                float middle = Around(centre);
                return p =>
                {
                    float round = Around(p); // unwrapped toward the triangle's middle, so none stretches across the seam at the back
                    if (round - middle > repeats / 2) round -= repeats; else if (middle - round > repeats / 2) round += repeats;
                    return new Vector2(round, Vector3.Dot(p - origin, axis) * TilesPerMetre);
                };
            }
            void Corner(Vector3 at, Vector3 normal, BoneWeight weight, float shade, Vector2 uv)
            {
                at.y = Mathf.Max(0, at.y); // soles stay on the ground
                var color = new Color(shade, shade, shade);
                if (QualitySettings.activeColorSpace == ColorSpace.Linear) color = color.linear; // vertex colours are not converted for us
                color.a = 1;
                t.Add(v.Count); v.Add(back.MultiplyPoint3x4(at)); n.Add(back.MultiplyVector(normal).normalized); w.Add(weight); c.Add(color); u.Add(uv);
            }
            foreach (var panel in Pattern(body, bodyName, piece, crown))
            {
                var edges = new Dictionary<(Vector3Int, Vector3Int), (Point a, Point b, Vector2 ua, Vector2 ub, int uses)>();
                for (int k = 0; k < tris.Length; k += 3)
                {
                    var bone = names[weights[tris[k]].boneIndex0];
                    // long hair never reaches the arms: skin there that shifts with the hair colour must not leave holes
                    if (detail[tris[k]] != Vector3.zero || hair != null && hair[k / 3] && !bone.Contains("Arm") && !bone.StartsWith("Hand")) continue;
                    if (!Array.Exists(panel.bones, prefix => bone.StartsWith(prefix))) continue;
                    var shape = new List<Point>(8);
                    for (int j = 0; j < 3; j++)
                    {
                        int i = tris[k + j];
                        shape.Add(new Point { at = vertices[i], lift = smooth[Key(vertices[i])].normalized, normal = matrix.MultiplyVector(normals[i]).normalized, weight = weights[i] });
                    }
                    var wrap = Wrapping(bone, (shape[0].at + shape[1].at + shape[2].at) / 3);
                    foreach (var cut in panel.cuts) { shape = Clip(shape, cut); if (shape.Count < 3) break; }
                    if (shape.Count < 3) continue;
                    for (int j = 1; j + 1 < shape.Count; j++)
                        foreach (var p in new[] { shape[0], shape[j], shape[j + 1] }) Corner(p.at + p.lift * panel.off, p.normal, p.weight, panel.shade, wrap(p.at));
                    for (int j = 0; j < shape.Count; j++)
                    {
                        Point a = shape[j], b = shape[(j + 1) % shape.Count];
                        Vector3Int ka = Key(a.at), kb = Key(b.at); if (ka == kb) continue;
                        var key = Before(ka, kb) ? (ka, kb) : (kb, ka);
                        edges[key] = edges.TryGetValue(key, out var seen) ? (seen.a, seen.b, seen.ua, seen.ub, seen.uses + 1) : (a, b, wrap(a.at), wrap(b.at), 1);
                    }
                }
                // close the cut edges down to the skin, so the garment shows a thickness instead of a floating sheet
                foreach (var edge in edges.Values)
                {
                    if (edge.uses != 1) continue;
                    Point a = edge.a, b = edge.b; float shade = panel.shade * Edge;
                    Vector3 top0 = a.at + a.lift * panel.off, top1 = b.at + b.lift * panel.off;
                    var quad = new[] { (top0, a, edge.ua), (a.at, a, edge.ua), (b.at, b, edge.ub), (top0, a, edge.ua), (b.at, b, edge.ub), (top1, b, edge.ub) };
                    foreach (var (at, p, uv) in quad) Corner(at, p.normal, p.weight, shade, uv);
                    for (int j = quad.Length - 1; j >= 0; j--) Corner(quad[j].Item1, quad[j].Item2.normal, quad[j].Item2.weight, shade, quad[j].Item3); // seen from both sides
                }
            }
            var result = new Mesh { name = bodyName + " " + piece };
            result.SetVertices(v); result.SetNormals(n); result.SetColors(c); result.SetUVs(0, u);
            result.boneWeights = w.ToArray(); result.bindposes = mesh.bindposes; result.SetTriangles(t, 0);
            return result;
        }

        static Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p * 5000);
        static bool Before(Vector3Int a, Vector3Int b) => a.x != b.x ? a.x < b.x : a.y != b.y ? a.y < b.y : a.z < b.z;

        // hair shares the skin mesh; it is the part of the atlas that changes with the hair colour
        static bool[] Hair(string bodyName, Vector2[] uv, int[] tris)
        {
            var look = new CharacterAppearance(0, 0, 0);
            var kind = bodyName.StartsWith("Female") ? CharacterKind.Cavewoman : CharacterKind.Caveman;
            var map = look.FaceMap(kind); var palette = look.Palette(kind);
            var hair = new bool[tris.Length / 3];
            if (!map || !palette) return hair;
            var index = map.GetPixels32(); var colors = palette.GetPixels32(); int rows = palette.height / 20;
            for (int t = 0; t < hair.Length; t++)
            {
                var centre = (uv[tris[t * 3]] + uv[tris[t * 3 + 1]] + uv[tris[t * 3 + 2]]) / 3;
                var entry = index[Mathf.Clamp((int)(centre.y * map.height), 0, map.height - 1) * map.width + Mathf.Clamp((int)(centre.x * map.width), 0, map.width - 1)];
                Color32 At(int choice) => colors[(palette.height - 1 - entry.g - choice * rows) * palette.width + entry.r];
                Color32 first = At(0), second = At(5); // same skin, another hair colour
                hair[t] = first.r != second.r || first.g != second.g || first.b != second.b;
            }
            return hair;
        }

        // Sutherland-Hodgman against one cut; the cuts are planes, so a straight interpolation lands exactly on them
        static List<Point> Clip(List<Point> shape, Func<Vector3, float> cut)
        {
            var kept = new List<Point>(shape.Count + 1);
            for (int i = 0; i < shape.Count; i++)
            {
                Point a = shape[i], b = shape[(i + 1) % shape.Count];
                float da = cut(a.at), db = cut(b.at);
                if (da >= 0) kept.Add(a);
                if (da >= 0 == db >= 0) continue;
                float s = da / (da - db);
                kept.Add(new Point { at = Vector3.Lerp(a.at, b.at, s), lift = Vector3.Slerp(a.lift, b.lift, s), normal = Vector3.Slerp(a.normal, b.normal, s), weight = Mix(a.weight, b.weight, s) });
            }
            return kept;
        }

        static BoneWeight Mix(BoneWeight a, BoneWeight b, float s)
        {
            var sum = new Dictionary<int, float>();
            void Add(int bone, float weight) { if (weight > 0) { sum.TryGetValue(bone, out var had); sum[bone] = had + weight; } }
            Add(a.boneIndex0, a.weight0 * (1 - s)); Add(a.boneIndex1, a.weight1 * (1 - s)); Add(a.boneIndex2, a.weight2 * (1 - s)); Add(a.boneIndex3, a.weight3 * (1 - s));
            Add(b.boneIndex0, b.weight0 * s); Add(b.boneIndex1, b.weight1 * s); Add(b.boneIndex2, b.weight2 * s); Add(b.boneIndex3, b.weight3 * s);
            var best = new List<KeyValuePair<int, float>>(sum); best.Sort((x, y) => y.Value.CompareTo(x.Value));
            while (best.Count < 4) best.Add(default);
            float total = best[0].Value + best[1].Value + best[2].Value + best[3].Value;
            return new BoneWeight
            {
                boneIndex0 = best[0].Key, weight0 = best[0].Value / total, boneIndex1 = best[1].Key, weight1 = best[1].Value / total,
                boneIndex2 = best[2].Key, weight2 = best[2].Value / total, boneIndex3 = best[3].Key, weight3 = best[3].Value / total,
            };
        }

        // ---------- textures ----------

        /// <summary>The tiling hide texture of a tailored piece.</summary>
        public static Texture2D Cloth(Outfit piece)
        {
            if (textures.TryGetValue(piece, out var cached) && cached) return cached;
            if (CharacterOutfit.Modelled(piece, out var set, out _)) return textures[piece] = Resources.Load<Texture2D>(ArmorPath + (set == "HeavyAssault" ? "heavy" : set.ToLowerInvariant()) + "_tex");
            var random = new System.Random((int)piece * 131);
            var coarse = Lattice(random, 8); var fine = Lattice(random, 16);
            Color tone = piece == Outfit.HideVest ? new Color(.45f, .30f, .18f) : piece == Outfit.HideDress ? new Color(.66f, .48f, .27f)
                : piece == Outfit.Leggings ? new Color(.36f, .24f, .15f) : piece == Outfit.HideBoots ? new Color(.30f, .19f, .11f)
                : piece == Outfit.HandWraps ? new Color(.68f, .57f, .39f) : piece == Outfit.WoolTunic ? new Color(.76f, .71f, .60f) : new Color(.55f, .23f, .13f);
            var thread = new Color(.74f, .63f, .43f);
            var pixels = new Color[Tile * Tile];
            for (int y = 0; y < Tile; y++)
                for (int x = 0; x < Tile; x++)
                {
                    // mottled leather in a few flat steps, with grain
                    float mottle = Noise(coarse, x, y) * .65f + Noise(fine, x, y) * .35f;
                    float shade = .8f + Mathf.Floor(mottle * 5) * .09f + ((float)random.NextDouble() - .5f) * .12f;
                    var color = tone * shade;
                    switch (piece)
                    {
                        case Outfit.HideDress: // the dark patches of a spotted pelt
                            if (Noise(fine, x + 23, y + 41) > .66f) color *= .66f;
                            break;
                        case Outfit.HandWraps: // wound strips, each shadowing the next
                            int turn = (y + x / 4) % 8;
                            color *= turn == 0 ? .55f : turn == 1 ? .8f : 1;
                            break;
                        case Outfit.WoolTunic: // a coarse over-and-under weave with two darker bands
                            color *= (x / 2 + y / 2) % 2 == 0 ? 1.06f : .84f;
                            if (y % 32 >= 26 && y % 32 < 30) color *= new Color(.66f, .58f, .5f);
                            break;
                        case Outfit.Headband: // plaited
                            color *= (x / 4 + y / 4) % 2 == 0 ? 1.12f : .8f;
                            break;
                        default: // two stitched seams a half turn apart, and a stitched join across
                            int seam = x % (Tile / 2);
                            if (seam == 0) color *= .55f;
                            else if ((seam == 1 || seam == Tile / 2 - 1) && y % 6 < 2) color = thread * shade * .8f;
                            if (piece == Outfit.HideBoots && y % 16 < 2) color = (x + y) % 6 < 3 ? thread * .65f : color * .6f; // lacing
                            else if (piece != Outfit.HideBoots && y == 40) color *= .62f;
                            else if (piece != Outfit.HideBoots && y == 42 && x % 6 < 2) color = thread * shade * .8f;
                            break;
                    }
                    color.a = 1; pixels[y * Tile + x] = color;
                }
            var texture = new Texture2D(Tile, Tile, TextureFormat.RGBA32, false) { name = piece + " cloth", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            texture.SetPixels(pixels); texture.Apply();
            return textures[piece] = texture;
        }

        static float[,] Lattice(System.Random random, int cells)
        {
            var values = new float[cells, cells];
            for (int x = 0; x < cells; x++) for (int y = 0; y < cells; y++) values[x, y] = (float)random.NextDouble();
            return values;
        }

        // value noise that tiles with the texture
        static float Noise(float[,] values, int x, int y)
        {
            int cells = values.GetLength(0);
            float fx = (float)x * cells / Tile, fy = (float)y * cells / Tile;
            int x0 = (int)fx % cells, y0 = (int)fy % cells, x1 = (x0 + 1) % cells, y1 = (y0 + 1) % cells;
            float tx = fx - (int)fx, ty = fy - (int)fy;
            return Mathf.Lerp(Mathf.Lerp(values[x0, y0], values[x1, y0], tx), Mathf.Lerp(values[x0, y1], values[x1, y1], tx), ty);
        }

        // the loincloth is drawn from the body's own atlas: decode the first male look into a plain texture
        static Texture2D Skin()
        {
            var look = new CharacterAppearance(0, 0, 0);
            var map = look.FaceMap(CharacterKind.Caveman); var palette = look.Palette(CharacterKind.Caveman);
            if (!map || !palette) { Debug.LogError("[Primal] Missing M appearance layers."); return null; }
            var index = map.GetPixels32(); var colors = palette.GetPixels32();
            for (int i = 0; i < index.Length; i++)
                index[i] = colors[(palette.height - 1 - index[i].g) * palette.width + index[i].r];
            var texture = new Texture2D(map.width, map.height, TextureFormat.RGBA32, false) { name = "Loincloth cloth", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(index); texture.Apply();
            return texture;
        }
    }
}

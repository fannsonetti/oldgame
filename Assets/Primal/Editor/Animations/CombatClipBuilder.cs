using System.Collections.Generic;
using System.IO;
using System.Linq;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Builds per-body Legacy combat clips from Resources/Animations/Combat/Combat_{Male,Female}.fbx
    /// (authored on the older Avg rigs in Modeling/Pipeline/Animations/Primal_CombatAnims.blend).
    /// Each body keeps its own bone lengths and takes the authored bone rotations. What the authored pose touched is then
    /// solved again for the new proportions and baked: the feet on the ground, both hands on a two-handed haft, the hand at
    /// the mouth or cheek. Fingertips follow the knuckles (HandPose).
    /// Clips bind from the body's "*_Rig" transform, so put the Animation component there.
    /// </summary>
    static class CombatClipBuilder
    {
        const string Root = "Assets/Primal/Resources/Animations/Combat";
        static readonly string[] Bodies = { "Male_Body_Avg", "Male_Body_Lean", "Male_Body_Stocky", "Female_Body_Avg", "Female_Body_Lean", "Female_Body_Broad" };

        /// <summary>The exports: Combat_* holds everything on land, Swim_* the strokes and Dive_* the dive from land (both Modeling/Pipeline/Animations/clips_swim.py).</summary>
        static readonly string[] Sets = { "Combat", "Swim", "Dive" };

        [MenuItem("PRIMAL/Animation/Build Combat Clips")]
        public static void Build()
        {
            int written = 0; string report = "";
            try
            {
                for (int i = 0; i < Bodies.Length; i++)
                {
                    EditorUtility.DisplayProgressBar("Combat clips", Bodies[i], i / (float)Bodies.Length);
                    foreach (string set in Sets) written += Build(Bodies[i], set, ref report);
                }
            }
            finally { EditorUtility.ClearProgressBar(); }
            AssetDatabase.SaveAssets();
            Debug.Log("Combat clips built: " + written + report);
        }

        // A character's bones by name, with positions read in metres, facing +z, from the spot it stands on.
        sealed class Figure
        {
            public readonly GameObject go; public readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
            readonly float turn;
            public Figure(GameObject prefab, float turn)
            {
                go = Object.Instantiate(prefab); go.transform.position = Vector3.zero; this.turn = turn;
                foreach (var t in go.GetComponentsInChildren<Transform>()) bones[t.name] = t;
            }
            public Vector3 At(string bone) => At(bones[bone].position);
            public Vector3 At(Vector3 world) => new Vector3(world.x * turn, world.y, world.z * turn);
            public float Length(string a, string b) => Vector3.Distance(bones[a].position, bones[b].position);
            public float Leg => Length("UpperLeg.L", "LowerLeg.L") + Length("LowerLeg.L", "Foot.L");
        }

        static int Build(string body, string set, ref string report)
        {
            bool male = body.StartsWith("Male"); string sex = (male ? "Male" : "Female") + ".fbx", source = Root + "/" + set + "_" + sex, dir = Root + "/" + body;
            if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(Root, body);
            var clips = AssetDatabase.LoadAllAssetsAtPath(source).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToArray();
            // The Blender export's bone frames are the bodies' turned 180 deg about each bone's Y axis, and it faces the other way.
            var from = new Figure(AssetDatabase.LoadAssetAtPath<GameObject>(source), -1); var to = new Figure(Resources.Load<GameObject>("Characters/Bodies/" + body), 1);
            try
            {
                var skin = to.go.GetComponentInChildren<SkinnedMeshRenderer>(); var binds = HandPose.Binds(skin); var rig = to.bones[body + "_Rig"];
                var moved = to.bones.Values.Where(t => t.IsChildOf(to.bones["Hips"])).ToArray();
                // both standing: where the ankles rest, and the pelvis above the thigh joints
                float newAnkle = to.At("Foot.L").y, newPelvis = to.At("Hips").y - to.At("UpperLeg.L").y, leg = to.Leg;
                AssetDatabase.LoadAllAssetsAtPath(Root + "/Combat_" + sex).OfType<AnimationClip>().First(c => c.name == "Unarmed_Idle_Relaxed").SampleAnimation(from.go, 0);
                float stand = Mathf.Min(from.At("Foot.L").y, from.At("Foot.R").y), pelvis = from.At("Hips").y - from.At("UpperLeg.L").y, k = leg / from.Leg;
                var origin = from.At("Hips"); origin.y = 0; origin.z = 0; // the female rig was authored off centre
                Vector3 oldGrip = male ? new Vector3(.00008f, .00113f, .00048f) : new Vector3(.00007f, .00093f, .00043f);
                float knuckles = to.bones["Fingers.L"].localPosition.y;
                Vector3 Place(Vector3 p) { p = (p - origin) * k; p.y += newAnkle - k * stand; return p; }
                Vector3 OldGrip(int side) => from.At(from.bones["Hand" + HandPose.Side(side)].TransformPoint(new Vector3(side == 0 ? -oldGrip.x : oldGrip.x, oldGrip.y, -oldGrip.z))) - origin;
                Vector3 NewGrip(int side) => to.bones["Hand" + HandPose.Side(side)].TransformPoint(HandPose.Grip(knuckles));
                int written = 0; float worstFoot = 0, worstGrip = 0;
                foreach (var src in clips)
                {
                    int frames = Mathf.Max(1, Mathf.RoundToInt(src.length * src.frameRate));
                    var keys = moved.Select(_ => new Quaternion[frames + 1]).ToArray(); var hips = new Vector3[frames + 1];
                    bool twoHanded = src.name.StartsWith("Thrust2H") || src.name.StartsWith("Overhead2H"), bow = src.name.StartsWith("Bow"), lying = src.name.StartsWith("Sleep") || src.name.StartsWith("Swim"); // no ground and no grip to keep
                    for (int f = 0; f <= frames; f++)
                    {
                        src.SampleAnimation(from.go, Mathf.Min(src.length, f / src.frameRate));
                        foreach (var t in moved) if (from.bones.TryGetValue(t.name, out var old)) { var q = old.localRotation; t.localRotation = new Quaternion(-q.x, q.y, -q.z, q.w); }
                        var pelvisAt = Place(from.At("Hips")); pelvisAt.y += newPelvis - k * pelvis;
                        to.bones["Hips"].position = pelvisAt;
                        for (int side = 0; side < 2; side++)
                        {
                            string s = HandPose.Side(side);
                            HandPose.Apply(to.bones, binds, side, HandPose.Flex(to.bones["Fingers" + s].localRotation));
                            var ankle = Place(from.At("Foot" + s));
                            Solve(to.bones["UpperLeg" + s], to.bones["LowerLeg" + s], to.bones["Foot" + s], ankle, .998f);
                            worstFoot = Mathf.Max(worstFoot, Vector3.Distance(to.bones["Foot" + s].position, ankle));
                        }
                        Vector3 face = from.At("Head") - origin + Vector3.up * .1f, newFace = to.At("Head") + Vector3.up * .1f;
                        // right hand first: the left one follows it along the haft, except on a bow, which the left hand holds
                        foreach (int side in bow ? new[] { 0, 1 } : new[] { 1, 0 })
                        {
                            if (lying) continue;
                            Vector3 grip = OldGrip(side), other = OldGrip(1 - side), now = NewGrip(side), want = now; float close = 0;
                            if (twoHanded && side == 0) { want = NewGrip(1) + grip - other; close = 1; }
                            else
                            {
                                float atFace = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.22f, .4f, Vector3.Distance(grip, face)));
                                float atBow = bow && side == 1 ? (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.2f, .45f, Vector3.Distance(grip, other)))) * (1 - atFace) : 0;
                                close = atFace + atBow;
                                if (close > 0) want = (atFace * (newFace + grip - face) + atBow * (NewGrip(1 - side) + grip - other)) / close;
                            }
                            if (close <= 0) continue;
                            string s = HandPose.Side(side); var hand = to.bones["Hand" + s];
                            want = Vector3.Lerp(now, want, close);
                            Solve(to.bones["UpperArm" + s], to.bones["LowerArm" + s], hand, hand.position + want - now, .996f);
                            if (close == 1) worstGrip = Mathf.Max(worstGrip, Vector3.Distance(NewGrip(side), want));
                        }
                        for (int i = 0; i < moved.Length; i++) keys[i][f] = moved[i].localRotation;
                        hips[f] = to.bones["Hips"].localPosition;
                    }
                    var clip = new AnimationClip { name = src.name, legacy = true, frameRate = src.frameRate, wrapMode = src.name.Contains("_Idle") || src.name == "Bow_Hold" || src.name.EndsWith("_Stroke") ? WrapMode.Loop : WrapMode.Once };
                    void Write(string path, string property, System.Func<int, float> value, float slack) => clip.SetCurve(path, typeof(Transform), property, Curve(frames, src.frameRate, value, slack));
                    for (int i = 0; i < moved.Length; i++)
                    {
                        string path = AnimationUtility.CalculateTransformPath(moved[i], rig); var q = keys[i];
                        for (int f = 1; f <= frames; f++) if (Quaternion.Dot(q[f], q[f - 1]) < 0) q[f] = new Quaternion(-q[f].x, -q[f].y, -q[f].z, -q[f].w);
                        for (int c = 0; c < 4; c++) { int n = c; Write(path, "localRotation." + "xyzw"[n], f => q[f][n], 2e-4f); }
                    }
                    for (int c = 0; c < 3; c++) { int n = c; Write("Hips", "localPosition." + "xyz"[n], f => hips[f][n], 1e-6f); } // rig units are 100 m
                    string file = dir + "/" + clip.name + ".anim"; var known = AssetDatabase.LoadAssetAtPath<AnimationClip>(file);
                    if (known) { EditorUtility.CopySerialized(clip, known); Object.DestroyImmediate(clip); } else AssetDatabase.CreateAsset(clip, file);
                    written++;
                }
                report += $"\n{body}: legs x{k:0.000}, worst ankle miss {worstFoot * 1000:0.0} mm, worst grip miss {worstGrip * 1000:0.0} mm";
                return written;
            }
            finally { Object.DestroyImmediate(from.go); Object.DestroyImmediate(to.go); }
        }

        // straight lines between keys, dropping every key the line already passes within slack
        static AnimationCurve Curve(int frames, float rate, System.Func<int, float> value, float slack)
        {
            var kept = new List<int> { 0 }; int start = 0;
            for (int end = 2; end <= frames; end++)
                for (int m = start + 1; m < end; m++)
                    if (Mathf.Abs(Mathf.Lerp(value(start), value(end), (m - start) / (float)(end - start)) - value(m)) > slack) { start = end - 1; kept.Add(start); break; }
            kept.Add(frames);
            var curve = new AnimationCurve();
            for (int i = 0; i < kept.Count; i++)
            {
                float Slope(int a, int b) => (value(kept[b]) - value(kept[a])) * rate / (kept[b] - kept[a]);
                float into = i > 0 ? Slope(i - 1, i) : 0, outOf = i + 1 < kept.Count ? Slope(i, i + 1) : 0;
                curve.AddKey(new Keyframe(kept[i] / rate, value(kept[i]), i > 0 ? into : outOf, i + 1 < kept.Count ? outOf : into));
            }
            return curve;
        }

        // two bones to a target, bending the way they already bend; the hand or foot keeps its facing
        static void Solve(Transform upper, Transform lower, Transform end, Vector3 target, float straight)
        {
            float a = Vector3.Distance(upper.position, lower.position), b = Vector3.Distance(lower.position, end.position);
            var facing = end.rotation; var way = target - upper.position; float d = Mathf.Clamp(way.magnitude, Mathf.Abs(a - b) + .05f * a, (a + b) * straight); way.Normalize();
            var bend = Vector3.ProjectOnPlane(lower.position - upper.position, (end.position - upper.position).normalized);
            bend = Vector3.ProjectOnPlane(Quaternion.FromToRotation(end.position - upper.position, way) * bend, way).normalized;
            float along = (a * a + d * d - b * b) / (2 * d); var joint = upper.position + way * along + bend * Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            upper.rotation = Quaternion.FromToRotation(lower.position - upper.position, joint - upper.position) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, upper.position + way * d - lower.position) * lower.rotation;
            end.rotation = facing;
        }
    }
}

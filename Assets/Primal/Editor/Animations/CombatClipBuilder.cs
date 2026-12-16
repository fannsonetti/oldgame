using System.IO;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Builds per-body Legacy combat clips from Resources/Animations/Combat/Combat_{Male,Female}.fbx
    /// (authored on the Avg rigs in Modeling/Animations/Primal_CombatAnims.blend).
    /// Each body keeps its own bone lengths: only rotations are copied, plus the Hips path scaled to the body's hip height.
    /// Clips bind from the body's "*_Rig" transform, so put the Animation component there.
    /// </summary>
    static class CombatClipBuilder
    {
        const string Root = "Assets/Primal/Resources/Animations/Combat";
        static readonly string[] Bodies = { "Male_Body_Avg", "Male_Body_Lean", "Male_Body_Stocky", "Female_Body_Avg", "Female_Body_Lean", "Female_Body_Broad" };

        [MenuItem("PRIMAL/Animation/Build Combat Clips")]
        public static void Build()
        {
            int written = 0;
            foreach (var body in Bodies)
            {
                bool male = body.StartsWith("Male");
                float scale = HipHeight(body) / HipHeight(male ? "Male_Body_Avg" : "Female_Body_Avg");
                string dir = Root + "/" + body;
                if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(Root, body);
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(Root + "/Combat_" + (male ? "Male" : "Female") + ".fbx"))
                {
                    var src = o as AnimationClip;
                    if (src == null || src.name.StartsWith("__preview__")) continue;
                    var clip = new AnimationClip { name = src.name, legacy = true, frameRate = src.frameRate, wrapMode = src.name.Contains("_Idle") || src.name == "Bow_Hold" ? WrapMode.Loop : WrapMode.Once };
                    foreach (var b in AnimationUtility.GetCurveBindings(src))
                    {
                        bool rotation = b.propertyName.StartsWith("m_LocalRotation");
                        bool hips = b.propertyName.StartsWith("m_LocalPosition") && b.path == "Hips";
                        if (!rotation && !hips) continue; // bone lengths stay the body's own
                        var curve = AnimationUtility.GetEditorCurve(src, b);
                        // The Blender export's bone frames are the bodies' turned 180 deg about each bone's Y axis:
                        // conjugating by that turn negates the x and z components of rotations and of the hips offset.
                        float sign = b.propertyName.EndsWith(".x") || b.propertyName.EndsWith(".z") ? -1 : 1;
                        float k = sign * (hips ? scale : 1);
                        var keys = curve.keys;
                        for (int i = 0; i < keys.Length; i++) { keys[i].value *= k; keys[i].inTangent *= k; keys[i].outTangent *= k; }
                        curve.keys = keys;
                        AnimationUtility.SetEditorCurve(clip, b, curve);
                    }
                    clip.EnsureQuaternionContinuity();
                    string path = dir + "/" + clip.name + ".anim";
                    var old = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                    if (old) { EditorUtility.CopySerialized(clip, old); Object.DestroyImmediate(clip); }
                    else AssetDatabase.CreateAsset(clip, path);
                    written++;
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("Combat clips built: " + written);
        }

        static float HipHeight(string body)
        {
            var prefab = Resources.Load<GameObject>("Characters/Bodies/" + body);
            foreach (var t in prefab.GetComponentsInChildren<Transform>()) if (t.name == "Hips") return t.localPosition.magnitude;
            throw new IOException("No Hips in " + body);
        }
    }
}

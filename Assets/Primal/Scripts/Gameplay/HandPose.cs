using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Closes a survivor's hand. Clips and gameplay only say how far the knuckles are bent (the Fingers bone); the
    /// fingertips and thumb, which those clips never had, follow from that one number. Used when baking clips and at runtime.
    /// </summary>
    public static class HandPose
    {
        /// <summary>Knuckle bend of a closed fist, degrees.</summary>
        public const float Fist = 100;
        const float Tips = 95, ThumbEnd = 40;
        static readonly string[] bent = { "Fingers", "Thumb", "ThumbTip", "FingerTip1", "FingerTip2", "FingerTip3", "FingerTip4" };

        /// <summary>Middle of a closed fist in the hand's own axes, from the wrist-to-knuckle length: where hafts run through.</summary>
        public static Vector3 Grip(float palm) => new Vector3(0, .8f, .3f) * palm;

        public static string Side(int side) => side == 0 ? ".L" : ".R";
        public static float Flex(Quaternion fingers) => Mathf.DeltaAngle(0, 2 * Mathf.Atan2(fingers.x, fingers.w) * Mathf.Rad2Deg);

        /// <summary>Each hand bone's open-handed local rotation, from the mesh's bind pose. Empty for a body without finger bones.</summary>
        public static Dictionary<string, Quaternion> Binds(SkinnedMeshRenderer body)
        {
            var found = new Dictionary<string, Quaternion>(); var rig = body.bones; var binds = body.sharedMesh.bindposes;
            for (int side = 0; side < 2; side++)
                foreach (var name in bent)
                {
                    int i = Array.FindIndex(rig, b => b && b.name == name + Side(side)); if (i < 0) return new Dictionary<string, Quaternion>();
                    int parent = Array.IndexOf(rig, rig[i].parent);
                    found[rig[i].name] = (binds[parent] * binds[i].inverse).rotation;
                }
            return found;
        }

        public static void Apply(IReadOnlyDictionary<string, Transform> bones, Dictionary<string, Quaternion> binds, int side, float flex)
        {
            flex = Mathf.Clamp(flex, 0, Fist); float closed = flex / Fist; string s = Side(side);
            void Set(string name, Func<Quaternion, Quaternion> pose) { if (bones.TryGetValue(name + s, out var bone)) bone.localRotation = pose(binds[name + s]); }
            Set("Fingers", b => Quaternion.AngleAxis(flex, Vector3.right) * Quaternion.Slerp(b, Quaternion.identity, closed)); // an open hand keeps its slanted knuckles; a fist squares to the haft
            for (int i = 1; i <= 4; i++) Set("FingerTip" + i, b => b * Quaternion.AngleAxis(Tips * closed, Vector3.right));
            float mirror = side == 0 ? -1 : 1;
            Set("Thumb", b => Quaternion.Slerp(b, new Quaternion(.046f, .455f * mirror, .13f * mirror, .88f).normalized, closed));
            Set("ThumbTip", b => b * Quaternion.AngleAxis(ThumbEnd * closed, Vector3.right));
        }
    }
}

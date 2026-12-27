using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Caves
{
    /// <summary>
    /// Trims a surface where a field falls below zero. A narrow strip beyond the edge is kept and folded back, behind the
    /// surface that takes over there, so that no gap can show between the two. Triangles near the edge are split first.
    /// Whether a side is split, and where the cut crosses it, depends on that side alone, so neighbours always still meet.
    /// </summary>
    public sealed class CaveCut
    {
        /// <summary>A corner, and its place in the triangle it came from.</summary>
        public struct Corner { public Vector3 At, Share; public float Value; }

        readonly Func<Vector3, float> field;
        readonly Func<Vector3, Vector3> slope, into;
        readonly float strip, fine, most;
        readonly Dictionary<Vector3, float> known;
        readonly Dictionary<Vector3, Vector3> folded = new Dictionary<Vector3, Vector3>();
        List<Corner> kept;

        /// <summary>Whether nothing was cut off the last triangle. It may still have been split.</summary>
        public bool Whole { get; private set; }

        /// <summary>Triangles that lie wholly outside this are kept as they are. The field must be at its most there.</summary>
        public Bounds Within = new Bounds(Vector3.zero, Vector3.one * 1e6f);

        /// <param name="field">A distance, right near its zero and never too large.</param>
        /// <param name="slope">The way the field grows fastest. See <see cref="Slope"/>.</param>
        /// <param name="into">The way into the rock behind the surface that is cut.</param>
        /// <param name="strip">Width of what is folded back.</param>
        /// <param name="fine">Longest side of the triangles that are cut.</param>
        /// <param name="most">Where the field stops growing.</param>
        /// <param name="known">What was already measured of the field, for one that never changes.</param>
        public CaveCut(Func<Vector3, float> field, Func<Vector3, Vector3> slope, Func<Vector3, Vector3> into, float strip, float fine, float most, Dictionary<Vector3, float> known = null)
        {
            this.field = field;
            this.slope = slope;
            this.into = into;
            this.known = known ?? new Dictionary<Vector3, float>();
            this.strip = strip;
            this.fine = fine;
            this.most = most * 0.94f;
        }

        /// <summary>Puts what is left of a triangle into a list, three corners at a time.</summary>
        public void Triangle(Vector3 a, Vector3 b, Vector3 c, List<Corner> into)
        {
            kept = into;
            Whole = true;
            var box = new Bounds(a, Vector3.zero);
            box.Encapsulate(b);
            box.Encapsulate(c);
            if (!Within.Intersects(box))
            {
                Keep(new Corner { At = a, Share = new Vector3(1, 0, 0) }, new Corner { At = b, Share = new Vector3(0, 1, 0) }, new Corner { At = c, Share = new Vector3(0, 0, 1) });
                return;
            }
            Split(Make(a, new Vector3(1, 0, 0)), Make(b, new Vector3(0, 1, 0)), Make(c, new Vector3(0, 0, 1)), 0);
        }

        Corner Make(Vector3 at, Vector3 share) => new Corner { At = at, Share = share, Value = Value(at) };

        float Value(Vector3 at)
        {
            if (!known.TryGetValue(at, out float v)) known.Add(at, v = field(at));
            return v;
        }

        bool Splits(Vector3 a, Vector3 b)
        {
            float length = (a - b).magnitude;
            return length > fine && Mathf.Abs(Value((a + b) * 0.5f)) < Mathf.Min(length * 0.9f, most);
        }

        void Split(Corner a, Corner b, Corner c, int depth)
        {
            bool ab = depth < 8 && Splits(a.At, b.At), bc = depth < 8 && Splits(b.At, c.At), ca = depth < 8 && Splits(c.At, a.At);
            int n = (ab ? 1 : 0) + (bc ? 1 : 0) + (ca ? 1 : 0);
            if (n == 0) { Clip(a, b, c); return; }
            // Turned so that a-b is split, and with two split sides c-a is the whole one.
            if (n == 1 && !ab || n == 2 && ca) { Split(b, c, a, depth); return; }
            Corner x = Middle(a, b);
            depth++;
            if (n == 1) { Split(a, x, c, depth); Split(x, b, c, depth); return; }
            Corner y = Middle(b, c);
            if (n == 2) { Split(x, b, y, depth); Split(a, x, y, depth); Split(a, y, c, depth); return; }
            Corner z = Middle(c, a);
            Split(a, x, z, depth); Split(x, b, y, depth); Split(z, y, c, depth); Split(x, y, z, depth);
        }

        Corner Middle(Corner a, Corner b) => Make((a.At + b.At) * 0.5f, (a.Share + b.Share) * 0.5f);

        void Clip(Corner a, Corner b, Corner c)
        {
            if (a.Value >= 0 && b.Value >= 0 && c.Value >= 0) { Keep(a, b, c); return; }
            Whole = false;
            shape.Clear();
            shape.Add(a); shape.Add(b); shape.Add(c);
            Part(shape, part, 0f, true);
            for (int i = 2; i < part.Count; i++) Keep(part[0], part[i - 1], part[i]);
            Part(shape, part, 0f, false);
            Part(part, shape, -strip, true);
            for (int i = 0; i < shape.Count; i++) shape[i] = Fold(shape[i]);
            for (int i = 2; i < shape.Count; i++) Keep(shape[0], shape[i - 1], shape[i]);
        }

        readonly List<Corner> shape = new List<Corner>(), part = new List<Corner>();

        /// <summary>The part of a flat shape on one side of a level.</summary>
        static void Part(List<Corner> from, List<Corner> to, float level, bool above)
        {
            to.Clear();
            for (int i = 0; i < from.Count; i++)
            {
                Corner a = from[i], b = from[(i + 1) % from.Count];
                if (above ? a.Value >= level : a.Value <= level) to.Add(a);
                if (a.Value > level && b.Value < level || a.Value < level && b.Value > level) to.Add(Cross(a, b, level));
            }
        }

        /// <summary>
        /// Moves a corner that lies beyond the edge back over it and into the rock, so that the strip runs on behind the
        /// surface that takes over.
        /// </summary>
        Corner Fold(Corner c)
        {
            if (c.Value >= 0) return c;
            if (!folded.TryGetValue(c.At, out var to))
                folded.Add(c.At, to = c.At - (slope(c.At) * 1.4f + into(c.At) * 1.6f) * c.Value);
            c.At = to;
            return c;
        }

        /// <summary>The way a distance grows fastest.</summary>
        public static Vector3 Slope(Func<Vector3, float> field, Vector3 at)
        {
            const float step = 0.05f;
            return new Vector3(
                field(at + new Vector3(step, 0, 0)) - field(at - new Vector3(step, 0, 0)),
                field(at + new Vector3(0, step, 0)) - field(at - new Vector3(0, step, 0)),
                field(at + new Vector3(0, 0, step)) - field(at - new Vector3(0, 0, step))).normalized;
        }

        static Corner Cross(Corner a, Corner b, float level)
        {
            // The same way round whichever triangle asks, for the very same point.
            if (Before(b.At, a.At)) (a, b) = (b, a);
            float t = (level - a.Value) / (b.Value - a.Value);
            return new Corner { At = a.At + (b.At - a.At) * t, Share = a.Share + (b.Share - a.Share) * t, Value = level };
        }

        static bool Before(Vector3 a, Vector3 b) => a.x != b.x ? a.x < b.x : a.y != b.y ? a.y < b.y : a.z < b.z;

        void Keep(Corner a, Corner b, Corner c)
        {
            if (Vector3.Cross(b.At - a.At, c.At - a.At).sqrMagnitude < 1e-12f) return;
            kept.Add(a); kept.Add(b); kept.Add(c);
        }
    }

    public sealed partial class CaveRock
    {
        /// <summary>Another piece of the same module, still empty.</summary>
        CaveRock(CaveRock like) { module = like.module; arches = like.arches; roof = like.roof; }

        /// <summary>This rock without what a field cuts away, or null if it cuts nothing.</summary>
        public CaveRock Cut(CaveCut cut)
        {
            var left = new CaveRock(this);
            var corners = new List<CaveCut.Corner>();
            bool whole = true;
            for (int i = 0; i < Points.Count; i += 3)
            {
                corners.Clear();
                cut.Triangle(Points[i], Points[i + 1], Points[i + 2], corners);
                whole &= cut.Whole;
                foreach (var c in corners)
                {
                    left.Points.Add(c.At);
                    left.Normals.Add(Normals[i]);
                    left.Uvs.Add(Uvs[i] * c.Share.x + Uvs[i + 1] * c.Share.y + Uvs[i + 2] * c.Share.z);
                    left.Colours.Add(Colours[i] * c.Share.x + Colours[i + 1] * c.Share.y + Colours[i + 2] * c.Share.z);
                }
            }
            return whole ? null : left;
        }

        /// <summary>
        /// As <see cref="ToShadowMesh()"/>, for rock that is made in blocks. Each corner is set back the way it is told, so that
        /// two blocks move the corners they share alike and no sunlight falls between them.
        /// </summary>
        public Mesh ToShadowMesh(System.Func<Vector3, Vector3> into)
        {
            const float back = 0.12f;
            int corners = Points.Count;
            var points = new Vector3[corners];
            var normals = new Vector3[corners];
            var triangles = new int[corners * 2];
            for (int i = 0; i < corners; i++)
            {
                points[i] = Points[i] + into(Points[i]) * back;
                normals[i] = Vector3.up;
                triangles[i] = triangles[2 * corners - 1 - i] = i;
            }
            var mesh = new Mesh { name = "Dug rock shadow" };
            if (corners > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = points;
            mesh.normals = normals;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Rock that was laid bare by digging, from triangles in the cave's plan. It has the same texture and look as the cave's own.</summary>
        public static CaveRock Bare(CaveLayout layout, List<Vector3> corners)
        {
            var rock = new CaveRock(layout, layout.EntranceModule, true);
            for (int i = 0; i < corners.Count; i += 3)
                rock.Triangle(Fresh(corners[i]), Fresh(corners[i + 1]), Fresh(corners[i + 2]), false);
            return rock;
        }

        static CaveRockPoint Fresh(Vector3 at) => new CaveRockPoint { At = at, Shade = 0.92f };
    }
}

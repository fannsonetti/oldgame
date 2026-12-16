using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Whether a bed can be slept in. Three things stay separate so weather and temperature can weigh them later:
    /// quality (the definition's sleepQuality), wetness (each bed, kept by the world authority) and overhead cover
    /// (the built structures above it). Rain does not fall yet: <see cref="Rainfall"/> stays 0 until a weather system sets it.
    /// </summary>
    public sealed class SleepSpots
    {
        /// <summary>Rain falling now, 0..1. Set by the future weather system on the authority (and mirrored to guests).</summary>
        public static float Rainfall;
        /// <summary>Overhead cover, 0..1, a bed needs to stay dry in the rain (a lean-to gives .6).</summary>
        public const float CoverNeeded = .5f;
        public const float WetLimit = .25f, WettingPerSecond = 1 / 60f, DryingPerSecond = 1 / 300f; // world seconds
        readonly Dictionary<uint, float> wetness = new Dictionary<uint, float>();
        readonly List<uint> drying = new List<uint>();

        /// <summary>0 dry .. 1 soaked. Only the authority's numbers are real; guests see dry beds until weather syncs.</summary>
        public float Wetness(uint id) => wetness.TryGetValue(id, out var w) ? w : 0;

        /// <summary>Wets exposed beds while it rains and dries every bed otherwise. <paramref name="seconds"/> is world time.</summary>
        public void Tick(BuildingWorld world, float seconds)
        {
            if (!world || seconds <= 0) return;
            if (Rainfall > 0)
                foreach (var piece in world.pieces.Values)
                {
                    if (!piece || !piece.Complete || piece.def.sleepQuality <= 0) continue;
                    float exposed = 1 - Mathf.Clamp01(Cover(piece) / CoverNeeded);
                    if (exposed > 0) wetness[piece.Id] = Mathf.Min(1, Wetness(piece.Id) + Rainfall * exposed * WettingPerSecond * seconds);
                }
            if (wetness.Count == 0) return;
            drying.Clear(); drying.AddRange(wetness.Keys);
            foreach (var id in drying)
            {
                if (!world.pieces.ContainsKey(id)) { wetness.Remove(id); continue; }
                float w = wetness[id];
                if (Rainfall > 0 && world.pieces[id].Complete && Cover(world.pieces[id]) < CoverNeeded) continue;
                w -= DryingPerSecond * seconds;
                if (w <= 0) wetness.Remove(id); else wetness[id] = w;
            }
        }

        /// <summary>Why this bed cannot be slept in now, or null. Night, reach and incapacity are checked by the caller.</summary>
        public string Refusal(BuildingPiece piece)
        {
            if (!piece || !piece.Complete || piece.def.sleepQuality <= 0) return "Not a place to sleep";
            if (Wetness(piece.Id) > WetLimit) return "Too wet to sleep on until it dries";
            if (Rainfall > 0 && Cover(piece) < CoverNeeded) return "Needs a roof overhead while it rains";
            if (!Anchor(piece, piece.transform.position, 1, out _)) return "No room to lie down here";
            return null;
        }

        // The space the sleep clips sweep (male Avg, measured from the posed mesh over every frame of lying down and getting
        // up), in the standing frame: x right, y up from the floor, z forward; the body lies back toward -z. Each row is a
        // 7.5 cm slice along z in one height layer (under .5 m, .5-1 m, above 1 m): z start, x min, x max, y min, y max.
        // Grown by 2 cm when built. Re-measure if the sleep clips change.
        static readonly Bounds[] BedSweep = Sweep(new[]
        {
            -1.1f,-0.20f,-0.11f,0.33f,0.45f, -1.1f,0.11f,0.16f,0.54f,0.57f, -1.025f,-0.27f,0.50f,0.32f,0.50f, -1.025f,-0.24f,0.49f,0.50f,0.87f, -0.95f,-0.34f,0.49f,0.33f,0.50f,
            -0.95f,-0.31f,0.61f,0.50f,0.98f, -0.95f,0.47f,0.69f,1.01f,1.13f, -0.875f,-0.87f,0.59f,0.37f,0.50f, -0.875f,-0.85f,0.85f,0.50f,1.00f, -0.875f,0.28f,0.71f,1.00f,1.24f,
            -0.8f,-0.87f,0.59f,0.38f,0.50f, -0.8f,-0.82f,0.89f,0.50f,1.00f, -0.8f,-0.01f,0.78f,1.00f,1.31f, -0.725f,-0.85f,0.91f,0.36f,0.50f, -0.725f,-0.81f,0.92f,0.50f,1.00f,
            -0.725f,-0.24f,0.79f,1.00f,1.38f, -0.65f,-0.69f,0.92f,0.36f,0.50f, -0.65f,-0.73f,0.93f,0.50f,1.00f, -0.65f,-0.28f,0.70f,1.00f,1.43f, -0.575f,-0.67f,0.92f,0.38f,0.50f,
            -0.575f,-0.81f,0.92f,0.50f,1.00f, -0.575f,-0.31f,0.42f,1.00f,1.46f, -0.5f,-0.87f,0.61f,0.38f,0.50f, -0.5f,-0.82f,0.90f,0.50f,1.00f, -0.5f,-0.33f,0.44f,1.00f,1.48f,
            -0.425f,-0.88f,0.61f,0.35f,0.50f, -0.425f,-0.85f,0.64f,0.50f,1.00f, -0.425f,-0.36f,0.42f,1.00f,1.51f, -0.35f,-0.73f,0.57f,0.29f,0.50f, -0.35f,-0.71f,0.63f,0.50f,1.00f,
            -0.35f,-0.38f,0.42f,1.00f,1.55f, -0.275f,-0.62f,0.55f,0.27f,0.50f, -0.275f,-0.68f,0.60f,0.50f,1.00f, -0.275f,-0.39f,0.42f,1.00f,1.64f, -0.2f,-0.61f,0.43f,0.26f,0.50f,
            -0.2f,-0.66f,0.59f,0.50f,1.00f, -0.2f,-0.39f,0.43f,1.00f,1.74f, -0.125f,-0.60f,0.23f,-0.00f,0.50f, -0.125f,-0.65f,0.66f,0.50f,1.00f, -0.125f,-0.41f,0.44f,1.00f,1.77f,
            -0.05f,-0.61f,0.21f,-0.00f,0.50f, -0.05f,-0.62f,0.67f,0.50f,1.00f, -0.05f,-0.43f,0.37f,1.00f,1.79f, 0.025f,-0.60f,0.25f,-0.00f,0.50f, 0.025f,-0.61f,0.62f,0.50f,1.00f,
            0.025f,-0.34f,0.35f,1.00f,1.76f, 0.1f,-0.54f,0.23f,-0.00f,0.50f, 0.1f,-0.55f,0.47f,0.50f,0.92f, 0.1f,-0.35f,0.13f,1.03f,1.68f, 0.175f,-0.45f,0.15f,-0.00f,0.50f,
            0.175f,-0.38f,0.35f,0.50f,0.87f, 0.175f,-0.00f,0.00f,1.56f,1.68f, 0.25f,-0.36f,-0.11f,-0.00f,0.46f, 0.25f,-0.34f,-0.26f,0.78f,0.79f,
        });
        static Bounds[] Sweep(float[] rows)
        {
            var boxes = new Bounds[rows.Length / 5];
            for (int i = 0; i < boxes.Length; i++)
            {
                float z = rows[i * 5];
                boxes[i].SetMinMax(new Vector3(rows[i * 5 + 1] - .02f, rows[i * 5 + 3], z - .02f), new Vector3(rows[i * 5 + 2] + .02f, rows[i * 5 + 4] + .02f, z + .095f));
            }
            return boxes;
        }
        static readonly Collider[] overlaps = new Collider[16];

        /// <summary>True when another built piece stands where the body passes while lying down or getting up there.</summary>
        public static bool Cramped(BuildingPiece piece, Pose stand, float bodyScale)
        {
            foreach (var box in BedSweep)
            {
                var centre = stand.position + stand.rotation * (box.center * bodyScale);
                int n = Physics.OverlapBoxNonAlloc(centre, box.extents * bodyScale, overlaps, stand.rotation, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    var other = overlaps[i].GetComponentInParent<BuildingPiece>();
                    if (other && other != piece) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Overhead cover, 0..1: the shelter value of the built structure straight above each of three points along the
        /// sleeping surface (a roof, a lean-to's thatch), averaged. Walls do not keep rain off a bed.
        /// </summary>
        public static float Cover(BuildingPiece piece)
        {
            var b = piece.def.LocalBounds; bool alongZ = b.size.z >= b.size.x; float total = 0;
            for (int i = -1; i <= 1; i++)
            {
                var local = new Vector3(b.center.x, b.max.y + .05f, b.center.z);
                if (alongZ) local.z += i * b.extents.z * .7f; else local.x += i * b.extents.x * .7f;
                var hits = Physics.RaycastAll(piece.transform.TransformPoint(local), Vector3.up, 12, ~0, QueryTriggerInteraction.Ignore);
                float best = 0;
                foreach (var hit in hits)
                {
                    var over = hit.collider.GetComponentInParent<BuildingPiece>();
                    if (over && over != piece && over.Complete) best = Mathf.Max(best, over.def.shelter);
                }
                total += best;
            }
            return total / 3;
        }

        /// <summary>World height of the surface the sleeper lies on.</summary>
        public static float SurfaceTop(BuildingPiece piece) => piece.transform.TransformPoint(new Vector3(0, piece.def.LocalBounds.max.y, 0)).y;

        /// <summary>The sleep clips' authored layout: standing at the long side, facing away, the surface centre this far behind (male Avg).</summary>
        public const float AuthoredBehind = .58f;

        /// <summary>
        /// Where to stand to lie down: beside a long side, facing away from the bed. The side nearest <paramref name="near"/>
        /// comes first; each side may slide a little along the bed to keep the body clear of other pieces (a lean-to's poles).
        /// False, with the plain near-side spot, when every try is cramped.
        /// </summary>
        public static bool Anchor(BuildingPiece piece, Vector3 near, float bodyScale, out Pose stand)
        {
            var b = piece.def.LocalBounds; var t = piece.transform;
            var across = Vector3.ProjectOnPlane(b.size.z >= b.size.x ? t.right : t.forward, Vector3.up);
            float side = Vector3.Dot(near - t.TransformPoint(b.center), across) < 0 ? -1 : 1;
            foreach (float s in new[] { side, -side })
                foreach (float slide in Slides)
                {
                    stand = Stand(piece, s, bodyScale, slide);
                    if (!Cramped(piece, stand, bodyScale)) return true;
                }
            stand = Stand(piece, side, bodyScale, 0);
            return false;
        }
        static readonly float[] Slides = { 0, -.1f, .1f, -.2f, .2f }; // metres along the bed

        /// <summary>The standing pose at one long side (<paramref name="side"/> ±1), on the floor beside the bed.</summary>
        static Pose Stand(BuildingPiece piece, float side, float bodyScale, float slide)
        {
            var b = piece.def.LocalBounds; var t = piece.transform;
            var across = side * Vector3.ProjectOnPlane(b.size.z >= b.size.x ? t.right : t.forward, Vector3.up).normalized;
            float top = SurfaceTop(piece);
            var at = t.TransformPoint(new Vector3(b.center.x, 0, b.center.z)) + across * (AuthoredBehind * bodyScale)
                + Vector3.Cross(Vector3.up, across) * slide;
            // the floor beside the bed: the highest hit below the sleeping surface, never the bed itself or a roof
            at.y = top - b.size.y;
            float best = float.NegativeInfinity;
            foreach (var hit in Physics.RaycastAll(new Vector3(at.x, top + .3f, at.z), Vector3.down, 3, 1, QueryTriggerInteraction.Ignore))
                if (hit.collider.GetComponentInParent<BuildingPiece>() != piece && !hit.collider.GetComponentInParent<PlayerMotor>()) best = Mathf.Max(best, hit.point.y);
            if (!float.IsInfinity(best)) at.y = best + .04f;
            return new Pose(at, Quaternion.LookRotation(across, Vector3.up));
        }
    }
}

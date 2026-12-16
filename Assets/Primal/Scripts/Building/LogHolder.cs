using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// How logs stack in a log holder: lengthwise along x on the bearers, between the two rows of stakes. A new log goes to the
    /// lowest place where it cannot roll: on the bearers, in the groove between two lower logs, or between a lower log and the
    /// stakes. Every log is its real tapered round, so any mix of lengths and thicknesses packs without overlapping. All lie about
    /// the middle, so the shortest log still spans the two inner bearers and whatever lies under it.
    /// The bay (see <see cref="StorageBay"/>) gives the bearers' top, the clear height over it and half the width between the stakes.
    /// </summary>
    internal static class LogHolder
    {
        /// <summary>Most logs in one holder, however thin: each is its own mesh, and the whole piece is sent on every change.</summary>
        public const int Capacity = 60;
        /// <summary>Logs are six-sided: they touch somewhere between a flat (.87 of the radius) and a corner (1).</summary>
        const float Contact = .9f;
        const float Slack = .003f, OuterBearer = .78f;

        /// <summary>A log in the holder's frame: centre, half length, and its contact radius at the -x and +x ends.</summary>
        struct Round
        {
            public float x, y, z, half, low, high;
            public float At(float px) => Mathf.Lerp(low, high, (px - x + half) / (2 * half));
            /// <summary>Its radius where it meets the bearers and stakes.</summary>
            public float Girth => Mathf.Max(At(-OuterBearer), At(OuterBearer));
        }

        static Round Of(TimberData t, Vector3 at, bool turned)
        {
            float butt = TrunkShape.Radius(t.r0, t.r1, t.height, t.y0) * t.scale * Contact, tip = TrunkShape.Radius(t.r0, t.r1, t.height, t.y1) * t.scale * Contact;
            return new Round { x = at.x, y = at.y, z = at.z, half = t.Length * .5f, low = turned ? tip : butt, high = turned ? butt : tip };
        }

        static List<Round> Rounds(IList<RackLoad> loads, RackLoad except = null)
        {
            var all = new List<Round>(loads.Count);
            foreach (var l in loads) if (l != except) all.Add(Of(TimberData.Checked(l.timber), l.position, (l.rotation * Vector3.up).x < 0));
            return all;
        }

        /// <summary>How far apart two axes must be: both taper evenly, so they are closest at an end of the stretch they share.</summary>
        static float Apart(Round a, Round b)
        {
            float from = Mathf.Max(a.x - a.half, b.x - b.half), to = Mathf.Min(a.x + a.half, b.x + b.half);
            return Mathf.Max(a.At(from) + b.At(from), a.At(to) + b.At(to));
        }

        static float Distance(Round a, Round b) => new Vector2(a.y - b.y, a.z - b.z).magnitude;
        static bool Touches(Round a, Round b) => Distance(a, b) <= Apart(a, b) + 2 * Slack;

        /// <summary>Whether a log stays put: on the bearers, or stopped from rolling either way with something lower under it.
        /// Only lower logs count, so the highest log of a stack never holds another and can always be lifted.</summary>
        static bool Held(StorageBay bay, List<Round> others, Round r)
        {
            float girth = r.Girth, wall = bay.shelfHalfDepth - girth - 2 * Slack;
            if (r.y <= bay.shelves[0] + girth + 2 * Slack) return true;
            bool left = r.z <= -wall, right = r.z >= wall, under = false;
            foreach (var o in others)
            {
                if (o.y >= r.y || !Touches(o, r)) continue;
                under = true; if (o.z < r.z) left = true; else right = true;
            }
            return under && left && right;
        }

        /// <summary>Where this log would come to lie, or why it cannot. Depends only on the log and the loads, so a guest's preview matches the host's answer.</summary>
        public static bool Fit(StorageBay bay, IList<RackLoad> loads, TimberData timber, out Vector3 position, out Quaternion rotation, out string refusal)
        {
            position = default; rotation = Quaternion.identity; refusal = null;
            if (timber.Length > bay.maxLength) { refusal = "Too long for the holder"; return false; }
            if (loads.Count >= Capacity) { refusal = "The holder is full"; return false; }
            uint seed = loads.Count == 0 ? 0 : loads[loads.Count - 1].id + (uint)loads.Count;
            float Jitter(float salt) => Mathf.Repeat(Mathf.Sin(seed % 9973 * 12.9898f + salt) * 4375.85f, 1) * 2 - 1;
            // butts and tips by turns, as people stack them, so the taper evens out
            bool turned = loads.Count % 2 == 1;
            // ends not quite in line; a short log keeps to the middle, over the inner bearers
            float x = Jitter(1) * Mathf.Clamp((timber.Length * .5f - .28f) * .2f, 0, .07f);
            var log = Of(timber, new Vector3(x, 0, 0), turned);
            float girth = log.Girth, floor = bay.shelves[0] + girth, wall = bay.shelfHalfDepth - girth, top = bay.shelves[0] + bay.topClear - girth;
            if (wall < 0) { refusal = "Too thick to fit between the stakes"; return false; }

            var all = Rounds(loads); var best = log; bool found = false;
            void Try(float y, float z)
            {
                if (float.IsNaN(y) || float.IsNaN(z) || y < floor - 1e-4f || y > top || Mathf.Abs(z) > wall + 1e-4f) return;
                if (found && (y > best.y + 1e-3f || y > best.y - 1e-3f && z >= best.z)) return;   // lowest first, then from the -z side
                var at = log; at.y = y; at.z = z;
                foreach (var o in all) if (Distance(at, o) < Apart(at, o) - Slack) return;
                if (!Held(bay, all, at)) return;
                best = at; found = true;
            }
            Try(floor, -wall); Try(floor, wall);
            for (int i = 0; i < all.Count; i++)
            {
                var a = all[i]; float da = Apart(log, a), dy = floor - a.y;
                float beside = Mathf.Sqrt(da * da - dy * dy);   // NaN (no such place) is refused above
                Try(floor, a.z - beside); Try(floor, a.z + beside);
                foreach (float z in new[] { -wall, wall }) Try(a.y + Mathf.Sqrt(da * da - (z - a.z) * (z - a.z)), z);
                for (int j = i + 1; j < all.Count; j++)
                {
                    // the groove over two logs: at its distance from both, on the upper side
                    var b = all[j]; float db = Apart(log, b), d = Distance(a, b);
                    if (d < 1e-4f || d > da + db) continue;
                    float along = (da * da - db * db + d * d) / (2 * d), up = Mathf.Sqrt(da * da - along * along);
                    float uy = (b.y - a.y) / d, uz = (b.z - a.z) / d, side = uz >= 0 ? 1 : -1;
                    Try(a.y + uy * along + uz * side * up, a.z + uz * along - uy * side * up);
                }
            }
            if (!found) { refusal = all.Count == 0 ? "Too thick for the holder" : "No room left for this log"; return false; }
            position = new Vector3(best.x, best.y, best.z);
            // the trunk's axis along x with a corner down, so its flats meet its neighbours', and a little roll so no two look alike
            rotation = Quaternion.AngleAxis(Jitter(2) * 9, Vector3.right) * Quaternion.Euler(0, 0, turned ? 90 : -90);
            return true;
        }

        /// <summary>Whether a log can be lifted out without another losing its hold.</summary>
        public static bool Free(StorageBay bay, IList<RackLoad> loads, RackLoad load)
        {
            var mine = Rounds(new[] { load })[0]; var rest = Rounds(loads, load);
            foreach (var r in rest) if (r.y > mine.y && Touches(r, mine) && !Held(bay, rest, r)) return false;
            return true;
        }

        /// <summary>The log the ray (holder's frame) meets first, or null.</summary>
        public static RackLoad Aimed(IList<RackLoad> loads, Ray ray)
        {
            RackLoad best = null; float nearest = float.MaxValue; var o = ray.origin; var d = ray.direction;
            foreach (var l in loads)
            {
                float r = l.size.y * .5f, half = l.size.x * .5f; var c = l.position;
                void Hit(float t)
                {
                    if (!(t > 0 && t < nearest)) return;
                    var p = o + d * t - c;
                    if (Mathf.Abs(p.x) <= half + 1e-3f && p.y * p.y + p.z * p.z <= r * r + 1e-3f) { nearest = t; best = l; }
                }
                float qa = d.y * d.y + d.z * d.z, qb = (o.y - c.y) * d.y + (o.z - c.z) * d.z, qc = (o.y - c.y) * (o.y - c.y) + (o.z - c.z) * (o.z - c.z) - r * r;
                if (qa > 1e-6f) Hit((-qb - Mathf.Sqrt(qb * qb - qa * qc)) / qa);
                if (Mathf.Abs(d.x) > 1e-6f) Hit((c.x - Mathf.Sign(d.x) * half - o.x) / d.x);
            }
            return best;
        }
    }
}

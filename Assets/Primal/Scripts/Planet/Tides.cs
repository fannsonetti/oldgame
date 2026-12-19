using System;
using System.Collections.Generic;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>
    /// The tide: how far the still sea stands above its mean at a place, from where the moon and the sun stand over the turning planet.
    /// Each raises a bulge under itself and one on the far side; in line they add up (spring tide), at right angles they work against each
    /// other (neap tide). It is one quadratic form of the direction from the planet's middle, so ground, globe and shaders share it exactly.
    /// Moon and sun come from the shared clock (SolarOrbits), so every machine has the same tide without a word about it.
    /// </summary>
    public sealed class Tides
    {
        /// <summary>The sun's pull against the moon's, as on Earth.</summary>
        public const float Sun = .46f;
        /// <summary>The largest setting, in percent, and the metres a spring tide rises at 100. Plants and camps keep about this far above the sea.</summary>
        public const int Most = 300; const float Metres = 1;
        /// <summary>How far a river's last stretch may sink with the ebb; its bed lies about this far down.</summary>
        const float Drain = .35f;

        readonly WorldPlan plan; readonly byte[] reach; Vector3 x, y, z;
        /// <summary>Metres a spring tide rises straight under the moon.</summary>
        public float High { get; private set; }
        /// <summary>Where the moon and the sun stand, as directions of the planet.</summary>
        public Vector3 ToMoon { get; private set; } = Vector3.right;
        public Vector3 ToSun { get; private set; } = Vector3.right;

        public Tides(WorldPlan plan) { this.plan = plan; reach = Reach(plan); }

        /// <summary>Sets the bulges for this moment.</summary>
        public void Set(Vector3 moon, Vector3 sun, int percent)
        {
            ToMoon = moon = moon.normalized; ToSun = sun = sun.normalized; High = Metres * Mathf.Clamp(percent, 0, Most) / 100f;
            float a = High / (1 + Sun), m = 1.5f * a, s = m * Sun, flat = -.5f * High;
            x = m * moon.x * moon + s * sun.x * sun + new Vector3(flat, 0, 0);
            y = m * moon.y * moon + s * sun.y * sun + new Vector3(0, flat, 0);
            z = m * moon.z * moon + s * sun.z * sun + new Vector3(0, 0, flat);
        }

        /// <summary>Metres the open sea stands above its mean, for a direction of the planet.</summary>
        public float Open(Vector3 d) => d.x * Vector3.Dot(x, d) + d.y * Vector3.Dot(y, d) + d.z * Vector3.Dot(z, d);

        /// <summary>Metres the sea stands above its mean at a place, on any copy of the ground.</summary>
        public float At(double px, double pz)
        {
            if (High <= 0) return 0; float share = Share(px, pz); if (share <= 0) return 0;
            var d = plan.Surface.Direction(px, pz); return share * Open(new Vector3((float)d.x, (float)d.y, (float)d.z));
        }

        /// <summary>The surface of fresh water, in metres above the mean sea: a river's mouth fills with the flood and sinks with the ebb, a lake keeps its level.</summary>
        public static float Fresh(float level, float tide, float drains) => tide > level ? tide : level + Mathf.Clamp(tide, -Drain, 0) * drains;
        /// <summary>How far fresh water at a level follows the ebb.</summary>
        public float Drains(double px, double pz, float level) => plan.IsLake(plan.Index(px, pz)) ? 0 : Mathf.Clamp01(1 - level);

        /// <summary>For the shaders: the form's rows for points of a globe of some radius.</summary>
        public void Upload(Vector4[] rows, double radius) { float k = (float)(1 / (radius * radius)); rows[0] = x * k; rows[1] = y * k; rows[2] = z * k; }

        /// <summary>0..1: whether the sea's tide comes here. 1 over the sea and the low land it can run onto, 0 over lakes and hollows it cannot.</summary>
        public float Share(double px, double pz)
        {
            var f = plan.Surface.Fold(px, pz); double gx = f.x / WorldPlan.Cell - .5, gz = f.z / WorldPlan.Cell - .5, fx = Math.Floor(gx), fz = Math.Floor(gz), u = gx - fx, v = gz - fz, sum = 0;
            for (int k = 0; k < 4; k++) sum += ((k & 1) == 0 ? 1 - u : u) * ((k >> 1) == 0 ? 1 - v : v) * reach[plan.At((int)fx + (k & 1), (int)fz + (k >> 1))];
            return (float)sum;
        }

        /// <summary>Marks every cell the largest tide can run to from the open sea, and the cells beside them, so that the tide does not slope off at a steep shore.</summary>
        static byte[] Reach(WorldPlan plan)
        {
            // Small seas with no way to the great ones have no tide of their own.
            var sea = new int[plan.Cells]; var sizes = new List<int> { 0 }; var queue = new Queue<int>();
            for (int i = 0; i < plan.Cells; i++)
            {
                if (sea[i] != 0 || !plan.IsSea(i)) continue; int id = sizes.Count, size = 0; sea[i] = id; queue.Enqueue(i);
                while (queue.Count > 0) { int c = queue.Dequeue(); size++; for (int n = 0; n < 9; n++) { int j = plan.Step(c, n % 3 - 1, n / 3 - 1); if (sea[j] == 0 && plan.IsSea(j)) { sea[j] = id; queue.Enqueue(j); } } }
                sizes.Add(size);
            }
            int great = 0; foreach (int size in sizes) great = Math.Max(great, size);
            var wet = new bool[plan.Cells]; double top = (Metres * Most / 100 + .2) * WorldPlan.Steps;
            for (int i = 0; i < plan.Cells; i++) if (sea[i] != 0 && sizes[sea[i]] * 20 >= great) { wet[i] = true; queue.Enqueue(i); }
            while (queue.Count > 0) { int c = queue.Dequeue(); for (int n = 0; n < 9; n++) { int j = plan.Step(c, n % 3 - 1, n / 3 - 1); if (!wet[j] && !plan.IsLake(j) && plan.height[j] < top) { wet[j] = true; queue.Enqueue(j); } } }
            var all = new byte[plan.Cells];
            for (int i = 0; i < plan.Cells; i++) if (wet[i]) for (int n = 0; n < 9; n++) { int j = plan.Step(i, n % 3 - 1, n / 3 - 1); if (!plan.IsLake(j)) all[j] = 1; }
            return all;
        }
    }
}

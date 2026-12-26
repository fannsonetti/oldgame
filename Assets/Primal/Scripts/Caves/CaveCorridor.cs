using System;
using System.Collections.Generic;

namespace Primal.Caves
{
    /// <summary>A position and the direction of travel through it.</summary>
    public struct CavePose
    {
        public CaveVec2 Position;
        public double Heading;

        public CavePose(CaveVec2 position, double heading) { Position = position; Heading = heading; }

        /// <summary>Follows <paramref name="step"/>, a pose written relative to this one.</summary>
        public CavePose Then(CavePose step) => new CavePose(Position + CaveVec2.Turn(step.Position, Heading), Heading + step.Heading);
    }

    /// <summary>
    /// A predefined passage shape: a centreline of straight steps with a turn before each, an opening at both ends and a
    /// wobble that makes the walls uneven. A copy may be stretched and bent a little, within the limits below, so that a
    /// chain of passages can close a loop exactly. Everything else keeps the shape as authored.
    /// </summary>
    public sealed class CaveCorridor
    {
        public const double MinStretch = 0.8;
        public const double MaxStretch = 1.25;
        /// <summary>Most extra bend one copy may take, in degrees, shared between its inner corners.</summary>
        public const double MaxBend = 18.0;

        public readonly string Id;
        public readonly CaveWidth From;
        public readonly CaveWidth To;
        readonly double height;
        readonly double weight;
        readonly double[] lengths;
        readonly double[] turns;
        readonly double[] wobble;

        /// <param name="steps">Length of each step in metres, and the turn in degrees made before it.</param>
        /// <param name="wobble">Sideways push of the walls at each corner between two steps.</param>
        public CaveCorridor(string id, CaveWidth from, CaveWidth to, double height, double weight,
            (double Length, double Turn)[] steps, double[] wobble)
        {
            if (steps.Length < 2 || wobble.Length != steps.Length - 1)
                throw new ArgumentException(id + ": needs two or more steps, and one wobble per inner corner");
            Id = id;
            From = from;
            To = to;
            this.height = height;
            this.weight = weight;
            this.wobble = wobble;
            lengths = new double[steps.Length];
            turns = new double[steps.Length];
            for (int i = 0; i < steps.Length; i++) { lengths[i] = steps[i].Length; turns[i] = steps[i].Turn; }
        }

        /// <summary>Where the far opening ends up when the passage is entered at the origin heading north.</summary>
        public CavePose End(double stretch, double bend, bool reversed)
        {
            int n = lengths.Length;
            double each = bend / (n - 1), heading = 0, x = 0, y = 0;
            for (int i = 0; i < n; i++)
            {
                // Walked backwards, the steps come in the opposite order and every turn is made the other way.
                int step = reversed ? n - 1 - i : i;
                if (i > 0) heading += reversed ? -(turns[step + 1] + each) : turns[step] + each;
                double r = heading * Math.PI / 180.0, length = lengths[step] * stretch;
                x += Math.Sin(r) * length;
                y += Math.Cos(r) * length;
            }
            return new CavePose(new CaveVec2(x, y), heading);
        }

        /// <summary>Points along the middle of the passage, entered at the origin heading north.</summary>
        public CaveVec2[] Track(bool reversed)
        {
            int n = lengths.Length;
            var track = new List<CaveVec2>();
            var pose = new CavePose(new CaveVec2(0, 0), 0);
            for (int i = 0; i < n; i++)
            {
                int step = reversed ? n - 1 - i : i;
                if (i > 0) pose.Heading += reversed ? -turns[step + 1] : turns[step];
                var along = CaveVec2.FromHeading(pose.Heading) * lengths[step];
                track.Add(pose.Position + along * 0.5);
                pose.Position = pose.Position + along;
                track.Add(pose.Position);
            }
            return track.ToArray();
        }

        public CaveModuleDef Build(double stretch = 1.0, double bend = 0.0)
        {
            int n = lengths.Length;
            double each = bend / (n - 1);
            double w0 = CaveSpec.WidthMetres(From), w1 = CaveSpec.WidthMetres(To);
            var headings = new double[n];
            var centre = new CaveVec2[n + 1];
            double h = 0;
            for (int i = 0; i < n; i++)
            {
                if (i > 0) h += turns[i] + each;
                headings[i] = h;
                centre[i + 1] = centre[i] + CaveVec2.FromHeading(h) * (lengths[i] * stretch);
            }

            // Counter-clockwise: up the right-hand wall, then back down the left.
            var right = new List<CaveVec2>();
            var left = new List<CaveVec2>();
            for (int i = 0; i <= n; i++)
            {
                bool end = i == 0 || i == n;
                double facing = i == 0 ? headings[0] : i == n ? headings[n - 1] : (headings[i - 1] + headings[i]) * 0.5;
                double half = (w0 + (w1 - w0) * i / n) * 0.5;
                double push = end ? 0 : wobble[i - 1];
                var side = CaveVec2.FromHeading(facing + 90.0);
                right.Add(centre[i] + side * (half - push * 0.6));
                left.Add(centre[i] - side * (half + push));
            }
            left.Reverse();
            right.AddRange(left);

            return new CaveModuleDef
            {
                Id = Id,
                Kind = CaveModuleKind.Passage,
                Height = height,
                Weight = weight,
                Outline = right.ToArray(),
                Sockets = new[]
                {
                    new CaveSocket { Position = centre[0], Heading = 180.0, Width = From },
                    new CaveSocket { Position = centre[n], Heading = CaveHeading.Normalise(headings[n - 1]), Width = To },
                },
                Corridor = this,
                Stretch = stretch,
                Bend = bend,
            };
        }
    }
}

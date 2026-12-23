using System;
using System.Collections.Generic;

namespace Downhill.EditorTools.Checks
{
    /// <summary>
    /// How well one wheel sits in its arch, from the triangles of the body round it. Everything is in the car's own
    /// space, in metres. Plain C#, so it is tested on the real models.
    /// </summary>
    public sealed class WheelArch
    {
        const double Step = 0.03, Reach = 0.8;

        readonly double side, hub, axle, halfWidth;

        /// <summary>From the hub to the nearest part of the body in front of, behind and above the wheel. Infinite if there is none.</summary>
        public double Front { get; private set; } = double.PositiveInfinity;
        public double Back { get; private set; } = double.PositiveInfinity;
        public double Top { get; private set; } = double.PositiveInfinity;

        /// <param name="x">Middle of the wheel, to the right.</param>
        /// <param name="hub">Height of its middle.</param>
        /// <param name="z">Middle of the wheel, forward.</param>
        public WheelArch(double x, double hub, double z, double halfWidth)
        {
            side = x;
            this.hub = hub;
            axle = z;
            this.halfWidth = halfWidth;
        }

        /// <summary>Takes a triangle of the body into account: three corners, each x, y, z.</summary>
        public void Add(double ax, double ay, double az, double bx, double by, double bz, double cx, double cy, double cz)
        {
            if (Outside(ax, bx, cx, side - halfWidth, side + halfWidth) || Outside(ay, by, cy, hub - 0.1, hub + Reach) || Outside(az, bz, cz, axle - Reach, axle + Reach)) return;
            double longest = Math.Max(Length(bx - ax, by - ay, bz - az), Math.Max(Length(cx - ax, cy - ay, cz - az), Length(cx - bx, cy - by, cz - bz)));
            int n = Math.Max(1, (int)Math.Ceiling(longest / Step));
            for (int i = 0; i <= n; i++)
            for (int k = 0; k <= n - i; k++)
            {
                double u = i / (double)n, v = k / (double)n;
                Point(ax + (bx - ax) * u + (cx - ax) * v, ay + (by - ay) * u + (cy - ay) * v, az + (bz - az) * u + (cz - az) * v);
            }
        }

        static bool Outside(double a, double b, double c, double low, double high) => Math.Max(a, Math.Max(b, c)) < low || Math.Min(a, Math.Min(b, c)) > high;
        static double Length(double x, double y, double z) => Math.Sqrt(x * x + y * y + z * z);

        void Point(double x, double y, double z)
        {
            double up = y - hub, along = z - axle;
            if (Math.Abs(x - side) > halfWidth || up < 0) return;
            double away = Math.Sqrt(up * up + along * along);
            if (Math.Abs(along) < up * 0.6) Top = Math.Min(Top, away);
            else if (along > 0) Front = Math.Min(Front, away);
            else Back = Math.Min(Back, away);
        }

        /// <summary>What is wrong, or null.</summary>
        public string Problem(double radius)
        {
            const double rub = 0.02, gap = 0.45, lopsided = 0.12;
            double nearest = Math.Min(Top, Math.Min(Front, Back));
            if (nearest < radius - rub) return $"the tyre cuts {(radius - nearest) * 100:0} cm into the body";
            if (Top > radius + gap) return "there is no arch over the wheel";
            if (Math.Abs(Front - Back) > lopsided) return $"the wheel is off centre in its arch, {(Front - radius) * 100:0} cm from the front of it and {(Back - radius) * 100:0} cm from the back";
            return null;
        }
    }

    /// <summary>How a car stands on flat ground: how far its springs are squashed, and what is under it. Plain C#, so it is tested.</summary>
    public readonly struct CarStance
    {
        /// <summary>Metres each axle's springs are squashed, and what they have.</summary>
        public readonly double Front, Rear, Travel;
        /// <summary>Height of the hubs, and of the ground under each axle, in the car's own space.</summary>
        public readonly double FrontHub, RearHub, FrontGround, RearGround;
        readonly double frontZ, rearZ;

        /// <param name="balance">Where the weight is, forward of the car's middle.</param>
        /// <param name="mount">Height of the top of the springs.</param>
        public CarStance(double mass, double balance, double frontZ, double rearZ, double mount, double travel, double stiffness, double radius)
        {
            this.frontZ = frontZ;
            this.rearZ = rearZ;
            double weight = mass * 9.81, share = (balance - rearZ) / (frontZ - rearZ);
            Travel = travel;
            Front = weight * share / 2 / stiffness;
            Rear = weight * (1 - share) / 2 / stiffness;
            FrontHub = mount - (travel - Math.Min(travel, Math.Max(0, Front)));
            RearHub = mount - (travel - Math.Min(travel, Math.Max(0, Rear)));
            FrontGround = FrontHub - radius;
            RearGround = RearHub - radius;
        }

        public double GroundAt(double z) => RearGround + (FrontGround - RearGround) * (z - rearZ) / (frontZ - rearZ);

        /// <summary>What is wrong, or null.</summary>
        /// <param name="bottom">Underside of the body's collider, and where it starts and ends.</param>
        public string Problem(double bottom, double back, double front)
        {
            if (Front <= 0 || Rear <= 0) return "all its weight is on one axle, so it tips over";
            if (Math.Max(Front, Rear) >= Travel - 0.01) return $"its springs are squashed flat at rest ({Math.Max(Front, Rear) * 100:0} cm of {Travel * 100:0})";
            double clear = bottom - Math.Max(GroundAt(back), GroundAt(front));
            return clear < 0.05 ? $"its body is {clear * 100:0} cm off the ground at rest" : null;
        }
    }

    /// <summary>A box square to the car, such as a piece of cargo or a collider, in metres. Plain C#, so it is tested.</summary>
    public readonly struct CarBox
    {
        public readonly string name;
        public readonly double x, y, z, width, height, length; // the middle, and the size

        public CarBox(string name, double x, double y, double z, double width, double height, double length) =>
            (this.name, this.x, this.y, this.z, this.width, this.height, this.length) = (name, x, y, z, width, height, length);

        /// <summary>How far two boxes are into each other, along whichever way is quickest out. Below 0 they are apart.</summary>
        public double Overlap(CarBox o) => Math.Min((width + o.width) / 2 - Math.Abs(x - o.x),
            Math.Min((height + o.height) / 2 - Math.Abs(y - o.y), (length + o.length) / 2 - Math.Abs(z - o.z)));

        /// <summary>Every pair that overlaps by more than this, in words. Boxes of the car itself are given separately, as they may touch each other.</summary>
        public static List<string> Clashes(IReadOnlyList<CarBox> cargo, IReadOnlyList<CarBox> car, double slack)
        {
            var found = new List<string>();
            for (int i = 0; i < cargo.Count; i++)
            {
                for (int k = i + 1; k < cargo.Count; k++)
                    if (cargo[i].Overlap(cargo[k]) > slack) found.Add($"{cargo[i].name} and {cargo[k].name} overlap by {cargo[i].Overlap(cargo[k]) * 100:0} cm");
                foreach (var part in car)
                    if (cargo[i].Overlap(part) > 0.01) found.Add($"{cargo[i].name} sinks {cargo[i].Overlap(part) * 100:0} cm into the car's {part.name}");
            }
            return found;
        }
    }
}

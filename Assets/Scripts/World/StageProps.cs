using System;
using System.Collections.Generic;
using Downhill.Rules;
using Downhill.Rules.Mountain;

namespace Downhill.World
{
    public enum PropKind { Tree, Boulder, Ramp, TrailMarker, SignJump, SignDanger, SignLeft, SignRight, Arch, Tent, Campfire, CliffFlag, CargoBoard, RepairBench, CampLantern, OilDrum, Generator, TyreStack, ScrapPile, Shack }

    /// <summary>One thing to place on the mountain, in world metres.</summary>
    public struct Prop
    {
        public PropKind Kind;
        public double X, Y, Z;
        /// <summary>Which way its front points on the map (a unit vector). For a ramp, the driving direction.</summary>
        public double DirX, DirZ;
        /// <summary>Tilt: metres it climbs per metre forward, and per metre to its right.</summary>
        public double RiseAhead, RiseRight;
        /// <summary>Scale of the model. For a boulder that is its radius, because the models have radius 1.</summary>
        public double Size;
        /// <summary>0 to 1: picks one of several models. The same on every machine.</summary>
        public double Look;
    }

    /// <summary>Lists everything that stands on one stage. Plain C#, so it can run off the main thread and be tested.</summary>
    public sealed class StageProps
    {
        /// <summary>Shortcuts at least this visible get signs. The rest are for players to find.</summary>
        public const double SignpostedFrom = 0.5;

        const double MarkerSpacing = 50, ArchInset = 2, FlagSpacing = 14, SlideWarning = 60;

        readonly MountainLayout layout;
        readonly MountainConfig config;
        readonly Stage stage;
        readonly StageGround ground;
        readonly SeededRandom looks; // only for looks and tree sizes, so it is separate from the layout's own rolls
        readonly List<Prop> props = new List<Prop>();

        /// <param name="rockslides">Put up warnings where rocks come down. Without them nothing falls there.</param>
        public static List<Prop> For(MountainLayout layout, StageGround ground, bool rockslides = false)
        {
            var list = new StageProps(layout, ground);
            list.AddCamps();
            list.AddRamps();
            list.AddShortcutSigns();
            if (rockslides) list.AddSlideSigns();
            list.AddTrailMarkers(); // after the signs, to keep clear of them
            list.AddCliffFlags();
            list.AddBoulders();
            list.AddTrees();
            return list.props;
        }

        StageProps(MountainLayout layout, StageGround ground)
        {
            this.layout = layout;
            this.ground = ground;
            config = layout.Config;
            stage = ground.Stage;
            looks = SeededRandom.Stream(layout.Seed + (ulong)layout.MountainNumber, 1000 + stage.Index);
        }

        void Add(PropKind kind, MapPoint at, double dirX, double dirZ, double size = 1) => props.Add(new Prop
        {
            Kind = kind, X = at.X, Y = ground.HeightAt(at.X, at.Z), Z = at.Z, DirX = dirX, DirZ = dirZ, Size = size, Look = looks.Value(),
        });

        void AddTurned(PropKind kind, MapPoint at, double size)
        {
            double angle = looks.Value() * 2 * Math.PI;
            Add(kind, at, Math.Sin(angle), Math.Cos(angle), size);
        }

        void AddTrees()
        {
            foreach (var p in layout.PlaceTrees(stage)) AddTurned(PropKind.Tree, p, 0.75 + 0.5 * looks.Value());
        }

        void AddBoulders()
        {
            foreach (var b in stage.Boulders) AddTurned(PropKind.Boulder, b.Position, b.Radius);
        }

        void AddCamps()
        {
            // An arch to drive out through at the top, and one to arrive through at every camp below.
            if (stage.Index == 0)
            {
                AddCamp(layout.Camps[0], layout.Camps[0].EndZ - ArchInset);
                AddCargoBoard(layout.Camps[0]);
            }
            var next = layout.Camps[stage.Index + 1];
            AddCamp(next, next.StartZ + ArchInset);
            if (stage.Index + 1 < layout.Camps.Length - 1)
            {
                AddCargoBoard(next);
                AddRepairs(next);
            }
            else AddGarage(next);
        }

        void AddCamp(Camp camp, double archZ)
        {
            Add(PropKind.Arch, new MapPoint(camp.X, archZ), 0, -1);
            // In the camp's top half, which is this stage's side of the seam.
            Add(PropKind.Tent, new MapPoint(camp.X + 16, camp.StartZ + 20), -1, 0);
            Add(PropKind.Tent, new MapPoint(camp.X + 15, camp.StartZ + 27), -1, 0);
            Add(PropKind.Campfire, new MapPoint(camp.X + 11, camp.StartZ + 23.5), -1, 0);
        }

        // All of these stay in the camp's top half too, and clear of StopZone's places for cars and cargo.

        /// <summary>Facing up the hill, towards whoever is arriving.</summary>
        void AddCargoBoard(Camp camp)
        {
            Add(PropKind.CargoBoard, new MapPoint(camp.X - 14.5, camp.StartZ + 31), 0, -1);
            Add(PropKind.CampLantern, new MapPoint(camp.X - 12.5, camp.StartZ + 31.5), 0, -1);
        }

        void AddRepairs(Camp camp)
        {
            Add(PropKind.RepairBench, new MapPoint(camp.X + 14, camp.StartZ + 34), -1, 0);
            Add(PropKind.CampLantern, new MapPoint(camp.X + 13.5, camp.StartZ + 31.5), -1, 0);
            Add(PropKind.OilDrum, new MapPoint(camp.X + 13.5, camp.StartZ + 36), -1, 0);
        }

        /// <summary>The base garage: a shack to work in and a yard full of parts, across from the tents.</summary>
        void AddGarage(Camp camp)
        {
            Add(PropKind.Shack, new MapPoint(camp.X - 22, camp.StartZ + 34), 1, 0);
            Add(PropKind.RepairBench, new MapPoint(camp.X - 16, camp.StartZ + 37), 0, -1);
            Add(PropKind.CampLantern, new MapPoint(camp.X - 14, camp.StartZ + 36.5), 0, -1);
            Add(PropKind.TyreStack, new MapPoint(camp.X - 18.5, camp.StartZ + 29), 1, 0);
            Add(PropKind.OilDrum, new MapPoint(camp.X - 19.5, camp.StartZ + 28), 1, 0);
            Add(PropKind.Generator, new MapPoint(camp.X - 22, camp.StartZ + 29), 1, 0);
            Add(PropKind.ScrapPile, new MapPoint(camp.X - 23, camp.StartZ + 23), 1, 0);
        }

        void AddRamps()
        {
            foreach (var ramp in stage.TrailRamps)
            {
                AddRamp(ramp);
                layout.Trail.Nearest(ramp.Position, out _, out double station, out _);
                AddSign(PropKind.SignJump, station - 35, SideOfTrail(ramp.Position, station));
            }
            foreach (var shortcut in stage.Shortcuts)
                if (shortcut.Ramp.HasValue) AddRamp(shortcut.Ramp.Value);
        }

        /// <summary>
        /// Lies along the ground between where its two ends stand, so the way on meets the ground
        /// whatever the slope does in the middle.
        /// </summary>
        void AddRamp(Ramp ramp)
        {
            double ahead = config.rampLength / 2, side = config.rampHalfWidth;
            double Ground(double forward, double right) => ground.HeightAt(
                ramp.Position.X + ramp.DirX * forward + ramp.DirZ * right, ramp.Position.Z + ramp.DirZ * forward - ramp.DirX * right);
            double End(double forward) => (Ground(forward, -side) + Ground(forward, 0) + Ground(forward, side)) / 3;

            double back = End(-ahead), front = End(ahead);
            props.Add(new Prop
            {
                Kind = PropKind.Ramp, X = ramp.Position.X, Y = (back + front) / 2, Z = ramp.Position.Z, DirX = ramp.DirX, DirZ = ramp.DirZ, Size = 1,
                RiseAhead = (front - back) / config.rampLength,
                // The way on matters most, so it alone sets the sideways tilt.
                RiseRight = (Ground(-ahead, side) - Ground(-ahead, -side)) / (2 * side),
            });
        }

        void AddShortcutSigns()
        {
            foreach (var s in stage.Shortcuts)
            {
                if (s.Visibility < SignpostedFrom) continue;
                // Judged 40 m or so in, because a tricky line can start out either way.
                int side = SideOfTrail(s.Path[Math.Min(8, s.Path.Length - 1)], s.LeaveStation);
                if (s.Type == ShortcutType.Jump) AddSign(PropKind.SignJump, s.LeaveStation - 25, side);
                if (s.Type == ShortcutType.CarKiller) AddSign(PropKind.SignDanger, s.LeaveStation - 25, side);
                AddSign(side > 0 ? PropKind.SignRight : PropKind.SignLeft, s.LeaveStation - 10, side);
            }
        }

        /// <summary>On the side the rocks come from.</summary>
        void AddSlideSigns()
        {
            foreach (var slide in stage.Rockslides)
                AddSign(PropKind.SignDanger, slide.Station - SlideWarning, SideOfTrail(slide.Source, slide.Station));
        }

        /// <summary>
        /// Flags round every ravine but not across its lower end, because from up the hill the ground hides it. A
        /// jump's own line stays clear.
        /// </summary>
        void AddCliffFlags()
        {
            foreach (var r in stage.Ravines)
            {
                bool down = r.A.Z <= r.B.Z;
                MapPoint top = down ? r.A : r.B, bottom = down ? r.B : r.A;
                double length = top.DistanceTo(bottom), dx = (bottom.X - top.X) / length, dz = (bottom.Z - top.Z) / length;
                double off = r.HalfWidth + config.cliffRim + 0.5;
                int count = (int)(length / FlagSpacing);
                for (int i = 0; i <= count; i++)
                foreach (int side in new[] { -1, 1 })
                {
                    double along = i * length / Math.Max(1, count);
                    AddFlag(new MapPoint(top.X + dx * along + dz * off * side, top.Z + dz * along - dx * off * side));
                }
                AddFlag(new MapPoint(top.X - dx * off, top.Z - dz * off));
            }
        }

        void AddFlag(MapPoint p)
        {
            if (p.X < 1 || p.X > stage.SizeX - 1 || InTheWay(p)) return;
            foreach (var b in stage.Boulders) if (p.DistanceTo(b.Position) < b.Radius + 0.5) return;
            Add(PropKind.CliffFlag, p, 0, 1);
        }

        void AddTrailMarkers()
        {
            for (double station = stage.StartStation + 15; station < stage.EndStation - 5; station += MarkerSpacing)
            {
                layout.Trail.DirectionAt(station, out double dx, out double dz);
                foreach (int side in new[] { -1, 1 })
                {
                    MapPoint p = Beside(station, side * (config.trailHalfWidth + 1));
                    if (InTheWay(p)) continue;
                    Add(PropKind.TrailMarker, p, dx, dz);
                }
            }
        }

        bool InTheWay(MapPoint p)
        {
            foreach (var s in stage.Shortcuts) if (s.DistanceTo(p, out _) < s.HalfWidth + 1) return true;
            foreach (var other in props) if (p.DistanceTo(new MapPoint(other.X, other.Z)) < 3) return true;
            return false;
        }

        /// <summary>A sign beside the trail, facing the cars coming down it.</summary>
        void AddSign(PropKind kind, double station, int side)
        {
            layout.Trail.DirectionAt(station, out double dx, out double dz);
            Add(kind, Beside(station, side * (config.trailHalfWidth + 1.5)), -dx, -dz);
        }

        MapPoint Beside(double station, double right)
        {
            MapPoint p = layout.Trail.PointAt(station);
            layout.Trail.DirectionAt(station, out double dx, out double dz);
            return new MapPoint(p.X + dz * right, p.Z - dx * right);
        }

        /// <summary>1 if the point is to the right of the trail for someone driving down it, -1 if to the left.</summary>
        int SideOfTrail(MapPoint p, double station)
        {
            MapPoint on = layout.Trail.PointAt(station);
            layout.Trail.DirectionAt(station, out double dx, out double dz);
            return (p.X - on.X) * dz - (p.Z - on.Z) * dx >= 0 ? 1 : -1;
        }
    }
}

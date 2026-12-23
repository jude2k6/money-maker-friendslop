using System;
using System.Collections.Generic;

namespace Downhill.Rules.Mountain
{
    /// <summary>
    /// Builds a <see cref="MountainLayout"/>. Trail first, then the slope under it, then the features
    /// around it. Features are placed by trying random spots and keeping those that leave the trail, camps
    /// and earlier features clear, so a crowded stage can end up with fewer than it asked for.
    /// </summary>
    public static class MountainGenerator
    {
        public const int StageCount = 3;

        // Random streams. Adding rolls to one part doesn't reshuffle the others.
        const int TrailStream = 1, SlopeStream = 2, GroundStream = 3, ModifierStream = 4;
        const int ShortcutStream = 10, RavineStream = 20, RampStream = 30, BoulderStream = 40, HerdStream = 50, RockslideStream = 60; // plus the stage index

        /// <param name="mountainNumber">1 for the first mountain of a run.</param>
        public static MountainLayout Build(ulong seed, int mountainNumber, MountainConfig config = null)
        {
            if (mountainNumber < 1) throw new ArgumentOutOfRangeException(nameof(mountainNumber), "Mountains count from 1.");
            config = config ?? new MountainConfig();
            config.Validate();
            double difficulty = config.Difficulty(mountainNumber);
            ulong mountainSeed = SeededRandom.Stream(seed, mountainNumber).NextULong();

            var stages = new Stage[StageCount];
            Trail trail = BuildTrail(SeededRandom.Stream(mountainSeed, TrailStream), config, stages, out Camp[] camps);
            GradeProfile profile = BuildProfile(SeededRandom.Stream(mountainSeed, SlopeStream), config, difficulty, camps);
            var modifiers = RollModifiers(SeededRandom.Stream(mountainSeed, ModifierStream), config, difficulty);
            var layout = new MountainLayout(seed, mountainNumber, config, SeededRandom.Stream(mountainSeed, GroundStream).NextULong(),
                modifiers, trail, camps, stages, profile);

            foreach (var stage in stages)
            {
                double relief = (config.hillHeight + config.bumpHeight + config.rubbleHeight) / 2;
                stage.MinY = profile.HeightAt(stage.MaxZ) - relief - config.ravineDepth;
                stage.SizeY = profile.HeightAt(stage.MinZ) + relief + config.ledgeHeight + config.edgeWallHeight - stage.MinY;

                double km = stage.TrailLength / 1000;
                var placer = new Placer(config, trail, stage, camps[stage.Index].EndZ, camps[stage.Index + 1].StartZ);
                placer.AddShortcuts(SeededRandom.Stream(mountainSeed, ShortcutStream + stage.Index));
                placer.AddRavines(SeededRandom.Stream(mountainSeed, RavineStream + stage.Index),
                    MapNoise.Lerp(config.ravinesPerKmStart, config.ravinesPerKmCap, difficulty) * km);
                placer.AddTrailRamps(SeededRandom.Stream(mountainSeed, RampStream + stage.Index));
                placer.AddBoulders(SeededRandom.Stream(mountainSeed, BoulderStream + stage.Index),
                    MapNoise.Lerp(config.bouldersPerKmStart, config.bouldersPerKmCap, difficulty) * km, layout);
                // After everything they have to keep clear of.
                placer.AddHerds(SeededRandom.Stream(mountainSeed, HerdStream + stage.Index), config.herdsPerKm * km, layout);
                placer.AddRockslides(SeededRandom.Stream(mountainSeed, RockslideStream + stage.Index),
                    MapNoise.Lerp(config.rockslidesPerKmStart, config.rockslidesPerKmCap, difficulty) * km, layout);
            }
            return layout;
        }

        /// <summary>Like SeededRandom.Range, but in doubles, so a runtime's handling of float precision doesn't matter.</summary>
        static double Roll(SeededRandom rng, double min, double max) => min + (max - min) * rng.Value();

        // ---------- Trail and slope ----------

        static Trail BuildTrail(SeededRandom rng, MountainConfig config, Stage[] stages, out Camp[] camps)
        {
            double middle = config.width / 2, x = middle, z = 0, heading = 0;
            var points = new List<MapPoint> { new MapPoint(x, z) };
            var headings = new List<double>();

            void Walk(double h)
            {
                Trail.Direction(h, out double dx, out double dz);
                x += dx * Trail.Step;
                z += dz * Trail.Step;
                points.Add(new MapPoint(x, z));
                headings.Add(h);
            }
            // Eased turn. The angle changes at most 2 x 1.5 x |change| over its length, which
            // is what sets the length for the tightest allowed radius.
            int TurnSteps(double from, double to) => (int)(3 * Math.Abs(to - from) * config.minTurnRadius / Trail.Step) + 1;
            void Turn(double to)
            {
                double from = heading;
                int steps = TurnSteps(from, to);
                for (int i = 0; i < steps; i++) Walk(MapNoise.Lerp(from, to, MapNoise.SmoothStep((i + 0.5) / steps)));
                heading = to;
            }
            Camp AddCamp()
            {
                double startZ = z;
                for (int i = 0; i < (int)(config.campLength / Trail.Step); i++) Walk(0);
                return new Camp(x, startZ, z);
            }

            camps = new Camp[stages.Length + 1];
            camps[0] = AddCamp();
            for (int s = 0; s < stages.Length; s++)
            {
                int start = headings.Count;
                int seconds = rng.Range(config.minStageSeconds, config.maxStageSeconds + 1);
                int end = start + (int)(seconds * config.averageTrailSpeed / Trail.Step);
                int side = rng.Chance(0.5f) ? 1 : -1;
                if (side * (x - middle) > config.trailMaxOffset / 2) side = -side;
                while (true)
                {
                    double next = side * Roll(rng, config.minHeading, config.maxHeading);
                    int straight = (int)(Roll(rng, config.minLegLength, config.maxLegLength) / Trail.Step);
                    int spare = end - headings.Count - TurnSteps(heading, next) - TurnSteps(next, 0);
                    if (spare < 0) break;
                    Turn(next);
                    // From near a side wall, keep going until there's room for the next bend back towards it.
                    for (int i = 0; i < spare && (i < straight || side * (x - middle) < config.trailMaxOffset * -0.67)
                                    && side * (x - middle) < config.trailMaxOffset; i++) Walk(heading);

                    bool room = side * (x - middle) < 0;
                    if (!(rng.Value() < config.sameSideChance && room)) side = -side;
                }
                Turn(0); // camps are entered straight
                while (headings.Count < end) Walk(0);
                camps[s + 1] = AddCamp();
                stages[s] = new Stage
                {
                    Index = s,
                    StartStation = start * Trail.Step,
                    EndStation = end * Trail.Step,
                    DriveSeconds = (end - start) * Trail.Step / config.averageTrailSpeed,
                };
            }

            for (int s = 0; s < stages.Length; s++)
            {
                stages[s].SizeX = config.width;
                stages[s].MinZ = s == 0 ? 0 : stages[s - 1].MaxZ;
                stages[s].SizeZ = (s == stages.Length - 1 ? z : (camps[s + 1].StartZ + camps[s + 1].EndZ) / 2) - stages[s].MinZ;
            }
            // The furthest from the trail that any placement check needs to see.
            double searchRadius = config.TrailReach + Math.Max(config.maxRavineHalfWidth, config.jumpGapHalfWidth) + 4;
            return new Trail(points, headings, config.width, searchRadius);
        }

        static GradeProfile BuildProfile(SeededRandom rng, MountainConfig config, double difficulty, Camp[] camps)
        {
            const double stretch = 150; // steep and gentle parts alternate over roughly this distance
            double steepness = MapNoise.Lerp(config.steepnessStart, config.steepnessCap, difficulty);
            var z = new List<double>();
            var grade = new List<double>();
            for (int c = 0; c < camps.Length; c++)
            {
                z.Add(camps[c].StartZ); grade.Add(config.campGrade);
                z.Add(camps[c].EndZ); grade.Add(config.campGrade);
                if (c == camps.Length - 1) break;
                double gap = camps[c + 1].StartZ - camps[c].EndZ;
                int knots = Math.Max(1, (int)(gap / stretch));
                for (int i = 1; i <= knots; i++)
                {
                    z.Add(camps[c].EndZ + gap * i / (knots + 1));
                    grade.Add(steepness * Roll(rng, 1 - config.steepnessVariation, 1 + config.steepnessVariation));
                }
            }
            return new GradeProfile(z, grade);
        }

        /// <summary>What Build would give this mountain, without the work of building it.</summary>
        public static MountainModifiers ModifiersFor(ulong seed, int mountainNumber, MountainConfig config = null)
        {
            config = config ?? new MountainConfig();
            ulong mountainSeed = SeededRandom.Stream(seed, mountainNumber).NextULong();
            return RollModifiers(SeededRandom.Stream(mountainSeed, ModifierStream), config, config.Difficulty(mountainNumber));
        }

        static MountainModifiers RollModifiers(SeededRandom rng, MountainConfig config, double difficulty)
        {
            var left = new List<MountainModifiers>
            {
                MountainModifiers.Fog, MountainModifiers.Ice, MountainModifiers.Night, MountainModifiers.Rockslides, MountainModifiers.LoggingTruck,
            };
            double extraChance = MapNoise.Lerp(config.extraModifierChanceStart, config.extraModifierChanceCap, difficulty);
            var chosen = MountainModifiers.None;
            for (int i = 0; i < Math.Min(config.maxModifiers, 5); i++)
            {
                if (i > 0 && rng.Value() >= extraChance) break;
                int pick = rng.Range(0, left.Count);
                chosen |= left[pick];
                left.RemoveAt(pick);
            }
            return chosen;
        }

        // ---------- Features ----------

        /// <summary>Places one stage's features, checking each against what is already there.</summary>
        sealed class Placer
        {
            readonly MountainConfig config;
            readonly Trail trail;
            readonly Stage stage;
            readonly double minZ, maxZ;               // clear of the camps
            readonly double minStation, maxStation;

            public Placer(MountainConfig config, Trail trail, Stage stage, double campAboveEndZ, double campBelowStartZ)
            {
                this.config = config;
                this.trail = trail;
                this.stage = stage;
                minZ = campAboveEndZ + config.campClearance;
                maxZ = campBelowStartZ - config.campClearance;
                // z never grows faster than distance along the trail, so check z too where it matters.
                minStation = stage.StartStation + config.campClearance;
                maxStation = stage.EndStation - config.campClearance;
            }

            public void AddShortcuts(SeededRandom rng)
            {
                int wanted = rng.Range(config.minShortcutsPerStage, config.maxShortcutsPerStage + 1);
                for (int tries = 0; tries < 600 && stage.Shortcuts.Count < wanted; tries++)
                {
                    double skipped = Roll(rng, config.minSkippedTrail, config.maxSkippedTrail);
                    double leave = Roll(rng, minStation, maxStation - skipped);
                    var type = (ShortcutType)rng.Range(0, 3);
                    int bendSide = rng.Chance(0.5f) ? 1 : -1;
                    double visibility = Roll(rng, config.minVisibility, config.maxVisibility);
                    var shortcut = TryShortcut(type, leave, leave + skipped, bendSide);
                    if (shortcut == null) continue;
                    shortcut.Visibility = visibility;
                    stage.Shortcuts.Add(shortcut);
                    if (shortcut.Gap.HasValue) stage.Ravines.Add(shortcut.Gap.Value);
                }
                stage.Shortcuts.Sort((a, b) => a.LeaveStation.CompareTo(b.LeaveStation));
            }

            Shortcut TryShortcut(ShortcutType type, double leave, double rejoin, int bendSide)
            {
                // Stretches that don't overlap can't cross either, because z only increases.
                foreach (var other in stage.Shortcuts)
                    if (leave < other.RejoinStation + 40 && rejoin > other.LeaveStation - 40) return null;

                MapPoint a = trail.PointAt(leave), b = trail.PointAt(rejoin);
                if (a.Z < minZ || b.Z > maxZ) return null;
                double chord = a.DistanceTo(b);
                if (chord > config.maxShortcutRatio * (rejoin - leave)) return null;
                double dirX = (b.X - a.X) / chord, dirZ = (b.Z - a.Z) / chord;

                // Straight, or for a tricky line an S through the trees.
                double bend = type == ShortcutType.TrickyLine ? config.trickyBend * bendSide : 0;
                var path = new MapPoint[(int)(chord / 5) + 2];
                double length = 0;
                for (int i = 0; i < path.Length; i++)
                {
                    double t = i / (path.Length - 1.0);
                    double swing = bend * 10.4 * t * (1 - t) * (1 - 2 * t); // 10.4 scales the peak to 1
                    path[i] = new MapPoint(a.X + (b.X - a.X) * t - dirZ * swing, a.Z + (b.Z - a.Z) * t + dirX * swing);
                    if (i > 0) length += path[i - 1].DistanceTo(path[i]);
                }
                if (length > config.maxShortcutRatio * (rejoin - leave)) return null;

                // It has to leave the trail promptly and touch it nowhere else.
                const double junction = 50;
                foreach (var p in path)
                {
                    if (!trail.Nearest(p, out double d, out double station, out _) || d > config.TrailReach) continue;
                    bool leaving = p.DistanceTo(a) < junction && Math.Abs(station - leave) < 1.5 * junction;
                    bool rejoining = p.DistanceTo(b) < junction && Math.Abs(station - rejoin) < 1.5 * junction;
                    if (!leaving && !rejoining) return null;
                }

                var shortcut = new Shortcut
                {
                    Type = type, Path = path, Length = length, LeaveStation = leave, RejoinStation = rejoin,
                    HalfWidth = type == ShortcutType.Jump ? config.jumpHalfWidth
                              : type == ShortcutType.TrickyLine ? config.trickyHalfWidth : config.carKillerHalfWidth,
                };
                if (type == ShortcutType.Jump)
                {
                    double midX = (a.X + b.X) / 2, midZ = (a.Z + b.Z) / 2, half = config.jumpGapHalfLength;
                    var gap = new Ravine(new MapPoint(midX - dirZ * half, midZ + dirX * half), new MapPoint(midX + dirZ * half, midZ - dirX * half), config.jumpGapHalfWidth);
                    if (!RavineClear(gap)) return null;
                    double back = config.jumpGapHalfWidth + config.rampLength / 2 + 1;
                    shortcut.Gap = gap;
                    shortcut.Ramp = new Ramp(new MapPoint(midX - dirX * back, midZ - dirZ * back), dirX, dirZ);
                }
                return shortcut;
            }

            public void AddRavines(SeededRandom rng, double expected)
            {
                int wanted = stage.Ravines.Count + (int)(expected + rng.Value());
                for (int tries = 0; tries < 60 * wanted && stage.Ravines.Count < wanted; tries++)
                {
                    MapPoint centre = Beside(Roll(rng, minStation, maxStation), Roll(rng, 30, 130) * (rng.Chance(0.5f) ? 1 : -1));
                    Trail.Direction(Roll(rng, -0.4, 0.4), out double dx, out double dz);
                    double half = Roll(rng, config.minRavineHalfLength, config.maxRavineHalfLength);
                    var ravine = new Ravine(new MapPoint(centre.X - dx * half, centre.Z - dz * half), new MapPoint(centre.X + dx * half, centre.Z + dz * half),
                        Roll(rng, config.minRavineHalfWidth, config.maxRavineHalfWidth));
                    if (RavineClear(ravine)) stage.Ravines.Add(ravine);
                }
            }

            bool RavineClear(Ravine r)
            {
                if (Math.Min(r.A.Z, r.B.Z) - r.HalfWidth < minZ || Math.Max(r.A.Z, r.B.Z) + r.HalfWidth > maxZ) return false;
                double edge = config.edgeWallWidth + r.HalfWidth;
                if (Math.Min(r.A.X, r.B.X) < edge || Math.Max(r.A.X, r.B.X) > config.width - edge) return false;
                int steps = (int)(r.A.DistanceTo(r.B) / 4) + 1;
                for (int i = 0; i <= steps; i++)
                {
                    double t = i / (double)steps;
                    var p = new MapPoint(MapNoise.Lerp(r.A.X, r.B.X, t), MapNoise.Lerp(r.A.Z, r.B.Z, t));
                    if (trail.Nearest(p, out double d, out _, out _) && d < config.TrailReach + r.HalfWidth + 2) return false;
                    if (OnShortcut(p, r.HalfWidth + 6)) return false;
                    foreach (var other in stage.Ravines)
                        if (p.DistanceTo(other.A, other.B, out _) < r.HalfWidth + other.HalfWidth + 6) return false;
                }
                return true;
            }

            public void AddTrailRamps(SeededRandom rng)
            {
                const double runUp = 20, landing = 40;
                int wanted = rng.Range(config.minTrailRamps, config.maxTrailRamps + 1);
                var used = new List<double>();
                for (int tries = 0; tries < 400 && used.Count < wanted; tries++)
                {
                    double station = Roll(rng, minStation + runUp, maxStation - landing);
                    int side = rng.Chance(0.5f) ? 1 : -1;
                    if (!StraightBetween(station - runUp, station + landing)) continue;
                    bool taken = false;
                    foreach (double u in used) taken |= Math.Abs(u - station) < 200;
                    foreach (var s in stage.Shortcuts)
                        taken |= Math.Abs(s.LeaveStation - station) < 40 || Math.Abs(s.RejoinStation - station) < 40;
                    MapPoint p = Beside(station, side * config.rampSideOffset);
                    if (taken || p.Z < minZ || p.Z > maxZ) continue;
                    used.Add(station);
                    trail.DirectionAt(station, out double dx, out double dz);
                    stage.TrailRamps.Add(new Ramp(p, dx, dz));
                }
            }

            bool StraightBetween(double from, double to)
            {
                double heading = trail.Headings[(int)(from / Trail.Step)];
                for (int i = (int)(from / Trail.Step); i <= (int)(to / Trail.Step); i++)
                    if (Math.Abs(trail.Headings[i] - heading) > 0.03) return false;
                return true;
            }

            public void AddBoulders(SeededRandom rng, double expected, MountainLayout layout)
            {
                int wanted = (int)(expected + rng.Value());
                for (int tries = 0; tries < 20 * wanted && stage.Boulders.Count < wanted; tries++)
                {
                    double radius = Roll(rng, config.minBoulderRadius, config.maxBoulderRadius);
                    MapPoint p = Beside(Roll(rng, minStation, maxStation), Roll(rng, config.trailHalfWidth, 60) * (rng.Chance(0.5f) ? 1 : -1));
                    bool anySurface = rng.Chance(0.3f);
                    if (p.Z < minZ || p.Z > maxZ || OnShortcut(p, radius + 1)) continue;
                    if (trail.Nearest(p, out double d, out _, out _) && d < config.trailHalfWidth + config.boulderTrailGap + radius) continue;
                    // Mostly on scree, so that scree reads as the rocky ground.
                    Surface surface = layout.SurfaceAt(p.X, p.Z);
                    if (surface == Surface.Scree || anySurface && surface != Surface.Cliff) stage.Boulders.Add(new Boulder(p, radius));
                }
            }

            public void AddHerds(SeededRandom rng, double expected, MountainLayout layout)
            {
                int wanted = (int)(expected + rng.Value());
                for (int tries = 0; tries < 60 * wanted && stage.Herds.Count < wanted; tries++)
                {
                    MapPoint home = Beside(Roll(rng, minStation, maxStation), Roll(rng, config.minHerdOffset, config.maxHerdOffset) * (rng.Chance(0.5f) ? 1 : -1));
                    var kind = (AnimalKind)rng.Range(0, 3);
                    int count = rng.Range(config.minHerd, config.maxHerd + 1);
                    if (!Pasture(home, layout)) continue;
                    var animals = new List<MapPoint>();
                    for (int i = 0; i < 12 * count && animals.Count < count; i++)
                    {
                        var p = new MapPoint(home.X + Roll(rng, -config.herdSpread, config.herdSpread), home.Z + Roll(rng, -config.herdSpread, config.herdSpread));
                        if (!Pasture(p, layout)) continue;
                        bool crowded = false;
                        foreach (var other in animals) crowded |= other.DistanceTo(p) < 3;
                        if (!crowded) animals.Add(p);
                    }
                    if (animals.Count >= config.minHerd) stage.Herds.Add(new Herd { Kind = kind, Home = home, Animals = animals.ToArray() });
                }
            }

            /// <summary>Open grass with nothing on it.</summary>
            bool Pasture(MapPoint p, MountainLayout layout)
            {
                if (p.Z < minZ || p.Z > maxZ || layout.SurfaceAt(p.X, p.Z) != Surface.Grass || OnShortcut(p, 3)) return false;
                if (trail.Nearest(p, out double d, out _, out _) && d < config.trailHalfWidth + 4) return false;
                foreach (var r in stage.Ravines) if (p.DistanceTo(r.A, r.B, out _) < r.HalfWidth + 8) return false;
                foreach (var b in stage.Boulders) if (p.DistanceTo(b.Position) < b.Radius + 2) return false;
                return true;
            }

            public void AddRockslides(SeededRandom rng, double expected, MountainLayout layout)
            {
                int wanted = (int)(expected + rng.Value());
                for (int tries = 0; tries < 80 * wanted && stage.Rockslides.Count < wanted; tries++)
                {
                    double station = Roll(rng, minStation + 80, maxStation - 20); // room to see it coming
                    double run = Roll(rng, config.minSlideRun, config.maxSlideRun);
                    var radii = new double[rng.Range(config.minSlideRocks, config.maxSlideRocks + 1)];
                    for (int i = 0; i < radii.Length; i++) radii[i] = Roll(rng, config.minSlideRock, config.maxSlideRock);
                    bool taken = false;
                    foreach (var other in stage.Rockslides) taken |= Math.Abs(other.Station - station) < config.slideSpacing;
                    MapPoint onTrail = trail.PointAt(station);
                    foreach (var ramp in stage.TrailRamps) taken |= ramp.Position.DistanceTo(onTrail) < 40;
                    if (taken || !RocksCanRoll(station, onTrail, run, layout)) continue;
                    stage.Rockslides.Add(new Rockslide { Station = station, Source = new MapPoint(onTrail.X, onTrail.Z - run), Radii = radii });
                }
                stage.Rockslides.Sort((a, b) => a.Station.CompareTo(b.Station));
            }

            /// <summary>Open ground, downhill all the way, that touches no other part of the trail.</summary>
            bool RocksCanRoll(double station, MapPoint onTrail, double run, MountainLayout layout)
            {
                double lowest = double.MaxValue;
                const double step = 3;
                for (double up = run; up > 0; up -= step)
                {
                    foreach (double side in new[] { -config.slideHalfWidth, 0, config.slideHalfWidth })
                    {
                        var p = new MapPoint(onTrail.X + side, onTrail.Z - up);
                        if (p.Z < minZ) return false;
                        Surface surface = layout.SurfaceAt(p.X, p.Z);
                        if (surface == Surface.Trees || surface == Surface.Cliff) return false;
                        if (trail.Nearest(p, out double d, out double at, out _) && d < config.trailHalfWidth + 3 && (up > run * 0.6 || Math.Abs(at - station) > 40)) return false;
                        foreach (var b in stage.Boulders) if (p.DistanceTo(b.Position) < b.Radius + step) return false;
                    }
                    double height = layout.HeightAt(onTrail.X, onTrail.Z - up);
                    if (height > lowest + 0.3) return false; // a dip that would catch them
                    lowest = Math.Min(lowest, height);
                }
                return layout.HeightAt(onTrail.X, onTrail.Z - run) - layout.HeightAt(onTrail.X, onTrail.Z) >= config.minSlideDrop;
            }

            /// <summary>The point this far to one side of the trail (negative for the other side).</summary>
            MapPoint Beside(double station, double offset)
            {
                MapPoint p = trail.PointAt(station);
                trail.DirectionAt(station, out double dx, out double dz);
                return new MapPoint(p.X + dz * offset, p.Z - dx * offset);
            }

            bool OnShortcut(MapPoint p, double margin)
            {
                foreach (var s in stage.Shortcuts)
                {
                    double reach = s.HalfWidth + margin + config.trickyBend;
                    if (p.Z < s.Path[0].Z - reach || p.Z > s.Path[s.Path.Length - 1].Z + reach) continue; // quick no
                    if (s.DistanceTo(p, out _) < s.HalfWidth + margin) return true;
                }
                return false;
            }
        }
    }
}

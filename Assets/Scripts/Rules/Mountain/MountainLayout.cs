using System;
using System.Collections.Generic;

namespace Downhill.Rules.Mountain
{
    /// <summary>
    /// One generated mountain: three stages between four camps (start, two checkpoints, base), and
    /// the ground itself as functions of (x, z). Build it with <see cref="MountainGenerator.Build"/>.
    ///
    /// Same seed, mountain number and config: same layout. The code only uses integer hashes and
    /// double + - * / Sqrt and Floor, never Sin or Pow, so results are bit-identical wherever those
    /// follow IEEE 754 as written (.NET, Mono and IL2CPP on 64-bit PCs). A compiler that fuses
    /// multiply and add (IL2CPP on ARM may) can change the last bits, which could in rare cases flip a
    /// placement; compare <see cref="Checksum"/> between host and client to catch it.
    /// </summary>
    public sealed class MountainLayout
    {
        public readonly ulong Seed;
        public readonly int MountainNumber;
        public readonly double Difficulty;     // 0..1
        public readonly MountainModifiers Modifiers;
        public readonly Trail Trail;
        public readonly Camp[] Camps;          // start, checkpoint 1, checkpoint 2, base
        public readonly Stage[] Stages;

        readonly MountainConfig config;
        readonly GradeProfile profile;
        readonly ulong hillSeed, bumpSeed, rubbleSeed, patchSeed, treeSeed;
        readonly double treeShare, screeShare;

        internal MountainLayout(ulong seed, int mountainNumber, MountainConfig config, ulong groundSeed,
            MountainModifiers modifiers, Trail trail, Camp[] camps, Stage[] stages, GradeProfile profile)
        {
            Seed = seed;
            MountainNumber = mountainNumber;
            Difficulty = config.Difficulty(mountainNumber);
            Modifiers = modifiers;
            Trail = trail;
            Camps = camps;
            Stages = stages;
            this.config = config;
            this.profile = profile;
            treeShare = MapNoise.Lerp(config.treeShareStart, config.treeShareCap, Difficulty);
            screeShare = MapNoise.Lerp(config.screeShareStart, config.screeShareCap, Difficulty);
            var rng = new SeededRandom(groundSeed);
            hillSeed = rng.NextULong();
            bumpSeed = rng.NextULong();
            rubbleSeed = rng.NextULong();
            patchSeed = rng.NextULong();
            treeSeed = rng.NextULong();
        }

        /// <summary>The numbers it was built with. Props need their sizes.</summary>
        internal MountainConfig Config => config;

        /// <summary>Size of the whole mountain: across, top to bottom, and downhill.</summary>
        public double TotalWidth => config.width;
        public double TotalLength => Stages[Stages.Length - 1].MaxZ;
        public double TotalDrop => profile.HeightAt(0) - profile.HeightAt(TotalLength);

        public Stage StageAt(double z)
        {
            foreach (var s in Stages) if (z < s.MaxZ) return s;
            return Stages[Stages.Length - 1];
        }

        /// <summary>Ground height in metres. The base is near 0 and the top is highest.</summary>
        public double HeightAt(double x, double z)
        {
            var p = new MapPoint(x, z);
            double onTrail = 0, trailHeight = 0;
            if (Trail.Nearest(p, out double distance, out _, out double trailZ))
            {
                onTrail = 1 - MapNoise.SmoothStep((distance - config.trailHalfWidth) / config.trailBlend);
                trailHeight = profile.HeightAt(trailZ);
                if (onTrail >= 1) return trailHeight;
            }

            double roughness = 1, lift = 0, cut = 0;
            var stage = StageAt(z);
            foreach (var s in stage.Shortcuts)
            {
                if (OutsideZ(z, s.Path[0].Z, s.Path[s.Path.Length - 1].Z, 25)) continue;
                double d = s.DistanceTo(p, out double along);
                double onLine = 1 - MapNoise.SmoothStep((d - s.HalfWidth) / 6);
                roughness = Math.Min(roughness, 1 - 0.7 * onLine);
                if (s.Type == ShortcutType.CarKiller) lift = Math.Max(lift, onLine * Ledge(along, s.Length));
            }
            foreach (var r in stage.Ravines)
            {
                if (OutsideZ(z, r.A.Z, r.B.Z, r.HalfWidth)) continue;
                double d = p.DistanceTo(r.A, r.B, out _);
                cut = Math.Max(cut, MapNoise.SmoothStep(1.4 * (1 - d / r.HalfWidth))); // 1.4 leaves a flat floor
            }
            roughness *= OffCamp(x, z);

            double noise = MapNoise.Smooth(hillSeed, x, z, config.hillSize) * config.hillHeight
                         + MapNoise.Smooth(bumpSeed, x, z, config.bumpSize) * config.bumpHeight
                         + MapNoise.Smooth(rubbleSeed, x, z, config.rubbleSize) * config.rubbleHeight;
            double ground = profile.HeightAt(z) + noise * roughness + lift - cut * config.ravineDepth
                          + MapNoise.SmoothStep(EdgeWall(x)) * config.edgeWallHeight;
            return MapNoise.Lerp(ground, trailHeight, onTrail);
        }

        /// <summary>What the ground is made of. Off-road ground comes in patches of one surface each.</summary>
        public Surface SurfaceAt(double x, double z)
        {
            var p = new MapPoint(x, z);
            Trail.Nearest(p, out double distance, out _, out _);
            if (distance <= config.trailHalfWidth || OffCamp(x, z) <= 0) return Surface.Trail;

            var stage = StageAt(z);
            foreach (var r in stage.Ravines)
                if (!OutsideZ(z, r.A.Z, r.B.Z, r.HalfWidth + config.cliffRim) && p.DistanceTo(r.A, r.B, out _) < r.HalfWidth + config.cliffRim) return Surface.Cliff;
            foreach (var s in stage.Shortcuts)
            {
                if (OutsideZ(z, s.Path[0].Z, s.Path[s.Path.Length - 1].Z, 25)) continue;
                double d = s.DistanceTo(p, out _);
                if (d <= s.HalfWidth) return s.Type == ShortcutType.CarKiller ? Surface.Scree : Surface.Grass;
                if (s.Type == ShortcutType.TrickyLine && d <= s.HalfWidth + 12) return Surface.Trees; // what makes it tricky
            }
            if (EdgeWall(x) > 0.15) return Surface.Cliff;
            return PatchAt(x, z);
        }

        /// <summary>
        /// Heights for Unity's TerrainData.SetHeights: [z, x], 0..1 over the stage's MinY and SizeY.
        /// The stage's last row uses the same positions as the next stage's first row.
        /// </summary>
        public float[,] SampleHeights(Stage stage, int resolution)
        {
            var heights = new float[resolution, resolution];
            for (int zi = 0; zi < resolution; zi++)
            for (int xi = 0; xi < resolution; xi++)
                heights[zi, xi] = (float)((HeightAt(SampleX(stage, xi, resolution), SampleZ(stage, zi, resolution)) - stage.MinY) / stage.SizeY);
            return heights;
        }

        /// <summary>Surfaces for the stage's alphamap: [z, x].</summary>
        public Surface[,] SampleSurfaces(Stage stage, int resolution)
        {
            var surfaces = new Surface[resolution, resolution];
            for (int zi = 0; zi < resolution; zi++)
            for (int xi = 0; xi < resolution; xi++)
                surfaces[zi, xi] = SurfaceAt(SampleX(stage, xi, resolution), SampleZ(stage, zi, resolution));
            return surfaces;
        }

        /// <summary>
        /// Trunk positions for the stage's tree patches. Worked out on demand because there are
        /// thousands and only the stage being built needs them.
        /// </summary>
        public List<MapPoint> PlaceTrees(Stage stage)
        {
            var trees = new List<MapPoint>();
            double spacing = config.treeSpacing;
            for (int zi = (int)(stage.MinZ / spacing); zi * spacing < stage.MaxZ; zi++)
            for (int xi = 0; xi * spacing < stage.SizeX; xi++)
            {
                var p = new MapPoint((xi + MapNoise.Hash(treeSeed, xi, zi)) * spacing, (zi + MapNoise.Hash(treeSeed + 1, xi, zi)) * spacing);
                if (p.X > stage.SizeX || p.Z < stage.MinZ || p.Z >= stage.MaxZ) continue;
                if (SurfaceAt(p.X, p.Z) != Surface.Trees) continue;
                if (OffCamp(p.X, p.Z) < 1) continue;
                if (Trail.Nearest(p, out double d, out _, out _) && d < config.trailHalfWidth + 3) continue;
                bool onLine = false;
                foreach (var s in stage.Shortcuts) onLine |= s.DistanceTo(p, out _) < s.HalfWidth + 1;
                if (!onLine) trees.Add(p);
            }
            return trees;
        }

        /// <summary>
        /// A fingerprint of the layout for checking that host and client agree. Positions are
        /// rounded to a centimetre first, so harmless last-bit differences don't show up.
        /// </summary>
        public ulong Checksum()
        {
            ulong h = 14695981039346656037UL; // FNV-1a
            void Add(double v) { h = (h ^ (ulong)(long)Math.Floor(v * 100 + 0.5)) * 1099511628211UL; }
            void AddPoint(MapPoint p) { Add(p.X); Add(p.Z); Add(HeightAt(p.X, p.Z)); }

            Add((int)Modifiers);
            foreach (var p in Trail.Points) AddPoint(p);
            foreach (var s in Stages)
            {
                Add(s.Shortcuts.Count);
                foreach (var c in s.Shortcuts) { Add((int)c.Type); Add(c.Visibility); foreach (var p in c.Path) AddPoint(p); }
                Add(s.Ravines.Count);
                foreach (var r in s.Ravines) { AddPoint(r.A); AddPoint(r.B); Add(r.HalfWidth); }
                Add(s.Boulders.Count);
                foreach (var b in s.Boulders) { AddPoint(b.Position); Add(b.Radius); }
                Add(s.TrailRamps.Count);
                foreach (var r in s.TrailRamps) AddPoint(r.Position);
                Add(s.Herds.Count);
                foreach (var a in s.Herds) { Add((int)a.Kind); AddPoint(a.Home); Add(a.Animals.Length); foreach (var p in a.Animals) AddPoint(p); }
                Add(s.Rockslides.Count);
                foreach (var r in s.Rockslides) { Add(r.Station); AddPoint(r.Source); Add(r.Radii.Length); foreach (double radius in r.Radii) Add(radius); }
            }
            return h;
        }

        internal static double SampleX(Stage s, int i, int resolution) => i / (resolution - 1.0) * s.SizeX;

        // The last row must land exactly on the next stage's MinZ.
        internal static double SampleZ(Stage s, int i, int resolution) => i == resolution - 1 ? s.MaxZ : s.MinZ + i / (resolution - 1.0) * s.SizeZ;

        static bool OutsideZ(double z, double a, double b, double margin) => z < Math.Min(a, b) - margin || z > Math.Max(a, b) + margin;

        /// <summary>0 at the foot of the wall, 1 at the map edge. Negative inside the playable area.</summary>
        double EdgeWall(double x) => 1 - Math.Min(x, config.width - x) / config.edgeWallWidth;

        /// <summary>0 on a camp's flat ground, 1 clear of it.</summary>
        double OffCamp(double x, double z)
        {
            const double blend = 15;
            double off = 1;
            foreach (var c in Camps)
            {
                double outside = Math.Max(Math.Abs(x - c.X) - config.campHalfWidth, Math.Max(c.StartZ - z, z - c.EndZ));
                off = Math.Min(off, MapNoise.SmoothStep(outside / blend));
            }
            return off;
        }

        /// <summary>The ground climbs gently above its natural height, then drops: a row of small cliffs.</summary>
        double Ledge(double along, double length)
        {
            double spacing = length / Math.Max(1, Math.Floor(length / config.ledgeSpacing)); // whole ledges only
            double t = along / spacing;
            t -= Math.Floor(t);
            const double drop = 0.12; // share of the spacing taken by the drop itself
            return config.ledgeHeight * (t < 1 - drop ? t / (1 - drop) : (1 - t) / drop);
        }

        /// <summary>Jittered cells, each one surface, with the borders bent so they look natural.</summary>
        Surface PatchAt(double x, double z)
        {
            double size = config.patchSize;
            double wx = (x + MapNoise.Smooth(patchSeed + 1, x, z, size * 0.4) * size * 0.4) / size;
            double wz = (z + MapNoise.Smooth(patchSeed + 2, x, z, size * 0.4) * size * 0.4) / size;
            int cx = (int)Math.Floor(wx), cz = (int)Math.Floor(wz);
            double best = double.MaxValue;
            int bestX = 0, bestZ = 0;
            for (int iz = cz - 1; iz <= cz + 1; iz++)
            for (int ix = cx - 1; ix <= cx + 1; ix++)
            {
                double dx = ix + MapNoise.Hash(patchSeed + 3, ix, iz) - wx, dz = iz + MapNoise.Hash(patchSeed + 4, ix, iz) - wz;
                double d = dx * dx + dz * dz;
                if (d < best) { best = d; bestX = ix; bestZ = iz; }
            }
            double roll = MapNoise.Hash(patchSeed, bestX, bestZ);
            return roll < treeShare ? Surface.Trees : roll < treeShare + screeShare ? Surface.Scree : Surface.Grass;
        }
    }

    /// <summary>The mountain's general lie: height as a function of z alone, from grades that change linearly between knots.</summary>
    internal sealed class GradeProfile
    {
        readonly double[] z, grade, height;

        /// <summary>Knots from top to bottom. The last one is at height 0.</summary>
        public GradeProfile(List<double> z, List<double> grade)
        {
            this.z = z.ToArray();
            this.grade = grade.ToArray();
            height = new double[z.Count];
            for (int i = z.Count - 2; i >= 0; i--)
                height[i] = height[i + 1] + (grade[i] + grade[i + 1]) / 2 * (z[i + 1] - z[i]);
        }

        public double HeightAt(double at)
        {
            at = Math.Max(z[0], Math.Min(z[z.Length - 1], at));
            int i = Array.BinarySearch(z, at);
            if (i < 0) i = ~i - 1;
            if (i >= z.Length - 1) return height[z.Length - 1];
            double d = at - z[i], change = (grade[i + 1] - grade[i]) / (z[i + 1] - z[i]);
            return height[i] - d * (grade[i] + change * d / 2);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Rules.Mountain;
using Downhill.World;

namespace Downhill.Replay
{
    /// <summary>
    /// The piece of mountain a crash happened on, worked out again from the seed, as the mountain itself may be gone.
    /// Plain C#, so it runs off the main thread. Heights come straight from the layout, and are within a few centimetres
    /// of the terrain that was driven on.
    /// </summary>
    public sealed class ReplayGround
    {
        /// <summary>Corners along a side of the mesh, and pixels along a side of its picture.</summary>
        public const int Corners = 201, Pixels = 512;

        public readonly MountainLayout Layout;
        /// <summary>The corner with the lowest x and z, in the mountain's own space, and how long a side is.</summary>
        public readonly double X, Z, Size;
        /// <summary>[z, x], in the mountain's own space.</summary>
        public readonly float[,] Heights = new float[Corners, Corners];
        /// <summary>Red, green and blue for each pixel, rows from low z.</summary>
        public readonly byte[] Colors = new byte[Pixels * Pixels * 3];
        /// <summary>What stands on it.</summary>
        public readonly List<Prop> Props = new List<Prop>();

        /// <param name="known">This mountain, if it is still about. Otherwise it is planned again.</param>
        public ReplayGround(CrashClip clip, MountainLayout known = null)
        {
            Layout = known != null && known.Seed == clip.seed && known.MountainNumber == clip.mountain ? known : MountainGenerator.Build(clip.seed, clip.mountain);
            var (x, z, size) = ReplayView.Ground(clip);
            Size = size;
            X = Math.Max(0, Math.Min(Layout.TotalWidth - size, clip.origin.X + x - size / 2f));
            Z = Math.Max(0, Math.Min(Layout.TotalLength - size, clip.origin.Z + z - size / 2f));

            for (int i = 0; i < Corners; i++)
            for (int j = 0; j < Corners; j++)
                Heights[i, j] = (float)Layout.HeightAt(X + Size * j / (Corners - 1), Z + Size * i / (Corners - 1));
            Paint();
            Stand();
        }

        /// <summary>Between the corners. Anywhere outside is as high as the nearest edge.</summary>
        public float HeightAt(double x, double z)
        {
            double u = Math.Max(0, Math.Min(Corners - 1, (x - X) / Size * (Corners - 1))), v = Math.Max(0, Math.Min(Corners - 1, (z - Z) / Size * (Corners - 1)));
            int j = Math.Min(Corners - 2, (int)u), i = Math.Min(Corners - 2, (int)v);
            u -= j;
            v -= i;
            return (float)((Heights[i, j] * (1 - u) + Heights[i, j + 1] * u) * (1 - v) + (Heights[i + 1, j] * (1 - u) + Heights[i + 1, j + 1] * u) * v);
        }

        void Paint()
        {
            bool icy = (Layout.Modifiers & MountainModifiers.Ice) != 0;
            for (int i = 0; i < Pixels; i++)
            for (int j = 0; j < Pixels; j++)
            {
                double x = X + Size * (j + 0.5) / Pixels, z = Z + Size * (i + 0.5) / Pixels;
                var surface = Layout.SurfaceAt(x, z);
                double tile = GroundPaint.TileSize(surface);
                GroundPaint.Pixel(surface, (int)(x % tile / tile * GroundPaint.Size), (int)(z % tile / tile * GroundPaint.Size), out float r, out float g, out float b);
                if (icy) (r, g, b) = (r * 0.4f + 0.86f * 0.6f, g * 0.4f + 0.93f * 0.6f, b * 0.4f + 0.6f); // as MountainBuilder frosts it
                int at = (i * Pixels + j) * 3;
                Colors[at] = Byte(r);
                Colors[at + 1] = Byte(g);
                Colors[at + 2] = Byte(b);
            }
        }

        static byte Byte(float f) => (byte)(Math.Max(0f, Math.Min(1f, f)) * 255f);

        void Stand()
        {
            bool rockslides = (Layout.Modifiers & MountainModifiers.Rockslides) != 0;
            foreach (var stage in Layout.Stages.Where(s => s.MaxZ > Z && s.MinZ < Z + Size))
            {
                // A coarse one is quick, and only decides how high and how tilted each thing is.
                var coarse = new StageGround(Layout, stage, 513, 2);
                foreach (var prop in StageProps.For(Layout, coarse, rockslides))
                {
                    if (prop.X < X || prop.X > X + Size || prop.Z < Z || prop.Z > Z + Size) continue;
                    var placed = prop;
                    placed.Y += HeightAt(prop.X, prop.Z) - coarse.HeightAt(prop.X, prop.Z);
                    Props.Add(placed);
                }
            }
        }
    }
}

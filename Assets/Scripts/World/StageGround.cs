using System;
using System.Linq;
using System.Threading.Tasks;
using Downhill.Rules.Mountain;

namespace Downhill.World
{
    /// <summary>
    /// One stage's ground, sampled and ready for Unity's TerrainData. Plain C#, so it can be worked out
    /// off the main thread. The samples come in bands of rows, so they can be handed to Unity a few at a time.
    ///
    /// Unity stores a height as a whole number of steps, 0 to 32766, over the terrain's vertical size. All
    /// stages of a mountain share one step size and start on a multiple of it, so both sides of a seam
    /// round to exactly the same height. With a range per stage they could differ by a centimetre or two.
    /// </summary>
    public sealed class StageGround
    {
        // 2049 keeps the car-killer ledges about as steep as designed. 1025 flattens them, and 4097
        // costs four times as much for little gain. WorldTests checks the ledges.
        public const int DefaultHeightResolution = 2049, DefaultSurfaceResolution = 1024;
        public const int BandRows = 128;
        const int MaxStep = 32766;

        public readonly Stage Stage;
        public readonly int HeightResolution, SurfaceResolution;
        /// <summary>World height of a 0 sample, and the height a 1 sample adds to it.</summary>
        public readonly double BaseY, SizeY;
        /// <summary>For TerrainData.SetHeights: bands of [z, x], 0..1. Band i starts at row i * BandRows.</summary>
        public readonly float[][,] Heights;
        /// <summary>For TerrainData.SetAlphamaps: bands of [z, x, layer], with one layer per Surface, in order.</summary>
        public readonly float[][,,] Surfaces;

        readonly double step;

        public StageGround(MountainLayout layout, Stage stage, int heightResolution = DefaultHeightResolution, int surfaceResolution = DefaultSurfaceResolution)
        {
            Stage = stage;
            HeightResolution = heightResolution;
            SurfaceResolution = surfaceResolution;
            step = layout.Stages.Max(s => s.SizeY) / (MaxStep - 1); // one to spare, for rounding the base down
            double baseStep = Math.Floor(stage.MinY / step);
            BaseY = baseStep * step;
            SizeY = MaxStep * step;

            Heights = new float[Bands(heightResolution)][,];
            EachBand(heightResolution, (band, row, rows) =>
            {
                var heights = new float[rows, heightResolution];
                for (int i = 0; i < rows; i++)
                {
                    double z = MountainLayout.SampleZ(stage, row + i, heightResolution);
                    for (int xi = 0; xi < heightResolution; xi++)
                    {
                        double steps = Math.Round(layout.HeightAt(MountainLayout.SampleX(stage, xi, heightResolution), z) / step) - baseStep;
                        // A quarter step up, so that it lands on this step whether Unity rounds or cuts off.
                        heights[i, xi] = (float)Math.Min(1, (Math.Max(0, steps) + 0.25) / MaxStep);
                    }
                }
                Heights[band] = heights;
            });

            int layers = Enum.GetValues(typeof(Surface)).Length;
            Surfaces = new float[Bands(surfaceResolution)][,,];
            EachBand(surfaceResolution, (band, row, rows) =>
            {
                // All or nothing: Unity blends between neighbouring samples when it draws them.
                var surfaces = new float[rows, surfaceResolution, layers];
                for (int i = 0; i < rows; i++)
                {
                    double z = MountainLayout.SampleZ(stage, row + i, surfaceResolution);
                    for (int xi = 0; xi < surfaceResolution; xi++)
                        surfaces[i, xi, (int)layout.SurfaceAt(MountainLayout.SampleX(stage, xi, surfaceResolution), z)] = 1f;
                }
                Surfaces[band] = surfaces;
            });
        }

        /// <summary>World height of the ground as built, between samples too, so that props sit on what is really there.</summary>
        public double HeightAt(double x, double z)
        {
            int last = HeightResolution - 1;
            double gx = Math.Max(0, Math.Min(last, x / Stage.SizeX * last)), gz = Math.Max(0, Math.Min(last, (z - Stage.MinZ) / Stage.SizeZ * last));
            int ix = Math.Min(last - 1, (int)gx), iz = Math.Min(last - 1, (int)gz);
            double u = gx - ix, v = gz - iz;
            return (Sample(ix, iz) * (1 - u) + Sample(ix + 1, iz) * u) * (1 - v) + (Sample(ix, iz + 1) * (1 - u) + Sample(ix + 1, iz + 1) * u) * v;
        }

        /// <summary>World height of one sample, as Unity will store it.</summary>
        public double Sample(int xi, int zi) => BaseY + Math.Floor(Heights[zi / BandRows][zi % BandRows, xi] * (double)MaxStep + 0.25) * step;

        static int Bands(int resolution) => (resolution + BandRows - 1) / BandRows;

        static void EachBand(int resolution, Action<int, int, int> fill)
        {
            // Leave a core for the game, which is still drawing frames.
            var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) };
            Parallel.For(0, Bands(resolution), options, band => fill(band, band * BandRows, Math.Min(BandRows, resolution - band * BandRows)));
        }
    }
}

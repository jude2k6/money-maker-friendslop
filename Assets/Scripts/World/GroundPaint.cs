using System;
using Downhill.Rules.Mountain;

namespace Downhill.World
{
    /// <summary>
    /// Paints a small repeating texture for each kind of ground, so they can be told apart at speed: by brightness first,
    /// then colour, then pattern. Grass is bright with fine blades, scree pale and stony, the forest floor dark, and
    /// cliffs nearly black with bands of rock. Plain C#.
    /// </summary>
    public static class GroundPaint
    {
        public const int Size = 128;

        /// <summary>Metres of ground one copy covers.</summary>
        public static float TileSize(Surface surface) => surface == Surface.Cliff ? 10f : surface == Surface.Trees ? 7f : 5f;

        public static void Pixel(Surface surface, int x, int y, out float r, out float g, out float b)
        {
            int id = 17 * (int)surface;
            float shade;
            switch (surface)
            {
                case Surface.Trail: // packed dirt with a little gravel
                    shade = 1f + 0.16f * Noise(x, y, 16, 16, id) + 0.1f * Noise(x, y, 4, 4, id + 1);
                    Tint(0.52f, 0.36f, 0.21f, shade, out r, out g, out b);
                    break;
                case Surface.Grass:
                    shade = 1f + 0.14f * Noise(x, y, 32, 32, id) + 0.28f * Noise(x, y, 2, 16, id + 1);
                    Tint(0.45f, 0.66f, 0.22f, shade, out r, out g, out b);
                    break;
                case Surface.Scree: // each stone its own shade, with dark gaps between
                    Stones(x, y, 16, id, out float edge, out float stone);
                    shade = edge < 0.12f ? 0.5f : 0.86f + 0.3f * stone;
                    Tint(0.76f, 0.74f, 0.7f, shade, out r, out g, out b);
                    break;
                case Surface.Trees: // needles
                    shade = 1f + 0.4f * Noise(x, y, 16, 16, id);
                    Tint(0.15f, 0.21f, 0.1f, shade, out r, out g, out b);
                    if (Noise(x, y, 8, 2, id + 1) > 0.36f) { r = 0.33f; g = 0.2f; b = 0.09f; }
                    break;
                default: // rock in layers
                    shade = 1f + 0.7f * Noise(x, y, 64, 8, id) + 0.3f * Noise(x, y, 8, 4, id + 1);
                    Tint(0.17f, 0.11f, 0.13f, shade, out r, out g, out b);
                    break;
            }
        }

        static void Tint(float red, float green, float blue, float shade, out float r, out float g, out float b)
        {
            r = Math.Min(1f, red * shade);
            g = Math.Min(1f, green * shade);
            b = Math.Min(1f, blue * shade);
        }

        static double Cell(int id, int x, int y, int acrossX, int acrossY) =>
            MapHash.Of((ulong)id + 9001, (x % acrossX + acrossX) % acrossX, (y % acrossY + acrossY) % acrossY);

        /// <summary>Smooth noise from -0.5 to 0.5 with cells this many pixels across. Size must divide by them, so that it repeats.</summary>
        static float Noise(int x, int y, int cellX, int cellY, int id)
        {
            int ix = x / cellX, iy = y / cellY, nx = Size / cellX, ny = Size / cellY;
            double u = Ease((x % cellX + 0.5) / cellX), v = Ease((y % cellY + 0.5) / cellY);
            double low = Cell(id, ix, iy, nx, ny) * (1 - u) + Cell(id, ix + 1, iy, nx, ny) * u;
            double high = Cell(id, ix, iy + 1, nx, ny) * (1 - u) + Cell(id, ix + 1, iy + 1, nx, ny) * u;
            return (float)(low * (1 - v) + high * v - 0.5);
        }

        static double Ease(double t) => t * t * (3 - 2 * t);

        /// <summary>Cells round scattered points: how far from the border with the next one (in cells), and a number for the stone.</summary>
        static void Stones(int x, int y, int cell, int id, out float edge, out float stone)
        {
            int n = Size / cell, cx = x / cell, cy = y / cell;
            double px = (x + 0.5) / cell, py = (y + 0.5) / cell, nearest = 99, second = 99;
            stone = 0;
            for (int iy = cy - 1; iy <= cy + 1; iy++)
            for (int ix = cx - 1; ix <= cx + 1; ix++)
            {
                double dx = ix + Cell(id, ix, iy, n, n) - px, dy = iy + Cell(id + 1, ix, iy, n, n) - py, d = Math.Sqrt(dx * dx + dy * dy);
                if (d < nearest) { second = nearest; nearest = d; stone = (float)Cell(id + 2, ix, iy, n, n); }
                else if (d < second) second = d;
            }
            edge = (float)(second - nearest);
        }
    }

    public enum CoverKind { GrassTuft, ScreeStones, Fern }

    /// <summary>
    /// How thickly each kind of ground is covered, for Unity's terrain details: tufts on grass, stones on scree, ferns
    /// under trees, and nothing on the trail or on cliffs. Only for looks. Plain C#.
    /// </summary>
    public static class GroundCover
    {
        public const int Resolution = 512, PerPatch = 16;
        // Placeholders, in plants or stones per square metre.
        static readonly double[] Thickness = { 0.35, 0.22, 0.16 };

        public static Surface GrowsOn(CoverKind kind) => kind == CoverKind.GrassTuft ? Surface.Grass : kind == CoverKind.ScreeStones ? Surface.Scree : Surface.Trees;

        /// <summary>How many to put in each cell, [z, x], for TerrainData.SetDetailLayer.</summary>
        public static int[,] For(MountainLayout layout, StageGround ground, CoverKind kind)
        {
            var counts = new int[Resolution, Resolution];
            double each = ground.Stage.SizeX * ground.Stage.SizeZ / ((double)Resolution * Resolution) * Thickness[(int)kind];
            int surface = (int)GrowsOn(kind);
            ulong seed = layout.Seed + (ulong)(100 * layout.MountainNumber + 10 * ground.Stage.Index + (int)kind);
            for (int z = 0; z < Resolution; z++)
            {
                int row = (int)((z + 0.5) / Resolution * ground.SurfaceResolution);
                var band = ground.Surfaces[row / StageGround.BandRows];
                for (int x = 0; x < Resolution; x++)
                {
                    int column = (int)((x + 0.5) / Resolution * ground.SurfaceResolution);
                    if (band[row % StageGround.BandRows, column, surface] > 0.5f) counts[z, x] = (int)(each + MapHash.Of(seed, x, z));
                }
            }
            return counts;
        }
    }

    static class MapHash
    {
        /// <summary>A fixed random value from 0 (included) to 1 (excluded) for a cell.</summary>
        public static double Of(ulong seed, int x, int y) => MapNoise.Hash(seed * 0x9E3779B97F4A7C15UL, x, y);
    }
}

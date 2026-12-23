using System;
using System.Collections.Generic;
using System.Numerics;

namespace Downhill.Replay
{
    /// <summary>How a clip is shown: slow round the hit, and from where. Plain C#.</summary>
    public static class ReplayView
    {
        /// <summary>The square of mountain round the crash that is built to show it on, in metres.</summary>
        public const float MostGround = 200f;
        const float Margin = 45f;

        /// <summary>How far into the clip it is after watching for this long, in seconds.</summary>
        public static float ClipSecond(CrashClip clip, float watched, ReplayConfig c)
        {
            float slowFrom = Math.Max(0f, clip.HitSecond - c.slowBefore), slowTo = Math.Min(clip.Seconds, clip.HitSecond + c.slowAfter);
            if (watched <= slowFrom) return Math.Max(0f, watched);
            float slowed = (slowTo - slowFrom) / c.slow;
            if (watched <= slowFrom + slowed) return slowFrom + (watched - slowFrom) * c.slow;
            return Math.Min(clip.Seconds, slowTo + watched - slowFrom - slowed);
        }

        /// <summary>How long it takes to watch.</summary>
        public static float Length(CrashClip clip, ReplayConfig c)
        {
            float slowFrom = Math.Max(0f, clip.HitSecond - c.slowBefore), slowTo = Math.Min(clip.Seconds, clip.HitSecond + c.slowAfter);
            return clip.Seconds + (slowTo - slowFrom) * (1f / c.slow - 1f);
        }

        /// <summary>The middle of the ground to show, from the clip's origin, and how long its sides are.</summary>
        public static (float x, float z, float size) Ground(CrashClip clip)
        {
            float minX = 0f, maxX = 0f, minZ = 0f, maxZ = 0f; // the hit is at the origin
            foreach (var pose in clip.Star.poses)
            {
                (minX, maxX) = (Math.Min(minX, pose.at.X), Math.Max(maxX, pose.at.X));
                (minZ, maxZ) = (Math.Min(minZ, pose.at.Z), Math.Max(maxZ, pose.at.Z));
            }
            float size = Math.Max(maxX - minX, maxZ - minZ) + 2f * Margin;
            // The hit itself must be on it, however far the car went.
            return size > MostGround ? (0f, 0f, MostGround) : ((minX + maxX) / 2f, (minZ + maxZ) / 2f, size);
        }

        /// <summary>
        /// Which way from the car to put the camera, in radians from +z towards +x: the way with the fewest things
        /// between them while the car drives its path, preferring to look a little ahead of it.
        /// </summary>
        /// <param name="blocks">Trees and other tall things, from the clip's origin, as x and z.</param>
        public static float BestAngle(CrashClip clip, IReadOnlyList<Vector2> blocks, float distance)
        {
            const int angles = 16;
            const float wide = 1.6f;
            var path = clip.Star.poses;
            Vector3 way = path[path.Length - 1].at - path[0].at;
            float ahead = (float)Math.Atan2(way.X, way.Z), best = 0f, least = float.MaxValue;
            for (int a = 0; a < angles; a++)
            {
                float angle = ahead + 2f * (float)Math.PI * a / angles;
                var to = new Vector2((float)Math.Sin(angle), (float)Math.Cos(angle)) * distance;
                float inWay = 0.5f * Math.Abs((float)Math.Cos(angle - ahead) - 0.5f); // from the front and to a side
                for (int i = 0; i < path.Length; i += 5)
                {
                    var car = new Vector2(path[i].at.X, path[i].at.Z);
                    // The hit matters most.
                    float weight = Math.Abs(clip.Star.first + i - clip.hitFrame) < clip.samplesPerSecond ? 2f : 1f;
                    foreach (var block in blocks)
                    {
                        float along = Vector2.Dot(block - car, to) / (distance * distance);
                        if (along > 0.15f && along < 1.1f && Vector2.Distance(block, car + to * along) < wide) inWay += weight;
                    }
                }
                if (inWay < least) (least, best) = (inWay, angle);
            }
            return best;
        }
    }
}

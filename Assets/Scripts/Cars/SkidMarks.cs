using UnityEngine;
using UnityEngine.Rendering;

namespace Downhill.Cars
{
    /// <summary>
    /// Every car's skid marks as one mesh of flat pieces, drawn in one go. How many there are is fixed, and TrackRing
    /// says how much of each is left. DriveEffects makes it and lays the pieces.
    /// </summary>
    public sealed class SkidMarks
    {
        const float Raised = 0.03f; // metres off the ground, or the two would flicker through each other
        const float FadeEvery = 0.2f;

        readonly TrackRing ring;
        readonly Collider[] ground;
        readonly Vector3[] corners;
        readonly Vector2[] uv;
        readonly Color32[] colors;
        readonly Color[] tint;
        readonly GameObject holder;
        readonly MeshRenderer look;
        readonly Mesh mesh;
        bool moved, any;
        float nextFade;

        /// <summary>One end of a piece: its two sides on the ground, and how far along the mark it is.</summary>
        public struct Edge
        {
            public Vector3 left, right;
            public float along;
        }

        public SkidMarks(int pieces, Material material, Transform parent)
        {
            ring = new TrackRing(pieces);
            pieces = ring.Count;
            ground = new Collider[pieces];
            tint = new Color[pieces];
            corners = new Vector3[pieces * 4];
            uv = new Vector2[pieces * 4];
            colors = new Color32[pieces * 4];
            var triangles = new int[pieces * 6];
            for (int i = 0; i < pieces; i++)
            {
                int c = i * 4, t = i * 6;
                triangles[t] = c; triangles[t + 1] = c + 2; triangles[t + 2] = c + 1;
                triangles[t + 3] = c + 1; triangles[t + 4] = c + 2; triangles[t + 5] = c + 3;
            }
            mesh = new Mesh { name = "Skid marks", vertices = corners, uv = uv, colors32 = colors, triangles = triangles };
            mesh.MarkDynamic();
            // Anywhere on a mountain, or beside it. Working out the real bounds isn't worth it for one mesh.
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 50000f);

            holder = new GameObject("Skid marks");
            holder.transform.SetParent(parent, false);
            holder.AddComponent<MeshFilter>().sharedMesh = mesh;
            look = holder.AddComponent<MeshRenderer>();
            look.sharedMaterial = material;
            look.shadowCastingMode = ShadowCastingMode.Off;
            look.receiveShadows = false;
            look.lightProbeUsage = LightProbeUsage.Off;
            look.reflectionProbeUsage = ReflectionProbeUsage.Off;
            look.enabled = false;
        }

        public int Pieces => ring.Count;

        public void Destroy()
        {
            Object.Destroy(holder);
            Object.Destroy(mesh);
        }

        public static Edge EdgeAt(Vector3 point, Vector3 normal, Vector3 travel, float width, float along)
        {
            Vector3 side = Vector3.Cross(normal, travel).normalized * (width * 0.5f);
            point += normal * Raised;
            return new Edge { left = point - side, right = point + side, along = along };
        }

        /// <param name="on">What it lies on. The mark goes when that does.</param>
        public void Lay(in Edge from, in Edge to, Color color, float strength, Collider on)
        {
            int i = ring.Add(Time.time, strength), c = i * 4;
            ground[i] = on;
            tint[i] = color.linear; // Unity only does that for particles and materials
            corners[c] = from.left; corners[c + 1] = from.right;
            corners[c + 2] = to.left; corners[c + 3] = to.right;
            uv[c] = new Vector2(0f, from.along); uv[c + 1] = new Vector2(1f, from.along);
            uv[c + 2] = new Vector2(0f, to.along); uv[c + 3] = new Vector2(1f, to.along);
            Paint(i);
            moved = any = true;
        }

        void Paint(int i)
        {
            Color color = tint[i];
            color.a = ring.Solid(i, Time.time);
            Color32 paint = color;
            int c = i * 4;
            colors[c] = colors[c + 1] = colors[c + 2] = colors[c + 3] = paint;
        }

        /// <summary>Call every frame, once all pieces are laid.</summary>
        public void Draw()
        {
            if (!any) return;
            bool fade = Time.time >= nextFade;
            if (fade) Fade();
            if (moved)
            {
                mesh.SetVertices(corners, 0, corners.Length, MeshUpdateFlags.DontRecalculateBounds);
                mesh.SetUVs(0, uv, 0, uv.Length, MeshUpdateFlags.DontRecalculateBounds);
            }
            if (moved || fade) mesh.SetColors(colors, 0, colors.Length, MeshUpdateFlags.DontRecalculateBounds);
            moved = false;
            look.enabled = any;
        }

        void Fade()
        {
            nextFade = Time.time + FadeEvery;
            any = false;
            for (int i = 0; i < ring.Count; i++)
            {
                if (!ring.Used(i)) continue;
                if (ground[i] == null) ring.Remove(i); // the mountain was cleared away
                Paint(i);
                if (ring.Used(i)) { any = true; continue; }
                ground[i] = null;
                int c = i * 4;
                corners[c + 1] = corners[c + 2] = corners[c + 3] = corners[c]; // no size, so it costs nothing to draw
                moved = true;
            }
        }
    }
}

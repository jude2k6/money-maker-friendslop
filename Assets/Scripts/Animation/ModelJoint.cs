using System;
using System.Globalization;
using UnityEngine;

namespace Downhill.Animation
{
    /// <summary>
    /// A moving part of a generated model: a door, a leg, a flag. Added on import from the joints set in
    /// Tools/blender, so animation code can ask for "half open" without knowing the hinge or its limits.
    /// Purely visual. The part's children move with it.
    /// </summary>
    public class ModelJoint : MonoBehaviour
    {
        public enum Kind { Turn, Slide, Spin }

        [Serializable]
        public struct Axis
        {
            public Kind kind;
            public Vector3 direction;
            /// <summary>Limits in degrees, or metres for a slide. 0 is the pose it was modelled in.</summary>
            public float low, high;
            /// <summary>Where it is now, in the same units.</summary>
            public float value;
        }

        public Axis[] axes = new Axis[0];
        [SerializeField] Vector3 restPosition;
        [SerializeField] Quaternion restRotation = Quaternion.identity;

        /// <summary>Moves one axis, in degrees or metres. Kept within its limits, except a spin, which has none.</summary>
        public void Set(float value, int axis = 0)
        {
            ref Axis a = ref axes[axis];
            a.value = a.kind == Kind.Spin ? Mathf.Repeat(value, 360f) : Mathf.Clamp(value, a.low, a.high);
            Apply();
        }

        /// <summary>-1 is the low limit, 0 the modelled pose and 1 the high limit.</summary>
        public void SetAmount(float amount, int axis = 0) =>
            Set(amount < 0f ? -amount * axes[axis].low : amount * axes[axis].high, axis);

        void Apply()
        {
            Vector3 position = restPosition;
            Quaternion rotation = restRotation;
            foreach (var a in axes)
            {
                if (a.kind == Kind.Slide) position += rotation * a.direction * a.value;
                else rotation *= Quaternion.AngleAxis(a.value, a.direction);
            }
            transform.localPosition = position;
            transform.localRotation = rotation;
        }

        /// <summary>Where it sits in its parent as modelled, before any axis moves.</summary>
        public Vector3 RestPosition => restPosition;
        public Quaternion RestRotation => restRotation;

        /// <summary>Puts the whole joint somewhere else in its parent. It stays as far open as it was.</summary>
        public void MoveRest(Vector3 position)
        {
            restPosition = position;
            Apply();
        }

        public void CaptureRest()
        {
            restPosition = transform.localPosition;
            restRotation = transform.localRotation;
        }

        /// <summary>Reads what the model kit writes, for example "turn 0 1 0 -70 0; turn 1 0 0 -20 20".</summary>
        public static Axis[] Parse(string text)
        {
            string[] parts = text.Split(';');
            var result = new Axis[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                string[] w = parts[i].Trim().Split(' ');
                if (w.Length != 6) throw new FormatException($"Bad joint '{parts[i]}'");
                float N(int n) => float.Parse(w[n], CultureInfo.InvariantCulture);
                result[i] = new Axis
                {
                    kind = (Kind)Enum.Parse(typeof(Kind), w[0], true),
                    direction = new Vector3(N(1), N(2), N(3)),
                    low = N(4), high = N(5),
                };
            }
            return result;
        }
    }
}

using UnityEngine;

namespace Downhill.OnFoot
{
    /// <summary>Something a player can sit on and steer: an animal, or a sled. See PlayerWalker.Ride.</summary>
    [RequireComponent(typeof(Rigidbody))]
    public abstract class Ridable : MonoBehaviour
    {
        /// <summary>Whoever is on it. Set by PlayerWalker.</summary>
        public PlayerWalker Rider { get; internal set; }
        public Rigidbody Body { get; protected set; }
        /// <summary>Where a rider's hips go.</summary>
        public Transform Saddle { get; protected set; }
        public bool Grounded { get; protected set; }

        /// <summary>Half its width, how far it reaches ahead and behind, and its height, for finding room to get off.</summary>
        public abstract float HalfWidth { get; }
        public abstract float Reach { get; }
        public abstract float Height { get; }
        /// <summary>From the saddle: the right foot, and the middle of what their hands hold on to.</summary>
        public abstract Vector3 FootPoint { get; }
        public abstract Vector3 HoldPoint { get; }

        /// <summary>What its rider wants: a world direction, at most 1 long, and how much they carry.</summary>
        public abstract void Steer(float x, float z, bool jumpNow, float loadKg);
    }
}

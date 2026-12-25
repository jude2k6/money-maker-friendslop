using Downhill.Animation;
using UnityEngine;

namespace Downhill.OnFoot
{
    /// <summary>Something a player can sit on and steer: an animal, or a sled. See PlayerWalker.Ride.</summary>
    [RequireComponent(typeof(Rigidbody))]
    public abstract class Ridable : MonoBehaviour
    {
        /// <summary>Whoever is on it. Set by PlayerWalker.</summary>
        public PlayerWalker Rider
        {
            get => rider;
            internal set { var was = rider; rider = value; if (value == null) OnRiderLeft(was); }
        }
        PlayerWalker rider;
        /// <summary>They have just got off or been thrown off. Not called when their object is destroyed.</summary>
        protected virtual void OnRiderLeft(PlayerWalker who) { }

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

        /// <summary>Its rider shifts their weight on it, so where they push is to its right and ahead of it, whichever way they look, and not a direction in the world.</summary>
        public virtual bool ByWeight => false;
        /// <summary>What its rider wants: a world direction, at most 1 long (or see ByWeight), and how much they carry.</summary>
        public abstract void Steer(float x, float z, bool jumpNow, float loadKg);

        /// <summary>Where to stand a rider who gets off. False to look for room by its measurements.</summary>
        public virtual bool FindExit(out Vector3 feet) { feet = default; return false; }
        /// <summary>Getting off faster than this ends in a tumble, m/s.</summary>
        public virtual float TumbleSpeed => float.PositiveInfinity;
        /// <summary>Changes how the rider sits, after the usual pose. Called every frame on every machine.</summary>
        public virtual void Pose(PlayerAnimator model) { }
    }
}

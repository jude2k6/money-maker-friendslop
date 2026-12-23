using Downhill.Cars;
using UnityEngine;

namespace Downhill.Cargo
{
    /// <summary>
    /// Remembers what a body has just run into, for whoever wants to know what broke something. NetworkRun puts one on
    /// each car, player, mount and piece of cargo on the host, and empties it every physics tick. Only looks on.
    /// </summary>
    public class HitSensor : MonoBehaviour
    {
        const float LongDrop = 3f; // metres down that make a landing a fall
        const float Landing = 0.5f; // seconds after the wheels touch that the rest of the car may still hit the ground

        public struct Hits
        {
            /// <summary>What it hit hardest. Null for nothing, or for something that has gone since.</summary>
            public Collider hardest;
            /// <summary>How hard, as the change in this body's speed, m/s. 0 for nothing.</summary>
            public float change;
            /// <summary>It had dropped a long way before that.</summary>
            public bool fell;
            /// <summary>Its roof cargo caught on a tree's branches.</summary>
            public bool snagged;
            /// <summary>It is touching something, and something other than the ground.</summary>
            public bool touching, touchingThing;
        }

        Hits hits;
        Rigidbody body;
        CarController car;
        bool resting;
        float peak, landedUntil, hitAt;

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            car = GetComponent<CarController>();
            peak = transform.position.y;
        }

        void FixedUpdate()
        {
            if (body == null) return;
            float y = transform.position.y;
            if (resting || body.isKinematic || car != null && car.GroundedWheelCount > 0)
            {
                if (peak - y > LongDrop && !body.isKinematic) landedUntil = Time.time + Landing;
                peak = y;
            }
            else peak = Mathf.Max(peak, y);
            resting = false;
        }

        void OnCollisionEnter(Collision collision)
        {
            Touch(collision.collider);
            float change = body != null ? collision.impulse.magnitude / body.mass : 0f;
            if (change <= hits.change) return;
            hits.change = change;
            hits.hardest = collision.collider;
            hits.fell = peak - transform.position.y > LongDrop || Time.time < landedUntil;
            hitAt = Time.time;
        }

        void OnCollisionStay(Collision collision) => Touch(collision.collider);

        void Touch(Collider other)
        {
            resting = hits.touching = true;
            hits.touchingThing |= !(other is TerrainCollider);
        }

        /// <summary>CarCargo says so when it happens.</summary>
        public void Snag()
        {
            hits.snagged = true;
            hitAt = Time.time;
        }

        /// <summary>Everything since the last time, which it then forgets. Hits nobody asked about in time are left out.</summary>
        public Hits Take()
        {
            var now = hits;
            hits = default;
            if (Time.time - hitAt > Time.fixedDeltaTime * 2.5f) (now.hardest, now.change, now.fell, now.snagged) = (null, 0f, false, false);
            return now;
        }
    }
}

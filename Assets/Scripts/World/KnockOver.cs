using Downhill.Animation;
using Downhill.Cars;
using UnityEngine;

namespace Downhill.World
{
    /// <summary>
    /// A sign or trail marker that a car knocks flat, away from the hit. It never slows the car, and it is only
    /// for looks, so every machine does it for itself and someone who joins later sees it standing.
    /// </summary>
    public class KnockOver : MonoBehaviour
    {
        const float Height = 1.6f;   // metres up the post that the car's speed is felt, so faster cars flatten it faster
        const float SlowestFall = 1f; // radians a second, so that a nudge still tips it

        ModelJoint post;
        Collider trigger;
        Flap fall;
        float ahead, sideways; // where the two hinges end up, in degrees

        /// <summary>Makes a placed model fall over when hit. Does nothing if its post has no hinges.</summary>
        public static void AddTo(GameObject go, float radius, float height)
        {
            ModelJoint found = null;
            foreach (var joint in go.GetComponentsInChildren<ModelJoint>(true))
                if (joint.axes.Length == 2) { found = joint; break; } // the board on it only has one
            if (found == null) return;

            var capsule = go.AddComponent<CapsuleCollider>();
            capsule.isTrigger = true;
            capsule.radius = radius;
            capsule.height = height;
            capsule.center = new Vector3(0f, height / 2f, 0f);
            var knock = go.AddComponent<KnockOver>();
            knock.post = found;
            knock.trigger = capsule;
            knock.enabled = false; // nothing to update until it is hit, and Unity still reports the hit
        }

        void OnTriggerEnter(Collider other)
        {
            if (enabled || trigger == null || other.isTrigger) return;
            var car = other.GetComponentInParent<CarController>();
            if (car == null) return;

            Vector3 push = car.Velocity;
            float speed = push.magnitude;
            if (speed < 0.5f) push = transform.position - car.transform.position;
            push = post.transform.InverseTransformDirection(push);
            push.y = 0f;
            push.Normalize();

            // The first hinge always lays it flat. The second, inside it, swings it round to the side it was hit towards.
            Vector3 turn = Vector3.Cross(Vector3.up, push);
            var a = post.axes;
            ahead = Vector3.Dot(turn, a[0].direction) < 0f ? a[0].low : a[0].high;
            float side = Vector3.Dot(turn, a[1].direction);
            sideways = side < 0f ? -side * a[1].low : side * a[1].high;

            fall.speed = Mathf.Max(SlowestFall, speed / Height);
            Destroy(trigger);
            enabled = true;
        }

        void Update()
        {
            float flat = Mathf.Abs(ahead) * Mathf.Deg2Rad;
            // Standing up, gravity pulls towards the hinge, so it pulls harder the further it has tipped.
            fall.Step(Time.deltaTime, flat, 0f, Physics.gravity.y, 0f, 0f, 0f);
            bool settled = flat - fall.angle < 0.005f && Mathf.Abs(fall.speed) < 0.1f;
            float share = settled ? 1f : fall.angle / flat;
            post.Set(ahead * share, 0);
            post.Set(sideways * share, 1);
            if (settled) Destroy(this);
        }
    }
}

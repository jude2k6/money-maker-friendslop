using System.Collections.Generic;
using UnityEngine;

namespace Downhill.Animation
{
    /// <summary>
    /// Shakes every loose part of a model as it is thrown about: cake tiers, a fridge door, a golf cart's canopy,
    /// the milk float's bottle, the hearse's coffin. Works on any model with joints and needs no setting up. Only
    /// for looks, so it runs separately on every machine. The junk car has its own CarAnimator instead.
    /// </summary>
    public class RattleAnimator : MonoBehaviour
    {
        [Tooltip("Degrees a hinged part turns for each m/s^2.")]
        public float turnPerPush = 2.5f;
        [Tooltip("Share of its range that a sliding part moves for each m/s^2.")]
        public float slidePerPush = 0.04f;

        [Tooltip("Parts that something else moves, by the start of their names. The ones in a car's CarParts are left out anyway.")]
        public string[] leaveOut = new string[0];

        class Part
        {
            public ModelJoint joint;
            public int axis;
            public Quaternion restInRoot;
            public Vector3 middle; // from the hinge, in the part's own directions
            public float rate;     // swings a second
            public Wobble wobble;
        }

        readonly List<Part> parts = new List<Part>();
        Vector3 lastPosition, lastVelocity, felt;
        int warmUp;

        void Awake()
        {
            var car = GetComponentInParent<Cars.CarBody>(true);
            foreach (var joint in GetComponentsInChildren<ModelJoint>(true))
            {
                if (car != null && Cars.CarParts.Moves(car, joint)) continue;
                if (System.Array.Exists(leaveOut, name => joint.name.StartsWith(name))) continue;
                var renderers = joint.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0) continue;
                Bounds bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                for (int i = 0; i < joint.axes.Length; i++)
                {
                    if (joint.axes[i].kind == ModelJoint.Kind.Spin) continue; // wheels, reels and valves
                    parts.Add(new Part
                    {
                        joint = joint, axis = i,
                        restInRoot = Quaternion.Inverse(transform.rotation) * joint.transform.rotation,
                        middle = joint.transform.InverseTransformPoint(bounds.center),
                        rate = 1.8f + parts.Count * 0.37f % 1.2f, // so they don't move as one
                    });
                }
            }
        }

        void OnEnable() => warmUp = 0;

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Vector3 velocity = (transform.position - lastPosition) / dt;
            Vector3 acceleration = (velocity - lastVelocity) / dt;
            lastPosition = transform.position;
            lastVelocity = velocity;
            if (warmUp < 2) { warmUp++; return; } // it takes two frames to know how it is moving

            // Parts were modelled standing level, so only the change from that counts.
            Vector3 push = transform.InverseTransformDirection(Physics.gravity - Vector3.ClampMagnitude(acceleration, 60f)) - Physics.gravity;
            felt = Vector3.Lerp(felt, push, 1f - Mathf.Exp(-20f * dt));
            foreach (var p in parts)
            {
                var a = p.joint.axes[p.axis];
                Vector3 f = Quaternion.Inverse(p.restInRoot) * felt, r = p.middle, d = a.direction;
                float target = a.kind == ModelJoint.Kind.Slide
                    ? Vector3.Dot(f, d) * slidePerPush * (a.high - a.low)
                    : Rattle.Turn(r.x, r.y, r.z, f.x, f.y, f.z, d.x, d.y, d.z) * turnPerPush;
                p.wobble.Step(dt, Mathf.Clamp(target, a.low, a.high), p.rate, 0.15f);
                p.joint.Set(p.wobble.value, p.axis);
            }
        }
    }
}

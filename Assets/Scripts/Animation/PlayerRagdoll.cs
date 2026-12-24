using System.Collections.Generic;
using UnityEngine;

namespace Downhill.Animation
{
    /// <summary>
    /// Lets the player model go limp and tumble, then stand up again. The bodies are made the first time it is
    /// needed. Each machine tumbles its own copy, so where it ends up must be decided by the host.
    /// </summary>
    [RequireComponent(typeof(PlayerAnimator))]
    public class PlayerRagdoll : MonoBehaviour
    {
        // Part, the body part it hangs from, mass in kg, capsule radius, and the capsule's far end from the pivot.
        static readonly (string part, string parent, float mass, float radius, Vector3 end)[] Bones =
        {
            ("Hips", null, 14f, 0.15f, new Vector3(0f, 0.04f, 0f)),
            ("Chest", "Hips", 20f, 0.17f, new Vector3(0f, 0.28f, 0f)),
            ("Head", "Chest", 6f, 0.19f, new Vector3(0f, 0.2f, 0f)),
            ("Arm_L", "Chest", 2.5f, 0.06f, new Vector3(0f, -0.23f, 0f)),
            ("Forearm_L", "Arm_L", 2f, 0.06f, new Vector3(0f, -0.3f, 0f)),
            ("Arm_R", "Chest", 2.5f, 0.06f, new Vector3(0f, -0.23f, 0f)),
            ("Forearm_R", "Arm_R", 2f, 0.06f, new Vector3(0f, -0.3f, 0f)),
            ("Leg_L", "Hips", 6f, 0.085f, new Vector3(0f, -0.29f, 0f)),
            ("Shin_L", "Leg_L", 4f, 0.075f, new Vector3(0f, -0.32f, 0f)),
            ("Leg_R", "Hips", 6f, 0.085f, new Vector3(0f, -0.29f, 0f)),
            ("Shin_R", "Leg_R", 4f, 0.075f, new Vector3(0f, -0.32f, 0f)),
        };

        readonly List<Rigidbody> bodies = new List<Rigidbody>();
        readonly List<Collider> colliders = new List<Collider>();

        Transform[] rest; // every body but the hips

        public bool Limp { get; private set; }
        /// <summary>The body to follow with a camera while limp.</summary>
        public Rigidbody Hips => bodies.Count > 0 ? bodies[0] : null;

        /// <summary>Goes limp, thrown at this speed.</summary>
        public void Go(Vector3 velocity)
        {
            if (Limp) return;
            if (bodies.Count == 0) Build();
            if (bodies.Count == 0) return; // not the player model
            Limp = true;
            GetComponent<PlayerAnimator>().enabled = false;
            foreach (var c in colliders) c.enabled = true;
            foreach (var b in bodies)
            {
                b.isKinematic = false;
                b.linearVelocity = velocity;
                b.angularVelocity = Random.insideUnitSphere * 3f;
            }
        }

        /// <summary>Stands up where the body came to rest, facing the way it lies.</summary>
        public void GetUp()
        {
            if (!Limp) return;
            Limp = false;
            var animator = GetComponent<PlayerAnimator>();
            animator.GetUpFrom(Hips.transform, rest);
            Vector3 at = Hips.position;
            Vector3 facing = Vector3.ProjectOnPlane(Hips.rotation * Vector3.up, Vector3.up);
            foreach (var b in bodies)
            {
                b.linearVelocity = b.angularVelocity = Vector3.zero;
                b.isKinematic = true;
            }
            foreach (var c in colliders) c.enabled = false; // also keeps the ray below from finding ourselves
            if (Physics.Raycast(at + Vector3.up * 0.5f, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore)) at = hit.point;
            if (facing.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(facing);
            transform.position = at;
            animator.enabled = true; // moves every part back to its joint
        }

        void Build()
        {
            var parts = new Dictionary<string, Rigidbody>();
            var found = new Dictionary<string, Transform>();
            foreach (var t in GetComponentsInChildren<Transform>(true)) found[t.name] = t;
            foreach (var bone in Bones) if (!found.ContainsKey(bone.part)) return;

            foreach (var bone in Bones)
            {
                var t = found[bone.part];
                var body = t.gameObject.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.mass = bone.mass;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                parts[bone.part] = body;
                bodies.Add(body);

                var capsule = t.gameObject.AddComponent<CapsuleCollider>();
                capsule.radius = bone.radius;
                capsule.height = bone.end.magnitude + 2f * bone.radius * 0.8f;
                capsule.center = bone.end * 0.5f;
                capsule.enabled = false;
                colliders.Add(capsule);
                if (bone.parent == null) continue;

                bool hinge = bone.part.StartsWith("Forearm") || bone.part.StartsWith("Shin");
                if (hinge)
                {
                    // Elbows fold forwards and knees back.
                    var joint = t.gameObject.AddComponent<HingeJoint>();
                    joint.axis = Vector3.right;
                    joint.useLimits = true;
                    joint.limits = bone.part.StartsWith("Shin") ? new JointLimits { min = -5f, max = 130f } : new JointLimits { min = -135f, max = 5f };
                    joint.connectedBody = parts[bone.parent];
                }
                else
                {
                    bool limb = bone.part.StartsWith("Arm") || bone.part.StartsWith("Leg");
                    var joint = t.gameObject.AddComponent<CharacterJoint>();
                    joint.axis = Vector3.right;
                    joint.swingAxis = Vector3.forward;
                    float bend = bone.part.StartsWith("Arm") ? 100f : limb ? 75f : 35f;
                    joint.lowTwistLimit = new SoftJointLimit { limit = -bend };
                    joint.highTwistLimit = new SoftJointLimit { limit = bend };
                    joint.swing1Limit = new SoftJointLimit { limit = limb ? 55f : 25f };
                    joint.swing2Limit = new SoftJointLimit { limit = 20f };
                    joint.enableProjection = true;
                    joint.connectedBody = parts[bone.parent];
                }
            }
            rest = bodies.GetRange(1, bodies.Count - 1).ConvertAll(b => b.transform).ToArray();
            // It is too stubby for its parts to keep out of each other.
            for (int i = 0; i < colliders.Count; i++)
                for (int j = i + 1; j < colliders.Count; j++) Physics.IgnoreCollision(colliders[i], colliders[j]);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace Downhill.CameraRig
{
    /// <summary>Chase camera that swings behind the car's direction of travel and looks ahead.</summary>
    public class FollowCamera : MonoBehaviour
    {
        public Rigidbody target;
        public float distance = 8f;
        public float height = 3.5f;
        public float lookAhead = 0.4f;
        public float positionSmoothing = 4f;
        public float rotationSmoothing = 6f;

        static readonly List<FollowCamera> all = new List<FollowCamera>();

        Vector3 heading = Vector3.forward;
        Vector3 velocity;
        Vector3 lastTargetPos;

        void Awake() => all.Add(this);
        void OnDestroy() => all.Remove(this);

        /// <summary>The camera watching this car on this machine, or null. Not one that is lent to a player on foot.</summary>
        public static FollowCamera Following(Rigidbody car) => all.Find(c => c.enabled && c.target == car);

        /// <summary>This machine's camera, whatever it is watching.</summary>
        public static FollowCamera Current => all.Count > 0 ? all[0] : null;

        /// <summary>Point the camera at a new car, e.g. the local player's car once it spawns.</summary>
        public void SetTarget(Rigidbody newTarget)
        {
            target = newTarget;
            SnapToTarget();
        }

        void LateUpdate()
        {
            if (target == null) return;

            // Velocity from movement rather than the Rigidbody, so it also works on network
            // clients where the car's body is kinematic.
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Vector3 targetNow = target.transform.position;
            if ((targetNow - lastTargetPos).sqrMagnitude > 50f * 50f) { SnapToTarget(); return; } // put somewhere else, not driven there
            velocity = Vector3.Lerp(velocity, (targetNow - lastTargetPos) / dt, 1f - Mathf.Exp(-10f * dt));
            lastTargetPos = targetNow;

            // Follow travel direction when moving, so spins and flips don't whip the camera around.
            Vector3 vel = velocity;
            Vector3 flatVel = Vector3.ProjectOnPlane(vel, Vector3.up);
            Vector3 flatFwd = Vector3.ProjectOnPlane(target.transform.forward, Vector3.up);
            bool forwards = Vector3.Dot(flatVel, flatFwd) > 0f; // don't swing in front when reversing
            Vector3 want = flatVel.magnitude > 3f && forwards ? flatVel.normalized : (flatFwd.sqrMagnitude > 0.01f ? flatFwd.normalized : heading);
            heading = Vector3.Slerp(heading, want, 1f - Mathf.Exp(-rotationSmoothing * Time.deltaTime)).normalized;

            Vector3 targetPos = target.transform.position; // interpolated, unlike Rigidbody.position
            Vector3 pos = targetPos - heading * distance + Vector3.up * height;
            transform.position = Vector3.Lerp(transform.position, pos, 1f - Mathf.Exp(-positionSmoothing * Time.deltaTime));

            Vector3 lookAt = targetPos + vel * lookAhead + Vector3.up;
            transform.rotation = Quaternion.LookRotation(lookAt - transform.position, Vector3.up);
        }

        public void SnapToTarget()
        {
            if (target == null) return;
            Vector3 f = Vector3.ProjectOnPlane(target.transform.forward, Vector3.up);
            heading = f.sqrMagnitude > 0.01f ? f.normalized : Vector3.forward;
            Vector3 targetPos = target.transform.position;
            lastTargetPos = targetPos;
            velocity = Vector3.zero;
            transform.position = targetPos - heading * distance + Vector3.up * height;
            transform.rotation = Quaternion.LookRotation(targetPos + Vector3.up - transform.position, Vector3.up);
        }
    }
}

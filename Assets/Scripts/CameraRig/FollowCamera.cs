using System.Collections.Generic;
using Downhill.Cars;
using Downhill.Controls;
using UnityEngine;

namespace Downhill.CameraRig
{
    /// <summary>
    /// Chase camera that swings behind the car's direction of travel and looks ahead. In first person it looks out
    /// from the driver's seat instead.
    /// </summary>
    public class FollowCamera : MonoBehaviour
    {
        public Rigidbody target;
        public float distance = 8f;
        public float height = 3.5f;
        public float lookAhead = 0.4f;
        public float positionSmoothing = 4f;
        public float rotationSmoothing = 6f;
        [Header("First person")]
        public float mouseDegreesPerPixel = 0.12f;
        public float stickDegreesPerSecond = 170f;
        [Tooltip("Seconds without looking round before a moving driver looks ahead again.")]
        public float recentreDelay = 3f;
        public float recentreSpeed = 100f;

        static readonly List<FollowCamera> all = new List<FollowCamera>();

        Vector3 heading = Vector3.forward;
        Vector3 velocity;
        Vector3 lastTargetPos;
        Camera lens;
        readonly SeatedEyes eyes = new SeatedEyes();
        float yaw, pitch, lastLook; // from straight ahead
        bool inside, wantInside;

        void Awake()
        {
            all.Add(this);
            lens = GetComponent<Camera>();
        }

        void OnDisable()
        {
            LookAhead();
            FirstPerson.ReleaseMouse();
        }

        void OnDestroy() => all.Remove(this);

        /// <summary>The camera watching this car on this machine, or null. Not one that is lent to a player on foot.</summary>
        public static FollowCamera Following(Rigidbody car) => all.Find(c => c.enabled && c.target == car);

        /// <summary>In first person, and not looking out through the windscreen.</summary>
        public bool LooksAside => inside && Mathf.Abs(yaw) > 50f;

        /// <summary>This machine's camera, whatever it is watching.</summary>
        public static FollowCamera Current => all.Count > 0 ? all[0] : null;

        /// <summary>Point the camera at a new car, e.g. the local player's car once it spawns.</summary>
        public void SetTarget(Rigidbody newTarget)
        {
            target = newTarget;
            LookAhead();
            SnapToTarget();
        }

        void LookAhead()
        {
            inside = false;
            yaw = pitch = 0f;
            eyes.Reset();
        }

        /// <summary>The driver to look through the eyes of, if the player is driving and wants that.</summary>
        CarDriver Driver() =>
            wantInside && target != null && target.TryGetComponent(out CarDriver seat) && seat.Hips != null ? seat : null;

        void Update()
        {
            wantInside = target != null && FirstPerson.Wanted(); // or typing an address to join would switch it
            if (Driver() == null) { FirstPerson.ReleaseMouse(); return; }
            var look = DriverControls.ReadLook(FirstPerson.HoldMouse());
            float turn = look.lookX * mouseDegreesPerPixel + look.stickX * stickDegreesPerSecond * Time.deltaTime;
            float tip = look.lookY * mouseDegreesPerPixel + look.stickY * stickDegreesPerSecond * 0.6f * Time.deltaTime;
            if (turn != 0f || tip != 0f) lastLook = Time.time;
            yaw = ViewMath.SeatYaw(yaw, turn);
            pitch = ViewMath.SeatPitch(pitch - tip);
            if (Time.time - lastLook < recentreDelay || velocity.sqrMagnitude < 9f) return;
            yaw = Mathf.MoveTowards(yaw, 0f, recentreSpeed * Time.deltaTime);
            pitch = Mathf.MoveTowards(pitch, 0f, recentreSpeed * 0.5f * Time.deltaTime);
        }

        /// <summary>True if it did, so there is no chasing to do.</summary>
        bool LookFromInside()
        {
            var seat = Driver();
            FirstPerson.Show(lens, seat != null ? seat.driver : null);
            if (seat == null)
            {
                if (inside) { LookAhead(); SnapToTarget(); }
                return false;
            }
            inside = true;
            eyes.Place(transform, target.transform, seat.Hips.position, CarBody.ShapeOf(seat).eyeLift, yaw, pitch);
            return true;
        }

        void LateUpdate()
        {
            if (target == null) { FirstPerson.Show(lens, null); return; }

            // Velocity from movement rather than the Rigidbody, so it also works on network
            // clients where the car's body is kinematic.
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Vector3 targetNow = target.transform.position;
            if ((targetNow - lastTargetPos).sqrMagnitude > 50f * 50f) { eyes.Reset(); SnapToTarget(); LookFromInside(); return; } // put somewhere else, not driven there
            velocity = Vector3.Lerp(velocity, (targetNow - lastTargetPos) / dt, 1f - Mathf.Exp(-10f * dt));
            lastTargetPos = targetNow;
            if (LookFromInside()) return;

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

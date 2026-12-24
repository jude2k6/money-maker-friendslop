using System.Collections.Generic;
using Downhill.Cars;
using Downhill.Controls;
using Downhill.Settings;
using UnityEngine;

namespace Downhill.CameraRig
{
    /// <summary>
    /// Chase camera that swings behind the car's direction of travel and looks ahead. The mouse or right stick looks
    /// round the car, and the look back button looks behind for as long as it is held. It stays out of hills and trees, but nothing that moves ever pushes it about. In first person it
    /// looks out from the driver's seat instead.
    /// </summary>
    public class FollowCamera : MonoBehaviour
    {
        public Rigidbody target;
        public float distance = 8f;
        public float height = 3.5f;
        public float lookAhead = 0.4f;
        public float positionSmoothing = 4f;
        public float rotationSmoothing = 6f;
        [Header("Looking round")]
        public float mouseDegreesPerPixel = 0.12f;
        public float stickDegreesPerSecond = 170f;
        [Tooltip("Degrees per second.")]
        public float recentreSpeed = 100f;
        [Header("Keeping clear")]
        [Tooltip("Room kept round the camera, metres.")]
        public float clearance = 0.3f;
        [Tooltip("How far it can be raised to stay over the ground behind a car going down a steep slope, metres.")]
        public float mostRaise = 4f;
        [Tooltip("With less room behind the car than this, metres, it looks down from above instead of from inside it.")]
        public float closest = 3f;

        static readonly List<FollowCamera> all = new List<FollowCamera>();

        Vector3 heading = Vector3.forward;
        Vector3 velocity;
        Vector3 lastTargetPos;
        Camera lens;
        readonly SeatedEyes eyes = new SeatedEyes();
        float yaw, pitch, lastLook; // from straight ahead. In third person, from where the camera is by itself
        Vector3 chase; // where that is, with nobody looking round and nothing in the way
        readonly CameraRoom room = new CameraRoom();
        readonly JumpWatch jumps = new JumpWatch();
        float raise, widening;
        static readonly RaycastHit[] hits = new RaycastHit[32];
        bool inside, wantInside, lookingBack;

        // Looking back is over the top of where they were looking, which is as it was when they let go.
        float ViewYaw => lookingBack ? 180f : yaw;
        float ViewPitch => lookingBack ? 0f : pitch;

        void Awake()
        {
            all.Add(this);
            lens = GetComponent<Camera>();
        }

        void OnDisable()
        {
            LookAhead();
            FirstPerson.ReleaseMouse();
            if (lens != null) lens.fieldOfView = GameSettings.ThirdPersonFov; // or a player on foot would keep the wide one
        }

        void OnDestroy() => all.Remove(this);

        /// <summary>The camera watching this car on this machine, or null. Not one that is lent to a player on foot.</summary>
        public static FollowCamera Following(Rigidbody car) => all.Find(c => c.enabled && c.target == car);

        /// <summary>In first person, and not looking out through the windscreen.</summary>
        public bool LooksAside => inside && Mathf.Abs(ViewYaw) > 50f;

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
            inside = lookingBack = false;
            yaw = pitch = 0f;
            eyes.Reset();
        }

        /// <summary>The driver to look through the eyes of, if the player is driving and wants that.</summary>
        CarDriver Driver() =>
            wantInside && target != null && target.TryGetComponent(out CarDriver seat) && seat.Hips != null ? seat : null;

        void Update()
        {
            wantInside = target != null && FirstPerson.Wanted(); // or typing an address to join would switch it
            if (target == null) { FirstPerson.ReleaseMouse(); return; }
            var look = DriverControls.ReadLook(FirstPerson.HoldMouse());
            bool back = DriverControls.LookBackHeld;
            if (back != lookingBack)
            {
                lookingBack = back;
                // The other side of the car has its own hill and its own trees.
                room.Reset();
                raise = 0f;
            }
            if (back)
            {
                lastLook += Time.deltaTime; // or it would swing back to ahead while they aren't looking there
                return;
            }
            FirstPerson.Adjust(ref look);
            float turn = look.lookX * mouseDegreesPerPixel + look.stickX * stickDegreesPerSecond * Time.deltaTime;
            float tip = look.lookY * mouseDegreesPerPixel + look.stickY * stickDegreesPerSecond * 0.6f * Time.deltaTime;
            if (turn != 0f || tip != 0f) lastLook = Time.time;
            bool seated = Driver() != null;
            yaw = seated ? ViewMath.SeatYaw(yaw, turn) : ViewMath.Wrap(yaw + turn);
            pitch = seated ? ViewMath.SeatPitch(pitch - tip) : ViewMath.ChaseTip(pitch - tip, Mathf.Atan2(height - 1f, distance) * Mathf.Rad2Deg);
            if (!SettingsRules.Recentres(GameSettings.RecentreDelay, Time.time - lastLook) || velocity.sqrMagnitude < 9f) return;
            yaw = Mathf.MoveTowards(yaw, 0f, recentreSpeed * Time.deltaTime);
            pitch = Mathf.MoveTowards(pitch, 0f, recentreSpeed * 0.5f * Time.deltaTime);
        }

        /// <summary>True if it did, so there is no chasing to do.</summary>
        bool LookFromInside()
        {
            var seat = Driver();
            if (seat != null && !inside) yaw = pitch = 0f; // these were from behind the car
            FirstPerson.Show(lens, seat != null ? seat.driver : null);
            if (seat == null)
            {
                if (inside) { LookAhead(); SnapToTarget(); }
                return false;
            }
            inside = true;
            eyes.Place(transform, target.transform, seat.Hips.position, CarBody.ShapeOf(seat).eyeLift, ViewYaw, ViewPitch);
            return true;
        }

        void LateUpdate()
        {
            if (SpectateCamera.Watching) return;
            if (target == null) { FirstPerson.Show(lens, null); return; }

            // Velocity from movement rather than the Rigidbody, so it also works on network
            // clients where the car's body is kinematic.
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Vector3 targetNow = target.transform.position;
            // Put somewhere else, not driven there. A slow frame's real length counts, as the car catches up on all of it.
            if (jumps.Tick((targetNow - lastTargetPos).magnitude, Mathf.Max(dt, Time.unscaledDeltaTime)))
            {
                LookAhead();
                SnapToTarget();
            }
            else velocity = Vector3.Lerp(velocity, (targetNow - lastTargetPos) / dt, 1f - Mathf.Exp(-10f * dt));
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
            chase = Vector3.Lerp(chase, pos, 1f - Mathf.Exp(-positionSmoothing * Time.deltaTime));

            Vector3 middle = targetPos + Vector3.up;
            transform.position = KeepClear(middle, LookRound(middle), dt);
            // Looking to the side, the car stays in the middle of the picture.
            Vector3 lookAt = middle + vel * (lookAhead * Mathf.Clamp01(1f - Mathf.Abs(ViewYaw) / 90f));
            transform.rotation = Quaternion.LookRotation(lookAt - transform.position, Vector3.up);

            widening = ViewMath.Ease(widening, GameSettings.FovWidensWithSpeed ? ViewMath.Widening(vel.magnitude) : 0f, 3f, 3f, dt);
            if (lens != null) lens.fieldOfView = GameSettings.ThirdPersonFov + widening;
        }

        /// <summary>Where the driver has moved the camera to, round the car. Left alone it is where it was.</summary>
        Vector3 LookRound(Vector3 middle)
        {
            if (ViewYaw == 0f && ViewPitch == 0f) return chase;
            Vector3 away = chase - middle;
            float usual = Mathf.Asin(Mathf.Clamp(away.y / Mathf.Max(0.01f, away.magnitude), -1f, 1f)) * Mathf.Rad2Deg;
            Vector3 flat = Vector3.ProjectOnPlane(away, Vector3.up);
            flat = flat.sqrMagnitude > 0.01f ? flat.normalized : -heading;
            Quaternion level = Quaternion.AngleAxis(ViewYaw, Vector3.up) * Quaternion.LookRotation(-flat, Vector3.up);
            return middle + level * Quaternion.Euler(ViewMath.Elevate(usual, ViewPitch), 0f, 0f) * Vector3.back * away.magnitude;
        }

        /// <summary>
        /// Keeps the camera out of the scenery. Over the ground it is raised, as on a steep slope the hill behind the car
        /// is always in the way, and for anything else it comes nearer.
        /// </summary>
        Vector3 KeepClear(Vector3 middle, Vector3 at, float dt)
        {
            float need = Mathf.Clamp(GroundUnder(at, middle.y) + clearance * 2f - at.y, 0f, mostRaise);
            // Eased over bumps, but never so late that the hill gets in the way.
            raise = Mathf.Max(ViewMath.Ease(raise, need, 10f, 3f, dt), need - clearance * 0.8f);
            at += Vector3.up * raise;

            Vector3 from = middle, way = at - from;
            float free = Free(from, way);
            // The middle itself can be in the ground, with the car on its nose.
            for (int i = 0; i < 2 && free < 0f; i++)
            {
                from += Vector3.up * 0.8f;
                way = at - from;
                free = Free(from, way);
            }
            float wanted = way.magnitude;
            if (wanted < 0.01f) return at;
            float left = room.Tick(wanted, free < 0f ? wanted : free, dt);
            if (!room.Blocked) return at;
            Vector3 place = from + way / wanted * left;
            if (left >= closest) return place;
            Vector3 up = Vector3.up * (closest - left);
            float over = Free(place, up);
            return place + (over < 0f ? up : Vector3.ClampMagnitude(up, over));
        }

        /// <summary>How far the camera can go this way before it meets the scenery, or -1 if it is in it already.</summary>
        float Free(Vector3 from, Vector3 way)
        {
            float free = way.magnitude;
            if (free < 1e-4f) return free;
            // Unlike Physics.SphereCast, this one doesn't make the direction a unit long itself.
            int count = Physics.SphereCastNonAlloc(from, clearance, way / free, hits, free, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (!IsScenery(hits[i])) continue;
                if (hits[i].distance <= 0f) return -1f;
                free = Mathf.Min(free, hits[i].distance);
            }
            return free;
        }

        /// <summary>
        /// Everything that can move has a body: this car and any other, whoever and whatever is on them or tied to them, loose
        /// cargo and parts. The camera looks past all of those, or it would jump about.
        /// </summary>
        static bool IsScenery(RaycastHit hit) => hit.rigidbody == null;

        /// <summary>The height of the terrain below or above a place, or far down if there is none.</summary>
        float GroundUnder(Vector3 at, float carHeight)
        {
            float top = Mathf.Max(at.y, carHeight) + 30f, best = float.NegativeInfinity;
            int count = Physics.RaycastNonAlloc(new Vector3(at.x, top, at.z), Vector3.down, hits, 60f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (hits[i].collider is TerrainCollider) best = Mathf.Max(best, hits[i].point.y);
            return best;
        }

        public void SnapToTarget()
        {
            if (target == null) return;
            Vector3 f = Vector3.ProjectOnPlane(target.transform.forward, Vector3.up);
            heading = f.sqrMagnitude > 0.01f ? f.normalized : Vector3.forward;
            Vector3 targetPos = target.transform.position;
            lastTargetPos = targetPos;
            velocity = Vector3.zero;
            transform.position = chase = targetPos - heading * distance + Vector3.up * height;
            room.Reset();
            jumps.Reset();
            raise = 0f;
            transform.rotation = Quaternion.LookRotation(targetPos + Vector3.up - transform.position, Vector3.up);
        }
    }
}

using Downhill.Animation;
using Downhill.Cars;
using Downhill.Rules.Garage;
using UnityEngine;

namespace Downhill.Towing
{
    /// <summary>
    /// The winch mod's self-recovery. Pressing tow with no car in reach throws the hook at whatever is ahead (a tree,
    /// a boulder, or else the ground) and reels the car in. Pressing it again lets go. TowRope passes the button on.
    /// Only the machine simulating the car pulls. NetworkCar tells the others where the hook is.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class Winch : MonoBehaviour
    {
        [Tooltip("Length of the cable, metres.")]
        public float range = 18f;
        [Tooltip("Lets go this close to the hook, metres.")]
        public float stopShort = 2f;
        public float reelSpeed = 1.6f;
        [Tooltip("Hardest pull, N. The stock car weighs about 12000.")]
        public float strongestPull = 18000f;
        [Tooltip("Seconds to take up the slack.")]
        public float takeUp = 0.6f;

        public bool IsOut { get; private set; }
        /// <summary>Where the hook is, in the world.</summary>
        public Vector3 Hook { get; private set; }

        static readonly float[] Rises = { -25f, -12f, 0f, 12f, 25f, 40f };

        CarController car;
        CarFitter fitter;
        LineRenderer cable;
        ModelJoint drum;
        float outFor, reeled;

        void Awake()
        {
            car = GetComponent<CarController>();
            fitter = GetComponent<CarFitter>();
            foreach (var joint in GetComponentsInChildren<ModelJoint>(true))
                if (joint.name == "Drum") drum = joint;
        }

        void OnDestroy() { if (cable != null) Destroy(cable.gameObject); }

        bool IsFitted => fitter != null && fitter.IsReady && (fitter.Stats.quirks & CarQuirks.SelfRecovery) != 0;

        /// <summary>Throws the hook if the winch is fitted and there is something to catch.</summary>
        public bool TryHook()
        {
            if (!IsFitted || car.frontHitch == null) return false;
            Vector3 from = car.frontHitch.position;
            Vector3 ahead = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (ahead.sqrMagnitude < 0.01f) ahead = transform.up; // standing on its nose or tail
            ahead.Normalize();

            float best = float.NegativeInfinity;
            for (float aside = -50f; aside <= 50f; aside += 5f)
            foreach (float rise in Rises)
            {
                Vector3 way = Quaternion.AngleAxis(aside, Vector3.up) * Quaternion.AngleAxis(-rise, Vector3.Cross(Vector3.up, ahead)) * ahead;
                if (!Physics.Raycast(from, way, out var hit, range, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (hit.rigidbody != null || hit.distance < stopShort * 1.5f) continue; // it would come to us, or is no help
                float score = WinchMath.Score(aside, hit.distance, Mathf.Abs(hit.normal.y));
                if (score <= best) continue;
                best = score;
                Hook = hit.point;
            }
            if (float.IsNegativeInfinity(best)) return false;
            IsOut = true;
            outFor = 0f;
            return true;
        }

        public void Release() => IsOut = false;

        /// <summary>Network clients: show what the host's winch is doing.</summary>
        public void ShowRemote(bool isOut, Vector3 hook)
        {
            IsOut = isOut;
            Hook = hook;
        }

        void FixedUpdate()
        {
            if (!IsOut || !car.Simulate) return;
            Vector3 from = car.frontHitch.position, to = Hook - from;
            float distance = to.magnitude;
            // Also when the mod broke off, the driver got out, or the car fell further than the cable reaches.
            if (!IsFitted || car.Driverless || distance < stopShort || distance > range * 1.3f) { Release(); return; }

            outFor += Time.fixedDeltaTime;
            Vector3 way = to / distance;
            float pull = WinchMath.Pull(Vector3.Dot(car.Body.GetPointVelocity(from), way), reelSpeed, strongestPull);
            car.Body.AddForceAtPosition(way * pull * Mathf.Clamp01(outFor / takeUp), from);
        }

        void LateUpdate()
        {
            if (cable == null && IsOut) cable = MakeCable();
            if (cable != null) cable.enabled = IsOut;
            if (!IsOut || car.frontHitch == null) return;
            cable.SetPosition(0, car.frontHitch.position);
            cable.SetPosition(1, Hook);
            if (drum == null || drum.axes.Length == 0) return;
            reeled += reelSpeed * Time.deltaTime;
            drum.Set(-reeled / 0.115f * Mathf.Rad2Deg); // the size of the drum on the model
        }

        LineRenderer MakeCable()
        {
            // In the world, not on the car, so nothing that changes the car's shape touches it.
            var line = new GameObject(name + " winch cable").AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.widthMultiplier = 0.05f;
            line.positionCount = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (TryGetComponent(out TowRope rope) && rope.line != null) line.sharedMaterial = rope.line.sharedMaterial;
            return line;
        }
    }
}

using System;
using Downhill.Cars;
using UnityEngine;

namespace Downhill.Towing
{
    /// <summary>
    /// Every car carries a tow rope on its rear hitch. Pressing tow near another car's hitch
    /// ties them together with a slack, stretchy rope; pressing again lets go. The rope can
    /// snap under a big enough yank. With no car in reach, the button works the winch instead, if there is one.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class TowRope : MonoBehaviour
    {
        [Tooltip("How close our rear hitch must be to another car's hitch to tie on.")]
        public float attachRange = 4f;
        public float ropeLength = 6f;
        [Tooltip("Stretchiness once the rope is taut, N per metre. Lower is bouncier.")]
        public float ropeSpring = 25000f;
        public float ropeDamper = 1500f;
        [Tooltip("Force that snaps the rope. Infinity never snaps.")]
        public float breakForce = 160000f;

        [Header("Look")]
        public LineRenderer line;
        public int linePoints = 16;
        public float sagPerSlackMetre = 0.5f;

        CarController car;
        ConfigurableJoint joint;
        Transform otherHitch;

        /// <summary>Fired on the simulating machine when the rope ties on to another car.</summary>
        public event Action<CarController> Attached;
        /// <summary>Fired on the simulating machine when the rope snaps (not when let go on purpose).</summary>
        public event Action<CarController> Snapped;

        public CarController Towed { get; private set; }

        /// <summary>How near the rope is to snapping from its stretch alone, 1 being there. A full Tension01 is only about a tenth of the way.</summary>
        public float SnapShare => !IsAttached || otherHitch == null || car.rearHitch == null ? 0f
            : Mathf.Max(0f, Vector3.Distance(car.rearHitch.position, otherHitch.position) - ropeLength) * ropeSpring / breakForce;

        /// <summary>0 while slack, rising to 1 as the rope stretches past its length. Works on network clients too.</summary>
        public float Tension01
        {
            get
            {
                if (Towed == null || otherHitch == null || car.rearHitch == null) return 0f;
                float stretch = Vector3.Distance(car.rearHitch.position, otherHitch.position) - ropeLength;
                return Mathf.Clamp01(stretch / Mathf.Max(0.05f, ropeLength * 0.1f));
            }
        }
        /// <summary>The hitch on the towed car that the rope is tied to.</summary>
        public Transform TowedHitch => otherHitch;
        /// <summary>True while tied, including a rope shown on a network client (where there is no joint).</summary>
        public bool IsAttached => Towed != null;

        void Awake()
        {
            car = GetComponent<CarController>();
            if (line != null) line.enabled = false;
        }

        void OnEnable() => car.TowToggleRequested += Toggle;
        void OnDisable() => car.TowToggleRequested -= Toggle;

        public void Toggle()
        {
            bool winch = TryGetComponent(out Winch w);
            if (IsAttached) Detach();
            else if (winch && w.IsOut) w.Release();
            else if (!TryAttach() && winch) w.TryHook();
        }

        public bool TryAttach()
        {
            if (!FindHitch(out var other, out var hitch)) return false;
            Attach(other, hitch);
            return true;
        }

        /// <summary>The nearest hitch on another car that the rope could be tied to from here. Works on network clients too.</summary>
        public bool FindHitch(out CarController best, out Transform bestHitch)
        {
            best = null;
            bestHitch = null;
            if (car.rearHitch == null) return false;
            Vector3 from = car.rearHitch.position;
            float bestDist = attachRange;
            foreach (var other in CarController.All)
            {
                if (other == car || IsAlreadyTiedTo(other)) continue;
                for (int i = 0; i < 2; i++)
                {
                    var hitch = i == 0 ? other.frontHitch : other.rearHitch;
                    if (hitch == null) continue;
                    float d = Vector3.Distance(from, hitch.position);
                    if (d < bestDist) { bestDist = d; best = other; bestHitch = hitch; }
                }
            }
            return best != null;
        }

        bool IsAlreadyTiedTo(CarController other)
        {
            var theirs = other.GetComponent<TowRope>();
            return theirs != null && theirs.Towed == car;
        }

        public void Attach(CarController other, Transform hitch)
        {
            Detach();

            joint = gameObject.AddComponent<ConfigurableJoint>();
            joint.connectedBody = other.Body;
            joint.autoConfigureConnectedAnchor = false;
            joint.anchor = transform.InverseTransformPoint(car.rearHitch.position);
            joint.connectedAnchor = other.transform.InverseTransformPoint(hitch.position);

            // A rope: free to swing and go slack, only resists past its length.
            joint.xMotion = ConfigurableJointMotion.Limited;
            joint.yMotion = ConfigurableJointMotion.Limited;
            joint.zMotion = ConfigurableJointMotion.Limited;
            joint.angularXMotion = ConfigurableJointMotion.Free;
            joint.angularYMotion = ConfigurableJointMotion.Free;
            joint.angularZMotion = ConfigurableJointMotion.Free;
            joint.linearLimit = new SoftJointLimit { limit = ropeLength, bounciness = 0f, contactDistance = 0.5f };
            joint.linearLimitSpring = new SoftJointLimitSpring { spring = ropeSpring, damper = ropeDamper };
            joint.enableCollision = true;
            joint.breakForce = breakForce;
            joint.breakTorque = Mathf.Infinity;

            Towed = other;
            other.parked = other.Held = false; // let a wreck roll once it's on the rope
            otherHitch = hitch;
            if (line != null) line.enabled = true;
            Attached?.Invoke(other);
        }

        /// <summary>
        /// Network clients: draw a rope the host has tied, without a joint (the host simulates
        /// the physics). Pass null to clear it.
        /// </summary>
        public void ShowRemote(CarController other, Transform hitch)
        {
            if (joint != null) return; // the simulating machine owns the real rope
            Towed = other;
            otherHitch = other != null ? hitch : null;
            if (line != null) line.enabled = Towed != null;
        }

        void FixedUpdate()
        {
            // The towed car was destroyed (despawned, player left): a joint left behind would
            // pin this car to a point in the world.
            if (joint != null && (Towed == null || joint.connectedBody == null)) Detach();
        }

        /// <summary>Push changed rope settings onto a rope that's already tied.</summary>
        public void RefreshJoint()
        {
            if (joint == null) return;
            joint.linearLimit = new SoftJointLimit { limit = ropeLength, bounciness = 0f, contactDistance = 0.5f };
            joint.linearLimitSpring = new SoftJointLimitSpring { spring = ropeSpring, damper = ropeDamper };
            joint.breakForce = breakForce;
        }

        public void Detach()
        {
            Cut(joint);
            ClearState();
        }

        /// <summary>Another car's rope is tied to this one.</summary>
        public static bool IsTowed(CarController car)
        {
            foreach (var other in CarController.All)
                if (other != car && other.TryGetComponent(out TowRope rope) && rope.Towed == car) return true;
            return false;
        }

        /// <summary>Lets go of every rope tied to this car, its own and other cars'.</summary>
        public static void DetachAll(CarController car)
        {
            foreach (var other in CarController.All)
                if (other.TryGetComponent(out TowRope rope) && rope.IsAttached && (other == car || rope.Towed == car)) rope.Detach();
        }

        /// <summary>
        /// A joint for anything else that hangs from a hitch, which only pulls past the linearLimit the caller sets. It
        /// never breaks by itself, because Unity would tell a car's TowRope that its own rope had snapped.
        /// </summary>
        public static ConfigurableJoint Tie(Rigidbody on, Vector3 anchor, Rigidbody to, Transform hitch, float spring, float damper)
        {
            var joint = on.gameObject.AddComponent<ConfigurableJoint>();
            joint.connectedBody = to;
            joint.autoConfigureConnectedAnchor = false;
            joint.anchor = anchor;
            joint.connectedAnchor = to.transform.InverseTransformPoint(hitch.position);
            joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Limited;
            joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Free;
            joint.linearLimitSpring = new SoftJointLimitSpring { spring = spring, damper = damper };
            joint.enableCollision = true;
            joint.breakForce = joint.breakTorque = Mathf.Infinity;
            return joint;
        }

        /// <summary>A straight line between two points, looking like this car's rope.</summary>
        public static LineRenderer MakeLine(string name, CarController car, float width)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.widthMultiplier = width;
            line.positionCount = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (car.TryGetComponent(out TowRope rope) && rope.line != null) line.sharedMaterial = rope.line.sharedMaterial;
            return line;
        }

        /// <summary>
        /// Removes a rope's joint, or does nothing without one. Unity only destroys things at the end of the frame, so
        /// it is made to stop pulling first: whoever cuts it may be about to move the car a long way.
        /// </summary>
        public static void Cut(ConfigurableJoint joint)
        {
            if (joint == null) return;
            joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Free;
            Destroy(joint);
        }

        void ClearState()
        {
            joint = null;
            Towed = null;
            otherHitch = null;
            if (line != null) line.enabled = false;
        }

        // Unity calls this on the joint's GameObject when the rope snaps, then removes the joint.
        void OnJointBreak(float force)
        {
            Debug.Log($"{name}'s tow rope snapped ({force:F0} N)");
            CarController other = Towed;
            ClearState();
            Snapped?.Invoke(other);
        }

        void LateUpdate()
        {
            if (line == null || !IsAttached || otherHitch == null) return;

            Vector3 a = car.rearHitch.position;
            Vector3 b = otherHitch.position;
            float slack = Mathf.Max(0f, ropeLength - Vector3.Distance(a, b));
            float sag = slack * sagPerSlackMetre;

            line.positionCount = linePoints;
            for (int i = 0; i < linePoints; i++)
            {
                float t = i / (linePoints - 1f);
                line.SetPosition(i, Vector3.Lerp(a, b, t) + Vector3.down * sag * 4f * t * (1f - t));
            }
        }
    }
}

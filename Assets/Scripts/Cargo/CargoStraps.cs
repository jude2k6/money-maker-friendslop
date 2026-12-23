using System.Collections.Generic;
using Downhill.Cars;
using Downhill.Towing;
using UnityEngine;

namespace Downhill.Cargo
{
    /// <summary>
    /// Straps for cargo too big for one car, such as the log and the sofa: one from each end to a car's tow hitch. It
    /// stays a real body, hanging between the two. If they keep the straps taut it rides clear of the ground, and if
    /// they bunch up it drags and gets damaged. On one car it can only be dragged. WorldCargo adds this to what needs it.
    /// <para>
    /// The straps are soft joints, like the tow rope. A third joint ties the cars to each other, no longer than the
    /// item and both straps, so that hauling one car with the other doesn't go through something as light as a sofa.
    /// </para>
    /// The machine simulating the cars has the joints. Everywhere else NetworkCargo says what is tied to what.
    /// </summary>
    [RequireComponent(typeof(WorldCargo))]
    public class CargoStraps : MonoBehaviour
    {
        public const int Ends = 2;

        [Tooltip("How far a car's hitch can be from the end of the item, metres. The strap is then reeled in.")]
        public float reach = 4f;
        public float length = 0.6f;
        [Tooltip("How fast a new strap is reeled in, m/s.")]
        public float reelSpeed = 0.8f;
        [Tooltip("Stretchiness, N per metre. Enough to lift the item between two cars.")]
        public float spring = 14000f;
        public float damper = 900f;
        [Tooltip("Pull that makes a strap let go, N.")]
        public float strength = 160000f;

        sealed class Strap
        {
            public CarController car;
            public Transform hitch;
            public ConfigurableJoint joint;
            public float length;
            public LineRenderer line;
        }

        readonly Strap[] straps = { new Strap(), new Strap() };
        static readonly List<CargoStraps> all = new List<CargoStraps>();

        WorldCargo cargo;
        ConfigurableJoint between; // on the first strap's car

        void Awake() => cargo = GetComponent<WorldCargo>();
        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        void OnDestroy()
        {
            ReleaseAll();
            foreach (var s in straps) if (s.line != null) Destroy(s.line.gameObject);
        }

        /// <summary>The car on this end of the item, or null.</summary>
        public CarController CarAt(int end) => straps[end].car;
        public bool IsFrontHitch(int end) => straps[end].car != null && straps[end].hitch == straps[end].car.frontHitch;
        public bool IsOn(CarController car) => car != null && (straps[0].car == car || straps[1].car == car);
        public int Count => (straps[0].car != null ? 1 : 0) + (straps[1].car != null ? 1 : 0);

        /// <summary>Everything strapped to this car.</summary>
        public static List<CargoStraps> On(CarController car) => all.FindAll(s => s.IsOn(car));

        /// <summary>The middle of one end, in the item's own space. The ends are as far apart as it is long.</summary>
        Vector3 EndPoint(int end)
        {
            Vector3 size = cargo.Box.size;
            Vector3 along = size.x > size.z ? Vector3.right * size.x : Vector3.forward * size.z;
            return cargo.Box.center + along * (end == 0 ? -0.5f : 0.5f);
        }

        float ItemLength => Mathf.Max(cargo.Box.size.x, cargo.Box.size.z);

        /// <summary>Which end and which hitch a strap from this car would join, if any are near enough.</summary>
        public bool FindEnd(CarController car, out int end, out Transform hitch)
        {
            end = 0;
            hitch = null;
            if (car == null || IsOn(car)) return false;
            float best = reach;
            for (int i = 0; i < Ends; i++)
            {
                if (straps[i].car != null) continue;
                Vector3 from = transform.TransformPoint(EndPoint(i));
                foreach (var h in new[] { car.frontHitch, car.rearHitch })
                {
                    if (h == null) continue;
                    float d = Vector3.Distance(from, h.position);
                    if (d >= best) continue;
                    best = d;
                    end = i;
                    hitch = h;
                }
            }
            return hitch != null;
        }

        /// <summary>Straps the nearest free end to this car. False if it is too far away or already on.</summary>
        public bool TryStrap(CarController car)
        {
            if (!cargo.IsLoose || !FindEnd(car, out int end, out var hitch)) return false;
            var s = straps[end];
            s.car = car;
            s.hitch = hitch;
            s.length = Mathf.Max(length, Vector3.Distance(transform.TransformPoint(EndPoint(end)), hitch.position));
            s.joint = Tie(cargo.Body, EndPoint(end), car.Body, hitch, spring, damper);
            SetLength(s.joint, s.length);
            TieCars();
            cargo.Body.WakeUp();
            return true;
        }

        /// <summary>Free to swing and turn, and only pulls once it is stretched past its length, as TowRope's does.</summary>
        static ConfigurableJoint Tie(Rigidbody on, Vector3 anchor, Rigidbody to, Transform hitch, float spring, float damper)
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
            // Never breaks by itself: Unity would tell the car's TowRope that its own rope had snapped. See Overloaded.
            joint.breakForce = joint.breakTorque = Mathf.Infinity;
            return joint;
        }

        static void SetLength(ConfigurableJoint joint, float metres) => joint.linearLimit = new SoftJointLimit { limit = metres, contactDistance = 0.1f };

        void TieCars()
        {
            if (between != null || straps[0].car == null || straps[1].car == null) return;
            var (a, b) = (straps[0], straps[1]);
            var rope = a.car.GetComponent<TowRope>();
            between = Tie(a.car.Body, a.car.transform.InverseTransformPoint(a.hitch.position), b.car.Body, b.hitch,
                rope != null ? rope.ropeSpring : 25000f, rope != null ? rope.ropeDamper : 1500f);
            SetLength(between, ItemLength + a.length + b.length);
        }

        /// <summary>Takes it off one car, and leaves it on the other.</summary>
        public void Release(CarController car)
        {
            for (int i = 0; i < Ends; i++) if (straps[i].car == car) Release(i);
        }

        public void ReleaseAll()
        {
            for (int i = 0; i < Ends; i++) Release(i);
        }

        void Release(int end)
        {
            var s = straps[end];
            TowRope.Cut(s.joint);
            TowRope.Cut(between);
            s.joint = between = null;
            s.car = null;
            s.hitch = null;
            if (cargo.Simulate && !cargo.Body.isKinematic) cargo.Body.WakeUp();
        }

        /// <summary>Network clients: draw what the host has tied, without joints.</summary>
        public void ShowRemote(int end, CarController car, bool front)
        {
            straps[end].car = car;
            straps[end].hitch = car == null ? null : front ? car.frontHitch : car.rearHitch;
        }

        void FixedUpdate()
        {
            if (!cargo.Simulate) return;
            for (int i = 0; i < Ends; i++)
            {
                var s = straps[i];
                if (s.joint == null) continue;
                // The car is gone, so its player left. A joint left behind would pin the item to a point in the world.
                if (s.car == null || s.joint.connectedBody == null || Overloaded(s.joint)) { Release(i); continue; }
                if (s.length <= length) continue;
                s.length = Mathf.MoveTowards(s.length, length, reelSpeed * Time.fixedDeltaTime);
                SetLength(s.joint, s.length);
                if (between != null) SetLength(between, ItemLength + straps[0].length + straps[1].length);
            }
            if (between != null && Overloaded(between)) ReleaseAll();
        }

        bool Overloaded(ConfigurableJoint joint) => joint.currentForce.sqrMagnitude > strength * strength;

        void LateUpdate()
        {
            for (int i = 0; i < Ends; i++)
            {
                var s = straps[i];
                bool on = s.car != null && s.hitch != null;
                if (s.line == null && on) s.line = MakeLine(s.car);
                if (s.line == null) continue;
                s.line.enabled = on;
                if (!on) continue;
                s.line.SetPosition(0, transform.TransformPoint(EndPoint(i)));
                s.line.SetPosition(1, s.hitch.position);
            }
        }

        LineRenderer MakeLine(CarController car)
        {
            var line = new GameObject(name + " strap").AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.widthMultiplier = 0.09f;
            line.positionCount = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (car.TryGetComponent(out TowRope rope) && rope.line != null) line.sharedMaterial = rope.line.sharedMaterial;
            return line;
        }
    }
}

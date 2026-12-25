using System.Collections.Generic;
using Downhill.Cars;
using Downhill.Towing;
using UnityEngine;

namespace Downhill.OnFoot
{
    /// <summary>
    /// Being dragged behind a car: a player on foot, or on a sled, holds the end of its tow rope. Like the tow rope it
    /// only pulls past its length, but much more softly, because it pulls on a person. PlayerWalker adds it. The
    /// machine simulating the cars has the joint, and NetworkWalker tells the rest who holds what.
    /// </summary>
    public class RopeGrab : MonoBehaviour
    {
        // Placeholders.
        const float GrabFrom = 2.5f, Length = 5f, Spring = 4000f, Damper = 400f;
        /// <summary>Stretched this much further than its length, it is out of their hands. Metres.</summary>
        const float Slips = 3f;
        const float Rest = 1.5f; // before they can grab again, so letting go near a car isn't grabbing it

        static readonly List<RopeGrab> all = new List<RopeGrab>();

        PlayerWalker walker;
        ConfigurableJoint joint;
        LineRenderer line;
        float limit, restUntil;

        /// <summary>The car whose rope they hold, or null.</summary>
        public CarController Car { get; private set; }
        public bool IsHeld => Car != null;

        void Awake() => walker = GetComponent<PlayerWalker>();
        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        void OnDestroy()
        {
            LetGo();
            if (line != null) Destroy(line.gameObject);
        }

        /// <summary>A car with a driver, whose rope isn't towing anything and is within reach.</summary>
        public CarController FindCar()
        {
            if (IsHeld || Time.time < restUntil || walker.Limp || walker.Hands.Held != null) return null;
            CarController best = null;
            float nearest = GrabFrom;
            foreach (var car in CarController.All)
            {
                if (!CanTow(car)) continue;
                float d = Vector3.Distance(car.rearHitch.position, transform.position + Vector3.up * 0.6f);
                if (d >= nearest) continue;
                nearest = d;
                best = car;
            }
            return best;
        }

        static bool CanTow(CarController car) =>
            car != null && car.rearHitch != null && !car.Driverless && car.TryGetComponent(out TowRope rope) && !rope.IsAttached
            && (!car.TryGetComponent(out CarDriver seat) || seat.Occupied); // nobody is in the wreck

        public void Grab(CarController car)
        {
            if (car == null || IsHeld || !walker.Simulate) return;
            bool riding = walker.Riding && walker.Mount is Sled;
            if (walker.Riding && !riding) return;
            Rigidbody body = riding ? walker.Mount.Body : walker.Body;
            Vector3 anchor = riding ? new Vector3(0f, 0.2f, walker.Mount.Reach) : Vector3.up;
            limit = Mathf.Max(Length, Vector3.Distance(body.transform.TransformPoint(anchor), car.rearHitch.position));
            joint = TowRope.Tie(body, anchor, car.Body, car.rearHitch, Spring, Damper);
            joint.linearLimit = new SoftJointLimit { limit = limit, contactDistance = 0.2f };
            Car = car;
        }

        public void LetGo()
        {
            if (joint != null) TowRope.Cut(joint);
            joint = null;
            if (Car != null) restUntil = Time.time + Rest;
            Car = null;
        }

        /// <summary>Everyone holding this car's rope lets go, because the car is about to be somewhere else.</summary>
        public static void LetGoOf(CarController car)
        {
            foreach (var grab in all) if (grab.Car == car) grab.LetGo();
        }

        /// <summary>Network clients: draw what the host says they hold.</summary>
        public void ShowRemote(CarController car)
        {
            if (Car != null && car == null) restUntil = Time.time + Rest;
            Car = car;
        }

        /// <summary>Where the rope ends, in their hands.</summary>
        public Vector3 HeldAt => walker.Riding ? transform.position + transform.up * 0.9f + transform.forward * 0.5f : transform.position + Vector3.up + transform.forward * 0.35f;

        /// <summary>The way it pulls them, where they are simulated: 1 long once it is stretched out, and nothing while it hangs loose.</summary>
        public Vector3 Pull
        {
            get
            {
                if (joint == null || Car == null) return Vector3.zero;
                const float loose = 0.7f; // share of its length
                Vector3 to = Car.rearHitch.position - HeldAt;
                return to.normalized * Mathf.InverseLerp(loose * limit, limit, to.magnitude);
            }
        }

        void FixedUpdate()
        {
            if (!walker.Simulate || joint == null && Car == null) return;
            // A joint whose car is gone would pin them to a point in the world.
            if (joint == null || joint.connectedBody == null || walker.Limp || !CanTow(Car)
                || Vector3.Distance(HeldAt, Car.rearHitch.position) > limit + Slips) LetGo();
        }

        void LateUpdate()
        {
            bool on = IsHeld && Car.rearHitch != null && !walker.Limp;
            if (line == null && on) line = TowRope.MakeLine(name + " rope", Car, 0.06f);
            if (line == null) return;
            line.enabled = on;
            if (!on) return;
            line.SetPosition(0, HeldAt);
            line.SetPosition(1, Car.rearHitch.position);
        }
    }
}

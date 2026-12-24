using System.Collections.Generic;
using Downhill.Cars;
using UnityEngine;

namespace Downhill.OnFoot
{
    /// <summary>
    /// People pushing one car by hand, or lifting it back onto its wheels. PlayerWalker adds it to a car the first time someone
    /// leans on it, on the machine simulating the cars and nowhere else. PushMath and Righting have the rules.
    /// <para>
    /// A parked car stays parked: it rolls only while and as far as it is pushed, so nobody can start one off down the hill.
    /// Lifters stand on the roof's side, and the car goes up and over away from them.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(50)] // once everyone has pushed, and the car has worked out its wheels
    public class CarPush : MonoBehaviour
    {
        struct Hands { public Vector3 way, at; public float effort; }

        readonly List<Hands> pushing = new List<Hands>(), lifting = new List<Hands>();
        readonly Righting righting = new Righting();
        CarController car;
        Vector3 over;  // level, the way the car goes when it is righted: where its wheels point
        float lowSide; // which side of the car is on the ground, -1 for its left

        /// <summary>The car is on its way up, or back down.</summary>
        public bool IsRighting => righting.Active;

        public static CarPush On(CarController car) => car.TryGetComponent(out CarPush push) ? push : car.gameObject.AddComponent<CarPush>();

        void Awake() => car = GetComponent<CarController>();

        /// <summary>Someone leans on the car in this tick.</summary>
        /// <param name="way">Level, towards the car.</param>
        /// <param name="effort">Share of their strength, 0 to 1.</param>
        /// <returns>They are lifting it, so their feet have to stay where they are.</returns>
        public bool Press(Vector3 way, Vector3 at, float effort)
        {
            var hands = new Hands { way = way, at = at, effort = effort };
            if (!righting.Active && !StartsRighting()) { pushing.Add(hands); return false; }
            // From the wheels' side it would come down on them.
            if (Vector3.Dot(way, over) < 0.6f) return false;
            lifting.Add(hands);
            return true;
        }

        bool StartsRighting()
        {
            Transform t = transform;
            if (!Righting.OnItsSide(t.up.y, t.right.y) || car.Body.linearVelocity.sqrMagnitude > 1f || car.Body.angularVelocity.sqrMagnitude > 1f) return false;
            over = Vector3.ProjectOnPlane(-t.up, Vector3.up).normalized;
            lowSide = t.right.y > 0f ? -1f : 1f;
            return true;
        }

        void FixedUpdate()
        {
            car.PushedAlong = 0;
            if (!car.Simulate || car.Body.isKinematic) righting.Stop();
            else if (righting.Active || lifting.Count > 0) Lift();
            else if (pushing.Count > 0) Roll();
            pushing.Clear();
            lifting.Clear();
        }

        void Roll()
        {
            var body = car.Body;
            bool onWheels = car.GroundedWheelCount >= 2;
            Vector3 ahead = transform.forward, all = Vector3.zero, at = Vector3.zero;
            float efforts = 0f;
            foreach (var p in pushing)
            {
                all += p.way * p.effort;
                at += p.at * p.effort;
                efforts += p.effort;
            }
            if (efforts <= 0f) return;
            at /= efforts;
            at += transform.up * Vector3.Dot(body.worldCenterOfMass - at, transform.up); // so that it doesn't tip the car

            if (!onWheels)
            {
                if (all.sqrMagnitude < 0.01f) return;
                Vector3 way = all.normalized;
                body.AddForceAtPosition(way * PushMath.Force(all.magnitude, Vector3.Dot(body.linearVelocity, way)), at);
                return;
            }
            // Wheels only roll one way. Sideways the tyres would hold it anyway, and mustn't let it creep.
            float force = PushMath.Force(Vector3.Dot(all, ahead), car.ForwardSpeed);
            if (car.parked)
            {
                force = PushMath.Parked(force, Vector3.Dot(Physics.gravity, ahead) * body.mass);
                car.PushedAlong = Mathf.Abs(force) > 1f ? (int)Mathf.Sign(force) : 0;
            }
            body.AddForceAtPosition(ahead * force, at);
        }

        void Lift()
        {
            var body = car.Body;
            Transform t = transform;
            Vector3 axis = Vector3.Dot(Vector3.Cross(t.up, Vector3.up), t.forward) < 0f ? -t.forward : t.forward;
            var shape = CarBody.ShapeOf(this);
            Vector3 edge = t.TransformPoint(new Vector3(lowSide * shape.boxes[0].width * 0.5f, shape.boxes[0].Bottom, 0f)); // what it turns over
            Vector3 arm = body.worldCenterOfMass - edge;
            arm -= axis * Vector3.Dot(arm, axis);
            int people = 0;
            foreach (var l in lifting) if (l.effort > 0.5f) people++;
            LookForPeople(shape, edge, out bool ahead, out bool under);
            float torque = righting.Tick(new TippedCar
            {
                angle = Mathf.Asin(Mathf.Clamp(t.up.y, -1f, 1f)) * Mathf.Rad2Deg, rate = Vector3.Dot(body.angularVelocity, axis),
                gravity = Vector3.Dot(arm, over) * body.mass * Physics.gravity.magnitude,
                inertia = body.inertiaTensor.z + body.mass * arm.sqrMagnitude, // CarLoad lines it up with the car
                wheelsDown = car.GroundedWheelCount, people = people, someoneAhead = ahead, someoneUnder = under,
            }, Time.fixedDeltaTime);
            // Only a turning force. The ground under the edge does the rest, and nothing can send the car off anywhere.
            if (torque != 0f) body.AddTorque(axis * torque);
        }

        /// <summary>Anyone where the car would come down, on foot or lying there. Those inside it don't count.</summary>
        void LookForPeople(BodyShape shape, Vector3 edge, out bool ahead, out bool under)
        {
            const float body = 0.3f;
            ahead = under = false;
            float tall = 0f;
            foreach (var box in shape.boxes) tall = Mathf.Max(tall, box.Top);
            foreach (var walker in PlayerWalker.All)
            {
                if (walker.Riding && walker.Mount is CarSeat) continue;
                Vector3 to = walker.transform.position - edge;
                float along = Vector3.Dot(to, transform.forward), across = Vector3.Dot(to, over);
                if (Mathf.Abs(to.y) > 3f || Mathf.Abs(along) > shape.boxes[0].length * 0.5f + body) continue;
                if (across > -body && across < tall + body) ahead = true;
                // How far the car reaches the other way, at their place along it. Lifters stand just beyond that.
                float reach = 0f;
                foreach (var box in shape.boxes)
                    if (along > box.Back - body && along < box.Front + body) reach = Mathf.Max(reach, box.Top - shape.boxes[0].Bottom);
                if (across <= -body && across > -reach - 0.1f) under = true;
            }
        }
    }
}

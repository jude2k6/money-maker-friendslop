using System.Collections.Generic;
using Downhill.Cars;
using UnityEngine;

namespace Downhill.OnFoot
{
    /// <summary>
    /// People pushing one car by hand. PlayerWalker adds it to a car the first time someone
    /// leans on it, on the machine simulating the cars and nowhere else. PushMath has the rules.
    /// <para>
    /// A parked car stays parked: it rolls only while and as far as it is pushed, so nobody can start one off down the hill.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(50)] // once everyone has pushed, and the car has worked out its wheels
    public class CarPush : MonoBehaviour
    {
        struct Hands { public Vector3 way, at; public float effort; }

        readonly List<Hands> pushing = new List<Hands>();
        CarController car;

        public static CarPush On(CarController car) => car.TryGetComponent(out CarPush push) ? push : car.gameObject.AddComponent<CarPush>();

        void Awake() => car = GetComponent<CarController>();

        /// <summary>Someone leans on the car in this tick.</summary>
        /// <param name="way">Level, towards the car.</param>
        /// <param name="effort">Share of their strength, 0 to 1.</param>
        public void Press(Vector3 way, Vector3 at, float effort) => pushing.Add(new Hands { way = way, at = at, effort = effort });

        void FixedUpdate()
        {
            car.PushedAlong = 0;
            if (car.Simulate && !car.Body.isKinematic && pushing.Count > 0) Roll();
            pushing.Clear();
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
    }
}

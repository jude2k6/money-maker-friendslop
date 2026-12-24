using System.Collections.Generic;
using Downhill.Rules;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// Everything on the car that isn't the car: mods and strapped-down cargo. Each has a weight and a
    /// place, and together they move the car's balance. Only the host's copy matters to the driving, since it runs the physics.
    /// Clients have the same mods and cargo in theirs, but not the people riding on the car.
    /// Don't add cargo that is loose in the car here: it already presses on it as a physics object.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class CarLoad : MonoBehaviour
    {
        readonly Dictionary<string, Weight> weights = new Dictionary<string, Weight>();
        CarController car;
        bool started, measured;
        Vector3 inertiaPerKg;

        public LoadBalance Balance { get; private set; }

        void Awake() => car = GetComponent<CarController>();

        void Start()
        {
            started = true;
            Refresh();
        }

        /// <summary>Adds an item or moves one that is already there. The key names it, for example "cargo/12".</summary>
        public void Set(string key, float kg, Vector3 localPosition)
        {
            weights[key] = new Weight(kg, localPosition.x, localPosition.y, localPosition.z);
            Refresh();
        }

        public void Remove(string key)
        {
            if (weights.Remove(key)) Refresh();
        }

        /// <summary>The car has another body, so its colliders spread the weight differently.</summary>
        public void Remeasure()
        {
            if (!measured) return;
            measured = false;
            car.Body.centerOfMass = car.centerOfMass;
            car.Body.ResetInertiaTensor();
            Refresh();
        }

        /// <summary>Works the balance out again. Call after changing the car's own mass or centre of mass.</summary>
        public void Refresh()
        {
            if (!started) return; // Start will do it, once Unity's own figures are ready to measure
            var body = car.Body;
            if (!measured)
            {
                // Unity's own figure for the empty car, turned to line up with the car's axes.
                Matrix4x4 r = Matrix4x4.Rotate(body.inertiaTensorRotation);
                Vector3 d = body.inertiaTensor;
                float About(int i) => r[i, 0] * r[i, 0] * d.x + r[i, 1] * r[i, 1] * d.y + r[i, 2] * r[i, 2] * d.z;
                inertiaPerKg = new Vector3(About(0), About(1), About(2)) / body.mass;
                measured = true;
            }

            Vector3 inertia = inertiaPerKg * car.emptyMass, centre = car.centerOfMass;
            var b = LoadBalance.Combine(new LoadBalance
            {
                mass = car.emptyMass, x = centre.x, y = centre.y, z = centre.z,
                inertiaX = inertia.x, inertiaY = inertia.y, inertiaZ = inertia.z,
            }, weights.Values);
            body.mass = b.mass;
            body.centerOfMass = new Vector3(b.x, b.y, b.z);
            body.inertiaTensor = new Vector3(b.inertiaX, b.inertiaY, b.inertiaZ);
            body.inertiaTensorRotation = Quaternion.identity;
            Balance = b;
            if (body.IsSleeping()) body.WakeUp(); // a parked car should sag when loaded
        }

        public string Describe()
        {
            var w = car.wheels;
            float front = Balance.FrontShare(w[0].localPosition.z, w[2].localPosition.z);
            float right = Balance.RightShare(w[1].localPosition.x);
            return $"{Balance.mass:0} kg, front {front:P0} / rear {1f - front:P0}, left {1f - right:P0} / right {right:P0}";
        }
    }
}

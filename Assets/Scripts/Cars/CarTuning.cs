using System;
using Downhill.Towing;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// A snapshot of the handling and tow rope numbers, so tuning done in play mode or in a
    /// Linux build can be saved as JSON and applied back to the car prefab.
    /// </summary>
    [Serializable]
    public class CarTuning
    {
        public const string FileName = "CarTuning.json";
        /// <summary>Copy kept in the project so the scene builder and version control pick it up.</summary>
        public const string ProjectPath = "Assets/Settings/" + FileName;

        [Header("Body")]
        public float mass = 1200f;
        public float centerOfMassHeight = 0.15f;

        [Header("Suspension")]
        public float restLength = 0.45f;
        public float springStiffness = 15000f;
        public float springDamping = 2200f;

        [Header("Engine and brakes")]
        public float motorForce = 9000f;
        public float maxSpeed = 30f;
        public float brakeForce = 14000f;
        public float rollingResistance = 0.05f;

        [Header("Grip")]
        public float lateralGrip = 9f;
        public float frictionCoefficient = 1.1f;
        public float handbrakeRearGrip = 0.3f;

        [Header("Steering")]
        public float maxSteerAngle = 32f;
        public float highSpeedSteerAngle = 10f;
        public float steerSpeed = 5f;

        [Header("Feel")]
        public float airControl = 2.5f;
        public float downforce = 0.1f;

        [Header("Tow rope")]
        public float ropeLength = 6f;
        public float ropeSpring = 25000f;
        public float ropeDamper = 1500f;
        public float ropeBreakForce = 160000f;
        public bool ropeUnbreakable;
        public float attachRange = 4f;

        public static CarTuning From(CarController car)
        {
            var t = new CarTuning
            {
                mass = car.emptyMass,
                centerOfMassHeight = car.centerOfMass.y,
                restLength = car.restLength,
                springStiffness = car.springStiffness,
                springDamping = car.springDamping,
                motorForce = car.motorForce,
                maxSpeed = car.maxSpeed,
                brakeForce = car.brakeForce,
                rollingResistance = car.rollingResistance,
                lateralGrip = car.lateralGrip,
                frictionCoefficient = car.frictionCoefficient,
                handbrakeRearGrip = car.handbrakeRearGrip,
                maxSteerAngle = car.maxSteerAngle,
                highSpeedSteerAngle = car.highSpeedSteerAngle,
                steerSpeed = car.steerSpeed,
                airControl = car.airControl,
                downforce = car.downforce,
            };
            var rope = car.GetComponent<TowRope>();
            if (rope != null)
            {
                t.ropeLength = rope.ropeLength;
                t.ropeSpring = rope.ropeSpring;
                t.ropeDamper = rope.ropeDamper;
                t.ropeUnbreakable = float.IsInfinity(rope.breakForce);
                t.ropeBreakForce = t.ropeUnbreakable ? 160000f : rope.breakForce;
                t.attachRange = rope.attachRange;
            }
            return t;
        }

        /// <summary>Apply to a car. Works at runtime (including on a rope already tied) and on prefabs in the editor.</summary>
        public void ApplyTo(CarController car)
        {
            var body = car.GetComponent<Rigidbody>();
            car.emptyMass = mass;
            car.centerOfMass = new Vector3(car.centerOfMass.x, centerOfMassHeight, car.centerOfMass.z);
            if (Application.isPlaying && car.TryGetComponent(out CarLoad load)) load.Refresh();
            else body.mass = mass;

            car.restLength = restLength;
            car.springStiffness = springStiffness;
            car.springDamping = springDamping;
            car.motorForce = motorForce;
            car.maxSpeed = maxSpeed;
            car.brakeForce = brakeForce;
            car.rollingResistance = rollingResistance;
            car.lateralGrip = lateralGrip;
            car.frictionCoefficient = frictionCoefficient;
            car.handbrakeRearGrip = handbrakeRearGrip;
            car.maxSteerAngle = maxSteerAngle;
            car.highSpeedSteerAngle = highSpeedSteerAngle;
            car.steerSpeed = steerSpeed;
            car.airControl = airControl;
            car.downforce = downforce;

            var rope = car.GetComponent<TowRope>();
            if (rope != null)
            {
                rope.ropeLength = ropeLength;
                rope.ropeSpring = ropeSpring;
                rope.ropeDamper = ropeDamper;
                rope.breakForce = ropeUnbreakable ? Mathf.Infinity : ropeBreakForce;
                rope.attachRange = attachRange;
                rope.RefreshJoint();
            }
        }

        public string ToJson() => JsonUtility.ToJson(this, true);

        public static CarTuning FromJson(string json)
        {
            var t = new CarTuning();
            JsonUtility.FromJsonOverwrite(json, t);
            return t;
        }

        /// <summary>Where a build saves tuning: ~/.config/unity3d/&lt;company&gt;/&lt;product&gt;/ on Linux.</summary>
        public static string PersistentPath => System.IO.Path.Combine(Application.persistentDataPath, FileName);
    }
}

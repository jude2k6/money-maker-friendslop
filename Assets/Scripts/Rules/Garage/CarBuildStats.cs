using System;
using System.Collections.Generic;

namespace Downhill.Rules.Garage
{
    /// <summary>Behaviour a mod adds that isn't a number. The driving code has to act on these.</summary>
    [Flags]
    public enum CarQuirks
    {
        None = 0,
        RocketMisfires = 1,
        CargoSnags = 2,
        SelfRecovery = 4,
    }

    /// <summary>
    /// How a car drives with its wheelbase and mods. The defaults are the stock medium car and match
    /// CarTuning; glue code should fill them from the real tuning before calling GarageRules.Stats.
    /// </summary>
    [Serializable]
    public class CarBuildStats
    {
        // Same names as CarTuning / CarController.
        public float mass = 1200f;
        public float centerOfMassHeight = 0.15f;
        public float restLength = 0.45f;
        public float springStiffness = 15000f;
        public float springDamping = 2200f;
        public float motorForce = 9000f;
        public float maxSpeed = 30f;
        public float brakeForce = 14000f;
        public float lateralGrip = 9f;
        public float frictionCoefficient = 1.1f;
        public float maxSteerAngle = 32f;
        public float highSpeedSteerAngle = 10f;
        public float steerSpeed = 5f;

        /// <summary>
        /// Heavy things the mods add or take out, and where. `mass` and `centerOfMassHeight` above are the
        /// car without them. Glue passes each one to CarLoad, which works out the balance.
        /// </summary>
        public List<Weight> weights = new List<Weight>();

        // Same names as CarDamage.
        public float damageMultiplier = 1f;
        public float axleResistance = 1f;

        // Nothing on the car reads these yet.

        /// <summary>Metres between the axles. There is no such field: it comes from the wheels' localPosition.z.</summary>
        public float wheelbase = 2.6f;
        /// <summary>Multiplies grip on gravel, mud and snow. The car doesn't know its surface yet.</summary>
        public float looseSurfaceGrip = 1f;
        /// <summary>1 is stock, lower tips over sooner. Partly covered by centerOfMassHeight.</summary>
        public float rolloverResistance = 1f;
        /// <summary>Multiplies pulling ability. TowRope.ropeSpring and breakForce are the closest fields.</summary>
        public float towStrength = 1f;
        /// <summary>Cargo slots, until the cargo rules settle what a car can carry.</summary>
        public int cargoCapacity = 2;

        public CarQuirks quirks;

        /// <summary>The build's mass and balance with its mods and no cargo.</summary>
        public LoadBalance Balance() => LoadBalance.Combine(new LoadBalance { mass = mass, y = centerOfMassHeight }, weights);

        public CarBuildStats Copy()
        {
            var copy = (CarBuildStats)MemberwiseClone();
            copy.weights = new List<Weight>(weights);
            return copy;
        }
    }
}

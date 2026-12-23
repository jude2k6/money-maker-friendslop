using System;

namespace Downhill.Rules.Garage
{
    public enum Wheelbase { Short, Medium, Long }

    /// <summary>Saved and sent by number, so only add to the end.</summary>
    public enum ModKind
    {
        RearBallast, FrontBallast, LiftKit, LoweredSuspension, RollCage, BigTires,
        CargoRack, ReinforcedAxles, Winch, StrippedInterior, RocketBooster,
    }

    /// <summary>Saved and sent by number, so only add to the end.</summary>
    public enum LoanerBody { MilkFloat, GolfCart, Hearse }

    /// <summary>Where a mod sits, which decides what hits can break it off. BoltedIn ones never come off.</summary>
    public enum ModMount { BoltedIn, Front, Rear, Roof }

    /// <summary>One mod in the catalogue: what it costs and what it does to the car, good and bad.</summary>
    public sealed class ModSpec
    {
        public ModKind kind;
        public string name;
        public int price;
        public bool cursed;
        public ModMount mount;
        public Action<CarBuildStats> apply;

        public ModSpec(ModKind kind, string name, int price, Action<CarBuildStats> apply, bool cursed = false, ModMount mount = ModMount.BoltedIn)
        {
            this.kind = kind;
            this.name = name;
            this.price = price;
            this.apply = apply;
            this.cursed = cursed;
            this.mount = mount;
        }
    }

    /// <summary>
    /// Every garage number. The spec fixes only modSlots, sellBackFraction and shedCapacity's 3-4 range;
    /// EVERY OTHER NUMBER HERE IS A PLACEHOLDER, never playtested.
    /// </summary>
    public class GarageConfig
    {
        public int modSlots = 2;
        /// <summary>The spec allows 3 or 4.</summary>
        public int shedCapacity = 4;
        public float sellBackFraction = 0.5f;

        // Placeholders from here down.

        /// <summary>How many scavenged wheels a player can have with them, and how many doors.</summary>
        public int mostSpares = 2;
        /// <summary>How loose a scavenged wheel or door is once it is on, 0..1. The garage can tighten it.</summary>
        public float spareLooseness = 0.5f;

        /// <summary>The spec allows a change at the base but names no price.</summary>
        public int wheelbasePrice = 0;

        /// <summary>Keep this at 1 or more, or patching up at camp first becomes a discount.</summary>
        public float campMarkup = 1.5f;
        /// <summary>A camp can only bring a part down to this much damage (0..1), however often it is visited.</summary>
        public float campDamageLeft = 0.4f;

        // Price of fixing each part from completely broken. Lighter damage costs proportionally less.
        public int axlePrice = 120;
        public int steeringPrice = 100;
        public int brakesPrice = 80;
        public int looseWheelPrice = 40;
        /// <summary>On top of looseWheelPrice, for a wheel that came off.</summary>
        public int missingWheelPrice = 60;
        public int windshieldPrice = 50;
        public int doorPrice = 40;
        /// <summary>On top of doorPrice, for each door that was torn off.</summary>
        public int missingDoorPrice = 30;
        /// <summary>On top of the part prices, to get a totalled car running again.</summary>
        public int totalledPrice = 200;

        /// <summary>One hit that changes the car's speed by this much, m/s, totals it. CarDamage's worst hit is 16, and top speed is 30.</summary>
        public float totalledByHit = 20f;
        /// <summary>Losing a wheel totals the car if this many are now gone. The spec lets a car limp home on three.</summary>
        public int totalledByWheelsLost = 2;
        /// <summary>How hard a hit (0..1, after damageMultiplier) must be to break a mod off the part of the car it lands on.</summary>
        public float modLossSeverity = 0.6f;

        /// <summary>
        /// Weights sit where the matching Mod*.fbx models do (Tools/blender/vehicles.py).
        /// Always applied in this order, so the slot a mod sits in never changes the result.
        /// Mass alone already makes a car slower to speed up, stop and tow, since the forces stay the same.
        /// </summary>
        public ModSpec[] mods =
        {
            new ModSpec(ModKind.RearBallast, "Rear-heavy ballast", 120, s =>
            {
                s.frictionCoefficient *= 1.15f;
                s.weights.Add(new Weight(200f, 0f, 1.2f, -1.55f));
                s.steerSpeed *= 0.85f;
                s.looseSurfaceGrip *= 0.85f;
            }, mount: ModMount.Rear),
            new ModSpec(ModKind.FrontBallast, "Front-heavy ballast", 120, s =>
            {
                s.maxSteerAngle *= 1.15f;
                s.steerSpeed *= 1.25f;
                s.weights.Add(new Weight(200f, 0f, 1.2f, 1.35f)); // the nosedive
            }, mount: ModMount.Front),
            new ModSpec(ModKind.LiftKit, "Lift kit", 180, s =>
            {
                s.restLength *= 1.4f;
                s.centerOfMassHeight += 0.15f;
                s.rolloverResistance *= 0.75f;
            }),
            new ModSpec(ModKind.LoweredSuspension, "Lowered suspension", 160, s =>
            {
                s.lateralGrip *= 1.2f;
                s.maxSpeed *= 1.08f;
                s.centerOfMassHeight -= 0.1f;
                s.rolloverResistance *= 1.2f;
                s.springStiffness *= 1.5f; // or the shorter spring bottoms out at rest
                s.restLength *= 0.65f; // the scraping
            }),
            new ModSpec(ModKind.RollCage, "Roll cage", 220, s =>
            {
                s.damageMultiplier *= 0.5f;
                s.weights.Add(new Weight(200f, 0f, 1f, -0.3f)); // high up, so it also leans more
                s.maxSpeed *= 0.92f;
            }),
            new ModSpec(ModKind.BigTires, "Big tires", 200, s =>
            {
                s.looseSurfaceGrip *= 1.4f;
                s.motorForce *= 0.85f;
                s.steerSpeed *= 0.7f;
                s.wheelRadius *= 1.2f; // the size of the model
            }),
            new ModSpec(ModKind.CargoRack, "Cargo rack", 150, s =>
            {
                s.cargoCapacity += 2;
                s.weights.Add(new Weight(40f, 0f, 1.75f, -0.3f));
                s.quirks |= CarQuirks.CargoSnags;
            }, mount: ModMount.Roof),
            new ModSpec(ModKind.ReinforcedAxles, "Reinforced axles", 180, s =>
            {
                s.axleResistance *= 3f;
                s.weights.Add(new Weight(60f, 0f, 0.1f, 0f));
                s.springStiffness *= 1.35f;
                s.springDamping *= 0.6f;
            }),
            new ModSpec(ModKind.Winch, "Winch", 200, s =>
            {
                s.towStrength *= 1.5f;
                s.quirks |= CarQuirks.SelfRecovery;
                s.weights.Add(new Weight(100f, 0f, 0.65f, 2.1f));
            }, mount: ModMount.Front),
            new ModSpec(ModKind.StrippedInterior, "Stripped interior", 140, s =>
            {
                s.weights.Add(new Weight(-250f, 0f, 0.6f, -0.3f));
                s.maxSpeed *= 1.08f;
                s.damageMultiplier *= 1.5f;
            }),
            new ModSpec(ModKind.RocketBooster, "Rocket booster", 400, s =>
            {
                s.maxSpeed *= 1.6f;
                s.motorForce *= 2f;
                s.weights.Add(new Weight(120f, 0f, 1.35f, -1.85f));
                s.quirks |= CarQuirks.RocketMisfires;
            }, cursed: true, mount: ModMount.Rear),
        };

        public ModSpec Find(ModKind kind) => Array.Find(mods, m => m.kind == kind);

        /// <summary>
        /// The mod a hit breaks off, or null. y and z are where it landed on the stock car, up and forward in metres.
        /// One at a time, so a single crash never strips a car.
        /// </summary>
        public ModKind? BrokenOff(CarBuild build, float y, float z, float severity)
        {
            if (!(severity >= modLossSeverity)) return null;
            foreach (var spec in mods)
            {
                bool hit = spec.mount == ModMount.Front && z > 0.8f || spec.mount == ModMount.Rear && z < -1.2f || spec.mount == ModMount.Roof && y > 1.3f;
                if (hit && build.Has(spec.kind)) return spec.kind;
            }
            return null;
        }

        /// <summary>How a car drives with this build. The stock car passed in isn't changed.</summary>
        public CarBuildStats Stats(CarBuild build, CarBuildStats stock)
        {
            var stats = stock.Copy();
            if (build.Loaner is LoanerBody body)
            {
                ApplyLoaner(body, stats);
                return stats;
            }
            ApplyWheelbase(build.Wheelbase, stats);
            foreach (var spec in mods)
                if (build.Has(spec.kind)) spec.apply(stats);
            return stats;
        }

        /// <summary>Medium is the stock car unchanged.</summary>
        public void ApplyWheelbase(Wheelbase wheelbase, CarBuildStats s)
        {
            if (wheelbase == Wheelbase.Short)
            {
                s.wheelbase *= 0.8f;
                s.maxSteerAngle *= 1.2f;
                s.highSpeedSteerAngle *= 1.4f; // twitchy at speed
                s.steerSpeed *= 1.2f;
                s.rolloverResistance *= 0.8f;
                s.cargoCapacity -= 1;
            }
            else if (wheelbase == Wheelbase.Long)
            {
                s.wheelbase *= 1.3f; // also what makes it bottom out on crests
                s.mass += 150f;
                s.maxSteerAngle *= 0.8f;
                s.highSpeedSteerAngle *= 0.8f;
                s.steerSpeed *= 0.85f;
                s.rolloverResistance *= 1.15f;
                s.towStrength *= 1.25f;
                s.cargoCapacity += 2;
            }
        }

        /// <summary>The wheelbases are the models', which don't stretch.</summary>
        public void ApplyLoaner(LoanerBody body, CarBuildStats s)
        {
            switch (body)
            {
                case LoanerBody.MilkFloat:
                    s.maxSpeed *= 0.7f;
                    s.motorForce *= 0.7f;
                    break;
                case LoanerBody.GolfCart:
                    s.mass *= 0.5f;
                    s.wheelbase = 1.8f;
                    s.maxSpeed *= 0.75f;
                    s.motorForce *= 0.5f;
                    s.springStiffness *= 0.5f;
                    s.springDamping *= 0.5f;
                    s.brakeForce *= 0.5f;
                    s.rolloverResistance *= 0.7f;
                    s.cargoCapacity -= 1;
                    break;
                case LoanerBody.Hearse:
                    s.mass += 400f;
                    s.wheelbase = 3.5f;
                    s.maxSteerAngle *= 0.75f;
                    s.lateralGrip *= 0.8f;
                    break;
            }
        }
    }
}

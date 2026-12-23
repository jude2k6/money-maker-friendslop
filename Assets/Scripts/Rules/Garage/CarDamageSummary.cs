using System;

namespace Downhill.Rules.Garage
{
    /// <summary>Things the garage can fix, each priced on its own line.</summary>
    public enum RepairPart
    {
        Axle, Steering, Brakes,
        WheelFL, WheelFR, WheelRL, WheelRR, // same order as CarDamageState's arrays
        Windshield,
        /// <summary>Doors, and the lids and bumpers too, which have no price of their own.</summary>
        Door,
        /// <summary>Getting a totalled car running again.</summary>
        Totalled,
    }

    /// <summary>
    /// Plain copy of a car's damage. The first five fields have the names and ranges of CarDamageState.
    /// CarDamageCopy copies it to and from the car, which has no totalled yet.
    /// </summary>
    [Serializable]
    public class CarDamageSummary
    {
        public const int WheelCount = 4;

        public float axleBend;
        public float steeringJam;
        public float brakeFade;
        public float[] wheelLoose = new float[WheelCount];
        public bool[] wheelDetached = new bool[WheelCount];

        public float windshieldSmashed;
        public float doorLoose;
        /// <summary>
        /// Which panels doorLoose is about, as CarDamageState's CarPanels bits. The rules only clear it, but
        /// without it a car would come back from the garage with a different door hanging off.
        /// </summary>
        public byte loosePanels;
        /// <summary>Doors torn right off, in the same bits. They are in loosePanels too.</summary>
        public byte tornPanels;
        public bool totalled;

        /// <summary>0 is fine, 1 is completely broken. Bad input from the physics side counts as in range.</summary>
        public float Severity(RepairPart part)
        {
            switch (part)
            {
                case RepairPart.Axle: return Clamp01(Math.Abs(axleBend));
                case RepairPart.Steering: return Clamp01(Math.Abs(steeringJam));
                case RepairPart.Brakes: return Clamp01(brakeFade);
                case RepairPart.Windshield: return Clamp01(windshieldSmashed);
                case RepairPart.Door: return Clamp01(doorLoose);
                case RepairPart.Totalled: return totalled ? 1f : 0f;
                default: return IsMissing(part) ? 1f : Clamp01(wheelLoose[Wheel(part)]);
            }
        }

        public bool IsMissing(RepairPart part) => MissingCount(part) > 0;

        /// <summary>How many of this part came off the car and have to be replaced. Only wheels and doors can.</summary>
        public int MissingCount(RepairPart part)
        {
            if (IsWheel(part)) return wheelDetached[Wheel(part)] ? 1 : 0;
            int count = 0;
            if (part == RepairPart.Door)
                for (int bits = tornPanels; bits != 0; bits &= bits - 1) count++;
            return count;
        }

        public static bool IsWheel(RepairPart part) => part >= RepairPart.WheelFL && part <= RepairPart.WheelRR;

        /// <summary>Lowers a part's damage to this severity. A bend keeps its side and missing wheels and doors go back on.</summary>
        internal void Repair(RepairPart part, float severity)
        {
            switch (part)
            {
                case RepairPart.Axle: axleBend = axleBend < 0f ? -severity : severity; break;
                case RepairPart.Steering: steeringJam = steeringJam < 0f ? -severity : severity; break;
                case RepairPart.Brakes: brakeFade = severity; break;
                case RepairPart.Windshield: windshieldSmashed = severity; break;
                case RepairPart.Door:
                    doorLoose = severity;
                    tornPanels = 0;
                    if (severity <= 0f) loosePanels = 0;
                    break;
                case RepairPart.Totalled: totalled = false; break;
                default:
                    wheelDetached[Wheel(part)] = false;
                    wheelLoose[Wheel(part)] = severity;
                    break;
            }
        }

        static int Wheel(RepairPart part) => part - RepairPart.WheelFL;

        /// <summary>NaN becomes 0.</summary>
        internal static float Clamp01(float v) => v > 0f ? Math.Min(v, 1f) : 0f;
    }
}

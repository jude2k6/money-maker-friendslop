using System;

namespace Downhill.Cars
{
    /// <summary>
    /// Persistent damage that changes how a car drives. Plain data, so it can be saved between
    /// stages and synced over the network later.
    /// </summary>
    [Serializable]
    public class CarDamageState
    {
        public const int WheelCount = 4;

        /// <summary>-1..1. The car pulls toward this side (negative is left) and crabs at speed.</summary>
        public float axleBend;

        /// <summary>-1..1. Steering toward this side is weak (positive means right turns are weak).</summary>
        public float steeringJam;

        /// <summary>0..1. Brakes lose strength, worst when pointing downhill.</summary>
        public float brakeFade;

        /// <summary>0..1 per wheel (FL, FR, RL, RR). Loose wheels wobble; a hit on a fully loose wheel knocks it off.</summary>
        public float[] wheelLoose = new float[WheelCount];

        public bool[] wheelDetached = new bool[WheelCount];

        /// <summary>Doors, lids and bumpers knocked loose. They flap about, and PanelEffects says what doors and the bonnet do to the driving.</summary>
        public CarPanels loosePanels;

        /// <summary>Doors torn right off. They count as loose too, because that is how they go back on at a camp.</summary>
        public CarPanels tornPanels;

        /// <summary>0..1. How much of the windshield is smashed, which blocks part of the driver's view.</summary>
        public float windshield;

        /// <summary>Goes up when a new car is given wheels or doors that were lost earlier. Then nobody should see them fly off again.</summary>
        internal byte restores;

        public void Repair()
        {
            loosePanels = tornPanels = CarPanels.None;
            windshield = 0f;
            axleBend = 0f;
            steeringJam = 0f;
            brakeFade = 0f;
            for (int i = 0; i < WheelCount; i++)
            {
                wheelLoose[i] = 0f;
                wheelDetached[i] = false;
            }
        }

        public void EnsureArrays()
        {
            if (wheelLoose == null || wheelLoose.Length != WheelCount) wheelLoose = new float[WheelCount];
            if (wheelDetached == null || wheelDetached.Length != WheelCount) wheelDetached = new bool[WheelCount];
        }

        public string Describe()
        {
            EnsureArrays();
            var s = new System.Text.StringBuilder();
            if (Math.Abs(axleBend) > 0.01f) s.AppendFormat("axle bent {0} {1:P0}  ", axleBend < 0 ? "L" : "R", Math.Abs(axleBend));
            if (Math.Abs(steeringJam) > 0.01f) s.AppendFormat("steering jammed {0} {1:P0}  ", steeringJam < 0 ? "L" : "R", Math.Abs(steeringJam));
            if (brakeFade > 0.01f) s.AppendFormat("brakes fading {0:P0}  ", brakeFade);
            string[] names = { "FL", "FR", "RL", "RR" };
            for (int i = 0; i < WheelCount; i++)
            {
                if (wheelDetached[i]) s.AppendFormat("{0} gone  ", names[i]);
                else if (wheelLoose[i] > 0.01f) s.AppendFormat("{0} loose {1:P0}  ", names[i], wheelLoose[i]);
            }
            var hanging = loosePanels & ~tornPanels;
            if (hanging != CarPanels.None) s.AppendFormat("loose: {0}  ", hanging);
            if (tornPanels != CarPanels.None) s.AppendFormat("torn off: {0}  ", tornPanels);
            if (windshield > 0.01f) s.AppendFormat("windshield smashed {0:P0}  ", windshield);
            return s.Length == 0 ? "no damage" : s.ToString();
        }
    }
}

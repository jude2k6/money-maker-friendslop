using System;
using Downhill.Rules.Garage;

namespace Downhill.Cars
{
    /// <summary>
    /// Copies damage between the car being driven and the garage's record of it: to the garage when a stage ends,
    /// and to the car when one starts or a repair is paid for. Both ways write into an existing object, because
    /// neither side holds everything: the car knows nothing of being totalled, and that must survive the trip.
    /// Lost mods aren't damage: CarFitter keeps count of those.
    /// </summary>
    public static class CarDamageCopy
    {
        const int PanelCount = 6;

        /// <summary>Updates the garage's record from the car. Leaves totalled alone.</summary>
        public static void ToSummary(CarDamageState car, CarDamageSummary garage)
        {
            car.EnsureArrays();
            garage.axleBend = Clamp(car.axleBend, -1f);
            garage.steeringJam = Clamp(car.steeringJam, -1f);
            garage.brakeFade = Clamp(car.brakeFade, 0f);
            garage.windshieldSmashed = Clamp(car.windshield, 0f);
            for (int i = 0; i < CarDamageState.WheelCount; i++)
            {
                garage.wheelLoose[i] = Clamp(car.wheelLoose[i], 0f);
                garage.wheelDetached[i] = car.wheelDetached[i];
            }

            // The garage prices all loose panels as one number, but a panel is only ever loose or not. So the
            // number only goes up when another panel has come loose or been torn off. Working it out afresh every time would
            // undo a camp's partial repair and charge for it again at the next one.
            CarPanels torn = car.tornPanels & CarPanels.Doors, loose = car.loosePanels | torn;
            bool worse = (loose & ~(CarPanels)garage.loosePanels) != 0 || (torn & ~(CarPanels)garage.tornPanels) != 0;
            if (loose == CarPanels.None) garage.doorLoose = 0f;
            else if (worse) garage.doorLoose = Math.Max(Clamp(garage.doorLoose, 0f), ShareLoose(loose));
            garage.loosePanels = (byte)loose;
            garage.tornPanels = (byte)torn;
        }

        /// <summary>Makes the car match the garage's record. The car can't show totalled yet.</summary>
        public static void ToCar(CarDamageSummary garage, CarDamageState car)
        {
            car.EnsureArrays();
            car.axleBend = Clamp(garage.axleBend, -1f);
            car.steeringJam = Clamp(garage.steeringJam, -1f);
            car.brakeFade = Clamp(garage.brakeFade, 0f);
            car.windshield = Clamp(garage.windshieldSmashed, 0f);
            bool restored = false;
            for (int i = 0; i < CarDamageState.WheelCount; i++)
            {
                restored |= garage.wheelDetached[i] && !car.wheelDetached[i];
                car.wheelLoose[i] = Clamp(garage.wheelLoose[i], 0f);
                car.wheelDetached[i] = garage.wheelDetached[i];
            }

            if (Clamp(garage.doorLoose, 0f) <= 0f) car.loosePanels = CarPanels.None;
            // Damage that didn't come from a car doesn't say which panel. Any will do, or it would be lost.
            else if (garage.loosePanels == 0) car.loosePanels = CarPanels.LeftDoor;
            else car.loosePanels = (CarPanels)garage.loosePanels & CarPanels.All;
            var torn = (CarPanels)garage.tornPanels & car.loosePanels & CarPanels.Doors;
            restored |= (torn & ~car.tornPanels) != 0;
            car.tornPanels = torn;
            if (restored) unchecked { car.restores++; }
        }

        static float ShareLoose(CarPanels panels)
        {
            int count = 0;
            for (int bits = (int)(panels & CarPanels.All); bits != 0; bits &= bits - 1) count++;
            return count / (float)PanelCount;
        }

        /// <summary>NaN becomes 0.</summary>
        static float Clamp(float v, float min) => float.IsNaN(v) ? 0f : Math.Min(Math.Max(v, min), 1f);
    }
}

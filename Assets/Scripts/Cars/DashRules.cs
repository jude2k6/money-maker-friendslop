using System;

namespace Downhill.Cars
{
    /// <summary>A light on the dashboard. On is for something that is simply switched on, the last two for something wrong.</summary>
    public enum DashLight { Off, On, Warn, Bad }

    /// <summary>
    /// What the dashboard makes of the state a car is in: when each light comes on, how steep it stands and what the rev
    /// counter says. CarReadings asks, and shows it to whatever draws a dashboard. Plain C#, so it is tested. The limits
    /// are placeholders.
    /// </summary>
    public static class DashRules
    {
        /// <summary>Damage smaller than this can't be felt. From the second on it is called bad. DamageWords goes by them too.</summary>
        public const float Least = 0.08f, Bad = 0.6f;
        /// <summary>Leaning over further than this, degrees, is worth a warning, and then a bad one.</summary>
        public const float LeansFar = 25f, LeansBadly = 40f;
        /// <summary>Where the needle is when idling, and where the red begins, 0..1.</summary>
        public const float Idle = 0.15f, Red = 0.88f;

        public static DashLight Light(float damage) => damage >= Bad ? DashLight.Bad : damage >= Least ? DashLight.Warn : DashLight.Off;

        public static DashLight Brakes(CarDamageState d) => Light(d.brakeFade);

        /// <summary>From where it can be heard to miss beats, and then to backfire. A wreck's has had it.</summary>
        public static DashLight Engine(float wear, bool wrecked) =>
            wrecked || wear >= EngineSound.BackfiresFrom ? DashLight.Bad : wear >= EngineSound.MissesFrom ? DashLight.Warn : DashLight.Off;

        /// <summary>The worst of the wheels. One that has gone is as bad as it gets.</summary>
        public static DashLight Wheels(CarDamageState d)
        {
            d.EnsureArrays();
            var worst = DashLight.Off;
            for (int i = 0; i < CarDamageState.WheelCount; i++)
            {
                var light = d.wheelDetached[i] ? DashLight.Bad : Light(d.wheelLoose[i]);
                if (light > worst) worst = light;
            }
            return worst;
        }

        /// <summary>Pulled, or holding the car where it stopped.</summary>
        public static DashLight Handbrake(Lamps lamps) => (lamps & (Lamps.Held | Lamps.Handbrake)) != 0 ? DashLight.On : DashLight.Off;
        public static DashLight Headlights(Lamps lamps) => (lamps & Lamps.Headlights) != 0 ? DashLight.On : DashLight.Off;
        public static DashLight Leaning(float roll) => Math.Abs(roll) >= LeansBadly ? DashLight.Bad : Math.Abs(roll) >= LeansFar ? DashLight.Warn : DashLight.Off;

        /// <summary>How steep the car stands, in degrees: positive with its nose up.</summary>
        /// <param name="forwardY">How far up its nose points: the y of its forward direction.</param>
        public static float Slope(float forwardY) => float.IsNaN(forwardY) ? 0f : (float)(Math.Asin(Math.Max(-1f, Math.Min(1f, forwardY))) * 180 / Math.PI);

        /// <summary>How far it leans over, in degrees: positive to the right, and 180 on its roof. 0 when it stands on its nose or tail, where it means nothing.</summary>
        /// <param name="rightY">The y of the direction to its right, and of its own up.</param>
        public static float Roll(float rightY, float upY) =>
            rightY * rightY + upY * upY < 0.01f || float.IsNaN(rightY + upY) ? 0f : (float)(Math.Atan2(-rightY, upY) * 180 / Math.PI);

        /// <summary>Follows a slope or a lean without the shaking of rough ground, and the short way round when it rolls over.</summary>
        public static float Follow(float shown, float now, float dt)
        {
            float apart = now - shown;
            if (float.IsNaN(apart)) return float.IsNaN(now) ? 0f : now;
            if (apart > 180f) apart -= 360f; else if (apart < -180f) apart += 360f;
            float to = shown + apart * (1f - (float)Math.Exp(-10f * Math.Max(0f, dt)));
            return to > 180f ? to - 360f : to < -180f ? to + 360f : to;
        }

        /// <summary>In words that fit on a gauge, such as "12° up".</summary>
        public static string SlopeWords(float slope) => Degrees(slope, "up", "down");
        public static string RollWords(float roll) => Degrees(roll, "right", "left");

        static string Degrees(float value, string positive, string negative)
        {
            int whole = (int)Math.Round(Math.Abs(value));
            return whole == 0 ? "level" : $"{whole}° {(value > 0f ? positive : negative)}";
        }

        /// <summary>Where the needle is, 0..1.</summary>
        /// <param name="revs">EngineSound's, where 0 is idling.</param>
        /// <param name="electric">It doesn't turn while the car stands still.</param>
        public static float Needle(bool turning, float revs, bool electric)
        {
            if (!turning) return 0f;
            float r = EngineSound.Clean(revs);
            return electric ? r : Idle + (1f - Idle) * r;
        }

        static readonly string[] Numbers = { "1", "2", "3", "4", "5", "6" }; // asked for on every repaint

        /// <summary>What the gear lever says: "-" with the engine off, "R", "D" for one that has no gears, or its number from 1.</summary>
        public static string Gear(bool turning, bool reversing, int gear, int gears) =>
            !turning ? "-" : reversing ? "R" : gears <= 1 ? "D" : Numbers[Math.Max(0, Math.Min(Numbers.Length - 1, gear))];
    }
}

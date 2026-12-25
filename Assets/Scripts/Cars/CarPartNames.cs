namespace Downhill.Cars
{
    /// <summary>
    /// What the parts and materials of a car model are called, for models whose CarParts doesn't point at them. Nothing
    /// else should look for a part of a car by its name. Plain C#, as the model checks and their tests go by it too.
    /// </summary>
    public static class CarPartNames
    {
        public const string DriverSeat = "DriverSeat", Pedals = "Pedals", SteeringWheel = "SteeringWheel", RadioLamp = "CBLamp", RadioMic = "CBMic";
        public const string LeftBeam = "LightPoint_L", RightBeam = "LightPoint_R", Windshield = "Windshield";
        public const string LeftDoor = "Door_L", RightDoor = "Door_R", Bonnet = "Bonnet", Boot = "Boot", FrontBumper = "Bumper_F", RearBumper = "Bumper_R";
        /// <summary>From the foot of the aerial to its tip.</summary>
        public static readonly string[] Aerial = { "Antenna", "Antenna2", "Antenna3" };

        /// <summary>On the mods. A spring's name ends in its wheel's.</summary>
        public const string WinchDrum = "Drum", RocketNozzle = "Nozzle", Spring = "Spring_";
        public static readonly string[] Wheels = { "FL", "FR", "RL", "RR" };

        /// <summary>How the names of the materials start.</summary>
        public const string Glass = "Glass", Headlight = "Headlight", Taillight = "Taillight";
    }
}

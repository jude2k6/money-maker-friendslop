using System;
using System.Collections.Generic;
using System.Linq;

namespace Downhill.EditorTools.Checks
{
    /// <summary>
    /// What the game counts on in each model: the parts it looks up by name, the materials it lights or paints, which
    /// way round it is, and roughly how big. Plain C#, so the tests hold the model files to it too.
    /// </summary>
    public static class ModelRules
    {
        /// <summary>A part's name and where it is in the model, x to the right and z forward.</summary>
        public readonly struct Place
        {
            public readonly string name;
            public readonly double x, y, z;
            public Place(string name, double x, double y, double z) => (this.name, this.x, this.y, this.z) = (name, x, y, z);
        }

        /// <summary>The bodies a car can have.</summary>
        public static readonly string[] Cars = { "JunkCar", "MilkFloat", "GolfCart", "Hearse" };
        static readonly string[] Animals = { "Goat", "Cow", "Pig" };

        static readonly string[] CarParts = { "SteeringWheel", "DriverSeat", "Pedals", "CBLamp", "CBMic", "LightPoint_L", "LightPoint_R", "Antenna", "Antenna2", "Antenna3", "Windshield" };
        static readonly string[] Panels = { "Door_L", "Door_R", "Bonnet", "Boot", "Bumper_F", "Bumper_R" };
        static readonly string[] AnimalParts = { "Neck", "Head", "Jaw", "Ear_L", "Ear_R", "Tail", "Leg_FL", "Leg_FR", "Leg_RL", "Leg_RR", "Shin_FL", "Shin_FR", "Shin_RL", "Shin_RR" };
        static readonly string[] PlayerParts =
        {
            "Hips", "Chest", "Head", "Jaw", "Arm_L", "Arm_R", "Forearm_L", "Forearm_R", "Hand_L", "Hand_R", "Leg_L", "Leg_R", "Shin_L", "Shin_R", "Foot_L", "Foot_R",
            "Hat_Crash", "Hat_Hard", "Hat_Bobble", "Hat_Cap", "Hat_Hair", // PlayerLook.HatParts
        };

        /// <summary>Parts that game code finds by name.</summary>
        public static IEnumerable<string> Parts(string model)
        {
            if (model == "JunkCar") return CarParts.Concat(Panels);
            if (Cars.Contains(model)) return CarParts;
            if (Animals.Contains(model)) return AnimalParts;
            switch (model)
            {
                case "Player": return PlayerParts;
                case "ModLiftKit": return new[] { "Spring_FL", "Spring_FR", "Spring_RL", "Spring_RR" };
                case "ModWinch": return new[] { "Drum" };
                case "ModRocketBooster": return new[] { "Nozzle" };
                case "LoggingTruck": return new[] { "Axle_F", "Axle_R", "LightPoint_L", "LightPoint_R" };
                case "Campfire": return new[] { "FlameBig", "FlameLeft", "FlameRight", "Stick" };
                default: return new string[0];
            }
        }

        /// <summary>Materials that game code finds by how their names start.</summary>
        public static IEnumerable<string> Materials(string model)
        {
            if (Cars.Contains(model)) return new[] { "Paint", "Headlight", "Taillight", "Glass" };
            if (model == "LoggingTruck") return new[] { "Headlight" };
            if (model == "Player") return new[] { "Outfit", "TeamScarf", "Skin", "Nose", "Hat", "Trim", "Gloves", "Boots" };
            return new string[0];
        }

        /// <summary>
        /// What is back to front or on the wrong side, in words. Only looks at models with parts that say which way
        /// they face. For signs and most props it takes an eye.
        /// </summary>
        public static List<string> FacingProblems(string model, IEnumerable<Place> places)
        {
            var at = new Dictionary<string, Place>();
            foreach (var p in places) at[p.name] = p;
            var wrong = new List<string>();
            void Say(bool ok, string what) { if (!ok) wrong.Add($"{model}: {what}"); }
            bool Both(string a, string b) => at.ContainsKey(a) && at.ContainsKey(b);

            foreach (var p in at.Values)
            {
                if (p.name.EndsWith("_L") && at.TryGetValue(p.name.Substring(0, p.name.Length - 2) + "_R", out var other))
                    Say(p.x < other.x, $"{p.name} is on the right");
                if (p.name.StartsWith("LightPoint_") || p.name == "Bumper_F") Say(p.z > 0, $"{p.name} is at the back");
            }
            if (Both("SteeringWheel", "DriverSeat")) Say(at["SteeringWheel"].z > at["DriverSeat"].z, "the steering wheel is behind the driver");
            if (Both("Pedals", "DriverSeat")) Say(at["Pedals"].z > at["DriverSeat"].z && at["Pedals"].y < at["DriverSeat"].y, "the pedals aren't down in front of the driver");
            if (Both("Bonnet", "Boot")) Say(at["Bonnet"].z > at["Boot"].z, "the bonnet is behind the boot");
            if (Animals.Contains(model) && Both("Head", "Tail")) Say(at["Head"].z > at["Tail"].z, "it walks backwards");
            if (model == "Player" && Both("Jaw", "Head")) Say(at["Jaw"].z > at["Head"].z, "it faces backwards");
            return wrong;
        }

        /// <summary>Whether a model is about life-size, in metres, or what is odd about it. Wide limits: this is for models 100 times too big or lying on their side.</summary>
        public static string SizeProblem(string category, string model, double width, double height, double length)
        {
            string size = $"{model} is {width:0.0#} wide, {height:0.0#} high and {length:0.0#} long";
            bool Is(double v, double low, double high) => v >= low && v <= high;
            bool ok;
            if (Cars.Contains(model)) ok = Is(width, 1.5, 2.6) && Is(height, 1.8, 4) && Is(length, 2.5, 6.5) && length > width;
            else if (model.StartsWith("Logging")) ok = Is(width, 2, 3.2) && Is(height, 2.5, 4.5) && Is(length, 5, 12);
            else if (model == "Wheel" || model == "ModBigTires") ok = Is(width, 0.15, 0.5) && Is(height, 0.55, 1) && Is(length, 0.55, 1);
            else if (category == "Characters") ok = Is(width, 0.4, 1.2) && Is(height, 1.4, 1.9) && Is(length, 0.25, 1);
            else if (model.StartsWith("Tree")) ok = Is(height, 4, 12) && height > width && height > length;
            else if (category == "Cargo" || category == "Rides") ok = Is(width, 0.1, 4.5) && Is(height, 0.05, 2.5) && Is(length, 0.1, 4.5);
            else ok = Is(width, 0.1, 20) && Is(height, 0.1, 10) && Is(length, 0.1, 20);
            return ok ? null : size;
        }

        /// <summary>References that may be empty in a saved scene or prefab, because something sets them in play.</summary>
        static readonly HashSet<string> MayBeEmpty = new HashSet<string>
        {
            "CarDebugHud.debugCar", // online, the player's own car once it spawns
            "FollowCamera.target",
        };

        /// <summary>Whether a script's reference has to be filled in. Fields are "Script.field".</summary>
        public static bool IsRequired(string script, string field) => !MayBeEmpty.Contains(script + "." + field);
    }
}

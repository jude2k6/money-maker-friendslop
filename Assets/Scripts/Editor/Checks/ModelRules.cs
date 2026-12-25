using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Cars;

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

        /// <summary>What a part of a car has to have, besides a place.</summary>
        public enum Need { Place, Look, Joint, Whip, Hinge }

        /// <summary>A part of a car or of its mods: today's name, what it is in words, and what goes wrong without it.</summary>
        public sealed class CarPart
        {
            public readonly string name, words, without;
            public readonly Need need;
            /// <summary>Only bodies with this panel need it.</summary>
            public readonly CarPanels panel;

            public CarPart(string name, string words, Need need, string without, CarPanels panel = CarPanels.None) =>
                (this.name, this.words, this.need, this.without, this.panel) = (name, words, need, without, panel);
        }

        /// <summary>What there is of a part, on a model.</summary>
        public struct Seen
        {
            /// <summary>There is something of that name, or something that CarParts points at.</summary>
            public bool there;
            /// <summary>It can be seen.</summary>
            public bool look;
            /// <summary>How many ways it can move, and how far the first goes: degrees, or metres for a slide.</summary>
            public int axes;
            public double widest;
        }

        /// <summary>In CarParts' order.</summary>
        public static readonly CarPart[] BodyParts =
        {
            new CarPart(CarPartNames.DriverSeat, "driver's seat", Need.Place, "nobody can be seen driving"),
            new CarPart(CarPartNames.Pedals, "pedals", Need.Place, "nobody can be seen driving"),
            new CarPart(CarPartNames.SteeringWheel, "steering wheel", Need.Joint, "it doesn't turn"),
            new CarPart(CarPartNames.RadioLamp, "CB radio lamp", Need.Look, "it doesn't light up"),
            new CarPart(CarPartNames.RadioMic, "CB hand mic", Need.Joint, "it isn't lifted to talk"),
            new CarPart(CarPartNames.LeftBeam, "left headlight position", Need.Place, "its beam starts from a guess"),
            new CarPart(CarPartNames.RightBeam, "right headlight position", Need.Place, "its beam starts from a guess"),
            new CarPart(CarPartNames.Windshield, "windscreen", Need.Look, "it can't be seen to break"),
            new CarPart(CarPartNames.Aerial[0], "foot of the aerial", Need.Whip, "it doesn't sway"),
            new CarPart(CarPartNames.Aerial[1], "middle of the aerial", Need.Whip, "it doesn't sway"),
            new CarPart(CarPartNames.Aerial[2], "tip of the aerial", Need.Whip, "it doesn't sway"),
            new CarPart(CarPartNames.LeftDoor, "left door", Need.Hinge, "it can't open, hang loose or come off", CarPanels.LeftDoor),
            new CarPart(CarPartNames.RightDoor, "right door", Need.Hinge, "it can't open, hang loose or come off", CarPanels.RightDoor),
            new CarPart(CarPartNames.Bonnet, "bonnet", Need.Hinge, "it can't come loose", CarPanels.Bonnet),
            new CarPart(CarPartNames.Boot, "boot lid", Need.Hinge, "it can't come loose", CarPanels.Boot),
            new CarPart(CarPartNames.FrontBumper, "front bumper", Need.Hinge, "it can't come loose", CarPanels.FrontBumper),
            new CarPart(CarPartNames.RearBumper, "rear bumper", Need.Hinge, "it can't come loose", CarPanels.RearBumper),
        };

        public static readonly CarPart[] ModParts =
        {
            new CarPart(CarPartNames.WinchDrum, "winch drum", Need.Joint, "it doesn't turn"),
            new CarPart(CarPartNames.RocketNozzle, "rocket nozzle", Need.Place, "there is no flame or roar"),
            new CarPart(CarPartNames.Spring + CarPartNames.Wheels[0], "front left lift spring", Need.Joint, "it doesn't follow its wheel"),
            new CarPart(CarPartNames.Spring + CarPartNames.Wheels[1], "front right lift spring", Need.Joint, "it doesn't follow its wheel"),
            new CarPart(CarPartNames.Spring + CarPartNames.Wheels[2], "rear left lift spring", Need.Joint, "it doesn't follow its wheel"),
            new CarPart(CarPartNames.Spring + CarPartNames.Wheels[3], "rear right lift spring", Need.Joint, "it doesn't follow its wheel"),
        };

        /// <summary>A door has to open this far for people to get in and out, in degrees.</summary>
        const double DoorOpens = 20;

        /// <summary>
        /// What is missing from a car, or from its mods, in words and with what goes wrong without it: "no left door hinge".
        /// </summary>
        /// <param name="panels">The panels this body should have (BodyShape).</param>
        /// <param name="find">What there is of a part, by its name in the lists above.</param>
        public static List<string> Missing(IEnumerable<CarPart> wanted, CarPanels panels, Func<string, Seen> find)
        {
            var wrong = new List<string>();
            foreach (var part in wanted)
            {
                if (part.panel != CarPanels.None && (panels & part.panel) == 0) continue;
                var seen = find(part.name);
                string joint = part.need == Need.Hinge ? "hinge" : "joint";
                if (!seen.there) wrong.Add($"no {part.words} ({part.name}), so {part.without}");
                else if (part.need == Need.Look && !seen.look) wrong.Add($"nothing to see of the {part.words} ({part.name}), so {part.without}");
                else if (part.need >= Need.Joint && seen.axes == 0) wrong.Add($"no {part.words} {joint} (a ModelJoint on {part.name}), so {part.without}");
                else if (part.need == Need.Whip && seen.axes != 2) wrong.Add($"the {part.words} ({part.name}) bends {seen.axes} way{(seen.axes == 1 ? "" : "s")} and needs 2, so {part.without}");
                else if (part.need >= Need.Joint && !(seen.widest > 0)) wrong.Add($"the {part.words} {joint} ({part.name}) has no room to move, so {part.without}");
                else if ((part.panel & CarPanels.Doors) != 0 && seen.widest <= DoorOpens) wrong.Add($"the {part.words} hinge ({part.name}) only opens {seen.widest:0}°, which nobody can get through");
            }
            return wrong;
        }

        /// <summary>What a car's materials are for, in words. Paint is always found by its name, as each panel has its own.</summary>
        public static List<string> MissingMaterials(bool paint, bool headlight, bool taillight, bool windscreen)
        {
            var wrong = new List<string>();
            if (!paint) wrong.Add("nothing to paint (a material called Paint)");
            if (!headlight) wrong.Add($"no headlight lens (a material called {CarPartNames.Headlight}), so its headlights don't glow");
            if (!taillight) wrong.Add($"no tail light lens (a material called {CarPartNames.Taillight}), so its tail and brake lights don't glow");
            if (!windscreen) wrong.Add($"no glass in the windscreen (a material called {CarPartNames.Glass}), so it can't be seen to break");
            return wrong;
        }

        /// <summary>Checked through CarParts on the car, not by name on the model.</summary>
        public static bool IsOnCar(string model) => Cars.Contains(model) || model == "ModLiftKit" || model == "ModWinch" || model == "ModRocketBooster";

        static readonly string[] AnimalParts = { "Neck", "Head", "Jaw", "Ear_L", "Ear_R", "Tail", "Leg_FL", "Leg_FR", "Leg_RL", "Leg_RR", "Shin_FL", "Shin_FR", "Shin_RL", "Shin_RR" };
        static readonly string[] PlayerParts =
        {
            "Hips", "Chest", "Head", "Jaw", "Arm_L", "Arm_R", "Forearm_L", "Forearm_R", "Hand_L", "Hand_R", "Leg_L", "Leg_R", "Shin_L", "Shin_R", "Foot_L", "Foot_R",
            "Hat_Crash", "Hat_Hard", "Hat_Bobble", "Hat_Cap", "Hat_Hair", // PlayerLook.HatParts
        };

        /// <summary>Parts that game code finds by name.</summary>
        public static IEnumerable<string> Parts(string model)
        {
            if (Cars.Contains(model)) return BodyParts.Where(p => p.panel == CarPanels.None || model == "JunkCar").Select(p => p.name);
            if (Animals.Contains(model)) return AnimalParts;
            switch (model)
            {
                case "Player": return PlayerParts;
                case "ModLiftKit": return CarPartNames.Wheels.Select(w => CarPartNames.Spring + w);
                case "ModWinch": return new[] { CarPartNames.WinchDrum };
                case "ModRocketBooster": return new[] { CarPartNames.RocketNozzle };
                case "LoggingTruck": return new[] { "Axle_F", "Axle_R", "LightPoint_L", "LightPoint_R" };
                case "Campfire": return new[] { "FlameBig", "FlameLeft", "FlameRight", "Stick" };
                default: return new string[0];
            }
        }

        /// <summary>Materials that game code finds by how their names start.</summary>
        public static IEnumerable<string> Materials(string model)
        {
            if (Cars.Contains(model)) return new[] { "Paint", CarPartNames.Headlight, CarPartNames.Taillight, CarPartNames.Glass };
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
            "CarParts.own", "CarParts.loaners", "CarParts.mods", // found by name then
        };

        /// <summary>Whether a script's reference has to be filled in. Fields are "Script.field".</summary>
        public static bool IsRequired(string script, string field) => !MayBeEmpty.Contains(script + "." + field);
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using Downhill.Rules.Garage;

namespace Downhill.Cars
{
    /// <summary>
    /// The measurements of one body a car can have: its player's own, or a loaner. Everything is in the car's own space,
    /// in metres, on the body as modelled: x to the right, y up from the ground it was modelled on, z forwards.
    /// <para>
    /// The game asks the car for them (CarBody.ShapeOf), which has them from a CarBodyData asset for each body. The
    /// numbers in here belong to the models in Tools/blender/vehicles.py. New assets start out with them, and they
    /// stand in for whatever an asset leaves out (<see cref="Checked"/>). Plain C#, so it is tested.
    /// </para>
    /// </summary>
    [Serializable]
    public sealed class BodyShape
    {
        /// <summary>A collider, always in the middle of the car's width.</summary>
        [Serializable]
        public struct Box
        {
            public string name;
            /// <summary>Its middle.</summary>
            public float y, z;
            public float width, height, length;

            public Box(string name, float y, float z, float width, float height, float length) =>
                (this.name, this.y, this.z, this.width, this.height, this.length) = (name, y, z, width, height, length);

            public float Top => y + height / 2f;
            public float Bottom => y - height / 2f;
            public float Front => z + length / 2f;
            public float Back => z - length / 2f;
        }

        /// <summary>The model's name in Assets/Art/Models/Vehicles.</summary>
        [NonSerialized] public string model;
        /// <summary>Where the axles are. The rear one is behind the middle, so below 0.</summary>
        public float frontAxle, rearAxle;
        /// <summary>From the middle to each wheel, and how high the springs are fixed to the body.</summary>
        public float wheelSide = 0.95f, wheelHeight = 0.5f;
        /// <summary>Colliders. The first is the body and the second the cabin, with anything else after.</summary>
        public Box[] boxes;
        /// <summary>Where ropes tie on.</summary>
        public float frontHitch, rearHitch, hitchHeight = 0.55f;
        /// <summary>Beside the seat, where the driver gets out.</summary>
        public float seat;
        /// <summary>There is a seat beside the driver's, just as far from the middle.</summary>
        public bool passengerSeat;
        /// <summary>How much higher than the model's eyes the first person view is, to see the road over the bonnet or under the windscreen's frame.</summary>
        public float eyeLift;
        /// <summary>From the middle of the steering wheel to the driver's hands.</summary>
        public float grip;
        /// <summary>Panels the model has, which can come loose. The loaners are all in one piece.</summary>
        public CarPanels panels;
        /// <summary>The right reversing lamp, just behind the rear panel. The left one mirrors it.</summary>
        public float lampX, lampY, lampZ;
        /// <summary>Someone standing further back than this is at the car's cargo.</summary>
        public float backLine;
        // Cargo has to be just clear of the colliders, so that an item coming loose doesn't start inside them.
        /// <summary>The place for cargo at the back: the bottom of the item, and its front edge. The golf cart has none.</summary>
        public float bootHeight, bootFront;
        /// <summary>The first place on the roof: the bottom of the item, and its middle.</summary>
        public float roofHeight, roofMiddle;
        /// <summary>The player's own body only: the back edge of the roof, where rows of cargo start.</summary>
        public float roofBack;
        /// <summary>The player's own body only: where the cabin ends, behind the doors. Another wheelbase mostly changes what is behind this.</summary>
        public float cabinEnd;

        /// <summary>Half the wheelbase.</summary>
        public float axle => (frontAxle - rearAxle) / 2f;

        /// <summary>The junk car. The only body that comes in other wheelbases, which StretchMap sees to.</summary>
        public static readonly BodyShape Own = new BodyShape
        {
            model = "JunkCar", frontAxle = 1.3f, rearAxle = -1.3f, frontHitch = 2.05f, rearHitch = -2.05f, seat = -0.1f, backLine = -1.2f, grip = 0.17f, eyeLift = 0.07f, panels = CarPanels.All, passengerSeat = true,
            boxes = new[] { new Box("Body", 0.65f, 0f, 1.8f, 0.7f, 3.9f), new Box("Cabin", 1.32f, -0.3f, 1.6f, 0.7f, 1.9f) },
            lampX = 0.55f, lampY = 0.8f, lampZ = -1.96f,
            bootHeight = 1.08f, bootFront = -1.28f, roofHeight = 1.7f, roofMiddle = -0.38f, roofBack = -1.22f, cabinEnd = -0.35f,
        };

        // In LoanerBody order. Cargo is clear of the milk bottle, the golf bags and the wreath.
        static readonly BodyShape[] loaners =
        {
            new BodyShape
            {
                model = "MilkFloat", frontAxle = 1.3f, rearAxle = -1.3f, frontHitch = 2.05f, rearHitch = -2.1f, seat = 0.9f, backLine = -1.2f, grip = 0.17f,
                boxes = new[]
                {
                    new Box("Body", 0.66f, -0.04f, 1.8f, 0.72f, 3.92f), new Box("Cabin", 1.55f, 1.2f, 1.6f, 1.06f, 1.24f),
                    new Box("Canopy", 2.02f, -0.17f, 1.8f, 0.14f, 3.6f),
                },
                lampX = 0.6f, lampY = 0.77f, lampZ = -1.96f,
                bootHeight = 2.13f, bootFront = -0.95f, roofHeight = 2.13f, roofMiddle = -0.5f,
            },
            new BodyShape
            {
                model = "GolfCart", frontAxle = 0.9f, rearAxle = -0.9f, frontHitch = 1.5f, rearHitch = -1.5f, seat = -0.3f, backLine = -0.9f, grip = 0.15f, eyeLift = -0.1f, passengerSeat = true,
                boxes = new[] { new Box("Body", 0.6f, 0f, 1.3f, 0.6f, 2.8f), new Box("Cabin", 1.5f, -0.2f, 1.3f, 1.24f, 1.4f) },
                lampX = 0.26f, lampY = 0.7f, lampZ = -1.34f,
                roofHeight = 2.16f, roofMiddle = -0.22f,
            },
            new BodyShape
            {
                model = "Hearse", frontAxle = 1.75f, rearAxle = -1.75f, frontHitch = 2.65f, rearHitch = -2.7f, seat = 0.4f, backLine = -1.9f, grip = 0.14f, eyeLift = 0.07f, passengerSeat = true,
                boxes = new[] { new Box("Body", 0.65f, -0.04f, 1.8f, 0.7f, 5.1f), new Box("Cabin", 1.36f, -0.75f, 1.6f, 0.76f, 3.3f) },
                lampX = 0.6f, lampY = 0.72f, lampZ = -2.555f,
                bootHeight = 1.78f, bootFront = -1.5f, roofHeight = 1.78f, roofMiddle = -0.2f,
            },
        };

        /// <summary>The numbers for today's models, whatever the assets say. The game asks CarBody instead.</summary>
        public static BodyShape Of(LoanerBody body) => loaners[(int)body];
        public static BodyShape Of(CarBuild build) => build.Loaner is LoanerBody body ? Of(body) : Own;
        /// <summary>Null is the player's own.</summary>
        public static BodyShape Of(LoanerBody? body) => body is LoanerBody loaner ? Of(loaner) : Own;

        /// <summary>One of its own, to change.</summary>
        public BodyShape Copy()
        {
            var copy = (BodyShape)MemberwiseClone();
            copy.boxes = (Box[])boxes?.Clone();
            return copy;
        }

        /// <summary>No car is longer than this from its middle, or as tall, in metres.</summary>
        const float Most = 10f;

        /// <summary>
        /// A copy that is safe to drive: whatever is missing or makes no sense is taken from the usual numbers instead, and
        /// said in words. A 0 counts as missing where it can't be meant.
        /// </summary>
        /// <param name="usual">The same body from <see cref="Of(LoanerBody?)"/>. What it doesn't use isn't asked for.</param>
        public BodyShape Checked(BodyShape usual, List<string> wrong)
        {
            var safe = Copy();
            safe.model = string.IsNullOrEmpty(model) ? usual.model : model;
            bool Wrong(string what) { wrong.Add(what); return false; }
            bool Is(float v, float low, float high, string what)
            {
                if (v == 0f || float.IsNaN(v)) return Wrong("no " + what);
                return v >= low && v <= high || Wrong($"the {what} makes no sense ({Say(v)})");
            }

            // Together, as half of one car and half of another would be neither.
            if (!(Is(frontAxle, 0.1f, Most, "front axle position") & Is(rearAxle, -Most, -0.1f, "rear axle position"))) (safe.frontAxle, safe.rearAxle) = (usual.frontAxle, usual.rearAxle);
            if (!Is(wheelSide, 0.1f, 3f, "distance from the middle to the wheels")) safe.wheelSide = usual.wheelSide;
            if (!Is(wheelHeight, 0.05f, 3f, "height for the springs")) safe.wheelHeight = usual.wheelHeight;

            bool solid = boxes != null && boxes.Length >= 2 || Wrong(boxes == null || boxes.Length == 0 ? "no collider boxes" : "only one collider box, and it needs one for the body and one for the cabin");
            for (int i = 0; solid && i < boxes.Length; i++)
            {
                var b = boxes[i];
                string name = $"collider box {i + 1}{(string.IsNullOrEmpty(b.name) ? "" : $" ({b.name})")}";
                if (!(b.width > 0f && b.height > 0f && b.length > 0f)) solid = Wrong(name + " has no size");
                else if (!(b.width <= Most && b.height <= Most && b.length <= 2f * Most && Math.Abs(b.y) <= Most && Math.Abs(b.z) <= Most)) solid = Wrong(name + " is far too big, or nowhere near the car");
            }
            if (!solid) safe.boxes = (Box[])usual.boxes.Clone();
            float front = safe.boxes[0].Front, back = safe.boxes[0].Back;

            if (!Is(frontHitch, 0.1f, Most, "front hitch position")) safe.frontHitch = usual.frontHitch;
            else if (frontHitch <= front) Wrong("the front hitch is inside the body's box, so ropes tie on in there");
            if (!Is(rearHitch, -Most, -0.1f, "rear hitch position")) safe.rearHitch = usual.rearHitch;
            else if (rearHitch >= back) Wrong("the rear hitch is inside the body's box, so ropes tie on in there");
            if (!Is(hitchHeight, 0.05f, 3f, "hitch height")) safe.hitchHeight = usual.hitchHeight;

            // 0 is a good place for a seat.
            if (!(seat > back && seat < front)) { Wrong($"the seat is outside the body ({Say(seat)})"); safe.seat = usual.seat; }
            if (!(Math.Abs(eyeLift) <= 1f)) { Wrong($"the eye lift makes no sense ({Say(eyeLift)})"); safe.eyeLift = usual.eyeLift; }
            if (!Is(grip, 0.02f, 0.5f, "size for the steering wheel (grip)")) safe.grip = usual.grip;
            if ((panels & ~CarPanels.All) != 0) safe.panels &= CarPanels.All; // Unity's "Everything" sets every bit
            if (!(Is(lampX, 0.01f, 3f, "distance from the middle to the reversing lamps") & Is(lampY, 0.05f, Most, "height for the reversing lamps") & Is(lampZ, -Most, -0.1f, "position along the car for the reversing lamps")))
                (safe.lampX, safe.lampY, safe.lampZ) = (usual.lampX, usual.lampY, usual.lampZ);

            if (!Is(backLine, -Most, -0.1f, "back line")) safe.backLine = usual.backLine;
            else if (backLine <= back) Wrong("the back line is behind the car, so its cargo can only be reached from further back");
            if (usual.bootHeight != 0f && !(Is(bootHeight, 0.1f, Most, "height for cargo at the back") & Is(bootFront, -Most, -0.1f, "front edge for cargo at the back"))) (safe.bootHeight, safe.bootFront) = (usual.bootHeight, usual.bootFront);
            if (!Is(roofHeight, 0.1f, Most, "roof height for cargo")) safe.roofHeight = usual.roofHeight;
            if (!(Math.Abs(roofMiddle) <= Most)) { Wrong($"the middle of the roof makes no sense ({Say(roofMiddle)})"); safe.roofMiddle = usual.roofMiddle; }
            if (usual.roofBack != 0f && !Is(roofBack, -Most, -0.1f, "back edge of the roof")) safe.roofBack = usual.roofBack;
            if (usual.cabinEnd != 0f && !Is(cabinEnd, safe.rearAxle, safe.frontAxle, "place where the cabin ends")) safe.cabinEnd = usual.cabinEnd;
            return safe;
        }

        static string Say(float v) => v.ToString("0.##", CultureInfo.InvariantCulture) + " m";
    }
}

using Downhill.Rules.Garage;

namespace Downhill.Cars
{
    /// <summary>
    /// The measurements of each body a car can have: its player's own, or a loaner. They come from the models in
    /// Tools/blender/vehicles.py. Everything is in the car's own space, in metres, on the body as modelled.
    /// The prefab builder makes the colliders from these too. Plain C#, so it is tested.
    /// </summary>
    public sealed class BodyShape
    {
        public readonly struct Box
        {
            public readonly string name;
            public readonly float y, z, width, height, length;

            public Box(string name, float y, float z, float width, float height, float length) =>
                (this.name, this.y, this.z, this.width, this.height, this.length) = (name, y, z, width, height, length);

            public float Top => y + height / 2f;
            public float Bottom => y - height / 2f;
            public float Front => z + length / 2f;
            public float Back => z - length / 2f;
        }

        public const float HitchHeight = 0.55f;

        /// <summary>The model's name in Assets/Art/Models/Vehicles.</summary>
        public string model;
        /// <summary>Half the wheelbase. Every body has its middle halfway between the axles.</summary>
        public float axle;
        /// <summary>Colliders. The first is the body and the second the cabin, with anything else after.</summary>
        public Box[] boxes;
        public float frontHitch, rearHitch;
        /// <summary>Beside the seat, where the driver gets out.</summary>
        public float seat;
        /// <summary>Someone standing further back than this is at the car's cargo.</summary>
        public float backLine;
        /// <summary>From the middle of the steering wheel to the driver's hands.</summary>
        public float grip;
        /// <summary>How much higher than the model's eyes the first person view is, to see the road over the bonnet or under the windscreen's frame.</summary>
        public float eyeLift;
        /// <summary>There is a seat beside the driver's, just as far from the middle.</summary>
        public bool passengerSeat;
        /// <summary>Panels the model has, which can come loose. The loaners are all in one piece.</summary>
        public CarPanels panels;

        /// <summary>The junk car. The only body that comes in other wheelbases, which StretchMap sees to.</summary>
        public static readonly BodyShape Own = new BodyShape
        {
            model = "JunkCar", axle = 1.3f, frontHitch = 2.05f, rearHitch = -2.05f, seat = -0.1f, backLine = -1.2f, grip = 0.17f, eyeLift = 0.07f, panels = CarPanels.All, passengerSeat = true,
            boxes = new[] { new Box("Body", 0.65f, 0f, 1.8f, 0.7f, 3.9f), new Box("Cabin", 1.32f, -0.3f, 1.6f, 0.7f, 1.9f) },
        };

        // In LoanerBody order.
        static readonly BodyShape[] loaners =
        {
            new BodyShape
            {
                model = "MilkFloat", axle = 1.3f, frontHitch = 2.05f, rearHitch = -2.1f, seat = 0.9f, backLine = -1.2f, grip = 0.17f,
                boxes = new[]
                {
                    new Box("Body", 0.66f, -0.04f, 1.8f, 0.72f, 3.92f), new Box("Cabin", 1.55f, 1.2f, 1.6f, 1.06f, 1.24f),
                    new Box("Canopy", 2.02f, -0.17f, 1.8f, 0.14f, 3.6f),
                },
            },
            new BodyShape
            {
                model = "GolfCart", axle = 0.9f, frontHitch = 1.5f, rearHitch = -1.5f, seat = -0.3f, backLine = -0.9f, grip = 0.15f, eyeLift = -0.1f, passengerSeat = true,
                boxes = new[] { new Box("Body", 0.6f, 0f, 1.3f, 0.6f, 2.8f), new Box("Cabin", 1.5f, -0.2f, 1.3f, 1.24f, 1.4f) },
            },
            new BodyShape
            {
                model = "Hearse", axle = 1.75f, frontHitch = 2.65f, rearHitch = -2.7f, seat = 0.4f, backLine = -1.9f, grip = 0.14f, eyeLift = 0.07f, passengerSeat = true,
                boxes = new[] { new Box("Body", 0.65f, -0.04f, 1.8f, 0.7f, 5.1f), new Box("Cabin", 1.36f, -0.75f, 1.6f, 0.76f, 3.3f) },
            },
        };

        public static BodyShape Of(LoanerBody body) => loaners[(int)body];
        public static BodyShape Of(CarBuild build) => build.Loaner is LoanerBody body ? Of(body) : Own;
    }
}

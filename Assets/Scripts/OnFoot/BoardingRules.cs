namespace Downhill.OnFoot
{
    /// <summary>A place on a car for a player.</summary>
    public enum CarPlace { None, Wheel, Passenger, Roof }

    /// <summary>What a car has to offer someone beside it or on it.</summary>
    public struct BoardingOffer
    {
        public bool wrecked, isOwner;
        /// <summary>The car's speed, and the speed above which getting out ends in a tumble, m/s.</summary>
        public float speed, tumbleSpeed;
        /// <summary>Whether each place is free. False too if the car doesn't have it.</summary>
        public bool wheelFree, passengerFree, roofFree;
        /// <summary>They are standing on its roof.</summary>
        public bool onRoof;
        /// <summary>They are at the passenger's side of the car.</summary>
        public bool passengerSide;
    }

    /// <summary>Who may get into a car, and where. Plain C#, so it is tested.</summary>
    public static class BoardingRules
    {
        /// <summary>
        /// An empty seat is anyone's, whoever owns the car. A taken one is only given up to the car's owner, and not
        /// at a speed where being put out would hurt.
        /// </summary>
        public static bool CanTakeSeat(bool wrecked, bool empty, bool isOwner, float speed, float tumbleSpeed) =>
            !wrecked && (empty || isOwner && speed < tumbleSpeed);

        /// <summary>
        /// Where Use puts them. A car that nobody is driving needs a driver first. After that come the passenger's
        /// seat and then the roof, but its owner gets the wheel back unless they walk round to the other door. Someone
        /// already on the roof holds on to it, except on their own empty car, or it could be hard to get into.
        /// </summary>
        public static CarPlace Choose(BoardingOffer car)
        {
            if (car.wrecked) return CarPlace.None;
            if (car.onRoof && car.roofFree && !(car.wheelFree && car.isOwner)) return CarPlace.Roof;
            bool slow = car.speed < car.tumbleSpeed, passenger = car.passengerFree && slow;
            if (car.wheelFree) return CarPlace.Wheel;
            if (passenger && (car.passengerSide || !car.isOwner)) return CarPlace.Passenger;
            if (CanTakeSeat(car.wrecked, car.wheelFree, car.isOwner, car.speed, car.tumbleSpeed)) return CarPlace.Wheel;
            return car.roofFree && slow ? CarPlace.Roof : CarPlace.None;
        }
    }
}

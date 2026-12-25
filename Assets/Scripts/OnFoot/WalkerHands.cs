using System.Collections.Generic;
using Downhill.Cargo;
using Downhill.Cars;
using Downhill.World;
using UnityEngine;

namespace Downhill.OnFoot
{
    /// <summary>
    /// What a player on foot does with the Use button: get in, ride something, take parts, hold on to a car's rope, or
    /// pick up, stow and put down cargo, one item at a time. Where none of that is in reach, holding it gives a teammate a hand (HelpingHand). The same choice makes the prompt on the player's screen and
    /// the action on the host, so they agree. Any car can be driven or ridden in, but only its owner loads, unloads and mends it.
    /// PlayerWalker adds it.
    /// </summary>
    public class WalkerHands : MonoBehaviour
    {
        public enum Action { None, GetIn, PickUp, Unload, Stow, PutDown, Ride, GetOff, Strap, Unstrap, BringCar, Take, Strip, FitSpare, GrabRope, LetGoOfRope, Catch, Sit, ClimbOn }

        [Tooltip("How far away cargo can be picked up from, metres.")]
        public float reach = 1.2f;

        /// <summary>
        /// Everything except what people are holding (Unity's Ignore Raycast layer, which still collides as normal),
        /// for the walker's own checks of what is around them.
        /// </summary>
        public const int NotHeld = ~(1 << HeldLayer);
        internal const int HeldLayer = 2;

        WorldCargo held;
        /// <summary>The item in their arms. Set by WorldCargo.</summary>
        public WorldCargo Held
        {
            get => held;
            internal set { held = value; Reshape(); }
        }
        /// <summary>What it weighs, or 0. Known on every machine.</summary>
        public float HeldKg => Held != null ? Held.Type.weightKg : 0f;

        static readonly List<Collider> found = new List<Collider>();
        PlayerWalker walker;

        BoxCollider solid;
        // What Next meant, by GetIn, Sit, ClimbOn, Ride, Take, Strip, GrabRope and Catch.
        CarBoarding seat;
        Ridable ride;
        LoosePart part;
        int quarry;
        CarController other;
        string what;
        int stowTurn;

        readonly ThrowCharge charge = new ThrowCharge(); // only counts where they are simulated
        HandsAsk letGo;
        bool winding;
        Rigidbody thrown;
        float thrownAt, noRoomAt = float.NegativeInfinity;

        /// <summary>The throw button is down. Only known where they are simulated.</summary>
        public bool Charging => charge.Active;

        /// <summary>What they want to do has just turned out not to fit. For telling their player.</summary>
        public bool NoRoom => Time.unscaledTime - noRoomAt < 1.5f;
        /// <summary>How to tell a player on another machine. Set by NetworkWalker.</summary>
        public System.Action TellNoRoom { get; set; }

        /// <summary>They can throw, drop or turn what they hold: on their own two feet, and steady on them.</summary>
        public bool CanThrow => Held != null && !walker.Limp && !walker.Stumbling && !walker.Riding && !walker.Climbing && !walker.Rope.IsHeld;

        /// <summary>Where scavenged parts go. Null where there is no run to keep them in.</summary>
        public static ISalvage Salvage { get; set; }

        void Awake()
        {
            walker = GetComponent<PlayerWalker>();
            var go = new GameObject("HeldShape") { layer = HeldLayer };
            go.transform.SetParent(transform, false);
            solid = go.AddComponent<BoxCollider>();
            solid.sharedMaterial = GetComponent<CapsuleCollider>().sharedMaterial;
            solid.enabled = false;
        }

        /// <summary>
        /// Makes the held item part of the walker's own shape, so it bumps into things with them. The item's own
        /// collider stays off, or it would push whoever holds it.
        /// </summary>
        internal void Reshape()
        {
            solid.enabled = held != null && !walker.Riding; // it would push what they ride
            // Picking something up against a wall eases them back from it instead of flinging them.
            walker.Body.maxDepenetrationVelocity = held != null ? 2f : Physics.defaultMaxDepenetrationVelocity;
            if (held == null) return;
            const float gap = 0.05f; // clear of the walker's own capsule, and of the cast that looks for the ground
            Vector3 size = held.HeldSize, foot = HoldPoint(held);
            float top = foot.y + size.y, front = foot.z + size.z * 0.5f;
            float bottom = CarryMath.SolidFrom(foot.y, top, front);
            solid.size = new Vector3(size.x, top - bottom, size.z - gap);
            solid.center = new Vector3(0f, (top + bottom) * 0.5f, foot.z + gap * 0.5f);
        }

        /// <summary>Whether this is the held item's shape rather than the walker's body.</summary>
        public bool IsHeldShape(Collider shape) => shape == solid;

        /// <summary>What pressing Use would do now, to which item, and where on the car.</summary>
        public Action Next(out WorldCargo cargo, out int slot)
        {
            cargo = Held;
            slot = 0;
            seat = null;
            ride = null;
            part = null;
            if (walker.Limp) return Action.None;
            if (walker.Rope.IsHeld) return Action.LetGoOfRope;
            other = walker.Rope.FindCar();
            if (walker.Riding) return other != null && walker.Mount is Sled ? Action.GrabRope : Action.GetOff;
            var towing = other;
            var boarding = walker.Car;
            bool atCar = boarding != null && boarding.CanReach(walker);
            CarCargo stowage = null;
            if (atCar) boarding.TryGetComponent(out stowage);

            var best = Action.None;
            float rank = float.MaxValue;
            foreach (var animal in Animal.All)
            {
                bool escaped = animal.CargoId != 0;
                if (escaped ? Held != null || Salvage == null || !Salvage.CanCatch(walker, animal.CargoId) : animal.Rider != null || animal.Dazed) continue;
                if ((animal.transform.position - transform.position).sqrMagnitude > 16f) continue;
                foreach (var shape in animal.Shapes)
                {
                    float r = Rank(shape, out float gap);
                    // With full arms the button usually means putting it down, so only an animal right in front counts.
                    if (gap > reach || r >= rank || Held != null && r > gap - 0.2f) continue;
                    rank = r;
                    best = escaped ? Action.Catch : Action.Ride;
                    ride = animal;
                    quarry = animal.CargoId;
                }
            }

            foreach (var loose in LoosePart.All)
            {
                if (loose.Gone || (loose.transform.position - transform.position).sqrMagnitude > 16f || loose.Sled != null && loose.Sled.Rider != null) continue;
                bool canTake = Held == null && Salvage != null && Salvage.CanTake(walker, loose);
                // A door is worth keeping, unless there is no car to put it on.
                bool canRide = loose.Rideable && !(canTake && boarding != null && !boarding.Wrecked);
                if (!canTake && !canRide) continue;
                float r = Rank(loose.Shape, out float gap);
                if (gap > reach || r >= rank || Held != null && r > gap - 0.2f) continue;
                rank = r;
                best = canRide ? Action.Ride : Action.Take;
                ride = loose.Sled;
                part = loose;
            }

            if (Held != null)
            {
                // The way it is turned, or else straight.
                stowTurn = Held.Turn;
                if (stowage != null && (stowage.FindRoom(Held, transform.position, stowTurn, out slot) || stowage.FindRoom(Held, transform.position, stowTurn = 0, out slot))) return Action.Stow;
                return best == Action.Ride ? best : Action.PutDown;
            }

            foreach (var car in CarController.All)
            {
                if (!car.TryGetComponent(out CarBoarding door) || !door.CanReach(walker)) continue;
                var place = door.PlaceFor(walker);
                var carAction = place == CarPlace.Wheel ? Action.GetIn : place == CarPlace.Passenger ? Action.Sit : place == CarPlace.Roof ? Action.ClimbOn : Action.None;
                WorldCargo load = null;
                int from = 0;
                if (door == boarding && stowage != null && stowage.IsAtBack(transform.position) && stowage.FindCargo(out from))
                {
                    carAction = Action.Unload;
                    load = stowage.At(from);
                }
                else if (door == boarding && Salvage != null && Salvage.SpareToFit(walker) is string spare)
                {
                    carAction = Action.FitSpare;
                    what = spare;
                }
                if (carAction == Action.None) continue;
                float carRank = RankCar(car, out _);
                if (best != Action.None && carRank >= rank) continue;
                (best, rank, cargo, slot, seat) = (carAction, carRank, load, from, door);
            }
            foreach (var car in CarController.All)
            {
                if (Salvage == null || (car.transform.position - transform.position).sqrMagnitude > 36f) continue;
                if (!car.TryGetComponent(out CarBoarding wreck) || !wreck.Wrecked) continue;
                float r = RankCar(car, out float gap);
                if (gap > reach || r >= rank || !(Salvage.NextOnWreck(walker, car) is string next)) continue;
                rank = r;
                best = Action.Strip;
                other = car;
                what = next;
            }
            foreach (var item in WorldCargo.All)
            {
                if (!item.IsLoose) continue;
                float r = Rank(item.Box, out float gap);
                if (gap > reach || r >= rank) continue;
                rank = r;
                best = item.Straps == null ? Action.PickUp : StrapAction(item.Straps); // too big for one person
                cargo = item;
            }
            if (best == Action.None && towing != null) // anything they could pick up beside the car comes first
            {
                other = towing;
                return Action.GrabRope;
            }
            return best;
        }

        /// <summary>Two-car cargo goes on their own car, if it is close enough to an end that is free.</summary>
        Action StrapAction(CargoStraps straps)
        {
            if (walker.Car == null || walker.Car.Wrecked || straps.Count == CargoStraps.Ends && !straps.IsOn(walker.Car.Car)) return Action.None;
            return straps.IsOn(walker.Car.Car) ? Action.Unstrap : straps.FindEnd(walker.Car.Car, out _, out _) ? Action.Strap : Action.BringCar;
        }

        float RankCar(CarController car, out float gap)
        {
            float best = gap = float.MaxValue;
            car.GetComponentsInChildren(found);
            foreach (var c in found)
            {
                if (!c.enabled || c.isTrigger) continue;
                float r = Rank(c, out float g);
                if (r >= best) continue;
                best = r;
                gap = g;
            }
            return best;
        }

        /// <summary>How little they seem to want this thing, going by how near it is and which way they face.</summary>
        float Rank(Collider thing, out float gap)
        {
            // From the part of the body level with it, so things on the ground don't count as further away.
            Vector3 from = transform.position;
            from.y = Mathf.Clamp(thing.bounds.center.y, from.y + 0.2f, from.y + 1.4f);
            Vector3 to = thing.ClosestPoint(from) - from;
            gap = to.magnitude;
            return CarryMath.Rank(gap, gap > 0.01f ? Vector3.Dot(to / gap, transform.forward) : 1f);
        }

        /// <summary>Does it. True if they got in a car, which removes them, or on or off something.</summary>
        public bool Use()
        {
            switch (Next(out var cargo, out int slot))
            {
                case Action.GetIn: return seat.GetIn(walker);
                case Action.Sit: return seat.Passenger.TryTake(walker);
                case Action.ClimbOn: return seat.Roof.TryTake(walker);
                case Action.PickUp: cargo.PutInHands(this); break;
                case Action.Unload: cargo.PutInHands(this, turn: cargo.Turn); break;
                case Action.Stow: cargo.PutOnCar(walker.Car.GetComponent<CarCargo>(), slot, turn: stowTurn); break;
                case Action.PutDown: if (!PutDown()) SayNoRoom(); break;
                case Action.Strap: cargo.Straps.TryStrap(walker.Car.Car); break;
                case Action.Unstrap: cargo.Straps.Release(walker.Car.Car); break;
                case Action.Ride: walker.Ride(ride); return true;
                case Action.GetOff: walker.GetOff(); return true;
                case Action.Take: Salvage.Take(walker, part); break;
                case Action.Strip: Salvage.Strip(walker, other); break;
                case Action.FitSpare: Salvage.FitSpare(walker); break;
                case Action.Catch: Salvage.Catch(walker, quarry); break;
                case Action.GrabRope: walker.Rope.Grab(other); break;
                case Action.LetGoOfRope: walker.Rope.LetGo(); break;
                case Action.None: walker.Hand.Ask(); break; // everything else comes first
            }
            return false;
        }

        // ---------- Throwing, dropping and turning ----------

        /// <summary>
        /// Asks for something to be done with what they hold. Only where they are simulated, which is where it is decided:
        /// whether they hold anything, for how long they charged, which way it goes and where from.
        /// </summary>
        public void Ask(HandsAsk ask)
        {
            if (!walker.Simulate) return;
            switch (ask.what)
            {
                case HandsDo.WindUp: letGo = default; if (CanThrow) charge.Begin(Held); break;
                case HandsDo.LetGo: letGo = ask; break; // in the next physics tick, once the charge has been counted up to now
                case HandsDo.Cancel: CancelThrow(); break;
                case HandsDo.Turn: if (CanThrow) Held.TurnTo(Held.Turn + 1); break;
            }
        }

        /// <summary>Whatever they were charging up is off. They keep the item.</summary>
        public void CancelThrow()
        {
            charge.Cancel();
            letGo = default;
        }

        void FixedUpdate()
        {
            if (!walker.Simulate) return;
            charge.Tick(Time.fixedDeltaTime, Held, CanThrow);
            bool let = letGo.what == HandsDo.LetGo, threw = let && charge.Active && LetFly(ThrowMath.Charge(letGo.held, charge.Seconds), letGo.aim);
            if (let) CancelThrow();
            if (!threw && winding != charge.Winding)
            {
                if (winding) walker.End(Animation.PlayerMove.WindUp);
                else walker.Act(Animation.PlayerMove.WindUp);
            }
            winding = charge.Winding;
        }

        /// <summary>Throws what they hold the way they face, or after a tap just lets go of it. False if there is no room, and then they keep it.</summary>
        bool LetFly(float seconds, sbyte aim)
        {
            var item = Held;
            float speed = ThrowMath.Speed(HeldKg, seconds), up = ThrowMath.Elevation(aim) * Mathf.Deg2Rad;
            Vector3 ahead = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized, moving = walker.Body.linearVelocity;
            // While they walk, this also has what keeps their feet on the ground in it.
            if (walker.Grounded) moving.y = walker.StandingOn != null ? walker.StandingOn.GetPointVelocity(transform.position).y : 0f;
            if (!item.TryLetFly(moving + (ahead * Mathf.Cos(up) + Vector3.up * Mathf.Sin(up)) * speed, walker, transform.position + Vector3.up)) { SayNoRoom(); return false; }
            (thrown, thrownAt) = (item.Body, Time.time);
            if (speed > 0f) walker.Act(Animation.PlayerMove.Throw);
            return speed > 0f;
        }

        /// <summary>They have only just let go of this, so it can't knock them about.</summary>
        internal bool JustThrew(Rigidbody body) => body != null && body == thrown && Time.time - thrownAt < ThrowMath.OwnThrow;

        void SayNoRoom()
        {
            if (TellNoRoom != null) TellNoRoom();
            else ShowNoRoom();
        }

        /// <summary>For this machine's player.</summary>
        public void ShowNoRoom() => noRoomAt = Time.unscaledTime;

        /// <summary>Lets go of whatever they hold, for when they are knocked over.</summary>
        public void Drop(Vector3 velocity)
        {
            if (Held != null) Held.ReleaseClear(velocity, walker.Body, transform.position + Vector3.up);
        }

        /// <summary>Puts down whatever they hold, whether or not there is a good place for it.</summary>
        public void SetDown()
        {
            if (Held != null) PutDown();
            Drop(Vector3.zero);
        }

        /// <summary>Stands it on the ground in front of them, or beside or behind if there's no room. False, and they keep hold, if there's none anywhere.</summary>
        bool PutDown()
        {
            Vector3 half = Held.HeldSize * 0.5f;
            for (int turn = 0; turn < 4; turn++)
            {
                Vector3 way = Quaternion.Euler(0f, turn == 0 ? 0f : turn == 1 ? 90f : turn == 2 ? -90f : 180f, 0f) * transform.forward;
                float away = 0.4f + (turn == 0 || turn == 3 ? half.z : half.x);
                Vector3 above = transform.position + way * away + Vector3.up * 1.3f;
                if (!Physics.Raycast(above, Vector3.down, out var hit, 2.6f, NotHeld, QueryTriggerInteraction.Ignore)) continue;

                Quaternion flat = Quaternion.FromToRotation(Vector3.up, hit.normal) * transform.rotation;
                Vector3 foot = hit.point + hit.normal * 0.08f; // clear of bumps
                Vector3 middle = foot + hit.normal * half.y;
                if (Physics.CheckBox(middle, half - Vector3.one * 0.03f, flat, NotHeld, QueryTriggerInteraction.Ignore)) continue;
                // Not through a wall.
                if (Physics.Linecast(transform.position + Vector3.up, middle, NotHeld, QueryTriggerInteraction.Ignore)) continue;

                Vector3 moving = hit.rigidbody != null ? hit.rigidbody.GetPointVelocity(hit.point) : Vector3.zero;
                Quaternion turned = flat * Quaternion.Euler(0f, 90f * Held.Turn, 0f);
                Held.Release(foot - turned * Held.Foot, turned, moving);
                return true;
            }
            return false;
        }

        /// <summary>Where the bottom of an item goes while it is carried, in the walker's space.</summary>
        public Vector3 HoldPoint(WorldCargo cargo) =>
            new Vector3(0f, CarryMath.HoldHeight(cargo.Box.size.y), 0.25f + cargo.HeldSize.z * 0.5f);

        static string RidingPrompt(CarSeat on)
        {
            if (on.OnRoof) return "let go of the roof";
            return $"get out, {Controls.DriverControls.JumpHelp()}: " + (on.Boarding.Car.Driverless ? "take the wheel" : "grab the wheel, while leaning left or right");
        }

        /// <summary>What Use would do, in words for the player. Null for nothing.</summary>
        /// <param name="isHint">It is advice, and Use does nothing yet.</param>
        public string Prompt(out bool isHint)
        {
            var next = Next(out var cargo, out int slot);
            isHint = next == Action.BringCar;
            if (walker.Actions.Current == Animation.PlayerMove.Helped)
            {
                isHint = true;
                return "A teammate has your hand. Walk away or jump to let go";
            }
            switch (next)
            {
                case Action.GetIn: return seat != walker.Car ? "drive this car" : seat.Car.Driverless ? "get in" : "take the wheel back";
                case Action.Sit: return "get in as a passenger";
                case Action.ClimbOn: return "hold on to the roof";
                case Action.PickUp: return "pick up " + cargo.Describe();
                case Action.Unload: return "unload " + cargo.Describe();
                case Action.Stow: return "put on the " + walker.Car.GetComponent<CarCargo>().NameOf(slot);
                case Action.PutDown: return "put down " + cargo.Describe();
                case Action.Ride: return "ride the " + (part != null && ride == part.Sled ? part.Describe() : ((Animal)ride).Kind.ToString().ToLowerInvariant());
                case Action.Catch: return "catch the escaped " + ((Animal)ride).Kind.ToString().ToLowerInvariant();
                case Action.Take: return "take the " + part.Describe();
                case Action.Strip: return $"take the {what} off the wreck";
                case Action.FitSpare: return $"put your spare {what} on";
                case Action.GrabRope: return "hold on to the tow rope";
                case Action.LetGoOfRope: return "let go of the rope";
                case Action.GetOff: return walker.Mount is CarSeat on ? RidingPrompt(on) : "get off";
                case Action.Strap: return $"strap the {cargo.Describe()} to your car" + (cargo.Straps.Count == 0 ? ", then a teammate's goes on the other end" : "");
                case Action.Unstrap: return $"unstrap the {cargo.Type.name} from your car";
                case Action.BringCar: return $"Bring the front or back of your car up to one end of the {cargo.Type.name}";
                default: return walker.Hand.Prompt();
            }
        }
    }
}

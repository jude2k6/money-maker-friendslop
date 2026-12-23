using System.Collections.Generic;
using Downhill.Cargo;
using Downhill.Cars;
using Downhill.World;
using UnityEngine;

namespace Downhill.OnFoot
{
    /// <summary>
    /// What a player on foot does with the Use button: get in, ride an animal, or pick up, stow and put
    /// down cargo, one item at a time. The same choice makes the prompt on the player's screen and the action on the
    /// host, so they agree. Any car can be driven, but only its owner loads and unloads it. PlayerWalker adds it.
    /// </summary>
    public class WalkerHands : MonoBehaviour
    {
        public enum Action { None, GetIn, PickUp, Unload, Stow, PutDown, Ride, GetOff }

        [Tooltip("How far away cargo can be picked up from, metres.")]
        public float reach = 1.2f;

        /// <summary>
        /// Everything except what people are holding (Unity's Ignore Raycast layer, which still collides as normal),
        /// for the walker's own checks of what is around them.
        /// </summary>
        public const int NotHeld = ~(1 << HeldLayer);
        const int HeldLayer = 2;

        WorldCargo held;
        /// <summary>The item in their arms. Set by WorldCargo.</summary>
        public WorldCargo Held
        {
            get => held;
            internal set { held = value; Reshape(); }
        }
        /// <summary>Share of normal speed they can walk at.</summary>
        public float SpeedShare => Held != null ? CarryMath.SpeedShare(Held.Type.weightKg) : 1f;

        static readonly List<Collider> found = new List<Collider>();
        PlayerWalker walker;

        BoxCollider solid;
        Animal beast; // the one Next meant by Ride
        CarBoarding ride; // and by GetIn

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
            solid.enabled = held != null && !walker.Riding; // on an animal it would push the animal
            // Picking something up against a wall eases them back from it instead of flinging them.
            walker.Body.maxDepenetrationVelocity = held != null ? 2f : Physics.defaultMaxDepenetrationVelocity;
            if (held == null) return;
            const float gap = 0.05f; // clear of the walker's own capsule, and of the cast that looks for the ground
            Vector3 size = held.Box.size, foot = HoldPoint(held);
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
            beast = null;
            ride = null;
            if (walker.Limp) return Action.None;
            if (walker.Riding) return Action.GetOff;
            var boarding = walker.Car;
            bool atCar = boarding != null && boarding.CanReach(walker);
            CarCargo stowage = null;
            if (atCar) boarding.TryGetComponent(out stowage);

            var best = Action.None;
            float rank = float.MaxValue;
            foreach (var animal in Animal.All)
            {
                if (animal.Rider != null || animal.Dazed || (animal.transform.position - transform.position).sqrMagnitude > 16f) continue;
                foreach (var shape in animal.Shapes)
                {
                    float r = Rank(shape, out float gap);
                    // With full arms the button usually means putting it down, so only an animal right in front counts.
                    if (gap > reach || r >= rank || Held != null && r > gap - 0.2f) continue;
                    rank = r;
                    best = Action.Ride;
                    beast = animal;
                }
            }

            if (Held != null)
                return stowage != null && stowage.FindRoom(Held, transform.position, out slot) ? Action.Stow : best == Action.Ride ? best : Action.PutDown;

            foreach (var car in CarController.All)
            {
                if (!car.TryGetComponent(out CarBoarding seat) || !seat.CanReach(walker)) continue;
                var carAction = seat.CanBoard(walker) ? Action.GetIn : Action.None;
                WorldCargo load = null;
                int from = 0;
                if (seat == boarding && stowage != null && stowage.IsAtBack(transform.position) && stowage.FindCargo(out from))
                {
                    carAction = Action.Unload;
                    load = stowage.At(from);
                }
                if (carAction == Action.None) continue;
                float carRank = float.MaxValue;
                car.GetComponentsInChildren(found);
                foreach (var c in found)
                    if (c.enabled && !c.isTrigger) carRank = Mathf.Min(carRank, Rank(c, out _));
                if (best != Action.None && carRank >= rank) continue;
                (best, rank, cargo, slot, ride) = (carAction, carRank, load, from, seat);
            }
            foreach (var other in WorldCargo.All)
            {
                if (!other.IsLoose || other.Type.twoCar) continue; // too big for one person
                float r = Rank(other.Box, out float gap);
                if (gap > reach || r >= rank) continue;
                rank = r;
                best = Action.PickUp;
                cargo = other;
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

        /// <summary>Does it. True if they got in a car, which removes them, or on an animal.</summary>
        public bool Use()
        {
            switch (Next(out var cargo, out int slot))
            {
                case Action.GetIn: return ride.GetIn(walker);
                case Action.PickUp:
                case Action.Unload: cargo.PutInHands(this); break;
                case Action.Stow: cargo.PutOnCar(walker.Car.GetComponent<CarCargo>(), slot); break;
                case Action.PutDown: PutDown(); break;
                case Action.Ride: walker.Ride(beast); return true;
            }
            return false;
        }

        /// <summary>Lets go of whatever they hold, for when they are knocked over.</summary>
        public void Drop(Vector3 velocity)
        {
            if (Held != null) Held.ReleaseClear(velocity, walker.Body, transform.position + Vector3.up);
        }

        /// <summary>Stands it on the ground in front of them, or beside or behind if there's no room. Keeps hold if there's none anywhere.</summary>
        void PutDown()
        {
            Vector3 half = Held.Box.size * 0.5f;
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
                Held.Release(foot - flat * Held.Foot, flat, moving);
                return;
            }
        }

        /// <summary>Where the bottom of an item goes while it is carried, in the walker's space.</summary>
        public Vector3 HoldPoint(WorldCargo cargo) =>
            new Vector3(0f, CarryMath.HoldHeight(cargo.Box.size.y), 0.25f + cargo.Box.size.z * 0.5f);

        /// <summary>What Use would do, in words for the player. Null for nothing.</summary>
        public string Prompt()
        {
            switch (Next(out var cargo, out int slot))
            {
                case Action.GetIn: return ride != walker.Car ? "drive this car" : ride.Car.Driverless ? "get in" : "take the wheel back";
                case Action.PickUp: return "pick up " + cargo.Describe();
                case Action.Unload: return "unload " + cargo.Describe();
                case Action.Stow: return "put on the " + walker.Car.GetComponent<CarCargo>().NameOf(slot);
                case Action.PutDown: return "put down " + cargo.Describe();
                case Action.Ride: return "ride the " + beast.Kind.ToString().ToLowerInvariant();
                case Action.GetOff: return "get off";
                default: return null;
            }
        }
    }
}

using System;
using Downhill.Cars;
using Downhill.Rules.Garage;
using UnityEngine;

namespace Downhill.Cargo
{
    /// <summary>
    /// Places on a car to stow cargo: the boot and the roof, one item each. Stowed cargo weighs the car down
    /// through CarLoad, takes a knock whenever the car does, and comes off in a hard enough crash.
    /// </summary>
    [RequireComponent(typeof(CarController), typeof(CarLoad))]
    public class CarCargo : MonoBehaviour
    {
        [Serializable]
        public struct Slot
        {
            public string name;
            [Tooltip("Where the bottom of the item goes, in the car's space.")]
            public Vector3 position;
            [Tooltip("The position is the item's front edge instead of its middle, so a deep one hangs off the back.")]
            public bool frontEdge;
            [Tooltip("Change in the car's speed that shakes an item off, m/s.")]
            public float holds;
        }

        public Slot[] slots =
        {
            // Just clear of the car's colliders, so an item coming loose doesn't start inside them.
            new Slot { name = "boot", position = new Vector3(0f, 1.08f, -1.28f), frontEdge = true, holds = 9f },
            new Slot { name = "roof", position = new Vector3(0f, 1.7f, -0.38f), holds = 6f },
        };
        [Tooltip("Someone standing further back than this is at the boot, metres from the car's middle.")]
        public float backLine = -1.2f;

        WorldCargo[] stowed;
        CarController car;
        CarLoad load;
        CarDamage damage;
        Vector3 velocityBefore;

        void Awake()
        {
            stowed = new WorldCargo[slots.Length];
            car = GetComponent<CarController>();
            load = GetComponent<CarLoad>();
            damage = GetComponent<CarDamage>();
        }

        void OnEnable() { if (damage != null) damage.Impact += OnImpact; }
        void OnDisable() { if (damage != null) damage.Impact -= OnImpact; }

        public WorldCargo At(int slot) => stowed[slot];

        /// <summary>At the back of the car is for its cargo, and anywhere else is for getting in.</summary>
        public bool IsAtBack(Vector3 point) => transform.InverseTransformPoint(point).z < backLine;

        /// <summary>Finds a full or an empty slot: the boot first for someone standing behind the car, and otherwise the roof.</summary>
        public bool Find(bool full, Vector3 from, out int slot)
        {
            slot = 0;
            if (!full && IsFull) return false;
            bool back = IsAtBack(from);
            for (int i = 0; i < slots.Length; i++)
            {
                slot = back ? i : slots.Length - 1 - i;
                if (stowed[slot] != null == full) return true;
            }
            slot = 0;
            return false;
        }

        /// <summary>Some builds have room for less than the car has places. Cargo already on stays on.</summary>
        bool IsFull
        {
            get
            {
                if (!TryGetComponent(out CarFitter fitter) || !fitter.IsReady) return false;
                int count = 0;
                foreach (var cargo in stowed) if (cargo != null) count++;
                return count >= fitter.Stats.cargoCapacity;
            }
        }

        /// <summary>Where the bottom of an item goes, in the car's space.</summary>
        public Vector3 StowPoint(int slot, WorldCargo cargo)
        {
            Vector3 p = slots[slot].position + Vector3.up * ModHeight(slots[slot].frontEdge);
            if (slots[slot].frontEdge) p.z -= cargo.Box.size.z * 0.5f;
            return p;
        }

        /// <summary>Cargo goes on top of a mod that is already in its place. Heights are from the mod models.</summary>
        float ModHeight(bool boot)
        {
            if (!TryGetComponent(out CarFitter fitter)) return 0f;
            if (!boot) return fitter.Build.Has(ModKind.CargoRack) ? 0.2f : 0f;
            if (fitter.Build.Has(ModKind.RocketBooster)) return 0.6f;
            return fitter.Build.Has(ModKind.RearBallast) ? 0.37f : 0f;
        }

        // Only WorldCargo calls these two, so that both always agree on what is where.
        internal void Put(int slot, WorldCargo cargo)
        {
            stowed[slot] = cargo;
            load.Set(LoadKey(slot), cargo.Type.weightKg, StowPoint(slot, cargo) + Vector3.up * cargo.Box.size.y * 0.5f);
        }

        internal void Take(int slot, WorldCargo cargo)
        {
            if (stowed[slot] != cargo) return;
            stowed[slot] = null;
            load.Remove(LoadKey(slot));
        }

        string LoadKey(int slot) => "cargo/" + slots[slot].name;

        // Runs before the physics, so after a crash this is still how fast the car was going.
        void FixedUpdate() => velocityBefore = car.Velocity;

        // Only happens on the machine simulating the car.
        void OnImpact(float changeInSpeed)
        {
            for (int i = 0; i < stowed.Length; i++)
            {
                var cargo = stowed[i];
                if (cargo == null) continue;
                cargo.Knock(changeInSpeed);
                // The car stops and the cargo doesn't. The hop gets it over the cabin.
                if (changeInSpeed > slots[i].holds) cargo.ReleaseClear(velocityBefore + Vector3.up * 2.5f, car.Body, car.Body.worldCenterOfMass);
            }
        }
    }
}

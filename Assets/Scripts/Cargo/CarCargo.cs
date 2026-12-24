using System;
using Downhill.Cars;
using Downhill.OnFoot;
using Downhill.Rules.Garage;
using Downhill.World;
using UnityEngine;

namespace Downhill.Cargo
{
    /// <summary>
    /// Places on a car to stow cargo: the boot and the roof, one item each. A long car or a cargo rack opens more on
    /// the roof (see CargoPlaces). Stowed cargo weighs the car down through CarLoad, takes a knock whenever the car
    /// does, and comes off in a hard enough crash. On a rack it also catches on branches (see CargoSnag).
    /// </summary>
    [RequireComponent(typeof(CarController), typeof(CarLoad))]
    public class CarCargo : MonoBehaviour
    {
        [Serializable]
        public struct Slot
        {
            public string name;
            [Tooltip("Where the bottom of the item goes, on the car as modelled. On the roof only the height counts, and CargoPlaces does the rest.")]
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
            new Slot { name = "roof", position = new Vector3(0f, 1.7f, 0f), holds = 6f },
            new Slot { name = "left of the roof", position = new Vector3(0f, 1.7f, 0f), holds = 6f },
            new Slot { name = "right of the roof", position = new Vector3(0f, 1.7f, 0f), holds = 6f },
            new Slot { name = "front left of the roof", position = new Vector3(0f, 1.7f, 0f), holds = 6f },
            new Slot { name = "front right of the roof", position = new Vector3(0f, 1.7f, 0f), holds = 6f },
        };
        WorldCargo[] stowed;
        CarController car;
        CarLoad load;
        CarDamage damage;
        CarFitter fitter;
        Vector3 velocityBefore;

        void Awake()
        {
            stowed = new WorldCargo[slots.Length];
            car = GetComponent<CarController>();
            load = GetComponent<CarLoad>();
            damage = GetComponent<CarDamage>();
            fitter = GetComponent<CarFitter>();
        }

        void OnEnable()
        {
            if (damage != null) damage.Impact += OnImpact;
            if (fitter != null) fitter.Refitted += OnRefitted;
        }

        void OnDisable()
        {
            if (damage != null) damage.Impact -= OnImpact;
            if (fitter != null) fitter.Refitted -= OnRefitted;
        }

        CarBuild Build => fitter != null ? fitter.Build : default;
        StretchMap Body => fitter != null ? fitter.Body : default;

        public WorldCargo At(int slot) => stowed[slot];

        /// <summary>At the back of the car is for its cargo, and anywhere else is for getting in.</summary>
        public bool IsAtBack(Vector3 point) => transform.InverseTransformPoint(point).z < Body.Map(CarBody.ShapeOf(this).backLine);

        /// <summary>A place's name, for the player.</summary>
        public string NameOf(int slot) => Build.Loaner is LoanerBody body ? CargoPlaces.OnLoaner(slot, body).name : slots[slot].name;

        /// <summary>Finds somewhere to put an item: the boot first for someone standing behind the car, and otherwise the roof.</summary>
        public bool FindRoom(WorldCargo cargo, Vector3 from, out int slot) => FindRoom(cargo, from, cargo.Turn, out slot);

        /// <param name="turn">How many quarters it is turned.</param>
        public bool FindRoom(WorldCargo cargo, Vector3 from, int turn, out int slot)
        {
            slot = 0;
            if (IsFull) return false;
            bool back = IsAtBack(from), riderUp = TryGetComponent(out CarBoarding boarding) && boarding.Roof != null && boarding.Roof.Rider != null;
            for (int i = 0; i < slots.Length; i++)
            {
                slot = back ? i : (i + 1) % slots.Length; // the boot last
                if (riderUp && !slots[slot].frontEdge) continue;
                if (stowed[slot] == null && CargoPlaces.IsOpen(slot, Build) && Fits(slot, cargo.SizeAt(turn))) return true;
            }
            slot = 0;
            return false;
        }

        /// <summary>Nothing is stowed where someone riding on the roof would be.</summary>
        public bool RoofIsClear
        {
            get
            {
                for (int i = 0; i < stowed.Length; i++) if (stowed[i] != null && !slots[i].frontEdge) return false;
                return true;
            }
        }

        /// <summary>Where they would be: on the first roof place, in the car's space.</summary>
        public Vector3 RoofPoint => StowPoint(CargoPlaces.Roof, null); // only the boot's place depends on the item

        /// <summary>Finds something to unload, the boot first.</summary>
        public bool FindCargo(out int slot)
        {
            slot = System.Array.FindIndex(stowed, c => c != null);
            if (slot >= 0) return true;
            slot = 0;
            return false;
        }

        /// <summary>Whether an item clears its neighbours. A piano on one side of the roof takes up both.</summary>
        bool Fits(int slot, Vector3 size)
        {
            if (!CargoPlaces.TakesDepth(size.z, slots[slot].frontEdge)) return false;
            Vector3 at = StowPoint(slot, size);
            for (int i = 0; i < stowed.Length; i++)
            {
                if (stowed[i] == null) continue;
                Vector3 apart = StowPoint(i, stowed[i]) - at, room = (stowed[i].HeldSize + size) * 0.5f;
                const float slack = 0.05f; // a bit of a squeeze is fine
                if (Mathf.Abs(apart.x) < room.x - slack && Mathf.Abs(apart.z) < room.z - slack) return false;
            }
            return true;
        }

        /// <summary>The build has changed. What had its place taken away falls off, and the rest may sit elsewhere.</summary>
        void OnRefitted()
        {
            for (int i = 0; i < stowed.Length; i++)
            {
                if (stowed[i] == null) continue;
                if (CargoPlaces.IsOpen(i, Build)) Put(i, stowed[i]);
                else if (car.Simulate) stowed[i].ReleaseClear(car.Velocity + Vector3.up * 2f, car.Body, car.Body.worldCenterOfMass);
            }
        }

        /// <summary>Some builds have room for less than the car has places. Cargo already on stays on.</summary>
        bool IsFull
        {
            get
            {
                if (fitter == null || !fitter.IsReady) return false;
                int count = 0;
                foreach (var cargo in stowed) if (cargo != null) count++;
                return count >= fitter.Stats.cargoCapacity;
            }
        }

        /// <summary>Where the bottom of an item goes, in the car's space.</summary>
        public Vector3 StowPoint(int slot, WorldCargo cargo) => StowPoint(slot, cargo != null ? cargo.HeldSize : Vector3.zero);

        Vector3 StowPoint(int slot, Vector3 size)
        {
            if (Build.Loaner is LoanerBody body)
            {
                var place = CargoPlaces.OnLoaner(slot, body);
                return new Vector3(0f, place.y, place.frontEdge ? place.z - size.z * 0.5f : place.z);
            }
            Vector3 p = slots[slot].position + Vector3.up * ModHeight(slots[slot].frontEdge);
            if (slots[slot].frontEdge) p.z = Body.Map(p.z) - size.z * 0.5f;
            else (p.x, p.z) = CargoPlaces.OnRoof(slot, Build, Body);
            return p;
        }

        /// <summary>Cargo goes on top of a mod that is already in its place. Heights are from the mod models.</summary>
        float ModHeight(bool boot)
        {
            if (!boot) return Build.Has(ModKind.CargoRack) ? 0.2f : 0f;
            if (Build.Has(ModKind.RocketBooster)) return 0.6f;
            return Build.Has(ModKind.RearBallast) ? 0.37f : 0f;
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
        void FixedUpdate()
        {
            velocityBefore = car.Velocity;
            if (car.Simulate) CatchOnBranches();
        }

        static readonly Collider[] trees = new Collider[32];
        float nextSnag;

        /// <summary>With a cargo rack, what is on the roof catches on trees the car passes close to.</summary>
        void CatchOnBranches()
        {
            if (Time.time < nextSnag || velocityBefore.sqrMagnitude < CargoSnag.SafeSpeed * CargoSnag.SafeSpeed) return;
            if (fitter == null || !fitter.IsReady || (fitter.Stats.quirks & CarQuirks.CargoSnags) == 0) return;
            if (!Array.Exists(stowed, c => c != null && !slots[c.Slot].frontEdge)) return;

            int count = Physics.OverlapSphereNonAlloc(transform.TransformPoint(slots[CargoPlaces.Roof].position), 4.5f, trees, ~0, QueryTriggerInteraction.Ignore);
            float speed = velocityBefore.magnitude;
            for (int t = 0; t < count; t++)
            {
                if (!trees[t].TryGetComponent(out Branches tree)) continue;
                for (int i = 0; i < stowed.Length; i++)
                {
                    var cargo = stowed[i];
                    if (cargo == null || slots[i].frontEdge) continue; // the boot is out of reach
                    Vector3 middle = transform.TransformPoint(StowPoint(i, cargo) + Vector3.up * cargo.Box.size.y * 0.5f);
                    if (!tree.AreAt(middle.y)) continue;
                    Vector3 across = Vector3.Cross(Vector3.up, velocityBefore).normalized, to = tree.transform.position - middle;
                    float halfWidth = (Mathf.Abs(Vector3.Dot(across, transform.right)) * cargo.HeldSize.x + Mathf.Abs(Vector3.Dot(across, transform.forward)) * cargo.HeldSize.z) * 0.5f;
                    if (!CargoSnag.Passes(to.x, to.z, velocityBefore.x, velocityBefore.z, Time.fixedDeltaTime, halfWidth, out float gap)) continue;
                    float bite = CargoSnag.Bite(speed, gap, tree.reach);
                    if (bite <= 0f) continue;

                    nextSnag = Time.time + 0.3f; // a dense wood would otherwise strip the roof at once
                    car.Body.AddForceAtPosition(velocityBefore / speed * -CargoSnag.Tug(bite, cargo.Type.weightKg), middle, ForceMode.Impulse);
                    if (TryGetComponent(out HitSensor sensor)) sensor.Snag();
                    cargo.Knock(bite * CargoSnag.KnockShare);
                    if (bite > slots[i].holds) cargo.ReleaseClear(velocityBefore * 0.3f + Vector3.up * 1.5f, car.Body, car.Body.worldCenterOfMass);
                    return;
                }
            }
        }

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

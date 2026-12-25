using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Cargo;
using Downhill.Cars;
using Downhill.OnFoot;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;
using Downhill.Rules.Mountain;
using Downhill.Rules.Run;
using Downhill.Towing;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace Downhill.Networking
{
    // The half that ties the run to the world, all on the host. The world says who holds which cargo, which cars are
    // wrecked and who has reached the stop. The run says what follows, and MatchWorld makes that so.
    public partial class NetworkRun
    {
        /// <summary>One player's car in the world, and whether it has just taken a hit that wrecks it.</summary>
        sealed class PlayerCar
        {
            public readonly CarController car;
            public readonly CarBoarding boarding;
            /// <summary>Acted on in the next physics tick, because a collision is no time to throw the driver out.</summary>
            public bool totalled;
            readonly CarDamage damage;

            public PlayerCar(CarController car)
            {
                this.car = car;
                boarding = car.GetComponent<CarBoarding>();
                damage = car.GetComponent<CarDamage>();
                if (damage != null) damage.Impact += OnImpact;
                car.WheelDetached += OnWheelDetached;
            }

            public void Forget()
            {
                if (damage != null) damage.Impact -= OnImpact;
                if (car != null) car.WheelDetached -= OnWheelDetached;
            }

            void OnImpact(float changeInSpeed) => totalled |= GarageRules.HitTotals(CarFitter.Config, changeInSpeed, damage.damageMultiplier);
            void OnWheelDetached(int wheel) => totalled |= GarageRules.WheelLossTotals(CarFitter.Config, car.damage.wheelDetached.Count(gone => gone));

            /// <summary>The car this player is in or on, whoever drives it. Null on foot.</summary>
            public CarBoarding Aboard => boarding == null ? null : boarding.Driving != null ? boarding.Driving : boarding.RidingWith;
            /// <summary>The player, if they are on foot.</summary>
            public PlayerWalker Walker => boarding != null ? boarding.Walker : null;
            public Vector3 PlayerPosition => boarding != null ? boarding.PlayerPosition : car.transform.position;
            /// <summary>The player is a passenger, in someone's car or on its roof.</summary>
            public bool Riding => boarding != null && boarding.RidingWith != null;
            /// <summary>The player has borrowed someone else's car.</summary>
            public bool Borrowing => boarding != null && boarding.Driving != null && boarding.Driving != boarding;
        }

        struct LastSeen { public Vector3 car, player; public Quaternion facing; }

        /// <summary>Set by NetSession before spawning: one prefab for each kind of cargo there is a model for.</summary>
        public GameObject[] CargoPrefabs { get; set; } = new GameObject[0];
        /// <summary>Where cars wait while there is no mountain. Set by NetSession too.</summary>
        public Transform[] WaitingSpots { get; set; } = new Transform[0];

        // By the run's own item objects: the world's cargo shares them, so knocks need no copying.
        readonly Dictionary<CargoItem, WorldCargo> cargoInWorld = new Dictionary<CargoItem, WorldCargo>();
        readonly Dictionary<int, LastSeen> lastSeen = new Dictionary<int, LastSeen>(); // where to put someone who rejoins
        bool onMountain; // the team has been taken up the generated mountain, so its camps count

        /// <summary>On the host: the team is on its way down the generated mountain.</summary>
        public bool DrivingDown => Run != null && onMountain && mountain.Layout != null && OnTheRoad;

        bool OnTheRoad => Run.state.phase == RunPhase.Driving;

        bool FindZone(int stop, out StopZone zone)
        {
            zone = default;
            if (!onMountain || mountain.Layout == null) return false;
            zone = StopZone.Of(mountain.Layout, stop);
            return true;
        }

        // ---------- World to run ----------

        void TotalWrecks()
        {
            foreach (var pair in cars.ToList())
            {
                if (!pair.Value.totalled) continue;
                pair.Value.totalled = false;
                Change(() => Run.TryTotalCar(pair.Key) && RecordWreck(pair.Key)); // refused in a camp, where a hit only does damage
            }
        }

        void ReadCargo()
        {
            if (Run.state.IsOver) return;
            // Everyone lets go before anyone picks up, or swapping one item for another could look like holding two.
            var held = cargoInWorld.Where(p => p.Value != null && p.Value.Straps == null).Select(p => (item: p.Key, world: p.Value, holder: HolderOf(p.Value))).ToList();
            foreach (var (item, _, holder) in held)
                if (item.carrierId != holder) Run.TrySetCarrier(item.id, CargoItem.Nobody);
            foreach (var (item, world, holder) in held)
                if (item.carrierId != holder && Run.state.FindCargo(item.id) == item && !Run.TrySetCarrier(item.id, holder)) LetGo(world);
            foreach (var (item, world) in cargoInWorld.Where(p => p.Value != null && p.Value.Straps != null).Select(p => (p.Key, p.Value)).ToList())
            {
                if (Run.state.FindCargo(item.id) != item || Run.TrySetCarriers(item.id, PlayerWith(world.Straps.CarAt(0)), PlayerWith(world.Straps.CarAt(1)))) continue;
                world.Straps.ReleaseAll();
                Run.TrySetCarriers(item.id, CargoItem.Nobody, CargoItem.Nobody);
            }
        }

        /// <summary>The player carrying it, in their arms or on their car, whoever is driving that.</summary>
        int HolderOf(WorldCargo cargo)
        {
            CarController car = null;
            if (cargo.Car != null) car = cargo.Car.GetComponent<CarController>();
            else if (cargo.Carrier != null && cargo.Carrier.TryGetComponent(out PlayerWalker walker) && walker.Car != null) car = walker.Car.Car;
            return PlayerWith(car);
        }

        int PlayerWith(CarController car)
        {
            if (car == null) return CargoItem.Nobody;
            foreach (var pair in cars) if (pair.Value.car == car) return pair.Key;
            return CargoItem.Nobody;
        }

        static void LetGo(WorldCargo cargo)
        {
            if (cargo.Car != null && cargo.Car.TryGetComponent(out CarController car)) cargo.ReleaseClear(car.Velocity, car.Body, car.Body.worldCenterOfMass);
            else if (cargo.Carrier != null) cargo.Carrier.Drop(Vector3.zero);
        }

        void LetGoOfAll(CarController car)
        {
            Unstrap(car);
            if (!car.TryGetComponent(out CarCargo stowage)) return;
            for (int i = 0; i < stowage.slots.Length; i++)
                if (stowage.At(i) != null) LetGo(stowage.At(i));
        }

        /// <summary>Takes two-car cargo off this car. It stays on the other one, if it was on two.</summary>
        static void Unstrap(CarController car)
        {
            foreach (var straps in CargoStraps.On(car)) straps.Release(car);
        }

        void CheckArrivals()
        {
            if (!OnTheRoad || !FindZone(Run.state.stop, out var zone)) return;
            foreach (var pair in cars.ToList())
            {
                var player = Run.state.FindPlayer(pair.Key);
                var its = pair.Value;
                if (!OnTheRoad) return; // that was the last of them
                if (player == null || player.arrived || its.car == null || !zone.Reached(mountain.ToMap(its.PlayerPosition))) continue;

                bool leftCar = its.car.Driverless && player.ride != Ride.OnFoot && zone.DistanceTo(mountain.ToMap(its.car.transform.position)) > StopZone.LeftBehind;
                if (leftCar) LetGoOfAll(its.car); // stays where the car was, as it would with a wreck
                if (Change(() => Run.TryArrive(pair.Key, leftCar, its.Riding)) && leftCar) PutAtStop(pair.Key, zone); // now their loaner
            }
        }

        /// <summary>Hands in what arrived players have with them in the camp it is bound for.</summary>
        void CheckDeliveries()
        {
            var s = Run.state;
            if (s.stop == 0 || !(OnTheRoad || s.phase == RunPhase.AtCamp || s.phase == RunPhase.QuotaCheck) || !FindZone(s.stop, out var zone)) return;
            ReadCargo();
            var here = s.cargo.Where(c => c.destinationStop == s.stop && c.carrierId != CargoItem.Nobody && s.FindPlayer(c.carrierId).arrived
                && cargoInWorld.TryGetValue(c, out var world) && world != null && zone.Contains(mountain.ToMap(world.transform.position))).ToList();
            if (here.Count == 0) return;
            Change(() =>
            {
                bool any = false;
                foreach (var item in here) any |= s.TryDeliver(item.carrierId, item.id);
                return any;
            });
        }

        // ---------- Run to world ----------

        void MatchWorld()
        {
            DropLeftCargo();
            MatchWrecks();
            KeepInCamp();
            MatchCargo();
        }

        /// <summary>A newcomer who gets a lift to the stop leaves what they were carrying. The rules have already taken it off them.</summary>
        void DropLeftCargo()
        {
            foreach (var pair in cars)
            {
                var player = Run.state.FindPlayer(pair.Key);
                var held = pair.Value.Walker != null ? pair.Value.Walker.Hands.Held : null;
                if (held != null && player.arrived && Run.state.cargo.Contains(held.item) && held.item.carrierId == CargoItem.Nobody) pair.Value.Walker.Hands.Drop(Vector3.zero);
            }
        }

        void MatchWrecks()
        {
            foreach (var pair in cars)
            {
                var (car, boarding) = (pair.Value.car, pair.Value.boarding);
                if (car == null || boarding == null) continue;
                bool wrecked = Run.state.FindPlayer(pair.Key).ride == Ride.OnFoot;
                if (wrecked && !boarding.Wrecked)
                {
                    LetGoOfAll(car);
                    car.parked = true;
                }
                bool restored = !wrecked && boarding.Wrecked;
                boarding.Wrecked = wrecked;
                if (wrecked && !car.Driverless) boarding.GetOut();
                // What they have now is a loaner, which is waiting in camp.
                if (!restored) continue;
                if (FindZone(Run.state.stop, out var zone)) PutAtStop(pair.Key, zone);
                else car.ResetUpright();
            }
        }

        /// <summary>
        /// Brings back anyone who has arrived and then strayed. It also takes the whole team up to the start line,
        /// which counts as a very long way to have strayed.
        /// </summary>
        void KeepInCamp()
        {
            if (Run.state.IsOver || !FindZone(Run.state.stop, out var zone)) return;
            foreach (var pair in cars)
            {
                var player = Run.state.FindPlayer(pair.Key);
                var its = pair.Value;
                if (its.car == null || !player.arrived) continue;
                // Whoever strayed in a borrowed car leaves it there, and is brought back by the last lines here.
                if (its.Borrowing && zone.MustComeBack(mountain.ToMap(its.PlayerPosition), !OnTheRoad)) its.boarding.Driving.GetOut();
                if (!IsTeammateOnTheWay(its) && zone.MustComeBack(mountain.ToMap(its.car.transform.position), !OnTheRoad))
                {
                    var towed = CargoStraps.On(its.car);
                    PutAtStop(pair.Key, zone);
                    foreach (var straps in towed) BringAlong(straps.GetComponent<WorldCargo>(), zone);
                }
            }
            // After every car, as passengers come along with the one they are in.
            foreach (var its in cars.Where(p => p.Value.car != null && Run.state.FindPlayer(p.Key).arrived).Select(p => p.Value))
                if (its.Walker != null && zone.MustComeBack(mountain.ToMap(its.PlayerPosition), !OnTheRoad)) MoveWalker(its, its.boarding.FreeSpot());
        }

        /// <summary>This car's owner is in, but someone still on their way down is driving it or riding in it. Fetching it would carry them past the rest of the stage.</summary>
        bool IsTeammateOnTheWay(PlayerCar its)
        {
            if (!OnTheRoad || its.boarding == null) return false;
            if (its.boarding.Riders.Any(IsOnTheWay)) return true;
            if (its.boarding.Driver == null || its.boarding.Driver == its.boarding) return false;
            var driver = Run.state.FindPlayer(PlayerWith(its.boarding.Driver.Car));
            return driver != null && !driver.arrived;
        }

        bool IsOnTheWay(PlayerWalker walker)
        {
            var player = walker.Car != null ? Run.state.FindPlayer(PlayerWith(walker.Car.Car)) : null;
            return OnTheRoad && player != null && !player.arrived;
        }

        /// <summary>
        /// What was strapped to a car that has been put back in camp would otherwise lie out of reach below it. If the
        /// other car still has it, it comes when that one does.
        /// </summary>
        void BringAlong(WorldCargo cargo, StopZone zone)
        {
            if (cargo.Straps.Count > 0 || zone.Contains(mountain.ToMap(cargo.transform.position))) return;
            var (at, facing) = LongSpot(zone, cargo.item.id, cargo.Box.size);
            cargo.Release(at, facing, Vector3.zero);
            Place(cargo, at, facing);
        }

        void MatchCargo()
        {
            var s = Run.state;
            foreach (var item in cargoInWorld.Keys.ToList())
            {
                if (s.cargo.Contains(item) && !item.onTheRun) continue; // the same object, not only the same id: ids start again with each run
                if (cargoInWorld[item] != null) cargoInWorld[item].GetComponent<NetworkObject>().Despawn();
                cargoInWorld.Remove(item);
            }
            foreach (var item in s.cargo.ToList())
                if (!cargoInWorld.ContainsKey(item) && !item.onTheRun) SpawnCargo(item); // MountainLife has those
        }

        void SpawnCargo(CargoItem item)
        {
            var prefab = CargoPrefabs.FirstOrDefault(p => p != null && p.GetComponent<WorldCargo>().item.typeId == item.typeId);
            cargoInWorld[item] = null; // tried, even if there is no model for it
            if (prefab == null)
            {
                Debug.LogWarning($"No cargo prefab for {item.typeId}, so it can't be seen or dropped.", this);
                return;
            }

            cars.TryGetValue(item.carrierId, out var carrier);
            if (carrier != null && carrier.car == null) carrier = null;
            Vector3 at;
            if (FindZone(Run.state.stop, out var zone)) at = mountain.ToWorld(zone.CargoSpot(item.id), 0.15f);
            else if (carrier != null) at = carrier.car.transform.position + carrier.car.transform.right * 3f + Vector3.up;
            else at = WaitingSpots.Length > 0 ? WaitingSpots[0].position + Vector3.up * 2f : Vector3.up * 2f;

            if (caughtAt is Vector3 spot) at = spot;

            Quaternion facing = Quaternion.identity;
            // Too big to hand to anyone. It waits on the ground for two cars to drive up to its ends.
            bool twoCar = item.Type.twoCar;
            if (twoCar && carrier == null && zone.HalfWidth <= 0) at += Vector3.right * 3f;
            if (twoCar && zone.HalfWidth > 0) (at, facing) = LongSpot(zone, item.id, prefab.GetComponent<BoxCollider>().size);

            var world = Instantiate(prefab, at, facing).GetComponent<WorldCargo>();
            world.item = item;
            world.GetComponent<NetworkObject>().Spawn(destroyWithScene: true);
            cargoInWorld[item] = world;
            if (carrier == null || twoCar) return;
            // A teammate may still be up the mountain with their car.
            bool carHere = zone.HalfWidth <= 0 || zone.DistanceTo(mountain.ToMap(carrier.car.transform.position)) <= StopZone.LeftBehind;

            // Straight into their arms, or on to their car. With no room it stays on the ground, and is nobody's.
            var walker = carrier.Walker;
            bool lift = carrier.boarding.RidingWith != null; // hands full would weigh the car down without it knowing
            if (walker != null && !lift && !walker.Limp && walker.Hands.Held == null) world.PutInHands(walker.Hands);
            else if (carHere && !carrier.boarding.Wrecked && carrier.car.TryGetComponent(out CarCargo stowage)
                     && stowage.FindRoom(world, carrier.car.transform.position - carrier.car.transform.forward * 3f, out int slot)) world.PutOnCar(stowage, slot);
        }

        /// <summary>Where two-car cargo lies in a camp, its long side along the way the cars drive.</summary>
        (Vector3 at, Quaternion facing) LongSpot(StopZone zone, int id, Vector3 size) =>
            (mountain.ToWorld(zone.LongCargoSpot(id), 0.15f), mountain.Downhill * Quaternion.Euler(0f, size.x > size.z ? 90f : 0f, 0f));

        /// <summary>The cargo put out for trying things with isn't part of any run, so it doesn't come along.</summary>
        static void ClearLooseCargo()
        {
            foreach (var cargo in WorldCargo.All.ToList())
                if (cargo.item.id == 0 && cargo.TryGetComponent(out NetworkObject o) && o.IsSpawned) o.Despawn();
        }

        // ---------- Moving players about ----------

        /// <summary>Puts a player's car down in a free spot at this stop, and the player beside it if they are out of it.</summary>
        void PutAtStop(int id, StopZone zone)
        {
            var its = cars[id];
            Vector3 at = default;
            for (int i = 0; i < NetSession.MaxPlayers; i++)
            {
                at = mountain.ToWorld(zone.CarSpot(id + i), 1.2f);
                if (CarController.All.All(c => c == its.car || (c.transform.position - at).sqrMagnitude > 12f)) break;
            }
            // Nobody gets a lift past the rest of the stage in it.
            if (its.boarding != null) foreach (var rider in its.boarding.Riders.Where(IsOnTheWay).ToList()) rider.GetOff();
            MoveCar(its.car, at, mountain.Downhill);
            if (its.Walker != null && zone.DistanceTo(mountain.ToMap(its.PlayerPosition)) > 0) MoveWalker(its, its.boarding.FreeSpot());
        }

        void TakeToWaitingSpots()
        {
            onMountain = false;
            if (WaitingSpots.Length == 0) return;
            int i = 0;
            foreach (var car in CarsHere().Values)
            {
                var spot = WaitingSpots[i++ % WaitingSpots.Length];
                MoveCar(car, spot.position, spot.rotation);
                if (car.TryGetComponent(out CarBoarding boarding) && boarding.Walker != null) MoveWalker(boarding.Walker, boarding.FreeSpot());
            }
        }

        static void MoveCar(CarController car, Vector3 position, Quaternion rotation)
        {
            TowRope.DetachAll(car); // or the rope would drag one after the other
            if (car.TryGetComponent(out Winch winch)) winch.Release(); // or it would pull the car back
            Unstrap(car);
            RopeGrab.LetGoOf(car);
            car.Body.linearVelocity = car.Body.angularVelocity = Vector3.zero;
            car.Body.position = position;
            car.Body.rotation = rotation;
            car.parked = car.Driverless;
            car.Held = !car.Driverless;
            Place(car, position, rotation);
        }

        static void MoveWalker(PlayerCar its, Vector3 feet) => MoveWalker(its.Walker, feet);

        static void MoveWalker(PlayerWalker walker, Vector3 feet)
        {
            walker.MoveTo(feet);
            Place(walker, feet, walker.transform.rotation);
        }

        /// <summary>Moves it at once on every machine, instead of sliding it across the map.</summary>
        static void Place(Component thing, Vector3 position, Quaternion rotation)
        {
            thing.transform.SetPositionAndRotation(position, rotation);
            if (thing.TryGetComponent(out NetworkTransform net) && net.IsSpawned) net.Teleport(position, rotation, thing.transform.localScale);
            Physics.SyncTransforms();
        }

        void RememberPlaces()
        {
            if (!onMountain) return;
            foreach (var pair in cars)
                if (pair.Value.car != null)
                    lastSeen[pair.Key] = new LastSeen
                    {
                        car = pair.Value.car.transform.position, facing = pair.Value.car.transform.rotation, player = pair.Value.PlayerPosition,
                    };
        }

        /// <summary>Someone has come back mid-run, in a new car at the waiting spots. Puts them where they left off.</summary>
        void PlaceRejoined(int id)
        {
            var player = Run.state.FindPlayer(id);
            if (!FindZone(Run.state.stop, out var zone)) return;
            if (player.arrived) { PutAtStop(id, zone); return; }
            if (player.newcomer) { PlaceNewcomer(id); return; }

            FindZone(Run.state.stop - 1, out var last);
            // The team may have moved on to a later stage since.
            if (!lastSeen.TryGetValue(id, out var seen) || mountain.ToMap(seen.car).Z < last.StartZ) { PutAtStop(id, last); return; }
            Vector3 heading = Vector3.ProjectOnPlane(seen.facing * Vector3.forward, Vector3.up);
            MoveCar(cars[id].car, seen.car + Vector3.up * 0.5f, heading.sqrMagnitude > 0.01f ? Quaternion.LookRotation(heading) : mountain.Downhill);
            if (player.ride != Ride.OnFoot) return;
            MatchWrecks(); // gets them out of it
            if (cars[id].Walker != null) MoveWalker(cars[id], seen.player + Vector3.up * 0.2f);
        }

        /// <summary>
        /// Someone new has joined partway down a stage. They have no car up here: theirs stays at the waiting spots, out
        /// of play, until a stop turns it into their loaner. They get the seat beside a teammate, or stand near one.
        /// </summary>
        void PlaceNewcomer(int id)
        {
            var its = cars[id];
            MatchWrecks(); // gets them out of it
            if (its.Walker == null) return;
            var team = cars.Where(p => p.Key != id && p.Value.boarding != null && p.Value.car != null && IsOnMountain(p.Key)).Select(p => p.Value.boarding).ToList();
            foreach (var mate in team)
            {
                var lift = mate.Driving;
                if (lift == null || !lift.Passenger.IsFree) continue;
                MoveWalker(its, lift.transform.position); // at once on clients, or they would slide there
                if (lift.Passenger.TryTake(its.Walker)) return;
            }
            var near = team.FirstOrDefault();
            if (near != null)
            {
                its.boarding.LastCar = near.LastCar; // rescued to there if they get stuck
                MoveWalker(its, near.Driving != null ? near.Driving.FreeSpot() : near.SpotBeside(near.PlayerPosition));
            }
            else if (FindZone(Run.state.stop - 1, out var last)) MoveWalker(its, mountain.ToWorld(last.CarSpot(id), 0.2f)); // alone on the stage
        }

        /// <summary>Still on the way down, and not waiting to be placed themselves.</summary>
        bool IsOnMountain(int id)
        {
            var player = Run.state.FindPlayer(id);
            return player != null && !player.arrived && !(player.newcomer && IsAtWaitingSpots(cars[id]));
        }

        /// <summary>For a newcomer, whose car is still where cars wait: whether they are there too.</summary>
        static bool IsAtWaitingSpots(PlayerCar its) => (its.PlayerPosition - its.car.transform.position).sqrMagnitude < 50f * 50f;

        /// <summary>Being rescued takes a newcomer to the last car they were near. If that has left the game it takes them to their own, off the mountain.</summary>
        void FetchNewcomers()
        {
            if (!OnTheRoad || !onMountain || mountain.Layout == null) return;
            foreach (var pair in cars.ToList())
            {
                var player = Run.state.FindPlayer(pair.Key);
                if (player.newcomer && !player.arrived && pair.Value.car != null && IsAtWaitingSpots(pair.Value)) PlaceNewcomer(pair.Key);
            }
        }
    }
}

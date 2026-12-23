using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Cargo;
using Downhill.Cars;
using Downhill.OnFoot;
using Downhill.Rules.Economy;
using Downhill.Rules.Mountain;
using Downhill.Rules.Run;
using Downhill.Towing;
using Downhill.World;
using Unity.Netcode;
using UnityEngine;

namespace Downhill.Networking
{
    // What happens on the way down. The host watches the cars and cargo every physics tick: for stunts, for who escorts
    // whom, for crates giving way, and for what did the damage, which makes the report at the end. StuntJudge, RunState
    // and IncidentLog decide what any of it is worth.
    public partial class NetworkRun
    {
        /// <summary>How each carried item's escort pay is coming along. Sent apart from the run, as it always changes.</summary>
        public class EscortSync : INetworkSerializable, IEquatable<EscortSync>
        {
            /// <summary>Cargo ids, and for each the share of the way it was escorted in percent and who is near it now.</summary>
            public int[] items = new int[0], percents = new int[0], escorts = new int[0];

            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
            {
                s.SerializeValue(ref items);
                s.SerializeValue(ref percents);
                s.SerializeValue(ref escorts);
            }

            public bool Equals(EscortSync o) => o != null && items.AsSpan().SequenceEqual(o.items) && percents.AsSpan().SequenceEqual(o.percents) && escorts.AsSpan().SequenceEqual(o.escorts);
            public override bool Equals(object obj) => Equals(obj as EscortSync);
            public override int GetHashCode() => items.Length;
        }

        public class ReportSync : INetworkSerializable, IEquatable<ReportSync>
        {
            /// <summary>From IncidentReport, a few hundred bytes. Empty when there is none.</summary>
            public byte[] report = new byte[0];

            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter => s.SerializeValue(ref report);

            public bool Equals(ReportSync o) => o != null && report.AsSpan().SequenceEqual(o.report);
            public override bool Equals(object obj) => Equals(obj as ReportSync);
            public override int GetHashCode() => report.Length;
        }

        const float KnocksLoose = 3f;       // a hit this hard, m/s, may take cargo off whoever has it. Less is only a bump
        const float CarHalfWidth = 0.9f, LooksAround = 4f;
        const float LiftSpeed = 7.5f, LiftReach = 3f; // a car this fast with someone this close alongside is carrying them: nobody runs so fast
        const float EscortNews = 1f;        // seconds between updates

        readonly NetworkVariable<EscortSync> escorts = new NetworkVariable<EscortSync>(new EscortSync());
        readonly NetworkVariable<ReportSync> report = new NetworkVariable<ReportSync>(new ReportSync());

        /// <summary>Raised on every machine for a stunt that has been paid: the player, what they did and the dollars.</summary>
        public event Action<int, StyleMove, int> StuntPaid;
        public EscortSync Escorts => escorts.Value;
        IncidentReport lastReport;

        /// <summary>What went wrong on this mountain (0 is the first), or null while it isn't known.</summary>
        public IncidentReport ReportOf(int mountainNumber) => lastReport != null && lastReport.mountain == mountainNumber ? lastReport : null;

        /// <summary>Who had an item at the last look, and the state it was in.</summary>
        sealed class Carried
        {
            public float condition;
            public int holder = CargoItem.Nobody;
            /// <summary>What it was on or in: one or two cars, or a player on foot and what they were riding.</summary>
            public Component on, alsoOn;
        }

        // Host only, new for each mountain. Null between mountains.
        StuntJudge judge;
        IncidentLog incidents;
        int judgedStop;
        float nextEscortNews;
        Vector3? caughtAt; // where a runaway has just been caught, for SpawnCargo
        readonly Dictionary<CargoItem, Carried> carried = new Dictionary<CargoItem, Carried>();
        readonly HashSet<(int player, int thing)> missed = new HashSet<(int, int)>();
        readonly Dictionary<GameObject, HitSensor.Hits> hits = new Dictionary<GameObject, HitSensor.Hits>(); // this tick's
        static readonly Collider[] around = new Collider[48];
        // Filled afresh every tick.
        readonly List<CargoItem> gone = new List<CargoItem>();
        readonly Component[] suspects = new Component[3];
        readonly Dictionary<int, CarController> driving = new Dictionary<int, CarController>(); // by who is at the wheel

        void StartRoad()
        {
            MountainLife.OnTheRun = id => Run?.state.FindCargo(id)?.onTheRun ?? false;
            report.OnValueChanged += OnReport;
            OnReport(null, report.Value);
        }

        void StopRoad()
        {
            report.OnValueChanged -= OnReport;
            if (ReferenceEquals(WalkerHands.Salvage, this)) MountainLife.OnTheRun = null;
        }

        void OnReport(ReportSync before, ReportSync now) => lastReport = IncidentReport.Read(now.report);

        /// <summary>The team is at the top of a mountain, and nothing has happened yet.</summary>
        void NewRoad()
        {
            judge = new StuntJudge();
            incidents = new IncidentLog(Run.state.mountain);
            judgedStop = 0;
            carried.Clear();
            missed.Clear();
            report.Value = new ReportSync();
        }

        /// <summary>Called before anything is published. Once the mountain is over, whichever way, its report goes out with the news of that.</summary>
        void FileReport()
        {
            if (incidents == null || Run == null) return;
            if (!Run.state.IsOver && Run.state.phase != RunPhase.Garage) return;
            if (Run.state.phase != RunPhase.Garage || Run.lastSettlement != null) report.Value = new ReportSync { report = incidents.Finish(Run.state.ledger).Write() };
            incidents = null;
            judge = null;
            escorts.Value = new EscortSync();
        }

        /// <summary>Every physics tick, before anything is done about wrecks.</summary>
        void WatchRoad()
        {
            hits.Clear();
            if (incidents == null) return;
            foreach (var its in cars.Values)
            {
                Look(its.car);
                Look(its.Walker);
                if (its.Walker != null && its.Walker.Riding) Look(its.Walker.Mount);
            }
            WatchCargo();
            if (!OnTheRoad) return;
            Run.state.TickEscorts(Time.fixedDeltaTime, MetresBetween);
            if (Time.time >= nextEscortNews) TellEscorts();
            if (DrivingDown) WatchStunts();
        }

        // ---------- What did it ----------

        void Look(Component body)
        {
            if (body == null || hits.ContainsKey(body.gameObject)) return;
            if (!body.TryGetComponent(out HitSensor sensor)) sensor = body.gameObject.AddComponent<HitSensor>();
            hits.Add(body.gameObject, sensor.Take());
        }

        HitSensor.Hits HitsOn(Component body) => body != null && hits.TryGetValue(body.gameObject, out var its) ? its : default;

        /// <summary>What has just hit this car, player, mount or item, and how hard. Unknown if nothing was seen to.</summary>
        Blame BlameFor(Component body, out float change)
        {
            var its = HitsOn(body);
            change = its.change;
            if (its.snagged && change < KnocksLoose) return new Blame(Cause.Branches);
            var what = CauseOf(its);
            return (what.cause == Cause.Ground || what.cause == Cause.Fall) && RideOf(body) is Cause ride ? new Blame(ride) : what;
        }

        /// <summary>Being on this explains a bad landing. Null if it doesn't.</summary>
        static Cause? RideOf(Component mount) => mount is Animal animal
            ? animal.Kind == AnimalKind.Goat ? Cause.GoatRide : animal.Kind == AnimalKind.Cow ? Cause.CowRide : Cause.PigRide : mount is Sled ? Cause.SledRide : (Cause?)null;

        Blame CauseOf(HitSensor.Hits its)
        {
            var thing = its.hardest;
            if (thing == null) return new Blame(Cause.Unknown);
            if (thing is TerrainCollider) return new Blame(its.fell ? Cause.Fall : Cause.Ground);
            if (thing.attachedRigidbody != null)
            {
                var body = thing.attachedRigidbody;
                if (body.TryGetComponent(out CarController car))
                {
                    int driver = DriverOf(car);
                    return driver == CargoItem.Nobody ? new Blame(car.Driverless ? Cause.EmptyCar : Cause.Unknown) : new Blame(Cause.DrivenCar, driver);
                }
                if (body.TryGetComponent(out PlayerWalker walker))
                {
                    int id = walker.Car != null ? PlayerWith(walker.Car.Car) : CargoItem.Nobody;
                    return id == CargoItem.Nobody ? new Blame(Cause.Unknown) : new Blame(Cause.Walker, id);
                }
                if (body.TryGetComponent(out Animal animal)) return new Blame(animal.Kind == AnimalKind.Goat ? Cause.Goat : animal.Kind == AnimalKind.Cow ? Cause.Cow : Cause.Pig);
                if (body.GetComponentInParent<LoggingTruck>() != null) return new Blame(Cause.LoggingTruck);
                if (body.TryGetComponent(out WorldCargo _)) return new Blame(Cause.OtherCargo);
                if (body.TryGetComponent(out LoosePart _)) return new Blame(Cause.LoosePart);
                return new Blame(IsRollingRock(body) ? Cause.RollingRock : Cause.Unknown);
            }
            if (thing.TryGetComponent(out Branches _)) return new Blame(Cause.Tree);
            // MountainBuilder names each prop after its kind.
            if (Enum.TryParse(thing.name, out PropKind prop))
                return new Blame(prop == PropKind.Boulder ? Cause.Boulder : prop == PropKind.Ramp ? its.fell ? Cause.Fall : Cause.Ground : Cause.CampProp);
            return new Blame(thing.name == "Walls" ? Cause.MapEdge : Cause.Unknown);
        }

        static bool IsRollingRock(Rigidbody body) => body.name == "FallingRock"; // as SlidingRocks calls them

        /// <summary>The player at the wheel of this car, whoever's it is.</summary>
        int DriverOf(CarController car) =>
            car != null && !car.Driverless && car.TryGetComponent(out CarBoarding boarding) && boarding.Driver != null ? PlayerWith(boarding.Driver.Car) : CargoItem.Nobody;

        /// <summary>Part of totalling a car, so that it is on record even if that ends the run. Always true.</summary>
        bool RecordWreck(int id)
        {
            var car = cars[id].car;
            incidents?.Wrecked(id, DriverOf(car), BlameFor(car, out _), Time.time);
            return true;
        }

        void WatchCargo()
        {
            List<(CargoItem item, Vector3 at)> broken = null;
            gone.Clear();
            foreach (var item in carried.Keys) if (!cargoInWorld.ContainsKey(item)) gone.Add(item);
            foreach (var item in gone) carried.Remove(item);
            foreach (var (item, world) in cargoInWorld)
            {
                if (world == null) continue;
                Look(world);
                if (!carried.TryGetValue(item, out var was)) carried.Add(item, was = new Carried { condition = item.condition });

                // They may just have been thrown off it.
                if (was.alsoOn is Ridable) Look(was.alsoOn);

                Component on, alsoOn = null;
                int holder, partner = CargoItem.Nobody;
                if (world.Straps != null)
                {
                    (on, alsoOn) = (world.Straps.CarAt(0), world.Straps.CarAt(1));
                    if (on == null) (on, alsoOn) = (alsoOn, null);
                    (holder, partner) = (PlayerWith(on as CarController), PlayerWith(alsoOn as CarController));
                    if (holder == CargoItem.Nobody) (holder, partner) = (partner, holder);
                }
                else
                {
                    on = world.Car != null ? world.Car.GetComponent<CarController>() : world.Carrier != null ? world.Carrier.GetComponent<PlayerWalker>() : (Component)null;
                    if (on is PlayerWalker rider && rider.Riding) alsoOn = rider.Mount;
                    holder = HolderOf(world);
                }

                // Whatever hit it, or what it was on when it was hit.
                var blame = new Blame(Cause.Unknown);
                float hardest = 0f;
                (suspects[0], suspects[1], suspects[2]) = (was.on, was.alsoOn, world);
                foreach (var body in suspects)
                {
                    var its = BlameFor(body, out float change);
                    if (its.cause == Cause.Branches) change = Mathf.Max(change, KnocksLoose);
                    if (change <= hardest) continue;
                    hardest = change;
                    blame = its;
                }

                bool hurt = item.condition < was.condition;
                if (hurt) incidents.Damaged(item.id, blame, (was.condition - item.condition) * item.value * item.payPercent / 100f, Time.time);
                was.condition = item.condition;
                if (was.holder != CargoItem.Nobody && holder == CargoItem.Nobody)
                {
                    Blame? shaken = null; // put down
                    if (was.on == null) shaken = new Blame(Cause.PlayerLeft); // the car or player it was on is gone altogether
                    else if (hardest >= KnocksLoose || was.on is PlayerWalker walker && walker.Limp) shaken = blame;
                    incidents.LetGo(item.id, shaken, Time.time);
                }
                if (holder != CargoItem.Nobody) incidents.Held(item, holder, partner);
                (was.on, was.alsoOn, was.holder) = (on, alsoOn, holder);

                if (!item.Type.live || item.uncrated || item.condition > Run.state.config.crateBreaksAt || !onMountain || MountainLife.Current == null) continue;
                incidents.Bolted(item.id, hurt ? blame : new Blame(Cause.Unknown), Time.time);
                (broken ??= new List<(CargoItem, Vector3)>()).Add((item, world.transform.position));
            }
            if (broken == null) return;
            foreach (var (item, at) in broken)
                if (Change(() => Run.state.TryBolt(item.id))) MountainLife.Current.LetLoose(item.id, at);
        }

        // ---------- Catching what ran off ----------

        public bool CanCatch(PlayerWalker walker, int cargoId)
        {
            int id = PlayerOf(walker);
            if (id == PlayerRoster.Nobody || Run.state.IsOver) return false;
            var item = Run.state.FindCargo(cargoId);
            return item != null && item.onTheRun;
        }

        public void Catch(PlayerWalker walker, int cargoId)
        {
            if (!IsServer || MountainLife.Current == null || !CanCatch(walker, cargoId)) return;
            var animal = MountainLife.Current.FindRunaway(cargoId);
            if (animal == null) return;
            int id = PlayerOf(walker);
            caughtAt = animal.transform.position + Vector3.up * 0.1f;
            Change(() => Run.state.TryCatch(id, cargoId)); // which puts it in their arms
            caughtAt = null;
            MountainLife.Current.ClearRunaways();
        }

        // ---------- Escorts ----------

        /// <summary>Endless for two in or on the same car: escorts are for keeping separate cars together.</summary>
        float MetresBetween(int a, int b)
        {
            if (!cars.TryGetValue(a, out var one) || !cars.TryGetValue(b, out var other) || one.car == null || other.car == null) return float.PositiveInfinity;
            var aboard = one.Aboard;
            return aboard != null && aboard == other.Aboard ? float.PositiveInfinity : Vector3.Distance(one.PlayerPosition, other.PlayerPosition);
        }

        void TellEscorts()
        {
            nextEscortNews = Time.time + EscortNews;
            var s = Run.state;
            var on = s.cargo.Where(c => c.carrierId != CargoItem.Nobody && !s.FindPlayer(c.carrierId).arrived).ToList();
            var now = new EscortSync
            {
                items = on.Select(c => c.id).ToArray(),
                percents = on.Select(c => Mathf.FloorToInt(c.EscortShare * 100f)).ToArray(),
                escorts = on.Select(c => s.EscortOf(c, MetresBetween)).ToArray(),
            };
            if (!now.Equals(escorts.Value)) escorts.Value = now;
        }

        // ---------- Stunts ----------

        void WatchStunts()
        {
            var s = Run.state;
            if (judgedStop != s.stop)
            {
                judgedStop = s.stop;
                judge.NewStage();
            }
            judge.Step(Time.fixedDeltaTime);

            driving.Clear();
            foreach (var its in cars.Values)
            {
                int driver = DriverOf(its.car);
                if (driver != CargoItem.Nobody && !its.totalled) driving[driver] = its.car;
            }
            foreach (var pair in cars)
            {
                var player = s.FindPlayer(pair.Key);
                if (!driving.TryGetValue(pair.Key, out var car) || player.arrived) { judge.NotDriving(pair.Key); continue; }
                var its = HitsOn(car);
                Vector3 at = mountain.Space.InverseTransformPoint(car.transform.position);
                judge.Drive(new DriveSample
                {
                    player = pair.Key, car = car.GetHashCode(), x = at.x, y = at.y, z = at.z, speed = car.Velocity.magnitude,
                    airborne = car.GroundedWheelCount == 0 && !its.touching, touching = its.touchingThing,
                    onWheels = car.GroundedWheelCount >= 2 && car.transform.up.y > 0.5f,
                }, Time.fixedDeltaTime);
                LookForNearMisses(pair.Key, car);
            }
            foreach (var pair in cars)
                if (pair.Value.car != null && !s.FindPlayer(pair.Key).arrived)
                    judge.At(pair.Key, (float)mountain.ToMap(pair.Value.PlayerPosition).Z, RescuerOf(pair.Key, pair.Value));

            while (judge.Take(out var stunt))
                if (Change(() => s.TryAwardStyle(stunt.player, stunt.move))) StuntRpc(stunt.player, (byte)stunt.move, s.config.StyleBonus(stunt.move));
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        void StuntRpc(int player, byte move, int dollars) => StuntPaid?.Invoke(player, (StyleMove)move, dollars);

        /// <summary>Trees, rocks, animals and the truck. Not teammates, who could do it on purpose.</summary>
        void LookForNearMisses(int player, CarController car)
        {
            if (!judge.FastEnough(player)) return;
            Vector3 middle = car.Body.worldCenterOfMass, velocity = car.Velocity;
            int count = Physics.OverlapSphereNonAlloc(middle, LooksAround, around, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var thing = around[i];
                if (thing is TerrainCollider) continue;
                var body = thing.attachedRigidbody;
                Component what = null;
                if (body == null) what = thing.TryGetComponent(out Branches _) || thing.name == nameof(PropKind.Boulder) ? thing : null;
                else if (body.TryGetComponent(out Animal animal)) what = animal;
                else if (IsRollingRock(body)) what = body;
                else what = body.GetComponentInParent<LoggingTruck>();
                if (what == null) continue;

                Vector3 to = thing.ClosestPoint(middle) - middle, passing = body != null ? velocity - body.linearVelocity : velocity;
                if (Mathf.Abs(to.y) > 1f || !CargoSnag.Passes(to.x, to.z, passing.x, passing.z, Time.fixedDeltaTime, CarHalfWidth, out float gap)) continue;
                var once = (player, what.GetHashCode());
                if (!missed.Contains(once) && judge.Passed(player, gap)) missed.Add(once);
            }
        }

        /// <summary>
        /// Who is getting a player down the mountain, or Nobody. Only a player whose car is a wreck, or has lost a wheel,
        /// can be rescued. Either costs far more than the bonus, so it isn't worth doing on purpose.
        /// </summary>
        int RescuerOf(int id, PlayerCar its)
        {
            var player = Run.state.FindPlayer(id);
            if (player.newcomer) return CargoItem.Nobody; // on foot because they have only just joined
            if (player.ride != Ride.OnFoot)
            {
                bool stuck = driving.TryGetValue(id, out var own) && own == its.car && Enumerable.Range(0, CarDamageState.WheelCount).Any(own.IsDetached);
                if (!stuck) return CargoItem.Nobody;
                foreach (var pair in driving)
                    if (pair.Value.TryGetComponent(out TowRope rope) && rope.Towed == own) return NotArrived(pair.Key);
                return CargoItem.Nobody;
            }
            var walker = its.Walker;
            if (walker == null || walker.Mount is Animal) return CargoItem.Nobody; // a goat needs no thanks
            foreach (var pair in driving)
            {
                if (pair.Key == id || pair.Value.Velocity.magnitude < LiftSpeed) continue;
                bool roped = walker.Rope.Car == pair.Value;
                var moving = walker.Riding && walker.Mount.Body != null ? walker.Mount.Body : walker.Body;
                if (roped || (pair.Value.Body.ClosestPointOnBounds(walker.transform.position) - walker.transform.position).magnitude < LiftReach
                    && (moving.linearVelocity - pair.Value.Velocity).magnitude < LiftReach) return NotArrived(pair.Key);
            }
            return CargoItem.Nobody;
        }

        int NotArrived(int id) => Run.state.FindPlayer(id).arrived ? CargoItem.Nobody : id;
    }
}

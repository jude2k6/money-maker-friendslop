using System;
using System.Collections.Generic;
using Downhill.Animation;
using Downhill.Cargo;
using Downhill.OnFoot;
using Downhill.Rules.Garage;
using Downhill.Towing;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// Fits a garage build to the car: how it drives, what it weighs and which mods can be seen on it.
    /// <para>
    /// The order is prefab, then tuning (F10), then build. This keeps the stock numbers, meaning the prefab's or
    /// whatever the tuning panel last set, and works every build out from those. So fitting twice, or going back
    /// to stock, never adds up, and tuning a car with mods on tunes the car underneath them. The catch: while
    /// the game runs, change these numbers through CarTuning.ApplyTo, because the next fitting overwrites
    /// anything written straight to the car.
    /// </para>
    /// Every machine fits the build, but on network clients only the looks matter.
    /// <para>
    /// A loaner is a build with another body, which CarBody swaps in, and is never stretched. The wheels, hitches and
    /// colliders of every body go where its BodyShape says, whatever the prefab has.
    /// </para>
    /// </summary>
    [RequireComponent(typeof(CarController), typeof(RocketMisfire), typeof(RocketEffects))]
    [RequireComponent(typeof(Winch))]
    public class CarFitter : MonoBehaviour
    {
        [Serializable]
        public struct ModModel
        {
            public ModKind kind;
            public GameObject model;
        }

        /// <summary>What each mod does. The debug panel lists the mods from here too.</summary>
        public static readonly GarageConfig Config = new GarageConfig();

        [Tooltip("Every mod's model, already in place on the car. Hidden until it is fitted. Big tires has one per wheel.")]
        public ModModel[] modModels = new ModModel[0];
        [Tooltip("Hidden while big tires are fitted.")]
        public GameObject[] stockWheels = new GameObject[0];

        /// <summary>False until Awake has read the stock numbers, and always false on a prefab.</summary>
        public bool IsReady { get; private set; }

        /// <summary>The car's numbers with the build on.</summary>
        public CarBuildStats Stats { get; private set; }

        /// <summary>Where the parts of the body are with this wheelbase. Anything given in the stock car's space goes through it.</summary>
        public StretchMap Body { get; private set; }

        /// <summary>The numbers and looks have just changed.</summary>
        public event Action Refitted;
        /// <summary>A crash broke this mod off. Raised on the machine simulating the car.</summary>
        public event Action<ModKind> BrokeOff;

        CarController car;
        CarDamage damage;
        CarLoad load;
        CarBody body;
        CarBuild build, lost;
        BodyStretch stretch;

        CarTuning stockTuning;
        CarBuildStats stockRest; // what CarTuning doesn't cover
        int weightCount;
        readonly ModelJoint[] springs = new ModelJoint[4];

        /// <summary>What is fitted now. Mods with no slot to go in are dropped.</summary>
        public CarBuild Build
        {
            get => build;
            set
            {
                value = value.Checked(Config);
                if (value.Equals(build)) return;
                build = value;
                lost = default; // whoever set this knows what is on the car
                if (IsReady) Apply(); // or else Awake does
            }
        }

        /// <summary>A copy of the tuning underneath the build.</summary>
        public CarTuning StockTuning => stockTuning.Copy();

        void Awake()
        {
            car = GetComponent<CarController>();
            damage = GetComponent<CarDamage>();
            load = GetComponent<CarLoad>();
            body = GetComponent<CarBody>();

            stockTuning = CarTuning.Read(car);
            if (body != null && body.FitColliders() && TryGetComponent(out Rigidbody mass))
            {
                // Unity worked out how hard it is to turn from the boxes on the prefab. For a loaner it does so again by itself.
                Physics.SyncTransforms();
                mass.ResetInertiaTensor();
            }
            var own = CarBody.ShapeOf(this, null);
            stockRest = new CarBuildStats
            {
                wheelbase = own.frontAxle - own.rearAxle,
                wheelRadius = car.wheelRadius,
                looseSurfaceGrip = car.looseSurfaceGrip,
                rolloverResistance = car.rolloverResistance,
            };
            if (damage != null)
            {
                stockRest.damageMultiplier = damage.damageMultiplier;
                stockRest.axleResistance = damage.axleResistance;
            }
            for (int i = 0; i < springs.Length; i++) springs[i] = CarParts.ModsOf(this).Spring(i);

            // The wheels follow the axles, the driver follows the seat, and loaners only come in one size.
            var leaveOut = new HashSet<Transform> { car.frontHitch, car.rearHitch };
            if (body != null) foreach (var loaner in body.loaners) if (loaner != null) leaveOut.Add(loaner.transform);
            foreach (var wheel in car.wheels) leaveOut.Add(wheel.visual);
            if (TryGetComponent(out CarDriver seat) && seat.driver != null) leaveOut.Add(seat.driver.transform);
            stretch = new BodyStretch(transform, leaveOut);

            IsReady = true;
            Apply();
        }

        /// <summary>Changes the numbers underneath the build, then fits the build again on top.</summary>
        public void Retune(CarTuning tuning)
        {
            stockTuning = tuning.Copy(); // the tuning panel goes on changing its own
            Apply();
        }

        void Apply()
        {
            var stock = stockRest.Copy();
            stockTuning.WriteTo(stock);
            Stats = Config.Stats(build, stock);

            stockTuning.With(Stats).WriteTo(car);
            car.wheelRadius = Stats.wheelRadius;
            car.looseSurfaceGrip = Stats.looseSurfaceGrip;
            car.rolloverResistance = Stats.rolloverResistance;
            bool swapped = body != null && body.Show(build.Loaner);
            var shape = CarBody.ShapeOf(this, build.Loaner);
            Body = MapOf(build, shape, Stats.wheelbase / stock.wheelbase);
            for (int i = 0; i < car.wheels.Length; i++) car.wheels[i].localPosition = WheelMount(shape, Body, i);
            stretch.Apply(Body);
            if (car.frontHitch != null) car.frontHitch.localPosition = new Vector3(0f, shape.hitchHeight, Body.Map(shape.frontHitch));
            if (car.rearHitch != null) car.rearHitch.localPosition = new Vector3(0f, shape.hitchHeight, Body.Map(shape.rearHitch));
            if (swapped) OnSwapped();

            if (damage != null)
            {
                damage.damageMultiplier = Stats.damageMultiplier;
                damage.axleResistance = Stats.axleResistance;
            }
            FitWeights();
            GetComponent<RocketMisfire>().enabled = (Stats.quirks & CarQuirks.RocketMisfires) != 0;
            ShowMods();
            Refitted?.Invoke();
        }

        /// <summary>How a body bends to its wheelbase. Loaners only come in one size.</summary>
        public static StretchMap MapOf(CarBuild build, BodyShape shape, float stretch) =>
            build.Loaner != null ? default : new StretchMap(shape.frontAxle, shape.rearAxle, stretch, shape.cabinEnd);

        /// <summary>Where a wheel's spring is fixed: front left, front right, rear left, rear right.</summary>
        public static Vector3 WheelMount(BodyShape shape, StretchMap map, int wheel) =>
            new Vector3(wheel % 2 == 0 ? -shape.wheelSide : shape.wheelSide, shape.wheelHeight, map.Map(wheel < 2 ? shape.frontAxle : shape.rearAxle));

        /// <summary>The car has become another one, where it stands.</summary>
        void OnSwapped()
        {
            if (load != null) load.Remeasure();
            if (!car.Simulate || car.Body == null) return; // still waking up
            TowRope.DetachAll(car); // tied to a hitch that has moved
            foreach (var straps in CargoStraps.On(car)) straps.Release(car);
            RopeGrab.LetGoOf(car);
            GetComponent<Winch>().Release();
            car.Body.position += Vector3.up * 0.3f; // the new body may be longer or lower than the ground here allows
        }

        /// <summary>
        /// A crash takes a mod off the car. The build changes at once, and the garage hears of it through
        /// <see cref="TakeLostMods"/>. Only for the machine simulating the car.
        /// </summary>
        public void BreakOff(ModKind kind)
        {
            if (!build.Has(kind)) return;
            ThrowOff(kind);
            build = build.Without(kind);
            lost = lost.With(kind);
            Apply();
            BrokeOff?.Invoke(kind);
        }

        /// <summary>Leaves a copy of the mod on the mountain and hides it on the car.</summary>
        public void ThrowOff(ModKind kind)
        {
            Debris.Throw(car, PartKind.Mod, (int)kind, 60f, car.Velocity + transform.up * 3f + UnityEngine.Random.insideUnitSphere * 1.5f);
            foreach (var m in modModels)
                if (m.kind == kind && m.model != null) m.model.SetActive(false);
        }

        /// <summary>Mods broken off since this was last asked, for the garage's record.</summary>
        public CarBuild TakeLostMods()
        {
            var taken = lost;
            lost = default;
            return taken;
        }

        /// <summary>Puts back the mods that broke off. A debug aid: in a run they are gone until someone finds them.</summary>
        public void RefitLostMods()
        {
            var whole = build;
            foreach (var spec in Config.mods) if (lost.Has(spec.kind)) whole = whole.With(spec.kind);
            Build = whole;
        }

        void FitWeights()
        {
            if (load == null) return;
            for (int i = 0; i < Stats.weights.Count; i++)
            {
                var w = Stats.weights[i];
                load.Set("mod/" + i, w.kg, new Vector3(w.x, w.y, Body.Map(w.z)));
            }
            for (int i = Stats.weights.Count; i < weightCount; i++) load.Remove("mod/" + i);
            weightCount = Stats.weights.Count;
        }

        void ShowMods()
        {
            foreach (var m in modModels)
                if (m.model != null) m.model.SetActive(build.Has(m.kind));
            foreach (var wheel in stockWheels)
                if (wheel != null) wheel.SetActive(!build.Has(ModKind.BigTires));

            // Some mods sit on or across a panel, which would swing right through them.
            var held = CarPanels.None;
            if (build.Has(ModKind.RollCage)) held |= CarPanels.LeftDoor | CarPanels.RightDoor;
            if (build.Has(ModKind.FrontBallast)) held |= CarPanels.Bonnet;
            if (build.Has(ModKind.RearBallast) || build.Has(ModKind.RocketBooster)) held |= CarPanels.Boot;
            if (TryGetComponent(out CarAnimator animator)) animator.HeldShut = held;
        }

        /// <summary>The lift kit's springs squash and stretch with the wheels.</summary>
        void LateUpdate()
        {
            if (!build.Has(ModKind.LiftKit)) return;
            for (int i = 0; i < springs.Length; i++)
            {
                var wheel = car.wheels[i].visual;
                if (springs[i] == null || wheel == null || car.IsDetached(i)) continue;
                springs[i].Set(transform.InverseTransformPoint(wheel.position).y - 0.25f); // modelled with the wheel at 0.25
            }
        }
    }
}

using System;
using Downhill.Animation;
using Downhill.Rules.Garage;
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
    /// </summary>
    [RequireComponent(typeof(CarController), typeof(RocketMisfire))]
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

        /// <summary>The car's numbers with the build on. Includes cargoCapacity and quirks, which nothing on the car reads.</summary>
        public CarBuildStats Stats { get; private set; }

        CarController car;
        CarDamage damage;
        CarLoad load;
        CarBuild build;

        CarTuning stockTuning;
        CarBuildStats stockRest; // what CarTuning doesn't cover
        readonly float[] stockWheelZ = new float[4];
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

            stockTuning = CarTuning.Read(car);
            for (int i = 0; i < stockWheelZ.Length; i++) stockWheelZ[i] = car.wheels[i].localPosition.z;
            stockRest = new CarBuildStats
            {
                wheelbase = stockWheelZ[0] - stockWheelZ[2],
                wheelRadius = car.wheelRadius,
                looseSurfaceGrip = car.looseSurfaceGrip,
                rolloverResistance = car.rolloverResistance,
            };
            if (damage != null)
            {
                stockRest.damageMultiplier = damage.damageMultiplier;
                stockRest.axleResistance = damage.axleResistance;
            }
            foreach (var joint in GetComponentsInChildren<ModelJoint>(true))
                for (int i = 0; i < springs.Length; i++)
                    if (joint.name == "Spring_" + car.wheels[i].name) springs[i] = joint;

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
            // Moves the axles only. The body and its colliders keep their length.
            float middle = (stockWheelZ[0] + stockWheelZ[2]) / 2f, stretch = Stats.wheelbase / stock.wheelbase;
            for (int i = 0; i < stockWheelZ.Length; i++) car.wheels[i].localPosition.z = middle + (stockWheelZ[i] - middle) * stretch;

            if (damage != null)
            {
                damage.damageMultiplier = Stats.damageMultiplier;
                damage.axleResistance = Stats.axleResistance;
            }
            FitWeights();
            GetComponent<RocketMisfire>().enabled = (Stats.quirks & CarQuirks.RocketMisfires) != 0;
            ShowMods();
        }

        void FitWeights()
        {
            if (load == null) return;
            for (int i = 0; i < Stats.weights.Count; i++)
            {
                var w = Stats.weights[i];
                load.Set("mod/" + i, w.kg, new Vector3(w.x, w.y, w.z));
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

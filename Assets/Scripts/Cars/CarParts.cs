using System;
using System.Collections.Generic;
using Downhill.Animation;
using Downhill.Rules.Garage;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>The parts of one body that the game moves, lights or puts people at. Any of them can be missing.</summary>
    [Serializable]
    public sealed class BodyParts
    {
        [Header("Inside")]
        [Tooltip("Where the driver's hips go. By name: DriverSeat.")]
        public Transform driverSeat;
        [Tooltip("The driver's feet go here. By name: Pedals.")]
        public Transform pedals;
        [Tooltip("Needs a ModelJoint to turn. By name: SteeringWheel.")]
        public Transform steeringWheel;
        [Tooltip("Lit while the CB is in use. By name: CBLamp.")]
        public Renderer radioLamp;
        [Tooltip("Needs a ModelJoint to be lifted. By name: CBMic.")]
        public Transform radioMic;

        [Header("Outside")]
        [Tooltip("The left headlight's beam starts here. By name: LightPoint_L.")]
        public Transform leftBeam;
        [Tooltip("By name: LightPoint_R.")]
        public Transform rightBeam;
        [Tooltip("Needs one of the glass materials. By name: Windshield.")]
        public Renderer windshield;
        [Tooltip("From the foot to the tip. By name: Antenna, Antenna2, Antenna3.")]
        public ModelJoint[] aerial = new ModelJoint[0];

        [Header("Panels, each by its hinge")]
        [Tooltip("By name: Door_L.")] public ModelJoint leftDoor;
        [Tooltip("By name: Door_R.")] public ModelJoint rightDoor;
        [Tooltip("By name: Bonnet.")] public ModelJoint bonnet;
        [Tooltip("By name: Boot.")] public ModelJoint boot;
        [Tooltip("By name: Bumper_F.")] public ModelJoint frontBumper;
        [Tooltip("By name: Bumper_R.")] public ModelJoint rearBumper;

        [Header("Materials. Left empty, by how their names start")]
        [Tooltip("Turns milky when smashed. By name: Glass.")]
        public Material[] glass = new Material[0];
        [Tooltip("Has to have Emission ticked. By name: Headlight.")]
        public Material[] headlights = new Material[0];
        [Tooltip("Has to have Emission ticked. By name: Taillight.")]
        public Material[] taillights = new Material[0];

        public bool IsGlass(Material m) => Is(m, glass, CarPartNames.Glass);
        public bool IsHeadlight(Material m) => Is(m, headlights, CarPartNames.Headlight);
        public bool IsTaillight(Material m) => Is(m, taillights, CarPartNames.Taillight);

        static bool Is(Material m, Material[] assigned, string name)
        {
            if (m == null) return false;
            bool any = false;
            if (assigned != null)
                foreach (var one in assigned)
                {
                    if (one == null) continue;
                    if (one == m) return true;
                    any = true;
                }
            return !any && m.name.StartsWith(name);
        }

        /// <summary>One of CarPanels' bits.</summary>
        public ModelJoint Panel(CarPanels flag)
        {
            switch (flag)
            {
                case CarPanels.LeftDoor: return leftDoor;
                case CarPanels.RightDoor: return rightDoor;
                case CarPanels.Bonnet: return bonnet;
                case CarPanels.Boot: return boot;
                case CarPanels.FrontBumper: return frontBumper;
                case CarPanels.RearBumper: return rearBumper;
                default: return null;
            }
        }

        /// <summary>Every part with the name it goes by in CarPartNames, null where there is none.</summary>
        public IEnumerable<(string name, Component part)> All()
        {
            yield return (CarPartNames.DriverSeat, driverSeat);
            yield return (CarPartNames.Pedals, pedals);
            yield return (CarPartNames.SteeringWheel, steeringWheel);
            yield return (CarPartNames.RadioLamp, radioLamp);
            yield return (CarPartNames.RadioMic, radioMic);
            yield return (CarPartNames.LeftBeam, leftBeam);
            yield return (CarPartNames.RightBeam, rightBeam);
            yield return (CarPartNames.Windshield, windshield);
            for (int i = 0; i < CarPartNames.Aerial.Length; i++) yield return (CarPartNames.Aerial[i], aerial != null && i < aerial.Length ? aerial[i] : null);
            yield return (CarPartNames.LeftDoor, leftDoor);
            yield return (CarPartNames.RightDoor, rightDoor);
            yield return (CarPartNames.Bonnet, bonnet);
            yield return (CarPartNames.Boot, boot);
            yield return (CarPartNames.FrontBumper, frontBumper);
            yield return (CarPartNames.RearBumper, rearBumper);
        }

        /// <summary>These parts, with every gap filled by name from the parts given. The last of a name counts.</summary>
        internal BodyParts Filled(IEnumerable<Transform> from)
        {
            var named = new Dictionary<string, Transform>();
            foreach (var t in from) named[t.name] = t;
            T Find<T>(T assigned, string name) where T : Component =>
                assigned != null ? assigned : named.TryGetValue(name, out var t) && t.TryGetComponent(out T part) ? part : null;

            var whips = new ModelJoint[CarPartNames.Aerial.Length];
            for (int i = 0; i < whips.Length; i++) whips[i] = Find(aerial != null && i < aerial.Length ? aerial[i] : null, CarPartNames.Aerial[i]);
            return new BodyParts
            {
                driverSeat = Find(driverSeat, CarPartNames.DriverSeat), pedals = Find(pedals, CarPartNames.Pedals), steeringWheel = Find(steeringWheel, CarPartNames.SteeringWheel),
                radioLamp = Find(radioLamp, CarPartNames.RadioLamp), radioMic = Find(radioMic, CarPartNames.RadioMic),
                leftBeam = Find(leftBeam, CarPartNames.LeftBeam), rightBeam = Find(rightBeam, CarPartNames.RightBeam),
                windshield = Find(windshield, CarPartNames.Windshield), aerial = whips,
                leftDoor = Find(leftDoor, CarPartNames.LeftDoor), rightDoor = Find(rightDoor, CarPartNames.RightDoor),
                bonnet = Find(bonnet, CarPartNames.Bonnet), boot = Find(boot, CarPartNames.Boot),
                frontBumper = Find(frontBumper, CarPartNames.FrontBumper), rearBumper = Find(rearBumper, CarPartNames.RearBumper),
                glass = glass, headlights = headlights, taillights = taillights,
            };
        }
    }

    /// <summary>The same for the mods, which are on the car whatever its body.</summary>
    [Serializable]
    public sealed class ModParts
    {
        [Tooltip("Turns as the winch reels in. By name: Drum.")]
        public ModelJoint winchDrum;
        [Tooltip("The rocket's flame comes out behind this. By name: Nozzle.")]
        public Transform rocketNozzle;
        [Tooltip("The lift kit's: front left, front right, rear left, rear right. By name: Spring_FL, Spring_FR, Spring_RL, Spring_RR.")]
        public ModelJoint[] springs = new ModelJoint[0];

        public ModelJoint Spring(int wheel) => springs != null && wheel < springs.Length ? springs[wheel] : null;

        internal ModParts Filled(IEnumerable<Transform> from)
        {
            var found = new ModParts { winchDrum = winchDrum, rocketNozzle = rocketNozzle, springs = new ModelJoint[CarPartNames.Wheels.Length] };
            for (int i = 0; i < found.springs.Length; i++) found.springs[i] = Spring(i);
            foreach (var t in from)
            {
                if (winchDrum == null && t.name == CarPartNames.WinchDrum && t.TryGetComponent(out ModelJoint drum)) found.winchDrum = drum;
                if (rocketNozzle == null && t.name == CarPartNames.RocketNozzle) found.rocketNozzle = t;
                for (int i = 0; i < found.springs.Length; i++)
                    if (Spring(i) == null && t.name == CarPartNames.Spring + CarPartNames.Wheels[i] && t.TryGetComponent(out ModelJoint spring)) found.springs[i] = spring;
            }
            return found;
        }
    }

    /// <summary>
    /// Which parts of its models the car uses, for each body it can have. Point a field at a part to use a model with
    /// other names. An empty one is found by today's name (CarPartNames), so the generated models need nothing filled in.
    /// <para>
    /// Everything that needs a part asks <see cref="Of(Component)"/>, and again on every <see cref="CarBody.Changed"/>, as
    /// that gives the parts of the body the car has now. It works before anything has woken, and on a prefab. Building
    /// the test scenes again keeps what is filled in here, as long as the parts still have the names they had.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public class CarParts : MonoBehaviour
    {
        [Tooltip("The player's own car.")]
        public BodyParts own = new BodyParts();
        [Tooltip("The same for each loaner, in LoanerBody order: milk float, golf cart, hearse.")]
        public BodyParts[] loaners = new BodyParts[0];
        public ModParts mods = new ModParts();

        readonly Dictionary<int, BodyParts> found = new Dictionary<int, BodyParts>(); // -1 is its own
        ModParts foundMods;

        /// <summary>The parts of the body the car has now.</summary>
        public static BodyParts Of(Component car) => Of(car, car.TryGetComponent(out CarBody body) ? body.Loaner : null);

        /// <summary>The parts of one of its bodies, shown or not. Null is its own.</summary>
        public static BodyParts Of(Component car, LoanerBody? which)
        {
            var list = On(car);
            int key = which is LoanerBody loaner ? (int)loaner : -1;
            if (list != null && list.found.TryGetValue(key, out var known)) return known;
            var assigned = list == null ? null : key < 0 ? list.own : list.loaners != null && key < list.loaners.Length ? list.loaners[key] : null;
            var parts = (assigned ?? new BodyParts()).Filled(CarBody.Parts<Transform>(car, which));
            if (Keeps(car)) list.found[key] = parts;
            return parts;
        }

        public static ModParts ModsOf(Component car)
        {
            var list = On(car);
            if (list != null && list.foundMods != null) return list.foundMods;
            var parts = (list?.mods ?? new ModParts()).Filled(car.GetComponentsInChildren<Transform>(true));
            if (Keeps(car)) list.foundMods = parts;
            return parts;
        }

        /// <summary>A lamp lens of the car's, whichever body it is on. Its material is one that builds keep the glowing shader for.</summary>
        public static Material LensOf(Component car)
        {
            Material Look(LoanerBody? which)
            {
                var parts = Of(car, which);
                foreach (var r in CarBody.Parts<Renderer>(car, which))
                    foreach (var m in r.sharedMaterials)
                        if (parts.IsHeadlight(m)) return m;
                return null;
            }
            var lens = Look(null);
            foreach (LoanerBody loaner in Enum.GetValues(typeof(LoanerBody))) if (lens == null) lens = Look(loaner);
            return lens;
        }

        /// <summary>The car moves this part itself, so nothing else should.</summary>
        public static bool Moves(Component car, ModelJoint joint)
        {
            bool Has(LoanerBody? which)
            {
                foreach (var (_, part) in Of(car, which).All()) if (part != null && part.transform == joint.transform) return true;
                return false;
            }
            if (Has(null)) return true;
            foreach (LoanerBody loaner in Enum.GetValues(typeof(LoanerBody))) if (Has(loaner)) return true;
            return false;
        }

        // A car from before there was a list gets an empty one. A prefab must not be changed, nor remembered, as it can be rebuilt.
        static bool Keeps(Component car) => car.gameObject.scene.IsValid();
        static CarParts On(Component car) => car.TryGetComponent(out CarParts list) ? list : Keeps(car) ? car.gameObject.AddComponent<CarParts>() : null;
    }
}

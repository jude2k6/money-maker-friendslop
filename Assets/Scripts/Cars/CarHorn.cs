using Downhill.Controls;
using Downhill.Haptics;
using Downhill.Towing;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// The car's horn, which a hard crash can jam on (see HornJam). The machine simulating the car decides, and NetworkCar
    /// sends everyone else the State. A driver hears their own horn at once, without waiting for the host.
    /// CarSound makes the noise.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class CarHorn : MonoBehaviour
    {
        public static readonly HornConfig Config = new HornConfig();

        /// <summary>What everyone has to be told. It also counts the tow rope snapping, which only the host sees.</summary>
        public HornState State { get; private set; }

        /// <summary>Its driver is sounding it, as heard on this machine.</summary>
        public bool Sounding { get; private set; }
        /// <summary>Its driver has the button down.</summary>
        public bool Pressed { get; private set; }
        /// <summary>How long it has been stuck, seconds, as far as this machine knows.</summary>
        public float StuckFor { get; private set; }

        readonly HornJam jam = new HornJam(Config);
        CarController car;
        CarDamage damage;
        CarHaptics haptics;
        TowRope rope;
        CarBody body;
        DamageHeard before;
        StuckHornPrompt prompt;
        int snaps;
        bool letGo = true;

        void Awake()
        {
            car = GetComponent<CarController>();
            damage = GetComponent<CarDamage>();
            haptics = GetComponent<CarHaptics>();
            rope = GetComponent<TowRope>();
            body = GetComponent<CarBody>();
            car.damage.EnsureArrays();
            before = DamageHeard.Of(car.damage);
        }

        void OnEnable()
        {
            if (damage != null) damage.Impact += OnImpact;
            if (rope != null) rope.Snapped += OnSnapped;
            if (body != null) body.Changed += jam.Free; // it is another car's horn now
        }

        void OnDisable()
        {
            if (damage != null) damage.Impact -= OnImpact;
            if (rope != null) rope.Snapped -= OnSnapped;
            if (body != null) body.Changed -= jam.Free;
            if (prompt != null) prompt.enabled = false;
        }

        void OnImpact(float changeInSpeed) => jam.Crash(changeInSpeed, Random.value);
        void OnSnapped(CarController other) => snaps++;

        /// <summary>Network clients: what the host says. A horn that was stuck before we joined has faded already.</summary>
        public void ShowRemote(HornState now, bool initial)
        {
            State = now;
            if (initial && now.Jammed) StuckFor = Config.drones;
        }

        void FixedUpdate()
        {
            if (!car.Simulate) return;
            var now = DamageHeard.Of(car.damage);
            if (now.Since(before).repaired) jam.Free();
            before = now;
            jam.Step(Time.fixedDeltaTime, car.Input.horn);
            State = new HornState(jam.Sounding, jam.Jammed, snaps);
        }

        void Update()
        {
            bool mine = haptics != null && haptics.locallyDriven && !car.Driverless;
            StuckFor = State.Jammed ? StuckFor + Time.deltaTime : 0f;
            if (car.Simulate || !mine)
            {
                Pressed = car.Simulate ? car.Input.horn : State.Sounding;
                Sounding = State.Sounding;
            }
            else
            {
                Pressed = DriverControls.Read().horn;
                if (!Pressed) letGo = true;
                else if (State.Jammed) letGo = false; // as in HornJam: the thump that frees it isn't a honk
                Sounding = Pressed && letGo && !State.Jammed;
            }

            bool tell = mine && State.Jammed;
            if (tell && prompt == null) prompt = gameObject.AddComponent<StuckHornPrompt>();
            if (prompt != null && prompt.enabled != tell) prompt.enabled = tell;
        }
    }

    /// <summary>Tells the driver how to shut a stuck horn up. Only there while they need it.</summary>
    public class StuckHornPrompt : MonoBehaviour
    {
        string text;
        GUIStyle style;

        void OnEnable() => text = $"The horn is stuck! Thump it: {DriverControls.HornHelp()}, over and over";

        void OnGUI()
        {
            if (DriverControls.MenuOpen) return;
            float scale = Mathf.Max(0.75f, Screen.height / 1080f);
            if (style == null) style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
            style.normal.textColor = Color.white;
            style.fontSize = Mathf.RoundToInt(24f * scale);
            float width = Mathf.Min(Screen.width * 0.9f, 780f * scale), height = Screen.width * 0.9f < 780f * scale ? 90f * scale : 52f * scale;
            GUI.Box(new Rect((Screen.width - width) * 0.5f, Screen.height * 0.78f - height * 0.5f, width, height), text, style);
        }
    }
}

using System.Collections.Generic;
using Downhill.Cars;
using Downhill.Controls;
using Downhill.Networking;
using Downhill.OnFoot;
using Downhill.Radio;
using Downhill.Replay;
using Downhill.Rules;
using Downhill.Rules.Run;
using Downhill.Settings;
using Downhill.Towing;
using UnityEngine;

namespace Downhill.Menus
{
    /// <summary>
    /// The dashboard, at the bottom right: speed, revs, gear, slope, lean, warning lights, damage, load and the tow rope of
    /// the car this machine's player is in, whoever's it is and whether or not they drive it. It adds itself to every
    /// scene. What it says comes from this machine's own copy of the car, which on a client the host keeps up to date.
    /// The instruments are CarReadings', DashLayout says where they go and DashGauges draws them.
    /// </summary>
    public class DriverHud : MonoBehaviour
    {
        public const float Width = DashLayout.Width, Margin = DashLayout.Margin;
        const float Refresh = 0.1f, StrainWarning = 0.8f;

        static Rect taken;
        static int shownFrame = -10;
        /// <summary>Where it is on the screen, in MenuStyle's units, for others to stay clear of. Empty if it isn't there.</summary>
        public static Rect Taken => Time.frameCount - shownFrame <= 1 ? taken : default;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => shownFrame = -10; // frames are counted from 0 again

        CarController car, last;
        CarReadings readings;
        readonly DashGauges gauges = new DashGauges();
        bool driving;

        /// <summary>The dashboard, the car this machine's player is in (or null), and whether they drive it.</summary>
        public static DriverHud Current { get; private set; }
        public CarController Car => car;
        public bool Driving => driving;
        CarRadio radio; // their own car's, as that is the one they talk through

        string speed = "", lines = "", hint;
        float nextRefresh, nextSearch, taut;
        bool tied, straining;
        NetworkRun run;
        GUIStyle dial, list, middle;
        DashLayout at;
        (float, float, bool, float) laidOutFor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (FindAnyObjectByType<DriverHud>() == null) DontDestroyOnLoad(new GameObject("DriverHud", typeof(DriverHud)));
        }

        /// <summary>The car this machine's player is in, driving or not, or null while they are on foot.</summary>
        void FindCar()
        {
            car = null;
            driving = false;
            radio = null;
            foreach (var own in CarController.All)
            {
                if (own.TryGetComponent(out NetworkCar net) && net.IsSpawned)
                {
                    if (!net.IsOwner || !net.NetworkObject.IsPlayerObject) continue; // the host owns the wreck too
                    car = net.Aboard;
                    driving = car != null && net.Driven == car;
                }
                else if (own.TryGetComponent(out LocalCarInput _)) // the solo scenes
                {
                    driving = !own.Driverless;
                    var walker = own.TryGetComponent(out CarBoarding boarding) ? boarding.Walker : null;
                    car = driving ? own : walker != null && walker.Mount is CarSeat seat && seat != null ? seat.Boarding.Car : null;
                }
                else continue;
                own.TryGetComponent(out radio);
                return;
            }
        }

        void OnEnable() => Current = this;
        void OnDestroy() => gauges.Free();

        void Update()
        {
            FindCar();
            if (car != last) (last, nextRefresh, readings) = (car, 0f, car != null ? CarReadings.Of(car) : null);
            if (car == null) return;
            if (driving && DriverControls.Read().resetPressed) OnFlipPressed();
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + Refresh;
            Read();
        }

        /// <summary>The host decides, but its answer would come too late to be any use, and the rules are the same here.</summary>
        void OnFlipPressed()
        {
            if (!car.Simulate && car.CanFlip == FlipAnswer.Ok) car.Flipping.Flipped(); // the host does the same with its own
        }

        void Read()
        {
            bool mph = GameSettings.SpeedInMph;
            speed = $"<size=46><b>{SettingsRules.SpeedNumber(readings.Speed, mph)}</b></size> {SettingsRules.SpeedUnit(mph)}";

            var said = DamageWords.Of(car.damage, car.TryGetComponent(out CarAnimator animator) ? animator.HeldShut : CarPanels.None);
            string load = LoadWords();
            if (load != null) said.Add(load);
            ReadRope(said);
            if (driving && car.TryGetComponent(out CarLights lights) && lights.Held) said.Add("Handbrake on");
            if (radio != null && radio.IsTalking && radio.NoMicrophone) said.Add("No microphone found");
            lines = string.Join("\n", said);
            hint = driving ? Hint() : null;
        }

        string Hint()
        {
            var answer = car.CanFlip;
            if (answer == FlipAnswer.NotTipped || answer == FlipAnswer.TooFast) return null; // still rolling, it may yet land on its wheels
            string how = car.transform.up.y < FlipRules.Config.tippedUp ? "Tipped over" : "Stuck";
            return answer == FlipAnswer.Ok ? $"{how}: press {DriverControls.FlipHelp()}" : $"{how}: {DriverControls.FlipHelp()} works again in {Mathf.CeilToInt(car.Flipping.Wait)} s";
        }

        /// <summary>
        /// Every machine puts mods and stowed cargo on its own copy of the car. Only the host adds the people riding on it, so
        /// a client does that here.
        /// </summary>
        string LoadWords()
        {
            if (!car.TryGetComponent(out CarLoad load)) return null;
            var balance = load.Balance;
            if (balance.mass <= 0f) return null; // not worked out yet
            if (!car.Simulate && car.TryGetComponent(out CarBoarding boarding))
            {
                var riders = new List<Weight>();
                foreach (var seat in new[] { boarding.Passenger, boarding.Roof })
                    if (seat != null && seat.Rider != null) riders.Add(seat.RiderWeight);
                if (riders.Count > 0) balance = LoadBalance.Combine(balance, riders);
            }
            Vector3 empty = car.centerOfMass;
            return DamageWords.Load(balance, empty.x, empty.z, car.wheels[1].localPosition.x, car.wheels[0].localPosition.z, car.wheels[2].localPosition.z);
        }

        /// <summary>The rope behind this car, and one from a car towing it.</summary>
        void ReadRope(List<string> said)
        {
            tied = car.TryGetComponent(out TowRope rope) && rope.IsAttached;
            taut = tied ? rope.Tension01 : 0f;
            straining = tied && rope.SnapShare > StrainWarning;
            foreach (var other in CarController.All)
            {
                if (other == car || !other.TryGetComponent(out TowRope theirs) || theirs.Towed != car) continue;
                tied = true;
                taut = Mathf.Max(taut, theirs.Tension01);
                straining |= theirs.SnapShare > StrainWarning;
            }
            if (!driving || rope == null || rope.IsAttached || car.TryGetComponent(out Winch winch) && winch.IsOut) return;
            if (rope.FindHitch(out var near, out _)) said.Add($"Rope can reach: {NameOf(near)}");
        }

        string NameOf(CarController other)
        {
            if (!other.TryGetComponent(out NetworkCar net) || !net.IsSpawned) return other.name;
            if (!net.NetworkObject.IsPlayerObject) return "the wreck";
            if (net.IsOwner) return "your own car"; // while driving someone else's
            if (run == null && Time.unscaledTime >= nextSearch)
            {
                nextSearch = Time.unscaledTime + 1f;
                run = FindAnyObjectByType<NetworkRun>();
            }
            int player = run != null ? run.PlayerOfClient(net.OwnerClientId) : PlayerRoster.Nobody;
            return player == PlayerRoster.Nobody ? "a teammate's car" : RunText.Player(player) + "'s car";
        }

        void OnGUI()
        {
            GUI.depth = 1; // behind every menu and prompt
            if (Event.current.type != EventType.Repaint || car == null || readings == null || DriverControls.MenuOpen || CrashTheatre.OnScreen != null) return;
            MenuStyle.Prepare();
            if (dial == null || dial.normal.background == null)
            {
                dial = new GUIStyle(MenuStyle.Hud) { richText = true, alignment = TextAnchor.LowerRight, wordWrap = false };
                list = new GUIStyle(MenuStyle.Hud) { alignment = TextAnchor.MiddleRight };
                middle = new GUIStyle(MenuStyle.Hud) { fontSize = 24, wordWrap = false };
            }
            var before = GUI.matrix;
            var text = GUI.contentColor;
            float scale = MenuStyle.Scale, width = Screen.width / scale, height = Screen.height / scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            var need = (width, height, tied, lines.Length > 0 ? list.CalcHeight(new GUIContent(lines), Width) : 0f);
            if (at == null || need != laidOutFor) (at, laidOutFor) = (new DashLayout(need.width, need.height, need.tied, need.Item4), need);
            GUI.Label(DashGauges.ToRect(at.speed), speed, dial);
            gauges.Draw(at, readings);
            if (tied) DrawStrain(DashGauges.ToRect(at.strain));
            if (lines.Length > 0) GUI.Label(DashGauges.ToRect(at.words), lines, list);
            taken = DashGauges.ToRect(at.all);
            shownFrame = Time.frameCount;

            if (hint != null)
            {
                GUI.contentColor = MenuStyle.Focus;
                Vector2 size = middle.CalcSize(new GUIContent(hint));
                GUI.Label(new Rect(DashLayout.Beside(width, ref size.x, size.x), height * 0.737f - size.y, size.x, size.y), hint, middle); // between the prompts, at any text size
            }
            GUI.matrix = before;
            GUI.contentColor = text;
        }

        void DrawStrain(Rect at)
        {
            GUI.Label(at, GUIContent.none, MenuStyle.Hud);
            GUI.Label(new Rect(at.x, at.y, 136f, at.height), straining ? "Rope snapping" : taut > 0f ? "Rope taut" : "Rope slack", MenuStyle.Value);
            var bar = new Rect(at.x + 136f, at.y + 11f, at.width - 148f, at.height - 22f);
            var tint = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.25f);
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            GUI.color = straining ? DashGauges.Warning : DashGauges.Calm;
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * taut, bar.height), Texture2D.whiteTexture);
            GUI.color = tint;
        }
    }
}

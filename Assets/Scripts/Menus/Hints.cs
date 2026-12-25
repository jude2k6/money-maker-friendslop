using Downhill.Animation;
using Downhill.CameraRig;
using Downhill.Cargo;
using Downhill.Cars;
using Downhill.Controls;
using Downhill.Networking;
using Downhill.OnFoot;
using Downhill.Replay;
using Downhill.Rules.Economy;
using Downhill.Settings;
using Downhill.Towing;
using Downhill.World;
using UnityEngine;

namespace Downhill.Menus
{
    /// <summary>
    /// Short advice the first time something matters, at the top right, or on the left if there is no room, clear of the dashboard, the prompts and the
    /// route strip. It takes no input and pauses nothing, and is gone while a menu, a screen or the replay is up.
    /// Settings switches it off or starts it over. It adds itself to every scene. What it says and when is HintRules
    /// and HintBoard; this only looks at what the player on this machine is doing.
    /// </summary>
    public class Hints : MonoBehaviour
    {
        const float LookEvery = 0.2f;
        /// <summary>Throttle against a car that hasn't moved for this long, seconds, is being stuck.</summary>
        const float StuckAfter = 6f, Still = 1f;
        /// <summary>How near a car on its side has to be, metres from its middle.</summary>
        const float NearCar = 5f;

        static Hints instance;

        static Rect taken;
        static int shownFrame = -10;
        /// <summary>Where the hint is on the screen, in MenuStyle's units, for others to stay clear of. Empty if there is none.</summary>
        public static Rect Taken => Time.frameCount - shownFrame <= 1 ? taken : default;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => shownFrame = -10; // frames are counted from 0 again

        HintBoard board;
        NetworkRun run;
        LocalWalkerInput walking;
        int matters, done;
        float nextLook, nextSearch, stuckFor, flipHeld;
        bool hidden;
        WorldCargo carried;
        string words = "";
        GUIStyle style;
        Hint? placed; // the one that onLeft is about
        bool onLeft;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (instance != null) return;
            var go = new GameObject("Hints");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<Hints>();
        }

        /// <summary>Every hint is new again.</summary>
        public static void ShowAgain()
        {
            GameSettings.HintsSeen = "";
            if (instance != null) instance.board?.Forget();
        }

        void Awake() => board = new HintBoard(HintRules.Read(GameSettings.HintsSeen));

        void Update()
        {
            var hud = DriverHud.Current;
            var car = hud != null ? hud.Car : null;
            bool driving = car != null && hud.Driving;
            if (Time.unscaledTime >= nextSearch)
            {
                nextSearch = Time.unscaledTime + 1f;
                if (run == null) run = FindAnyObjectByType<NetworkRun>();
                walking = FindAnyObjectByType<LocalWalkerInput>();
            }
            var walker = walking != null ? walking.GetComponent<PlayerWalker>() : null;

            hidden = !GameSettings.Hints || car == null && walker == null || DriverControls.MenuOpen
                || CrashTheatre.OnScreen != null || SpectateCamera.Watching;
            float seconds = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            Watch(car, driving, walker, seconds);
            if (Time.unscaledTime >= nextLook)
            {
                nextLook = Time.unscaledTime + LookEvery;
                matters = Look(car, driving, walker);
                if (board.Showing is Hint up) words = Say(up);
            }
            var before = board.Showing;
            if (board.Tick(matters, done, seconds, hidden)) GameSettings.HintsSeen = HintRules.Write(board.Seen);
            done = 0;
            if (board.Showing != before && board.Showing is Hint now) words = Say(now);
        }

        static string Say(Hint hint) => HintRules.Words(hint, DriverControls.HintKey, DriverControls.OnGamepad, UnstuckRules.HoldSeconds, GameSettings.RouteStrip);

        void Did(Hint hint) => done |= HintRules.Bit(hint);

        /// <summary>What has to be seen as it happens. Every frame.</summary>
        void Watch(CarController car, bool driving, PlayerWalker walker, float seconds)
        {
            float throttle = 0f;
            if (driving)
            {
                var input = DriverControls.Read();
                throttle = Mathf.Abs(input.throttle);
                if (throttle > 0.2f && Mathf.Abs(car.ForwardSpeed) > 3f) Did(Hint.Drive);
                if (input.resetPressed && Tipped(car)) Did(Hint.Flip);
                if (car.TryGetComponent(out TowRope rope) && rope.IsAttached) Did(Hint.Tow);
            }
            stuckFor = driving && throttle > 0.5f && !Tipped(car) && car.Velocity.magnitude < Still ? stuckFor + seconds : 0f;
            flipHeld = DriverControls.FlipHeld ? flipHeld + seconds : 0f;
            if (flipHeld >= UnstuckRules.HoldSeconds) Did(Hint.Unstuck);

            var holds = walker != null ? walker.Hands.Held : null;
            if (holds != null) Did(Hint.PickUp);
            // Out of their hands and put somewhere, not thrown, dropped or knocked away.
            else if (carried != null && walker != null && !walker.Limp && !carried.LetFall) Did(Hint.Load);
            carried = holds;
            if (walker != null)
            {
                if (walker.Actions.Current == PlayerMove.Throw) Did(Hint.Throw);
                if (walker.Actions.Current == PlayerMove.Push && OnItsSideNear(walker)) Did(Hint.Right);
                if (walker.Actions.Current == PlayerMove.Help) Did(Hint.Hand);
            }
            if (run != null && run.IsSpawned && run.Pings.Count > 0)
            {
                int me = run.LocalPlayer;
                foreach (var ping in run.Pings) if (ping.player == me) Did(Hint.Ping);
            }
            if (RunScreens.OnlyRunPage && AtCamp()) Did(Hint.Camp);
        }

        static bool OnItsSideNear(PlayerWalker walker)
        {
            foreach (var car in CarController.All)
                if ((car.transform.position - walker.transform.position).sqrMagnitude < NearCar * NearCar && Righting.OnItsSide(car.transform.up.y, car.transform.right.y)) return true;
            return false;
        }

        static bool Tipped(CarController car) => car.transform.up.y < FlipRules.Config.tippedUp;

        /// <summary>Which hints fit right now.</summary>
        int Look(CarController car, bool driving, PlayerWalker walker)
        {
            int now = 0;
            void Matters(Hint hint) => now |= HintRules.Bit(hint);

            if (driving)
            {
                Matters(Hint.Drive);
                if (Tipped(car)) Matters(Hint.Flip);
                if (car.TryGetComponent(out TowRope rope) && !rope.IsAttached && rope.FindHitch(out _, out _)) Matters(Hint.Tow);
            }
            if (walker != null)
            {
                if (walker.Hands.Held != null)
                {
                    Matters(Hint.Load);
                    if (walker.Hands.CanThrow) Matters(Hint.Throw);
                }
                else
                {
                    var next = walker.Hands.Next(out _, out _);
                    if (next == WalkerHands.Action.PickUp || next == WalkerHands.Action.Unload) Matters(Hint.PickUp);
                    if (next == WalkerHands.Action.None && walker.Hand.CanSeeSomeone(out _)) Matters(Hint.Hand);
                }
            }

            if (walker != null && walker.Mount != null && walker.Mount.ByWeight) Matters(Hint.Ride);
            if (walker != null && !walker.Riding && !walker.Limp && OnItsSideNear(walker)) Matters(Hint.Right);

            var layout = run != null && run.IsSpawned && run.Mountain != null ? run.Mountain.Layout : null;
            if (layout != null && (driving || walker != null))
            {
                // Only on the mountain can anyone be put back on the trail.
                var at = run.Mountain.ToMap(driving ? car.transform.position : walker.transform.position);
                if (UnstuckRules.IsOn(layout, at) && (stuckFor >= StuckAfter || UnstuckRules.InRavine(layout, at))) Matters(Hint.Unstuck);
            }
            var state = run != null && run.IsSpawned && run.Run != null ? run.Run.state : null;
            var me = state?.FindPlayer(run.LocalPlayer);
            if (me != null && state.phase == RunPhase.Driving && !me.arrived && MountainStorm.Current != null && MountainStorm.Current.Here) Matters(Hint.Storm);
            if (AtCamp()) Matters(Hint.Camp);
            // Only worth telling someone who isn't alone.
            if (state != null && state.phase == RunPhase.Driving && GameSettings.Callouts != CalloutMode.Off && state.players.FindAll(p => p.connected).Count > 1) Matters(Hint.Ping);
            return now;
        }

        /// <summary>At a camp, not the start line or the base.</summary>
        bool AtCamp()
        {
            var state = run != null && run.IsSpawned && run.Run != null ? run.Run.state : null;
            var me = state?.FindPlayer(run.LocalPlayer);
            return me != null && state.stop > 0 && !state.AtFinalStop && (state.phase == RunPhase.AtCamp || state.phase == RunPhase.Driving && me.arrived);
        }

        void OnGUI()
        {
            GUI.depth = 1; // behind every menu and prompt
            if (Event.current.type != EventType.Repaint || hidden || board.Showing == null || DriverControls.MenuOpen) return;
            MenuStyle.Prepare();
            if (style == null || style.normal.background == null) style = new GUIStyle(MenuStyle.Hud) { alignment = TextAnchor.MiddleLeft };
            var before = GUI.matrix;
            float scale = MenuStyle.Scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            var content = new GUIContent(words);
            var dashboard = DriverHud.Taken;
            if (placed != board.Showing) (placed, onLeft) = (board.Showing, false);
            float Tall(float across, int size)
            {
                style.fontSize = size;
                return style.CalcHeight(content, across);
            }
            taken = DashGauges.ToRect(HintRules.Place(Screen.width / scale, Screen.height / scale, MenuStyle.HudWidth, RouteStrip.Taken,
                new Box(dashboard.x, dashboard.y, dashboard.width, dashboard.height), Tall, ref onLeft, out int letters));
            style.fontSize = letters;
            shownFrame = Time.frameCount;
            GUI.Label(taken, content, style);
            GUI.matrix = before;
        }
    }
}

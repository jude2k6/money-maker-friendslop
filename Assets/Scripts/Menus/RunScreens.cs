using System.Collections.Generic;
using System.Linq;
using Downhill.Cars;
using Downhill.Controls;
using Downhill.Networking;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;
using Downhill.Rules.Run;
using UnityEngine;

namespace Downhill.Menus
{
    /// <summary>
    /// The run's screens for the player on this machine: choosing a mode, the garage, the camps, the quota check, the
    /// payout and the end, plus a line at the top while driving. Which one shows follows from the run, so there is one
    /// button to open and close them all. NetworkRun adds this to itself. The pages are in the other RunScreens files,
    /// and how they look is in MenuStyle.
    /// </summary>
    public partial class RunScreens : MonoBehaviour
    {
        enum Page { PickMode, Garage, Payout, Camp, OnTheWay, Quota, Over }

        struct Notice { public string text; public bool bad; public float until; }

        const float NoticeSeconds = 6f, PopUpDeafSeconds = 0.7f;

        public NetworkRun run;

        readonly MenuGui gui = new MenuGui();
        readonly MenuGate gate = new MenuGate();
        readonly List<Notice> notices = new List<Notice>();
        bool open, payoutUnread, pickingMode, sure;
        bool celebrate; // once nothing hides it
        int tab;
        Page shown;
        Notice answer; // to the last request, for the foot of the page

        TeamRun Team => run.Run;
        RunState State => run.Run.state;
        int Me => run.LocalPlayer;
        /// <summary>Null for someone who joined after the run ended, and waits for the next.</summary>
        RunPlayer Player => Team?.state.FindPlayer(Me);

        /// <summary>We are somewhere this machine hasn't built yet. The host has, so our car is safe there.</summary>
        bool Blind
        {
            get
            {
                var cam = Camera.main;
                return cam != null && run.Mountain != null && run.Mountain.GroundMissingAt(cam.transform.position);
            }
        }

        Page Current
        {
            get
            {
                if (Team == null || (State.IsOver && pickingMode)) return Page.PickMode;
                switch (State.phase)
                {
                    case RunPhase.Garage: return payoutUnread && Team.lastSettlement != null ? Page.Payout : Page.Garage;
                    case RunPhase.AtCamp: return Page.Camp;
                    case RunPhase.QuotaCheck: return Page.Quota;
                    case RunPhase.Driving: return Player != null && Player.arrived && !State.AtFinalStop ? Page.Camp : Page.OnTheWay;
                    default: return Page.Over;
                }
            }
        }

        void Start()
        {
            replay = run.GetComponent<NetworkCrashReplay>();
            run.Answered += OnAnswer;
            run.PhaseChanged += OnPhase;
            run.PlayerArrived += OnArrived;
            run.CarTotalled += OnTotalled;
            run.CargoDelivered += OnDelivered;
            StartStunts();
        }

        void OnDestroy()
        {
            DriverControls.SetMenuOpen(this, false);
            OnlyBlind = OnlyRunPage = false;
            StopReplay();
            StopStunts();
            if (run == null) return;
            run.Answered -= OnAnswer;
            run.PhaseChanged -= OnPhase;
            run.PlayerArrived -= OnArrived;
            run.CarTotalled -= OnTotalled;
            run.CargoDelivered -= OnDelivered;
        }

        // ---------- News ----------

        void OnAnswer(GarageResult result)
        {
            if (result == GarageResult.Ok) { answer = default; return; }
            answer = new Notice { text = RunText.Refusal(run.LastAnswered, result), bad = true, until = Time.unscaledTime + NoticeSeconds };
            if (!open) notices.Add(answer);
        }

        void OnPhase(RunPhase phase)
        {
            RecordDaily(phase);
            celebrate = phase == RunPhase.Garage || phase == RunPhase.Won;
            if (phase == RunPhase.Garage) payoutUnread = true; // the only way there mid-run is from the quota check
            replayUntil = phase == RunPhase.Won || phase == RunPhase.Fired ? Time.unscaledTime + ReplayWait : 0f;
            if (phase == RunPhase.Driving) SetOpen(false);
            // Camps don't open by themselves, as people roll into them at speed.
            else if (phase != RunPhase.AtCamp) SetOpen(true, poppedUp: true);
        }

        void OnArrived(int id)
        {
            if (id != Me) Tell($"{RunText.Player(id)} has reached {RunText.Stop(State.stop)}.");
        }

        void OnTotalled(int id) => Tell(id == Me ? "Your car is totalled. Carry on down on foot." : $"{RunText.Player(id)} has totalled their car.", bad: true);
        void OnDelivered(Delivery d) => Tell(RunText.Delivered(d, Me));

        void Tell(string text, bool bad = false) => notices.Add(new Notice { text = text, bad = bad, until = Time.unscaledTime + NoticeSeconds });

        // ---------- Opening, closing and controls ----------

        void SetOpen(bool on, bool poppedUp = false)
        {
            open = on;
            answer = default;
            sure = false;
            kickAsking = PlayerRoster.Nobody;
            if (!on) pickingMode = false;
            shown = Current;
            tab = 0;
            gui.Reset(poppedUp ? PopUpDeafSeconds : 0f);
        }

        /// <summary>The only reason a menu has the controls is that the ground is still being built, so the pause menu may open.</summary>
        public static bool OnlyBlind { get; private set; }
        /// <summary>The run's page is open with nothing over it.</summary>
        public static bool OnlyRunPage { get; private set; }

        /// <summary>The pause, Controls, paint or settings screen is over ours, and has the controls.</summary>
#if ENABLE_INPUT_SYSTEM
        static bool Covered => ControlsScreen.IsOpen || PaintScreen.IsOpen || SettingsScreen.IsOpen || PauseMenu.IsOpen;
#else
        static bool Covered => PaintScreen.IsOpen || SettingsScreen.IsOpen || PauseMenu.IsOpen;
#endif

        void Update()
        {
            if (run == null || !run.IsSpawned) return;
            notices.RemoveAll(n => Time.unscaledTime > n.until);
            if (Time.unscaledTime > answer.until) answer = default;
            if (Team == null || !State.IsOver) pickingMode = false;

            bool blind = Blind;
            if (WatchReplay())
            {
                OnlyBlind = OnlyRunPage = false;
                return;
            }
            if (Covered) gate.Shut(); // or the button that closes it would close ours too
            else if (!blind)
            {
                if (DriverControls.MenuPressed) SetOpen(!open);
                else if (open) UseMenu();
            }
            DriverControls.SetMenuOpen(this, open || blind);
            OnlyBlind = blind && !open && !Covered;
            OnlyRunPage = open && !blind && !Covered;
            if (!celebrate || open || blind || Covered) return;
            celebrate = false;
            run.CelebratePayday();
        }

        void UseMenu()
        {
            var input = MenuControls.Read();
            if (!gate.IsOpen(input.held)) input = default;
            if (input.cancelPressed) { SetOpen(false); return; }
            gui.Update(input);
            if (!open || Current == shown) return;
            // The run has moved on, here or on the host.
            shown = Current;
            tab = 0;
            sure = false;
            kickAsking = PlayerRoster.Nobody;
            gui.Reset(PopUpDeafSeconds);
        }

        void Ask(RunRequestKind kind, int a = 0, int target = 0, int b = 0) => run.Request(new RunRequest { kind = kind, a = a, target = target, b = b });

        // ---------- Drawing ----------

        void OnGUI()
        {
            if (run == null || !run.IsSpawned) return;
            MenuStyle.Prepare();
            GUI.depth = -1; // over the debug overlays and prompts
            var before = GUI.matrix;
            float scale = MenuStyle.Scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = Screen.width / scale, height = Screen.height / scale;
            if (theatre != null && theatre.Playing) DrawReplay(width, height);
            else if (Blind) DrawBlind(width, height);
            else if (!open)
            {
                DrawHud(width);
                DrawStunts(width, height);
            }
            else if (!Covered) DrawPage(width, height);
            GUI.matrix = before;
        }

        void DrawBlind(float width, float height)
        {
            // Not over NetSession's corner, which has the Leave button.
            GUI.Box(new Rect(0f, 0f, width, height - 160f / MenuStyle.Scale), run.Mountain.TakingTooLong
                ? "Your game still hasn't built this part of the mountain. Something may be wrong.\nLeave and join again to get your seat, money and car back."
                : "Your game is still building this part of the mountain.\nYour car is safe, with its handbrake on.", MenuStyle.Cover);
        }

        void DrawPage(float width, float height)
        {
            var size = new Vector2(Mathf.Min(MenuStyle.PanelWidth, width - 20f), Mathf.Min(MenuStyle.PanelHeight, height - 20f));
            GUILayout.BeginArea(new Rect((width - size.x) / 2f, (height - size.y) / 2f, size.x, size.y), MenuStyle.Panel);
            gui.Begin();
            var page = Current;
            GUILayout.BeginHorizontal();
            gui.Title(TitleOf(page));
            GUILayout.FlexibleSpace();
            if (Player != null) gui.Text($"${Player.wallet.balance}", GUILayout.ExpandWidth(false));
            GUILayout.EndHorizontal();
            switch (page)
            {
                case Page.PickMode: DrawPickMode(); break;
                case Page.Garage: DrawGarage(); break;
                case Page.Payout: DrawPayout(); break;
                case Page.Camp: DrawCamp(); break;
                case Page.OnTheWay: DrawOnTheWay(); break;
                case Page.Quota: DrawQuota(); break;
                case Page.Over: DrawOver(); break;
            }
            gui.End();
            GUILayout.EndArea();
        }

        string TitleOf(Page page)
        {
            switch (page)
            {
                case Page.PickMode: return "Start a run";
                case Page.Garage: return "Base garage";
                case Page.Payout: return "Payday";
                case Page.Camp: return State.stop == 0 ? "The start line" : $"Camp {State.stop}";
                case Page.Quota: return "Quota check";
                case Page.Over: return State.phase != RunPhase.Won ? "You're fired!" : State.mode == RunMode.Daily ? "Mountain of the day done!" : "Season complete!";
                default: return $"On the way to {RunText.Stop(State.stop)}";
            }
        }

        /// <summary>What went wrong with the last request, then the host's buttons and Close.</summary>
        void DrawFooter(System.Action hostButtons = null)
        {
            if (answer.text != null) GUILayout.Label(answer.text, MenuStyle.Warning);
            GUILayout.BeginHorizontal();
            if (run.IsServer) hostButtons?.Invoke();
            GUILayout.FlexibleSpace();
            // A gamepad has no F11 or F12.
            gui.Button("Paint and clothes", PaintScreen.Toggle, GUILayout.ExpandWidth(false));
#if ENABLE_INPUT_SYSTEM
            gui.Button("Controls", ControlsScreen.Toggle, GUILayout.ExpandWidth(false));
#endif
            gui.Button("Settings", SettingsScreen.Toggle, GUILayout.ExpandWidth(false));
            gui.Button("Close", () => SetOpen(false), GUILayout.ExpandWidth(false));
            GUILayout.EndHorizontal();
        }

        void DrawHud(float width)
        {
            var lines = new List<string>();
            if (Team != null && !State.IsOver && State.phase != RunPhase.Garage)
            {
                lines.Add($"Quota: ${State.ledger.TeamTotal(State.config)} of ${State.ledger.quota}");
                string clock = RunText.StageClock(State);
                if (clock != null) lines.Add(clock);
                AddEscorts(lines);
            }
            if (Team != null && run.Preparing) lines.Add("Building the next mountain...");
            string hint = Hint();
            if (hint != null) lines.Add($"{DriverControls.MenuHelp()}: {hint}");

            GUILayout.BeginArea(new Rect((width - MenuStyle.HudWidth) / 2f, 8f, MenuStyle.HudWidth, 400f));
            if (lines.Count > 0) GUILayout.Label(string.Join("\n", lines), MenuStyle.Hud);
            DrawStorm();
            foreach (var n in notices) GUILayout.Label(n.text, n.bad ? MenuStyle.Warning : MenuStyle.Success);
            GUILayout.EndArea();
        }

        /// <summary>In a box, as it has to be read against fog and snow.</summary>
        static void DrawStorm()
        {
            string warning = World.MountainStorm.Current != null ? World.MountainStorm.Current.Warning : null;
            if (warning == null) return;
            var before = GUI.contentColor;
            GUI.contentColor = MenuStyle.Focus;
            GUILayout.Label(warning, MenuStyle.Hud);
            GUI.contentColor = before;
        }

        string Hint()
        {
            if (run.Preparing) return null;
            switch (Current)
            {
                case Page.PickMode: return run.IsServer ? "start a run" : "about the run (the host starts it)";
                case Page.Garage: return "garage";
                case Page.Camp: return State.stop == 0 ? "cargo board" : "cargo board and repairs";
                case Page.OnTheWay: return "crew";
                case Page.Quota: return "quota check";
                case Page.Payout: return "payout";
                default: return "how it went";
            }
        }

        // ---------- Used by several pages ----------

        string Cargo(int id)
        {
            string cargo = string.Join(", ", State.cargo.Where(c => c.IsCarriedBy(id)).Select(c => $"{RunText.Name(c)} ({c.condition:P0})"));
            return cargo.Length == 0 ? "nothing on board" : "carrying " + cargo;
        }

        string RideOf(RunPlayer p)
        {
            if (!p.connected) return "gone";
            string ride = p.ride == Ride.OnFoot ? "on foot" : p.ride == Ride.Loaner ? "in a loaner " + RunText.Loaner(Team.garages[p.id].loanerBody) : "in their own car";
            return State.phase == RunPhase.Driving ? ride + (p.arrived ? ", arrived" : ", on the way") : ride;
        }

        void DrawCrewList()
        {
            foreach (var p in State.players)
                gui.Line($"{RunText.Player(p.id, Me)}: {RideOf(p)}, {Cargo(p.id)}", $"${p.wallet.balance}");
        }
    }
}

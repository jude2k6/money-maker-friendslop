using System;
using System.Linq;
using Downhill.Networking;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;
using Downhill.Rules.Run;
using UnityEngine;

namespace Downhill.Debugging
{
    /// <summary>
    /// A plain window onto the run, for trying the rules online before the camps, garage and boards have scenes.
    /// Everyone sees it all and can use the board and the garage. The host also gets buttons to move the run along,
    /// and to skip what normally happens by driving, such as reaching a camp. Opened from the NetTest menu.
    /// </summary>
    public class RunPanel : MonoBehaviour
    {
        const int WindowId = 0x7275; // any id unique among OnGUI windows

        public NetworkRun run;
        public bool visible;

        static RunPanel instance;
        public static bool IsOpen => instance != null && instance.visible;

        public static void Close()
        {
            if (instance != null) instance.visible = false;
        }

        void Awake() => instance = this;

        Rect window = new Rect(0, 10, 560, 0);
        string answer = "";
        bool replaceSaved;

        void Start()
        {
            window.x = Mathf.Max(0f, Screen.width - window.width - 10f);
            run.Answered += OnAnswer;
        }

        void OnDestroy()
        {
            if (run != null) run.Answered -= OnAnswer;
        }

        void OnAnswer(GarageResult result) => answer = "Last request: " + result;

        void OnGUI()
        {
            if (visible && run != null && run.IsSpawned) window = GUILayout.Window(WindowId, window, Draw, "Run (test panel)");
        }

        void Draw(int id)
        {
            var team = run.Run;
            if (run.IsServer) DrawHost(team);
            if (team == null) GUILayout.Label("No run yet. The host starts one.");
            else
            {
                DrawRun(team);
                foreach (var player in team.state.players) DrawPlayer(team, player);
                if (team.state.FindPlayer(run.LocalPlayer) != null) DrawGarage(team, run.LocalPlayer);
            }
            if (answer.Length > 0) GUILayout.Label(answer);
            if (GUILayout.Button("Close")) visible = false;
            GUI.DragWindow(new Rect(0, 0, 10000, 20));
        }

        // ---------- Host only ----------

        void DrawHost(TeamRun team)
        {
            GUILayout.BeginHorizontal();
            if (team == null || team.state.IsOver)
            {
                if (run.Saved != null && run.Saved.Any)
                {
                    if (run.Saved.saved != null && GUILayout.Button("Continue the saved one")) run.ContinueRun();
                    replaceSaved = GUILayout.Toggle(replaceSaved, "Replace the saved one");
                }
                if (GUILayout.Button("Start a Season")) run.StartRun(RunMode.Season, replaceSaved);
                if (GUILayout.Button("Start Endless")) run.StartRun(RunMode.Endless, replaceSaved);
            }
            else if (team.state.phase == RunPhase.Garage)
            {
                replaceSaved = false; // asked anew for the next run
                if (run.Preparing) GUILayout.Label("Building the mountain...");
                else if (GUILayout.Button("Go to the top of the mountain")) run.StartMountain();
            }
            else if (team.state.phase == RunPhase.AtCamp)
            {
                if (GUILayout.Button("Debug: everyone takes cargo")) run.Change(() => TakeCargo(team));
                if (GUILayout.Button("Set off")) run.LeaveCamp();
            }
            else if (team.state.phase == RunPhase.Driving)
            {
                if (GUILayout.Button("Debug: everyone arrives and delivers")) run.Change(() => ArriveAll(team));
                if (team.state.AtFinalStop && team.state.players.Any(p => p.connected && p.arrived) && GUILayout.Button("Finish without the rest")) run.FinishWithoutStragglers();
            }
            else if (team.state.phase == RunPhase.QuotaCheck)
            {
                if (GUILayout.Button("Check the quota")) run.Settle();
            }
            GUILayout.EndHorizontal();
        }

        static bool TakeCargo(TeamRun team)
        {
            bool any = false;
            foreach (var player in team.state.players.Where(p => p.connected))
            {
                var item = team.state.board.FirstOrDefault(c => !c.Type.twoCar);
                if (item != null) any |= team.state.TryTakeFromBoard(player.id, item.id);
            }
            return any;
        }

        static bool ArriveAll(TeamRun team)
        {
            bool any = false;
            foreach (var player in team.state.players) any |= team.TryArrive(player.id);
            foreach (var item in team.state.cargo.ToList()) any |= team.state.TryDeliver(item.carrierId, item.id);
            return any;
        }

        // ---------- Everyone ----------

        static void DrawRun(TeamRun team)
        {
            var s = team.state;
            GUILayout.Label($"{s.mode}, mountain {s.mountain + 1}, {s.phase}" + (s.phase == RunPhase.Fired ? $" ({s.firedReason})" : ""));
            if (s.phase == RunPhase.Garage || s.IsOver)
            {
                var last = team.lastSettlement;
                if (last != null) GUILayout.Label($"Last mountain: ${last.teamTotal} of ${last.quota}, ${last.surplus} shared out");
                return;
            }
            string clock = s.stop == 0 ? "at the start line" : $"stop {s.stop} of {EconomyConfig.StagesPerMountain}, {s.stageSeconds:F0} s (par {s.ParSeconds:F0}, storm {s.StormSeconds:F0})";
            GUILayout.Label($"Quota ${s.ledger.TeamTotal(s.config)} of ${s.ledger.quota}, {clock}");
            if (s.board.Count > 0) GUILayout.Label("Board: " + string.Join(", ", s.board.Select(c => $"{c.Type.name} ${c.value} to {c.destinationStop}")));
        }

        void DrawPlayer(TeamRun team, RunPlayer p)
        {
            var g = team.garages[p.id];
            string who = RunText.Player(p.id, run.LocalPlayer) + (p.connected ? "" : " (gone)");
            string ride = p.ride == Ride.Loaner ? $"loaner ({g.loanerBody})" : p.ride == Ride.OnFoot ? "on foot" : "own car";
            string cargo = string.Join(", ", team.state.cargo.Where(c => c.IsCarriedBy(p.id)).Select(c => $"{RunText.Name(c)} {c.condition:P0}"));
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{who}: ${p.wallet.balance}, {ride}, {(p.arrived ? "arrived" : "driving")}" + (cargo.Length > 0 ? ", carrying " + cargo : ""));
            if (run.IsServer && team.state.phase == RunPhase.Driving && !p.arrived && GUILayout.Button("Debug: total their car", GUILayout.Width(150)))
                run.Change(() => team.TryTotalCar(p.id));
            GUILayout.EndHorizontal();
        }

        void DrawGarage(TeamRun team, int me)
        {
            if (team.state.phase == RunPhase.QuotaCheck)
            {
                var wallet = team.state.FindPlayer(me).wallet;
                int missing = Math.Min(team.state.ledger.Shortfall(team.state.config), wallet.balance);
                if (missing > 0 && GUILayout.Button($"Chip in ${missing}")) Ask(RunRequestKind.ChipIn, missing);
            }

            if (team.state.FindPlayer(me).arrived)
                foreach (var item in team.state.board)
                    if (GUILayout.Button($"Take the {item.Type.name}: ${item.value} at stop {item.destinationStop}")) Ask(RunRequestKind.TakeCargo, item.id);

            var place = team.PlaceOf(me);
            if (place == GaragePlace.Mountain) return;
            GUILayout.Space(6);
            foreach (var p in team.state.players)
            {
                if (team.PlaceOf(p.id) != place) continue;
                var quote = team.rules.QuoteRepair(team.garages[p.id], place);
                if (quote.result == GarageResult.Ok && GUILayout.Button($"Repair {RunText.Player(p.id)}'s own car: ${quote.total}")) Ask(RunRequestKind.Repair, target: p.id);
                if (quote.result == GarageResult.Ok) DrawSplit(team, me, p.id, quote.total);
                if (quote.result == GarageResult.NothingToRepair && p.id == me && team.garages[me].hasLoaner && GUILayout.Button("Give the loaner back")) Ask(RunRequestKind.Repair, target: me);
            }

            var mine = team.garages[me];
            if (!mine.hasLoaner && GUILayout.Button("Take a loaner")) Ask(RunRequestKind.TakeLoaner);
            foreach (var mod in mine.fitted)
                if (GUILayout.Button($"Take off: {mod.kind}")) Ask(RunRequestKind.Remove, mod.id);
            foreach (var mod in mine.shed)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button($"Fit: {mod.kind}")) Ask(RunRequestKind.Fit, mod.id);
                if (place == GaragePlace.Base && GUILayout.Button($"Sell for ${team.rules.SellPrice(mod)}")) Ask(RunRequestKind.Sell, mod.id);
                GUILayout.EndHorizontal();
            }
            if (place != GaragePlace.Base) return;

            GUILayout.BeginHorizontal();
            foreach (Wheelbase w in Enum.GetValues(typeof(Wheelbase)))
                if (w != mine.wheelbase && GUILayout.Button(w + " wheelbase")) Ask(RunRequestKind.ChangeWheelbase, (int)w);
            GUILayout.EndHorizontal();
            var mods = Downhill.Cars.CarFitter.Config.mods;
            for (int i = 0; i < mods.Length; i += 3)
            {
                GUILayout.BeginHorizontal();
                foreach (var spec in mods.Skip(i).Take(3))
                    if (GUILayout.Button($"{spec.name} ${spec.price}")) Ask(RunRequestKind.Buy, (int)spec.kind);
                GUILayout.EndHorizontal();
            }
        }

        /// <summary>Sharing the bill for all of someone's repairs.</summary>
        void DrawSplit(TeamRun team, int me, int owner, int total)
        {
            var job = team.FindRepair(owner);
            int mine = job?.PledgedBy(me) ?? 0, parts = job?.parts ?? 0, missing = job == null ? total : team.MissingFrom(job);
            GUILayout.BeginHorizontal();
            if (job != null) GUILayout.Label("Pledged: " + string.Join(", ", job.pledges.Select(p => $"{RunText.Player(p.playerId)} ${p.amount}")) + $". ${missing} to go");
            int half = Math.Max(1, missing / 2);
            if (GUILayout.Button($"Pledge ${half}")) Ask(RunRequestKind.PledgeRepair, mine + half, owner, parts);
            if (job != null && GUILayout.Button($"Pledge ${missing}")) Ask(RunRequestKind.PledgeRepair, mine + missing, owner, parts);
            if (mine > 0 && GUILayout.Button("Back out")) Ask(RunRequestKind.PledgeRepair, 0, owner);
            GUILayout.EndHorizontal();
        }

        void Ask(RunRequestKind kind, int a = 0, int target = 0, int b = 0) => run.Request(new RunRequest { kind = kind, a = a, target = target, b = b });
    }
}

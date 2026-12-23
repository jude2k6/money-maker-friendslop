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
    /// Everyone sees it all and can use the garage. The host also gets buttons for what the world will do later,
    /// such as reaching a camp. Opened from the NetTest menu.
    /// </summary>
    public class RunPanel : MonoBehaviour
    {
        const int WindowId = 0x7275; // any id unique among OnGUI windows

        public NetworkRun run;
        public bool visible;

        Rect window = new Rect(0, 10, 560, 0);
        string answer = "";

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
                if (GUILayout.Button("Start a Season")) run.StartRun(RunMode.Season);
                if (GUILayout.Button("Start Endless")) run.StartRun(RunMode.Endless);
            }
            else if (team.state.phase == RunPhase.Garage)
            {
                if (GUILayout.Button("Go to the top of the mountain")) run.StartMountain();
            }
            else if (team.state.phase == RunPhase.AtCamp)
            {
                if (GUILayout.Button("Everyone takes cargo")) run.Change(() => TakeCargo(team));
                if (GUILayout.Button("Set off")) run.Change(team.TryLeaveCamp);
            }
            else if (team.state.phase == RunPhase.Driving)
            {
                if (GUILayout.Button("Everyone arrives and delivers")) run.Change(() => ArriveAll(team));
            }
            else if (team.state.phase == RunPhase.QuotaCheck)
            {
                if (GUILayout.Button("Check the quota")) run.Change(team.TrySettle);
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
            string who = $"Player {p.id + 1}" + (p.id == run.LocalPlayer ? " (you)" : "") + (p.connected ? "" : " (gone)");
            string ride = p.ride == Ride.Loaner ? $"loaner ({g.loanerBody})" : p.ride == Ride.OnFoot ? "on foot" : "own car";
            string cargo = string.Join(", ", team.state.cargo.Where(c => c.IsCarriedBy(p.id)).Select(c => $"{c.Type.name} {c.condition:P0}"));
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{who}: ${p.wallet.balance}, {ride}, {(p.arrived ? "arrived" : "driving")}" + (cargo.Length > 0 ? ", carrying " + cargo : ""));
            if (run.IsServer && team.state.phase == RunPhase.Driving && !p.arrived && GUILayout.Button("Total their car", GUILayout.Width(110)))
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

            var place = team.PlaceOf(me);
            if (place == GaragePlace.Mountain) return;
            GUILayout.Space(6);
            foreach (var p in team.state.players)
            {
                if (team.PlaceOf(p.id) != place) continue;
                var quote = team.rules.QuoteRepair(team.garages[p.id], place);
                if (quote.result == GarageResult.Ok && GUILayout.Button($"Repair player {p.id + 1}'s own car: ${quote.total}")) Ask(RunRequestKind.Repair, target: p.id);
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

        void Ask(RunRequestKind kind, int a = 0, int target = 0) => run.Request(new RunRequest { kind = kind, a = a, target = target });
    }
}

using System;
using System.Linq;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;
using Downhill.Rules.Run;
using UnityEngine;

namespace Downhill.Menus
{
    // Starting a run, and how each mountain and the whole run went.
    public partial class RunScreens
    {
        static readonly EconomyConfig Defaults = new EconomyConfig();

        void DrawPickMode()
        {
            gui.BeginBody();
            gui.Heading("Season");
            gui.Text($"{Defaults.seasonMountains} mountains, with a quota that rises on each one. Meet them all to win.");
            if (run.IsServer) gui.Button("Start a Season", () => StartRun(RunMode.Season), Narrow);
            gui.Heading("Endless");
            gui.Text("Mountains until you miss a quota. The storm leaves less time at every camp.");
            if (run.IsServer) gui.Button("Start Endless", () => StartRun(RunMode.Endless), Narrow);
            DrawDaily();
            DrawCrewControls();
            gui.EndBody();
            gui.Text(run.IsServer ? "Everyone who is here now is in the crew. Others can join at any time." : "The host picks one and starts the run.");
            DrawFooter();
        }

        void StartRun(RunMode mode)
        {
            payoutUnread = false;
            if (run.StartRun(mode)) pickingMode = false;
        }

        void DrawOnTheWay()
        {
            gui.Text($"Quota: ${State.ledger.TeamTotal(State.config)} of ${State.ledger.quota}");
            string clock = RunText.StageClock(State);
            if (clock != null) gui.Text(clock);
            gui.BeginBody();
            gui.Heading("Crew");
            DrawCrewList();
            DrawCrewControls();
            gui.EndBody();
            DrawWatch();
            bool canFinish = State.AtFinalStop && State.players.Any(p => p.connected && p.arrived);
            if (canFinish && run.IsServer) gui.Text("You can finish without the others, but the team loses the full crew bonus.");
            DrawFooter(() =>
            {
                if (canFinish) gui.Button("Finish without the rest", () => run.FinishWithoutStragglers(), Narrow);
            });
        }

        // ---------- The quota ----------

        void DrawQuota()
        {
            var ledger = State.ledger;
            int shortfall = ledger.Shortfall(State.config), total = ledger.TeamTotal(State.config);
            gui.BeginBody();
            DrawTakings(ledger.CargoTotal, ledger.EscortTotal, ledger.timeBonus, ledger.fullCrew, ledger.chippedIn, total, ledger.quota);
            gui.Heading("Delivered by");
            foreach (var p in State.players) gui.Line(RunText.Player(p.id, Me), $"${ledger.DeliveredBy(p.id)}");
            if (shortfall > 0)
            {
                gui.Heading($"${shortfall} short");
                gui.Text("Chip in from your own wallet, or the crew is fired. You don't get it back.");
                int most = Player == null ? 0 : Math.Min(shortfall, Player.wallet.balance);
                GUILayout.BeginHorizontal();
                foreach (int amount in new[] { Math.Min(25, most), (most + 1) / 2, most }.Where(n => n > 0).Distinct().OrderBy(n => n))
                    gui.Button($"Chip in ${amount}", () => Ask(RunRequestKind.ChipIn, amount), Narrow);
                GUILayout.EndHorizontal();
                if (Player != null && most == 0) gui.Text("You have nothing to chip in.");
            }
            else GUILayout.Label($"Quota met, with ${total - ledger.quota} to share out.", MenuStyle.Success);
            gui.EndBody();
            if (!run.IsServer) gui.Text("The host hands it over to the boss.");
            DrawFooter(() =>
            {
                // Being fired ends the run for everyone, so not on one press.
                if (shortfall > 0 && !sure) gui.Button("Give up and face the boss", () => sure = true, Narrow);
                else gui.Button(shortfall > 0 ? "Really? You'll all be fired" : "Pay the boss", () => run.Settle(), Narrow);
            });
        }

        void DrawTakings(int cargo, int escort, int timeBonus, bool fullCrew, int chippedIn, int total, int quota)
        {
            gui.Heading("The team's takings");
            gui.Line("Cargo delivered", $"${cargo - escort}");
            if (escort > 0) gui.Line("Escort pay", $"${escort}");
            gui.Line("Stage time bonuses", $"${timeBonus}");
            gui.Line(fullCrew ? "Everyone made it down" : "Not everyone made it down", $"x{(fullCrew ? State.config.fullCrewPercent : 100) / 100f:0.##}");
            if (chippedIn > 0) gui.Line("Chipped in", $"${chippedIn}");
            gui.Line("Total", $"${total}");
            gui.Line("The boss's quota", $"${quota}");
        }

        void DrawSettlement(Settlement s)
        {
            DrawTakings(s.cargoTotal, s.escortPay, s.timeBonus, s.fullCrew, s.chippedIn, s.teamTotal, s.quota);
            if (!s.quotaMet)
            {
                gui.Warning($"${s.quota - s.teamTotal} short. Nobody gets paid.");
                return;
            }
            gui.Heading($"${s.surplus} to share, by cargo delivered");
            foreach (var pay in s.pay) gui.Line($"{RunText.Player(pay.playerId, Me)} delivered ${pay.delivered}", $"+${pay.paid}");
        }

        void DrawPayout()
        {
            gui.BeginBody();
            DrawSettlement(Team.lastSettlement);
            DrawReport(State.mountain - 1); // the garage already counts as the next
            gui.EndBody();
            if (answer.text != null) gui.Warning(answer.text);
            gui.Button("To the garage", () => payoutUnread = false, Narrow);
        }

        // ---------- The end ----------

        void DrawOver()
        {
            bool wrecked = State.firedReason == FiredReason.AllCarsTotalled;
            string mountains = State.mountain == 1 ? "1 mountain" : $"{State.mountain} mountains";
            gui.Text(State.phase == RunPhase.Won ? (State.mode == RunMode.Daily
                    ? $"The quota for {DailyMountain.Name(State.date)} is met. The crew took ${Team.lastSettlement?.teamTotal}."
                    : $"All {State.config.seasonMountains} quotas met. The boss is almost pleased.")
                : (wrecked ? "Every car on the crew is a wreck." : "The crew missed its quota.")
                    + (State.mode == RunMode.Daily ? "" : $" You finished {mountains}."));
            gui.BeginBody();
            var awards = RunAwards.For(Team);
            if (awards.Count > 0) gui.Heading("Awards");
            foreach (var award in awards)
                gui.Line($"{RunText.Title(award.kind)}: {string.Join(" and ", award.playerIds.Select(id => RunText.Player(id, Me)))}", RunText.Reason(award));
            DrawBestCrash();
            DrawReport(State.mountain);
            // After a wreck the last settlement is an earlier mountain's.
            if (!wrecked && Team.lastSettlement != null) DrawSettlement(Team.lastSettlement);
            gui.Heading("Money left");
            foreach (var p in State.players.OrderByDescending(p => p.wallet.balance)) gui.Line(RunText.Player(p.id, Me), $"${p.wallet.balance}");
            gui.EndBody();
            if (!run.IsServer) gui.Text("The host can start another run.");
            DrawFooter(() => gui.Button("Start another run", () => pickingMode = true, Narrow));
        }
    }
}

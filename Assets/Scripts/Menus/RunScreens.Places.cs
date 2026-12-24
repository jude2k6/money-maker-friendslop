using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Cars;
using Downhill.Controls;
using Downhill.Rules.Economy;
using Downhill.Rules.Garage;
using Downhill.Rules.Run;
using UnityEngine;

namespace Downhill.Menus
{
    // The places a crew stops at: the garage and the camps. Buttons are always there to press, and the host's refusal
    // says why not. That keeps the rules in one place.
    public partial class RunScreens
    {
        static readonly string[] GarageTabs = { "Your car", "Buy mods", "Crew" };
        static readonly string[] CampTabs = { "Cargo board", "Repairs and mods", "Crew" };
        static readonly string[] StartTabs = { "Cargo board", "Crew" };

        static readonly GUILayoutOption Narrow = GUILayout.ExpandWidth(false);

        void PickTab(int to)
        {
            tab = to;
            answer = default;
        }

        // ---------- Garage ----------

        void DrawGarage()
        {
            string before = State.mode == RunMode.Daily ? $"Mountain of the day, {DailyMountain.Name(State.date)}"
                : $"{State.mode}, before mountain {State.mountain + 1}";
            gui.Text(before + (State.mode == RunMode.Season ? $" of {State.config.seasonMountains}" : "")
                     + $". Its quota is ${State.config.Quota(State.mountain)}.");
            if (Player == null) { gui.Text("You're not in this run yet."); DrawFooter(); return; }
            gui.Tabs(GarageTabs, tab, PickTab);
            gui.BeginBody();
            if (tab == 0) DrawMyCar(GaragePlace.Base);
            else if (tab == 1) DrawShop();
            else DrawCrew(GaragePlace.Base);
            gui.EndBody();

            if (run.Preparing) gui.Text("Building the mountain..." + Names(" Still waiting for ", run.IsServer ? run.StillBuilding : null));
            else if (!run.IsServer) gui.Text("The host sets off for the next mountain.");
            else DrawSaveNote();
            DrawReady();
            DrawFooter(() =>
            {
                if (!run.Preparing) gui.Button("setoff", $"Go up mountain {State.mountain + 1}{(AnyoneNotReady ? " anyway" : "")}", () => run.StartMountain(), Narrow);
            });
        }

        string Names(string before, IEnumerable<int> ids)
        {
            var names = ids == null ? new List<string>() : ids.Select(id => RunText.Player(id, Me)).ToList();
            return names.Count == 0 ? "" : before + string.Join(", ", names) + ".";
        }

        void DrawMyCar(GaragePlace place)
        {
            var mine = Team.garages[Me];
            var config = CarFitter.Config;
            if (mine.hasLoaner)
                gui.Text($"You're driving a loaner {RunText.Loaner(mine.loanerBody)}. It's yours until your own car is repaired at the base garage.");

            gui.Heading("Repairs");
            DrawRepairs(Me, place);
            if (!mine.hasLoaner)
            {
                gui.Button("Take a loaner car", () => Ask(RunRequestKind.TakeLoaner), Narrow);
                gui.Text("Free if you can't pay for your repairs. You get whatever junk is on the lot, with no mod slots.");
            }

            gui.Heading($"Mods on your car ({mine.fitted.Count} of {config.modSlots})");
            if (mine.fitted.Count == 0) gui.Text("None.");
            foreach (var mod in mine.fitted) DrawMod(mod, mine, place, fitted: true);
            gui.Heading($"Parts shed ({mine.shed.Count} of {config.shedCapacity})");
            if (mine.shed.Count == 0) gui.Text("Empty.");
            foreach (var mod in mine.shed) DrawMod(mod, mine, place, fitted: false);
            DrawSpares(mine, place);

            if (place != GaragePlace.Base) return;
            gui.Heading("Wheelbase");
            foreach (Wheelbase w in Enum.GetValues(typeof(Wheelbase)))
            {
                GUILayout.BeginHorizontal();
                gui.Text($"{w}{(w == mine.wheelbase ? " (fitted)" : "")}: {RunText.About(w)}");
                GUILayout.FlexibleSpace();
                if (w != mine.wheelbase)
                    gui.Button(config.wheelbasePrice > 0 ? $"Fit {w}: ${config.wheelbasePrice}" : $"Fit {w}", () => Ask(RunRequestKind.ChangeWheelbase, (int)w), Narrow);
                GUILayout.EndHorizontal();
            }
        }

        void DrawMod(ModInstance mod, PlayerGarage mine, GaragePlace place, bool fitted)
        {
            var config = CarFitter.Config;
            string name = config.Find(mod.kind).name;
            int id = mod.id;
            GUILayout.BeginHorizontal();
            gui.Text($"{name}, {mod.condition:P0}{(mod.scavenged ? ", scavenged" : "")}");
            GUILayout.FlexibleSpace();
            // A camp only works on scavenged parts.
            if (place == GaragePlace.Base || mod.scavenged)
            {
                if (fitted) gui.Button($"Take off {name}", () => Ask(RunRequestKind.Remove, id), Narrow);
                else if (mine.fitted.Count < config.modSlots) gui.Button($"Fit {name}", () => Ask(RunRequestKind.Fit, id), Narrow);
                else
                    foreach (var other in mine.fitted)
                        gui.Button($"Swap for {config.Find(other.kind).name}", () => Ask(RunRequestKind.Fit, id, b: other.id), Narrow);
            }
            if (!fitted && mod.scavenged)
                foreach (var mate in Here(place))
                    gui.Button($"Give to {RunText.Player(mate.id)}", () => Ask(RunRequestKind.Give, id, target: mate.id), Narrow);
            if (place == GaragePlace.Base) gui.Button($"Sell for ${Team.rules.SellPrice(mod)}", () => Ask(RunRequestKind.Sell, id), Narrow);
            GUILayout.EndHorizontal();
        }

        void DrawSpares(PlayerGarage mine, GaragePlace place)
        {
            gui.Heading("Spare wheels and doors");
            gui.Text($"Found on the mountain, up to {CarFitter.Config.mostSpares} of each. Beside a car of yours that is missing one, {DriverControls.UseHelp()} puts it on for nothing.");
            foreach (SparePart part in Enum.GetValues(typeof(SparePart)))
            {
                var kind = part;
                string name = RunText.Spare(part);
                int count = mine.spares[(int)part];
                GUILayout.BeginHorizontal();
                gui.Text(count == 1 ? $"1 {name}" : $"{count} {name}s");
                GUILayout.FlexibleSpace();
                if (count > 0)
                    foreach (var mate in Here(place))
                        gui.Button($"Give a {name} to {RunText.Player(mate.id)}", () => Ask(RunRequestKind.GiveSpare, (int)kind, target: mate.id), Narrow);
                GUILayout.EndHorizontal();
            }
        }

        void DrawShop()
        {
            var mine = Team.garages[Me];
            gui.Text($"A mod goes into your parts shed ({mine.shed.Count} of {CarFitter.Config.shedCapacity}). Fit it under {GarageTabs[0]}.");
            foreach (var spec in CarFitter.Config.mods)
            {
                var kind = spec.kind;
                GUILayout.BeginHorizontal();
                bool have = mine.fitted.Concat(mine.shed).Any(m => m.kind == kind);
                gui.Text($"{spec.name}{(have ? " (you have one)" : "")}: {RunText.About(kind)}");
                GUILayout.FlexibleSpace();
                if (spec.cursed && Team.garage.cursedModAppeared) gui.Text("Gone for this run", Narrow);
                else gui.Button($"Buy: ${spec.price}", () => Ask(RunRequestKind.Buy, (int)kind), Narrow);
                GUILayout.EndHorizontal();
            }
        }

        // ---------- Repairs ----------

        /// <summary>Teammates at the same stop.</summary>
        IEnumerable<RunPlayer> Here(GaragePlace place) => State.players.Where(p => p.id != Me && Team.PlaceOf(p.id) == place);

        /// <summary>One car's bill: any part of it, all of it, or a share of it.</summary>
        void DrawRepairs(int owner, GaragePlace place)
        {
            var quote = Team.rules.QuoteRepair(Team.garages[owner], place);
            if (quote.result != GarageResult.Ok)
            {
                bool returning = quote.result == GarageResult.NothingToRepair && place == GaragePlace.Base && Team.garages[owner].hasLoaner;
                gui.Text(returning ? (owner == Me ? "Your" : "Their") + " own car is in one piece." : RunText.Refusal(RunRequestKind.Repair, quote.result));
                if (returning && owner == Me) gui.Button("Give the loaner back", () => Ask(RunRequestKind.Repair, target: owner), Narrow);
                return;
            }

            if (place == GaragePlace.Camp) gui.Text($"A camp charges {CarFitter.Config.campMarkup:0.#} times the garage's price, and can only patch things up.");
            foreach (var line in quote.lines)
            {
                var part = line.part;
                GUILayout.BeginHorizontal();
                gui.Text(RunText.Part(part) + (line.severityAfter > 0f ? $", down to {line.severityAfter:P0} damage" : ""));
                GUILayout.FlexibleSpace();
                gui.Button($"Fix: ${line.price}", () => Ask(RunRequestKind.Repair, 1 << (int)part, target: owner), Narrow);
                GUILayout.EndHorizontal();
            }
            if (quote.lines.Count > 1) gui.Button($"Fix everything: ${quote.total}", () => Ask(RunRequestKind.Repair, target: owner), Narrow);
            if (State.players.Count(p => p.connected) > 1) DrawPledges(owner, quote.total);
        }

        void DrawPledges(int owner, int total)
        {
            var job = Team.FindRepair(owner);
            int mine = job?.PledgedBy(Me) ?? 0, parts = job?.parts ?? 0, missing = job == null ? total : Team.MissingFrom(job);
            if (job == null) gui.Text("Or share the bill. Nobody pays until the pledges cover it:");
            else gui.Text("Pledged so far: " + string.Join(", ", job.pledges.Select(p => $"{RunText.Player(p.playerId, Me)} ${p.amount}")) + $". ${missing} to go.");
            GUILayout.BeginHorizontal();
            foreach (int more in new[] { Math.Min(25, missing), (missing + 1) / 2, missing }.Where(n => n > 0).Distinct().OrderBy(n => n))
                gui.Button($"Pledge ${more}{(mine > 0 ? " more" : "")}", () => Ask(RunRequestKind.PledgeRepair, mine + more, owner, parts), Narrow);
            if (mine > 0) gui.Button("Take my pledge back", () => Ask(RunRequestKind.PledgeRepair, 0, owner), Narrow);
            GUILayout.EndHorizontal();
        }

        void DrawCrew(GaragePlace place)
        {
            DrawCrewList();
            DrawCrewControls();
            if (place == GaragePlace.Mountain) return;
            foreach (var mate in Here(place))
            {
                gui.Heading($"{RunText.Player(mate.id)}'s car");
                DrawRepairs(mate.id, place);
            }
        }

        // ---------- Camps ----------

        void DrawCamp()
        {
            string clock = RunText.StageClock(State);
            if (clock != null) gui.Text(clock);
            if (Player == null) { gui.Text("You're not in this run."); DrawFooter(); return; }

            // The start line has no repairs. The garage was the place for that.
            var place = Team.PlaceOf(Me);
            bool repairs = place == GaragePlace.Camp;
            gui.Tabs(repairs ? CampTabs : StartTabs, tab, PickTab);
            gui.BeginBody();
            if (tab == 0) DrawBoard();
            else if (tab == 1 && repairs) DrawMyCar(place);
            else DrawCrew(place);
            gui.EndBody();

            bool waiting = State.phase == RunPhase.Driving;
            if (waiting) gui.Text("The team leaves once everyone is here." + Names(" Still out: ", State.players.Where(p => p.connected && !p.arrived).Select(p => p.id)));
            else if (!run.IsServer) gui.Text("The host sets off when the crew is ready.");
            else if (!run.NextStageReady) gui.Text("The next stage is still being built.");
            else gui.Text("Cargo that nobody is carrying gets left behind." + Names(" Their game is still building the next stage: ", run.StillBuilding));
            DrawWatch();
            DrawReady();
            DrawFooter(() =>
            {
                if (!waiting && run.NextStageReady) gui.Button("setoff", run.StillBuilding.Any() || AnyoneNotReady ? "Set off anyway" : "Set off", () => run.LeaveCamp(), Narrow);
            });
        }

        void DrawBoard()
        {
            gui.Text($"You're {Cargo(Me)}. What you take goes on your car, or on the ground beside it if there's no room.");
            if (CanBeEscorted) gui.Text(RunText.EscortOffer(State.config));
            if (State.board.Count == 0) gui.Text("The board is empty.");
            foreach (var item in State.board)
            {
                int id = item.id;
                GUILayout.BeginHorizontal();
                gui.Text($"{item.Type.name}: ${item.value} at {RunText.Stop(item.destinationStop)}. {Handling(item.Type)}");
                GUILayout.FlexibleSpace();
                gui.Button($"Take {item.Type.name}", () => Ask(RunRequestKind.TakeCargo, id), Narrow);
                GUILayout.EndHorizontal();
            }
        }

        static string Handling(CargoType type) =>
            $"{type.weightKg:0} kg" + (type.fragility >= 1f ? ", very fragile" : type.fragility >= 0.6f ? ", fragile" : "") + (type.twoCar ? ", goes between two cars, so it waits behind the tents" : "") + (type.live ? ", and runs off if its crate breaks" : "") + ".";
    }
}

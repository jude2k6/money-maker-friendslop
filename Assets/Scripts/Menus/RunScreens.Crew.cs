using System.Linq;
using Downhill.Radio;
using Downhill.Rules.Economy;
using Downhill.Rules.Run;
using Downhill.Settings;
using UnityEngine;

namespace Downhill.Menus
{
    // The others who are here: how loud each is on this machine, and for the host, removing them. Also the
    // mountain of the day.
    public partial class RunScreens
    {
        int kickAsking = PlayerRoster.Nobody; // who the host has been asked to confirm

        void DrawCrewControls()
        {
            var others = run.PlayersHere.Where(id => id != Me).OrderBy(id => id).ToList();
            if (others.Count == 0) return;
            gui.Heading("Voices");
            var mix = VoiceMix.Session;
            foreach (int id in others)
            {
                int who = id;
                string name = RunText.Player(id);
                bool muted = mix.IsMuted(id);
                GUILayout.BeginHorizontal();
                gui.Text($"{name}: {(muted ? "muted" : $"volume {Mathf.RoundToInt(mix.Volume(id) * 100f)}%")}");
                GUILayout.FlexibleSpace();
                gui.Button($"mute{id}", muted ? "Unmute" : "Mute", () => mix.SetMuted(who, !muted), Narrow);
                gui.Button($"quieter{id}", "Quieter", () => mix.Turn(who, -1), Narrow);
                gui.Button($"louder{id}", "Louder", () => mix.Turn(who, 1), Narrow);
                if (run.IsServer)
                {
                    // "No" takes the place and the focus of "Kick", so pressing twice by accident keeps them.
                    if (kickAsking != id) gui.Button($"kick{id}", "Kick", () => kickAsking = who, Narrow);
                    else
                    {
                        gui.Button($"kicked{id}", "Yes, kick", () => { run.Kick(who); kickAsking = PlayerRoster.Nobody; }, Narrow);
                        gui.Button($"kick{id}", "No", () => kickAsking = PlayerRoster.Nobody, Narrow);
                    }
                }
                GUILayout.EndHorizontal();
                if (run.IsServer && kickAsking == id) gui.Warning($"Remove {name}? They can't come back while you're hosting.");
            }
        }

        void DrawDaily()
        {
            int today = run.Today;
            gui.Heading("Mountain of the day");
            gui.Text($"{DailyMountain.Name(today)}: {RunText.Modifiers(DailyMountain.Modifiers(today))}. One mountain, the same for every crew today.");
            var record = GameSettings.DailyRecord;
            if (record.Best > 0)
                gui.Text((record.On(today) > 0 ? $"Your best today: ${record.On(today)}. " : "") + $"Your best ever: ${record.Best}, on {DailyMountain.Name(record.BestDay)}.");
            if (run.IsServer) gui.Button("Start the mountain of the day", () => StartRun(RunMode.Daily), Narrow);
        }

        /// <summary>Keeps this player's best when a mountain of the day has been settled.</summary>
        void RecordDaily(RunPhase phase)
        {
            if (State.mode != RunMode.Daily || Team.lastSettlement == null || Player == null) return;
            if (phase == RunPhase.Won || phase == RunPhase.Fired && State.firedReason == FiredReason.QuotaMissed)
                GameSettings.RecordDaily(State.date, Team.lastSettlement.teamTotal);
        }
    }
}

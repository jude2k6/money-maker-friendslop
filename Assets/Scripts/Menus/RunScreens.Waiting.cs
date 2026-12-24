using System.Collections.Generic;
using System.Linq;
using Downhill.CameraRig;
using Downhill.Rules.Run;
using UnityEngine;

namespace Downhill.Menus
{
    // Waiting for the others: watching those still on the way, and the ready check in the garage and the camps. That is
    // only there with two or more players, and never stops the host.
    public partial class RunScreens
    {
        /// <summary>A button for each teammate still on the way, for someone who has arrived.</summary>
        void DrawWatch()
        {
            var away = WatchRules.Watchable(State, Me);
            if (away.Count == 0) return;
            GUILayout.BeginHorizontal();
            foreach (int id in away)
            {
                int who = id;
                gui.Button($"watch{id}", $"Watch {RunText.Player(id)}", () =>
                {
                    SetOpen(false);
                    SpectateCamera.Watch(who);
                }, Narrow);
            }
            GUILayout.EndHorizontal();
        }

        bool AsksReady => Team != null && !run.Preparing && ReadyCheck.IsAsked(State);

        void DrawReady()
        {
            if (!AsksReady || !ReadyCheck.CanSay(State, Me)) return;
            bool mine = run.IsReady(Me);
            var ready = State.players.Where(p => p.connected && run.IsReady(p.id)).Select(p => p.id);
            string who = Names("Ready to set off: ", ready) + Names(" Not yet: ", ReadyCheck.NotYet(State, run.IsReady));
            gui.Text(who.Trim());
            gui.Button("ready", mine ? "I'm not ready after all" : "I'm ready", () => run.SayReady(!mine), Narrow);
        }

        /// <summary>Someone other than us hasn't said they are ready. It only changes what the host's button is called.</summary>
        bool AnyoneNotReady => AsksReady && ReadyCheck.NotYet(State, run.IsReady).Any(id => id != Me);

        /// <summary>For the line at the top, while the screens are closed.</summary>
        void AddReady(List<string> lines)
        {
            if (!AsksReady || Player == null || State.phase == Rules.Economy.RunPhase.Driving) return;
            int here = State.players.Count(p => p.connected), waiting = ReadyCheck.NotYet(State, run.IsReady).Count;
            lines.Add(waiting == 0 ? "Everyone is ready to set off" : $"Ready to set off: {here - waiting} of {here}{(run.IsReady(Me) ? "" : ", not you yet")}");
        }
    }
}

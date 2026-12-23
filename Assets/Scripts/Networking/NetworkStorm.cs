using System;
using System.Collections.Generic;
using Downhill.OnFoot;
using Downhill.Rules.Economy;
using Downhill.World;
using UnityEngine;

namespace Downhill.Networking
{
    /// <summary>
    /// Has the storm on this machine's mountain follow the run's clock. The host's clock reaches every client with the
    /// rest of the run, and the storm's place follows from that and the mountain, so nothing more is sent, and someone
    /// who joins late sees the same storm. NetworkRun adds this to itself.
    /// </summary>
    public class NetworkStorm : MonoBehaviour
    {
        const float LookEvery = 0.5f;

        public NetworkRun run;

        /// <summary>
        /// THE PLACE FOR A CONSEQUENCE, and unused until one is decided. Raised on the host when the storm reaches a
        /// player who is still on the way, once a stage each, with their player id. Nothing may listen to it before
        /// "What the storm does when it catches the team" in Docs/TODO.md is settled.
        /// </summary>
        public event Action<int> PlayerCaught;

        readonly HashSet<int> caught = new HashSet<int>();
        int caughtOn = -1; // the stage those are for
        float nextLook;

        void Update()
        {
            var storm = MountainStorm.Current;
            if (storm == null) return;
            if (!Blowing(out var state)) { storm.Clear(); caughtOn = -1; return; }
            storm.Follow(state.stop - 1, state.stageSeconds, state.StormSeconds);
            if (run.IsServer) LookForCaught(state, storm);
        }

        void OnDisable()
        {
            if (MountainStorm.Current != null) MountainStorm.Current.Clear();
        }

        /// <summary>Only while the team is driving down a mountain this machine has. It is gone in camps, and everything with it.</summary>
        bool Blowing(out RunState state)
        {
            state = run != null && run.IsSpawned && run.Run != null ? run.Run.state : null;
            if (state == null || state.phase != RunPhase.Driving || state.stop < 1 || state.stop > state.driveSeconds.Length) return false;
            var layout = run.Mountain != null ? run.Mountain.Layout : null;
            return layout != null && state.stop <= layout.Stages.Length && layout.MountainNumber == state.mountain + 1; // the generator counts from 1
        }

        void LookForCaught(RunState state, MountainStorm storm)
        {
            if (caughtOn != state.stop) { caught.Clear(); caughtOn = state.stop; }
            if (PlayerCaught == null || Time.time < nextLook) return;
            nextLook = Time.time + LookEvery;
            var layout = run.Mountain.Layout;
            double z = StormMath.ZAt(layout.Trail, StormMath.StationAt(layout.Stages[state.stop - 1], state.stageSeconds, state.StormSeconds, storm.config));
            foreach (var player in state.players)
            {
                if (!player.connected || player.arrived || caught.Contains(player.id)) continue;
                var car = run.CarOf(player.id);
                if (car == null || !car.TryGetComponent(out CarBoarding boarding) || run.Mountain.ToMap(boarding.PlayerPosition).Z > z) continue;
                caught.Add(player.id);
                PlayerCaught?.Invoke(player.id);
            }
        }
    }
}

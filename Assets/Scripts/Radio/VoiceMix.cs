using System;
using System.Collections.Generic;

namespace Downhill.Radio
{
    /// <summary>
    /// Who this player has muted or turned down, for the CB and voices on foot alike. It only changes what this
    /// machine hears. Kept by player id, so it holds when someone reconnects with a new client id, and only while
    /// playing with the same host, as ids mean nothing to another.
    /// </summary>
    public sealed class VoiceMix
    {
        public const float Step = 0.25f, Loudest = 2f;

        public static readonly VoiceMix Session = new VoiceMix();

        readonly Dictionary<int, float> volumes = new Dictionary<int, float>();
        readonly HashSet<int> muted = new HashSet<int>();

        public bool IsMuted(int player) => muted.Contains(player);

        public void SetMuted(int player, bool on)
        {
            if (on && player >= 0) muted.Add(player);
            else muted.Remove(player);
        }

        /// <summary>1 is as they come.</summary>
        public float Volume(int player) => volumes.TryGetValue(player, out float v) ? v : 1f;

        /// <summary>Louder by this many steps, or quieter if negative.</summary>
        public void Turn(int player, int steps)
        {
            if (player < 0) return;
            volumes[player] = Math.Max(0f, Math.Min(Loudest, (float)Math.Round(Volume(player) / Step + steps) * Step));
        }

        /// <summary>
        /// What to multiply their voice by. A negative id is someone whose id hasn't arrived yet: they stay silent
        /// while anyone is muted, as it could be that player coming back.
        /// </summary>
        public float Gain(int player) => player < 0 ? (muted.Count > 0 ? 0f : 1f) : IsMuted(player) ? 0f : Volume(player);

        /// <summary>Player ids have changed, by old id. Whoever isn't in here is forgotten, as their old id may be someone else's now.</summary>
        public void Renumber(IReadOnlyDictionary<int, int> now)
        {
            var (oldVolumes, oldMuted) = (new Dictionary<int, float>(volumes), new List<int>(muted));
            Clear();
            foreach (var pair in oldVolumes) if (now.TryGetValue(pair.Key, out int id)) volumes[id] = pair.Value;
            foreach (int old in oldMuted) if (now.TryGetValue(old, out int id)) muted.Add(id);
        }

        public void Clear()
        {
            volumes.Clear();
            muted.Clear();
        }
    }
}

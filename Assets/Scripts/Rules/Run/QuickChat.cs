using System;
using System.Collections.Generic;

namespace Downhill.Rules.Run
{
    /// <summary>What can be said without a microphone. Sent as a number, so only add to the end.</summary>
    public enum Phrase : byte { Wait, Follow, Storm, Cargo, Nice, Sorry }

    public static class QuickChat
    {
        public static readonly Phrase[] All = (Phrase[])Enum.GetValues(typeof(Phrase));

        public static bool IsValid(Phrase phrase) => Array.IndexOf(All, phrase) >= 0;

        public static string Words(Phrase phrase)
        {
            switch (phrase)
            {
                case Phrase.Wait: return "Wait for me!";
                case Phrase.Follow: return "Follow me!";
                case Phrase.Storm: return "Storm's coming!";
                case Phrase.Cargo: return "Mind the cargo!";
                case Phrase.Nice: return "Nice one!";
                case Phrase.Sorry: return "My fault!";
                default: throw new ArgumentOutOfRangeException(nameof(phrase));
            }
        }
    }

    /// <summary>Keeps anyone from filling the screen. On the host, by player. Placeholder numbers.</summary>
    public sealed class ChatLimit
    {
        /// <summary>Seconds between two of one player's phrases, and no more than so many within the longer time.</summary>
        public const double Apart = 1, Within = 10;
        public const int Most = 4;

        readonly Dictionary<int, Queue<double>> said = new Dictionary<int, Queue<double>>();

        /// <summary>Whether they may say something now. Counts it if so.</summary>
        public bool Allows(int player, double time)
        {
            if (!said.TryGetValue(player, out var times)) said[player] = times = new Queue<double>();
            while (times.Count > 0 && time - times.Peek() >= Within) times.Dequeue();
            double last = double.NegativeInfinity;
            foreach (double t in times) last = t;
            if (times.Count >= Most || time - last < Apart) return false;
            times.Enqueue(time);
            return true;
        }

        public void Clear() => said.Clear();
    }

    /// <summary>What was said lately, as this machine heard it. Each player's latest takes the place of the one before.</summary>
    public sealed class ChatLog
    {
        /// <summary>How long a phrase is shown, seconds. A placeholder.</summary>
        public const double Shows = 5;

        readonly List<(int player, Phrase phrase, double at)> lines = new List<(int, Phrase, double)>(); // oldest first

        /// <summary>Goes up with each phrase, for whoever plays the sound.</summary>
        public int Heard { get; private set; }
        public int LastSpeaker { get; private set; } = PlayerRoster.Nobody;

        /// <summary>False if it is no phrase, or nobody's.</summary>
        public bool Say(int player, Phrase phrase, double time)
        {
            if (player < 0 || !QuickChat.IsValid(phrase)) return false;
            lines.RemoveAll(l => l.player == player);
            lines.Add((player, phrase, time));
            Heard++;
            LastSpeaker = player;
            return true;
        }

        /// <summary>What a player is saying, or null.</summary>
        public Phrase? Of(int player, double time)
        {
            foreach (var l in lines) if (l.player == player && time - l.at < Shows) return l.phrase;
            return null;
        }

        /// <summary>Everyone who is saying something, the oldest first.</summary>
        public void Now(double time, List<(int player, Phrase phrase)> into)
        {
            into.Clear();
            lines.RemoveAll(l => time - l.at >= Shows);
            foreach (var l in lines) into.Add((l.player, l.phrase));
        }

        public void Clear() => lines.Clear();
    }
}

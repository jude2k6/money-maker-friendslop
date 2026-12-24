using System;
using System.Text.RegularExpressions;

namespace Downhill.Rules.Run
{
    /// <summary>Why this machine is no longer connected, or never was, in words for the player.</summary>
    public sealed class ConnectionEnd
    {
        public enum Kind { Lost, HostClosed, Kicked, SentAway, Refused, OtherVersion, NoAnswer }

        // How Netcode 3.2.1 writes its own reasons, as opposed to one the host gave.
        const string NetcodeStart = "[Disconnect Event]", ClosedByHost = "[ClosedByRemote]", HostQuit = "Disconnected due to host shutting down.";
        static readonly Regex noReason = new Regex(@"^Client-\d+ disconnected by server\.$");

        const string ComeBack = "\nRejoin to get your seat, money and car back, as long as the host is still playing.";

        public Kind kind;
        public string title, text;
        /// <summary>Kicked players are turned away, so they aren't offered it.</summary>
        public bool CanRetry => kind != Kind.Kicked;
        public string RetryLabel => kind == Kind.Lost || kind == Kind.HostClosed || kind == Kind.SentAway ? "Rejoin" : "Try again";

        /// <param name="wasIn">They had got into the game, rather than still being on their way in.</param>
        /// <param name="reason">NetworkManager.DisconnectReason, which is the host's reason, Netcode's own or nothing.</param>
        /// <param name="where">The address and port they were joining.</param>
        public static ConnectionEnd Of(bool wasIn, string reason, string where)
        {
            reason = reason ?? "";
            ConnectionEnd End(Kind kind, string title, string text) => new ConnectionEnd { kind = kind, title = title, text = text };

            if (reason == PlayerRoster.Removed) return End(Kind.Kicked, "You were kicked", reason);
            // The only time the host leaves out the reason is when Netcode finds that the two builds don't match.
            if (reason == JoinRequest.OtherVersionReason || !wasIn && noReason.IsMatch(reason))
                return End(Kind.OtherVersion, "Different versions", JoinRequest.OtherVersionReason);
            if (reason.Length > 0 && reason != HostQuit && !reason.StartsWith(NetcodeStart, StringComparison.Ordinal) && !noReason.IsMatch(reason))
                return wasIn ? End(Kind.SentAway, "The host disconnected you", reason) : End(Kind.Refused, "You can't join yet", reason);

            bool closed = reason == HostQuit || reason.Contains(ClosedByHost);
            if (!wasIn)
                return End(Kind.NoAnswer, "Couldn't connect", closed
                    ? $"The game at {where} closed the connection before you were in."
                    : $"No answer from {where}. Check the address and port, and that the host's game is running.");
            return closed
                ? End(Kind.HostClosed, "Connection lost", "The host's game closed the connection. They may have quit." + ComeBack)
                : End(Kind.Lost, "Connection lost", "The host's game stopped answering. It may be your network or theirs." + ComeBack);
        }
    }
}

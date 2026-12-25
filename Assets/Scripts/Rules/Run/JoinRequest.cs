using System;
using System.Text;

namespace Downhill.Rules.Run
{
    /// <summary>
    /// What a player's machine tells the host when it connects. Anyone can send anything here, so reading it never
    /// throws and takes nothing that isn't exactly right.
    /// </summary>
    public sealed class JoinRequest
    {
        public enum Result { Ok, OtherVersion, Unreadable }

        /// <summary>
        /// Raise it whenever a build can't play with the one before: a changed RPC, NetworkVariable or packed state,
        /// or a car body with another model or measurements.
        /// The host then turns the other build away with a reason, whichever of the two is older.
        /// </summary>
        public const byte Version = 8; // 2: getting unstuck, stumbling and key steering. 3: the ready check. 4: throwing, pushing, climbing, pings and lamps. 5: held buttons on foot in one byte. 6: the driver's pedal. 7: riding by shifting weight. 8: whether an empty trolley rolls
        public const int MaxTokenBytes = 64;
        const int MaxNameBytes = 4 * PlayerNames.MaxLength;

        public const string OtherVersionReason = "Your game and the host's are different versions. You both need the same one.";
        public const string UnreadableReason = "The host couldn't make sense of your game's request to join. Check that you both have the same version.";

        // Builds from before there were names sent only a token, in hexadecimal, so they can't start like this.
        static readonly byte[] mark = { (byte)'D', (byte)'H', (byte)'J', (byte)'R' };
        static readonly Encoding strict = new UTF8Encoding(false, throwOnInvalidBytes: true);

        /// <summary>Who this is. See PlayerRoster.</summary>
        public string token = "";
        /// <summary>Made up each time the game starts, so the host can tell a player who reconnects from a second copy of the game.</summary>
        public string launch = "";
        /// <summary>As they typed it. The host cleans it.</summary>
        public string name = "";

        public byte[] Write()
        {
            byte[] t = strict.GetBytes(token), l = strict.GetBytes(launch), n = strict.GetBytes(PlayerNames.Clean(name));
            if (t.Length == 0 || t.Length > MaxTokenBytes || l.Length > MaxTokenBytes) throw new InvalidOperationException("The token or launch id is empty or too long.");
            var data = new byte[mark.Length + 1 + 3 + t.Length + l.Length + n.Length];
            mark.CopyTo(data, 0);
            int at = mark.Length;
            data[at++] = Version;
            foreach (byte[] part in new[] { t, l, n })
            {
                data[at++] = (byte)part.Length;
                part.CopyTo(data, at);
                at += part.Length;
            }
            return data;
        }

        /// <param name="request">Null unless the answer is Ok.</param>
        public static Result Read(byte[] data, out JoinRequest request)
        {
            request = null;
            if (data == null || data.Length == 0) return Result.Unreadable;
            for (int i = 0; i < mark.Length; i++) if (i >= data.Length || data[i] != mark[i]) return Result.OtherVersion;
            int at = mark.Length;
            if (at >= data.Length) return Result.Unreadable;
            if (data[at++] != Version) return Result.OtherVersion;
            if (!Next(data, ref at, MaxTokenBytes, out string token) || !Next(data, ref at, MaxTokenBytes, out string launch)
                || !Next(data, ref at, MaxNameBytes, out string name) || at != data.Length || token.Trim().Length == 0) return Result.Unreadable;
            request = new JoinRequest { token = token, launch = launch, name = name };
            return Result.Ok;
        }

        static bool Next(byte[] data, ref int at, int most, out string text)
        {
            text = null;
            if (at >= data.Length) return false;
            int length = data[at++];
            if (length > most || length > data.Length - at) return false;
            try { text = strict.GetString(data, at, length); }
            catch (ArgumentException) { return false; } // not UTF-8
            at += length;
            return true;
        }
    }
}

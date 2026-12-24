using System;
using System.Globalization;
using System.Linq;

namespace Downhill.Rules.Run
{
    /// <summary>
    /// The name and address last used, as kept in a file on this machine: a line each, such as "name=Ann". Lines that
    /// can't be read are passed over, so a damaged or newer file never stops anyone playing.
    /// </summary>
    public sealed class JoinFile
    {
        public const int MaxAddressLength = 253; // the longest a host name can be

        /// <summary>Empty until the player picks one. It is never guessed from the computer.</summary>
        public string name = "";
        /// <summary>Empty if none has been used yet, and 0 for the port.</summary>
        public string address = "";
        public ushort port;

        public string Write() => $"name={PlayerNames.Clean(name)}\naddress={CleanAddress(address)}\nport={port.ToString(CultureInfo.InvariantCulture)}\n";

        public static JoinFile Read(string text)
        {
            var file = new JoinFile();
            foreach (string line in (text ?? "").Split('\n'))
            {
                int equals = line.IndexOf('=');
                if (equals < 0) continue;
                string value = line.Substring(equals + 1).Trim();
                switch (line.Substring(0, equals).Trim())
                {
                    case "name": file.name = PlayerNames.Clean(value); break;
                    case "address": file.address = CleanAddress(value); break;
                    case "port": if (ushort.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ushort port)) file.port = port; break;
                }
            }
            return file;
        }

        /// <summary>Without spaces and line breaks, which come along when an address is pasted. Empty if it can't be one.</summary>
        public static string CleanAddress(string address)
        {
            string text = new string((address ?? "").Where(c => !char.IsWhiteSpace(c) && !char.IsControl(c)).ToArray());
            return text.Length <= MaxAddressLength ? text : "";
        }
    }
}

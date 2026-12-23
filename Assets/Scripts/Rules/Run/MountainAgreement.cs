using System.Collections.Generic;
using System.Linq;

namespace Downhill.Rules.Run
{
    public enum MountainMatch { Waiting, Same, Different }

    /// <summary>
    /// Whether every client built the same mountain as the host, going by the checksums they send, and who has
    /// ground to look at yet. Lives on the host. Each mountain has a build number, so that a late report about
    /// the last one isn't held against this one.
    /// </summary>
    public sealed class MountainAgreement
    {
        readonly Dictionary<ulong, ulong> reports = new Dictionary<ulong, ulong>();
        readonly Dictionary<ulong, int> stages = new Dictionary<ulong, int>();
        ulong? host;

        public int Build { get; private set; }

        public void Start(int build)
        {
            Build = build;
            host = null;
            reports.Clear();
            stages.Clear();
        }

        /// <summary>The host's own checksum. Clients may have sent theirs before it is known.</summary>
        public void SetHost(ulong checksum) => host = checksum;

        public void Report(ulong client, int build, ulong checksum)
        {
            if (build == Build) reports[client] = checksum;
        }

        /// <summary>How many stages this client can drive on so far, counting from the top.</summary>
        public void SetReady(ulong client, int build, int stagesReady = 1)
        {
            if (build == Build) stages[client] = stagesReady;
        }

        /// <summary>Whether this client has the right ground for this many stages.</summary>
        public bool HasStages(ulong client, int count) => stages.TryGetValue(client, out int have) && have >= count && Check(client) == MountainMatch.Same;

        public MountainMatch Check(ulong client)
        {
            if (!host.HasValue || !reports.TryGetValue(client, out ulong theirs)) return MountainMatch.Waiting;
            return theirs == host.Value ? MountainMatch.Same : MountainMatch.Different;
        }

        public bool AllReady(IEnumerable<ulong> clients) => clients.All(c => HasStages(c, 1));
    }
}

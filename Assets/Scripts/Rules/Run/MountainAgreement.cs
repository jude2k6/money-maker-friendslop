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
        readonly HashSet<ulong> ready = new HashSet<ulong>();
        ulong? host;

        public int Build { get; private set; }

        public void Start(int build)
        {
            Build = build;
            host = null;
            reports.Clear();
            ready.Clear();
        }

        /// <summary>The host's own checksum. Clients may have sent theirs before it is known.</summary>
        public void SetHost(ulong checksum) => host = checksum;

        public void Report(ulong client, int build, ulong checksum)
        {
            if (build == Build) reports[client] = checksum;
        }

        public void SetReady(ulong client, int build)
        {
            if (build == Build) ready.Add(client);
        }

        public MountainMatch Check(ulong client)
        {
            if (!host.HasValue || !reports.TryGetValue(client, out ulong theirs)) return MountainMatch.Waiting;
            return theirs == host.Value ? MountainMatch.Same : MountainMatch.Different;
        }

        public bool AllReady(IEnumerable<ulong> clients) => clients.All(c => ready.Contains(c) && Check(c) == MountainMatch.Same);
    }
}

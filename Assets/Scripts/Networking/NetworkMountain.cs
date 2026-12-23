using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Downhill.Rules.Mountain;
using Downhill.Rules.Run;
using Downhill.World;
using Unity.Netcode;
using UnityEngine;

namespace Downhill.Networking
{
    /// <summary>
    /// Has every machine build the host's mountain from its seed, and checks that they all got the same one.
    /// A client whose checksum differs is sent home with an explanation: the host runs the physics, so they would
    /// see cars driving through hills. Sits on the same object as NetworkRun, which says when to build. The
    /// MountainBuilder itself is in the scene.
    /// </summary>
    public class NetworkMountain : NetworkBehaviour
    {
        [Tooltip("Longest the host waits for clients to have ground to look at before going up without them, seconds.")]
        public float waitForClients = 60f;
        [Tooltip("The host gives up on a mountain that hasn't got a first stage by now, seconds.")]
        public float giveUpAfter = 120f;

        /// <summary>Which mountain to build. Build counts up from 1, so asking for the same one again is still noticed.</summary>
        public struct MountainSync : INetworkSerializable, IEquatable<MountainSync>
        {
            public int build, number;
            public ulong seed;

            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
            {
                s.SerializeValue(ref build);
                s.SerializeValue(ref number);
                s.SerializeValue(ref seed);
            }

            public bool Equals(MountainSync o) => build == o.build && number == o.number && seed == o.seed;
            public override bool Equals(object obj) => obj is MountainSync o && Equals(o);
            public override int GetHashCode() => HashCode.Combine(build, number, seed);
        }

        readonly NetworkVariable<MountainSync> wanted = new NetworkVariable<MountainSync>();
        readonly MountainAgreement agreement = new MountainAgreement(); // host only

        MountainBuilder builder;
        int started; // the build this machine is on
        float startedAt;
        Task<ulong> summing;
        bool summed;
        int saidReady; // stages the host has been told about

        /// <summary>On the host: a client built a different mountain and was sent home. Gives their client id.</summary>
        public event Action<ulong> Mismatched;

        /// <summary>The mountain everyone is on or about to go to, or null before it is planned.</summary>
        public MountainLayout Layout => started > 0 && builder != null ? builder.Layout : null;
        /// <summary>How many stages can be driven on here so far, counting from the top.</summary>
        public int StagesReady => started > 0 && builder != null ? builder.StagesReady : 0;
        public bool CanBuild => builder != null && builder.catalogue != null && builder.catalogue.Problem() == null;

        /// <summary>On the host: the first stage is there, and everyone else's too unless they take too long.</summary>
        public bool TeamReady => summed && StagesReady > 0 &&
            (agreement.AllReady(NetworkManager.ConnectedClientsIds.Where(IsClientOnly)) || Time.time - startedAt > waitForClients);
        /// <summary>On the host: it isn't going to be built.</summary>
        public bool Failed => started > 0 && !(summed && StagesReady > 0) && Time.time - startedAt > giveUpAfter;

        /// <summary>On the host: clients whose own copy doesn't have this many stages yet. They would see cars driving on nothing.</summary>
        public IEnumerable<ulong> Behind(int stages) => started == 0
            ? Enumerable.Empty<ulong>()
            : NetworkManager.ConnectedClientsIds.Where(c => IsClientOnly(c) && !agreement.HasStages(c, stages));

        /// <summary>This place is on the mountain, but this machine hasn't built that part yet.</summary>
        public bool GroundMissingAt(Vector3 world) => started > 0 && builder != null && builder.Covers(world) && !builder.HasGroundAt(world);
        /// <summary>This machine has spent longer building than any mountain should take.</summary>
        public bool TakingTooLong => started > 0 && Time.time - startedAt > giveUpAfter;

        public override void OnNetworkSpawn() => builder = FindAnyObjectByType<MountainBuilder>();

        /// <summary>Host: has everyone build this mountain, instead of any that is there now. Watch TeamReady and Failed.</summary>
        public void Begin(ulong seed, int number)
        {
            if (!IsServer) return;
            wanted.Value = new MountainSync { build = started + 1, number = number, seed = seed };
            agreement.Start(started + 1);
            StartBuilding(wanted.Value);
        }

        void StartBuilding(MountainSync m)
        {
            started = m.build;
            startedAt = Time.time;
            summing = null;
            summed = false;
            saidReady = 0;
            if (CanBuild) builder.Build(m.seed, m.number);
            else
            {
                Debug.LogError("This scene can't build the host's mountain. Run Downhill > Build Test Scenes.", this);
                summed = true;
                if (!IsServer) ReportRpc(started, 0); // no mountain at all is a different mountain
            }
        }

        void Update()
        {
            if (!IsSpawned) return;
            // Checked every frame rather than on change, so someone who joins on the mountain builds it too.
            if (!IsServer && wanted.Value.build != started) StartBuilding(wanted.Value);
            if (started == 0) return;

            if (!summed && summing == null && Layout != null)
            {
                var layout = Layout;
                summing = Task.Run(layout.Checksum);
            }
            if (!summed && summing != null && summing.IsCompleted)
            {
                summed = true;
                if (summing.IsFaulted) Debug.LogException(summing.Exception, this);
                ulong sum = summing.IsFaulted ? 0 : summing.Result;
                if (IsServer) agreement.SetHost(sum);
                else ReportRpc(started, sum);
            }
            if (!IsServer && StagesReady > saidReady)
            {
                saidReady = StagesReady;
                ReadyRpc(started, saidReady);
            }
            if (IsServer) SendHomeMismatches();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void ReportRpc(int build, ulong checksum, RpcParams rpc = default) => agreement.Report(rpc.Receive.SenderClientId, build, checksum);

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        void ReadyRpc(int build, int stages, RpcParams rpc = default) => agreement.SetReady(rpc.Receive.SenderClientId, build, stages);

        void SendHomeMismatches()
        {
            foreach (ulong client in NetworkManager.ConnectedClientsIds.Where(IsClientOnly).ToList())
            {
                if (agreement.Check(client) != MountainMatch.Different) continue;
                Debug.LogError($"Client {client} built a different mountain {wanted.Value.number} from seed {wanted.Value.seed}. Disconnecting them.", this);
                NetworkManager.DisconnectClient(client, "Your game built a different mountain from the host's, so you can't play together. " +
                                                        "Make sure you both have the same version of the game.");
                Mismatched?.Invoke(client);
            }
        }

        static bool IsClientOnly(ulong client) => client != NetworkManager.ServerClientId;

        // ---------- Places. The builder needn't be at the origin. ----------

        public MapPoint ToMap(Vector3 world)
        {
            Vector3 p = builder.transform.InverseTransformPoint(world);
            return new MapPoint(p.x, p.z);
        }

        /// <summary>The mountain's own space, which its layout is in.</summary>
        public Transform Space => builder.transform;
        /// <summary>The models to build it from, or null in a scene without a mountain.</summary>
        public MountainCatalogue Catalogue => builder != null ? builder.catalogue : null;

        /// <summary>A place this far above the ground.</summary>
        public Vector3 ToWorld(MapPoint p, float up) =>
            builder.transform.TransformPoint(new Vector3((float)p.X, (float)Layout.HeightAt(p.X, p.Z) + up, (float)p.Z));

        /// <summary>Facing down the mountain.</summary>
        public Quaternion Downhill => builder.transform.rotation;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Downhill.Cars;
using Downhill.Rules.Run;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Downhill.Networking
{
    /// <summary>
    /// Hosting and joining for the network test: who gets in and what they are called, a 4-player cap,
    /// spawn points on the trail, and a parked wreck spawned by the host. The menu and the message about a lost
    /// connection are in NetSession.Menu.cs. Command-line flags let two Linux instances connect without the menu:
    ///   game.x86_64 -host [-port 7777]
    ///   game.x86_64 -join 127.0.0.1 [-port 7777] [-player 2]
    /// -player makes one of several copies on a machine a player of its own, so it can join or come back mid-run.
    /// </summary>
    [RequireComponent(typeof(NetworkManager))]
    public partial class NetSession : MonoBehaviour
    {
        public const int MaxPlayers = 4;

        public Transform[] spawnPoints = new Transform[0];
        [Tooltip("Where the host leaves a broken, parked car for players to tow.")]
        public Transform wreckPoint;
        [Tooltip("Spawned when a player gets out of their car.")]
        public GameObject walkerPrefab;
        [Tooltip("Cargo the host puts out at the start, one for each cargo point.")]
        public GameObject[] cargoPrefabs = new GameObject[0];
        public Transform[] cargoPoints = new Transform[0];
        [Tooltip("Holds the run: money, quota, garages. The host spawns one when it starts.")]
        public GameObject runPrefab;
        [Tooltip("Anything lying on the mountain that isn't cargo: parts broken off cars, and things to ride.")]
        public GameObject partPrefab;
        public string address = "127.0.0.1";
        public ushort port = 7777;
        [Tooltip("Scene the menu's solo test button loads.")]
        public string soloScene = "TowTest";
        [Tooltip("Scene the menu's mountain button loads. The button is hidden if the build doesn't have it.")]
        public string mountainScene = "MountainTest";

        NetworkManager net;
        UnityTransport transport;
        string portText;
        string status = "";
        int nextSpawn;
        bool hasMountain;
        PlayerRoster roster = new PlayerRoster(); // host only
        NetworkRun run; // host only

        // Made up each time the game starts. See JoinRequest.launch.
        static readonly string launch = Guid.NewGuid().ToString("N");
        static NetSession current;
        string token = "", playerName = "";
        bool wasIn, leaving;
        // Host only: players who are back while their old connection still looks alive.
        readonly List<Returning> returning = new List<Returning>();
        // Host only: what was answered to those Netcode hasn't connected yet.
        readonly Dictionary<ulong, NetworkManager.ConnectionApprovalResponse> answered = new Dictionary<ulong, NetworkManager.ConnectionApprovalResponse>();

        struct Returning { public ulong client, old; public JoinRequest who; public NetworkManager.ConnectionApprovalResponse response; }

        /// <summary>Host only: which of the car colours a client has, from 0.</summary>
        public static int ColorOf(ulong client) => current == null ? 0 : current.roster.ColorOf(client);

        void Awake()
        {
            current = this;
            net = GetComponent<NetworkManager>();
            transport = GetComponent<UnityTransport>();
            LoadLast();
            portText = port.ToString();
            hasMountain = Application.CanStreamedLevelBeLoaded(mountainScene);
        }

        void Start()
        {
            net.ConnectionApprovalCallback = Approve;
            // Before starting, on every machine.
            AddPrefab(walkerPrefab);
            foreach (var prefab in cargoPrefabs) AddPrefab(prefab);
            AddPrefab(runPrefab);
            AddPrefab(partPrefab);
            net.OnServerStarted += OnServerStarted;
            net.OnClientDisconnectCallback += OnClientDisconnect;
            net.OnClientConnectedCallback += OnClientConnected;
            net.OnClientStopped += OnStopped;

            string[] args = Environment.GetCommandLineArgs();
            token = PlayerToken();
            if (TryArg(args, "-player", out string copy)) token += "/" + (copy.Length > 16 ? copy.Substring(0, 16) : copy);
            if (TryArg(args, "-port", out string p) && ushort.TryParse(p, out ushort parsed)) { port = parsed; portText = p; }
            if (TryArg(args, "-join", out string ip)) { address = ip; Join(); }
            else if (Array.IndexOf(args, "-host") >= 0) Host();
        }

        /// <summary>The editor may have listed it already, and adding it twice is an error.</summary>
        void AddPrefab(GameObject prefab)
        {
            if (prefab != null && !net.NetworkConfig.Prefabs.Contains(prefab)) net.AddNetworkPrefab(prefab);
        }

        /// <summary>
        /// Made up once and kept on this machine, so the host knows who is rejoining. Only the host ever sees it.
        /// </summary>
        static string PlayerToken()
        {
            const string key = "PlayerToken";
            string token = PlayerPrefs.GetString(key);
            if (token.Length == 0)
            {
                token = Guid.NewGuid().ToString("N");
                PlayerPrefs.SetString(key, token);
                PlayerPrefs.Save();
            }
            return token;
        }

        void OnDestroy()
        {
            if (current == this) current = null;
            if (net == null) return;
            net.OnServerStarted -= OnServerStarted;
            net.OnClientDisconnectCallback -= OnClientDisconnect;
            net.OnClientConnectedCallback -= OnClientConnected;
            net.OnClientStopped -= OnStopped;
        }

        public void Host()
        {
            nextSpawn = 0; // before StartHost: the host's own approval runs inside it
            roster = new PlayerRoster();
            run = null;
            returning.Clear();
            answered.Clear();
            GetReady();
            // Force our values over the transport's own -port/-ip command-line handling.
            transport.SetConnectionData(true, "127.0.0.1", port, "0.0.0.0"); // listen on every interface so LAN friends can join
            status = net.StartHost() ? $"Hosting on port {port}" : "Couldn't start the host. Is the port in use?";
        }

        /// <summary>Joins the game at the address. Also how to rejoin: the host knows us by our token.</summary>
        public void Join()
        {
            address = JoinFile.CleanAddress(address);
            if (address.Length == 0) { status = "Type the host's address first."; return; }
            GetReady();
            transport.SetConnectionData(true, address, port);
            status = net.StartClient() ? $"Connecting to {address}:{port}..." : "Couldn't start the client.";
        }

        void GetReady()
        {
            wasIn = leaving = false;
            ShowEnd(null);
            net.NetworkConfig.ConnectionData = new JoinRequest { token = token, launch = launch, name = playerName }.Write();
        }

        /// <summary>
        /// Leaves on purpose, or stops hosting. Always go through this, as Netcode's own Shutdown looks like a lost connection.
        /// </summary>
        public void Leave()
        {
            if (!net.IsListening) return;
            leaving = true;
            net.Shutdown();
            status = "You left the game.";
        }

        void OpenAlone(string scene)
        {
            // NetworkManager survives scene loads, so remove it or its menu follows us there.
            Destroy(gameObject);
            SceneManager.LoadScene(scene);
        }

        // Host side: who gets in, and where they start.
        void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            answered[request.ClientNetworkId] = response;
            var result = JoinRequest.Read(request.Payload, out var who);
            if (result != JoinRequest.Result.Ok)
            {
                Refuse(response, result == JoinRequest.Result.OtherVersion ? JoinRequest.OtherVersionReason : JoinRequest.UnreadableReason);
                return;
            }
            if (roster.Banned(who.token)) { Refuse(response, PlayerRoster.Removed); return; }
            if (roster.DeadConnection(who.token, who.launch) is ulong old && old != NetworkManager.ServerClientId)
            {
                // Netcode is reading messages right now, so the old connection has to wait for Update.
                response.Pending = true;
                returning.Add(new Returning { client = request.ClientNetworkId, old = old, who = who, response = response });
                return;
            }
            Admit(request.ClientNetworkId, who, response);
        }

        static void Refuse(NetworkManager.ConnectionApprovalResponse response, string reason)
        {
            response.Approved = false;
            response.Reason = reason;
        }

        /// <summary>
        /// Clears out the old connections of players who are back, who would otherwise be kept waiting for up to 30 s. The
        /// run has to see them gone before they return, so that their cargo and car are dealt with as for anyone who drops.
        /// </summary>
        void LetBackIn()
        {
            if (returning.Count == 0) return;
            if (net.IsServer && !net.ShutdownInProgress)
                foreach (var back in returning.ToArray())
                {
                    // Without a reason it happens at once. Two requests can name the same old connection.
                    if (roster.PlayerOf(back.old) != PlayerRoster.Nobody) net.DisconnectClient(back.old, null);
                    roster.Leave(back.old);
                    if (run != null && run.IsSpawned) run.LookWhoIsHere();
                    Admit(back.client, back.who, back.response);
                    back.response.Pending = false;
                }
            returning.Clear();
        }

        void Admit(ulong client, JoinRequest who, NetworkManager.ConnectionApprovalResponse response)
        {
            roster.LeaveUnless(c => c == client || answered.ContainsKey(c) || net.ConnectedClientsIds.Contains(c));
            if (roster.Here >= MaxPlayers) // Netcode's own list leaves out anyone else let in this frame
            {
                Refuse(response, $"The crew is full ({MaxPlayers} players).");
                return;
            }
            if (run != null && run.Run != null && !run.Run.HasRoomFor(roster.IdFor(who.token, who.launch), roster.IsHere(who.token)))
            {
                Refuse(response, "You still seem to be in this game. If you just dropped out, try again in half a minute.");
                return;
            }
            roster.Sit(client, who.token, who.launch, who.name);

            response.Approved = true;
            response.CreatePlayerObject = true;
            Transform sp = FreeSpawnPoint();
            if (sp != null)
            {
                response.Position = sp.position;
                response.Rotation = sp.rotation;
            }
        }

        /// <summary>
        /// The first spawn point with no car near it, so a player who rejoins doesn't land on
        /// someone. Approvals in the same frame can't see each other's cars yet, so it also
        /// rotates through the points.
        /// </summary>
        Transform FreeSpawnPoint()
        {
            if (spawnPoints.Length == 0) return null;
            for (int n = 0; n < spawnPoints.Length; n++)
            {
                Transform sp = spawnPoints[(nextSpawn + n) % spawnPoints.Length];
                bool taken = false;
                foreach (var car in CarController.All)
                    if (car != null && (car.transform.position - sp.position).sqrMagnitude < 9f) { taken = true; break; }
                if (taken) continue;
                nextSpawn = (nextSpawn + n + 1) % spawnPoints.Length;
                return sp;
            }
            return spawnPoints[nextSpawn++ % spawnPoints.Length]; // all crowded: best effort
        }

        void SpawnCargo()
        {
            for (int i = 0; i < cargoPrefabs.Length && i < cargoPoints.Length; i++)
                Instantiate(cargoPrefabs[i], cargoPoints[i].position, cargoPoints[i].rotation).GetComponent<NetworkObject>().Spawn(destroyWithScene: true);
        }

        void SpawnRun()
        {
            if (runPrefab == null) return; // a scene built before there were runs
            run = Instantiate(runPrefab).GetComponent<NetworkRun>();
            run.Roster = roster;
            run.CargoPrefabs = cargoPrefabs;
            run.WaitingSpots = spawnPoints;
            run.PartPrefab = partPrefab;
            run.GetComponent<NetworkObject>().Spawn(destroyWithScene: true);
        }

        void OnServerStarted()
        {
            SpawnCargo();
            SpawnRun();
            if (wreckPoint == null || net.NetworkConfig.PlayerPrefab == null) return;

            var wreck = Instantiate(net.NetworkConfig.PlayerPrefab, wreckPoint.position, wreckPoint.rotation);
            wreck.name = "Wreck";
            var car = wreck.GetComponent<CarController>();
            car.damage.EnsureArrays();
            car.damage.axleBend = 0.6f;
            car.damage.wheelLoose[0] = 0.8f;
            car.damage.wheelDetached[3] = true;
            car.damage.loosePanels = CarPanels.Bonnet | CarPanels.LeftDoor | CarPanels.FrontBumper;
            car.parked = true;
            wreck.GetComponent<NetworkObject>().Spawn(destroyWithScene: true); // owned by the host, nobody drives it
        }

        void OnClientDisconnect(ulong clientId)
        {
            if (!net.IsServer) return;
            roster.Leave(clientId);
            // Netcode acts on an answer a frame later, even if they have gone by then. It would add a player who isn't
            // there, with a car, and never notice.
            if (!answered.Remove(clientId, out var response)) return;
            response.Approved = response.Pending = false;
            response.Reason = null;
            returning.RemoveAll(back => back.client == clientId);
        }

        void OnClientConnected(ulong clientId)
        {
            if (net.IsServer) answered.Remove(clientId);
            if (net.IsServer || clientId != net.LocalClientId) return;
            wasIn = true;
            status = $"Connected to {address}:{port}";
        }

        /// <summary>
        /// However it ended: lost, refused, kicked, or never answered. Netcode's disconnect callback isn't enough, as it
        /// says nothing when the host doesn't answer our request to join in time.
        /// </summary>
        void OnStopped(bool wasHost)
        {
            returning.Clear();
            answered.Clear();
            if (leaving || !isActiveAndEnabled) return; // on purpose, or the game is closing
            if (wasHost) { status = "Hosting stopped because the network failed."; return; }
            status = "";
            ShowEnd(ConnectionEnd.Of(wasIn, net.DisconnectReason, $"{address}:{port}"));
        }

        static bool TryArg(string[] args, string name, out string value)
        {
            int i = Array.IndexOf(args, name);
            value = i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
            return value != null;
        }
    }
}

using System;
using System.Text;
using Downhill.Cars;
using Downhill.Debugging;
using Downhill.Menus;
using Downhill.Rules.Run;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Downhill.Networking
{
    /// <summary>
    /// Hosting and joining for the network test: a small on-screen menu, a 4-player cap,
    /// spawn points on the trail, and a parked wreck spawned by the host. Command-line flags
    /// let two Linux instances connect without touching the menu:
    ///   game.x86_64 -host [-port 7777]
    ///   game.x86_64 -join 127.0.0.1 [-port 7777] [-player 2]
    /// -player makes one of several copies on a machine a player of its own, so it can join or come back mid-run.
    /// </summary>
    [RequireComponent(typeof(NetworkManager))]
    public class NetSession : MonoBehaviour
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

        void Awake()
        {
            net = GetComponent<NetworkManager>();
            transport = GetComponent<UnityTransport>();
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

            string[] args = Environment.GetCommandLineArgs();
            string token = PlayerToken();
            if (TryArg(args, "-player", out string copy)) token += "/" + copy;
            net.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(token);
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
            if (net == null) return;
            net.OnServerStarted -= OnServerStarted;
            net.OnClientDisconnectCallback -= OnClientDisconnect;
        }

        public void Host()
        {
            nextSpawn = 0; // before StartHost: the host's own approval runs inside it
            roster = new PlayerRoster();
            run = null;
            // Force our values over the transport's own -port/-ip command-line handling.
            transport.SetConnectionData(true, "127.0.0.1", port, "0.0.0.0"); // listen on every interface so LAN friends can join
            status = net.StartHost() ? $"Hosting on port {port}" : "Couldn't start the host. Is the port in use?";
        }

        public void Join()
        {
            transport.SetConnectionData(true, address, port);
            status = net.StartClient() ? $"Connecting to {address}:{port}..." : "Couldn't start the client.";
        }

        public void Leave()
        {
            net.Shutdown();
            status = "Disconnected";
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
            if (net.ConnectedClientsIds.Count >= MaxPlayers)
            {
                response.Approved = false;
                response.Reason = $"The crew is full ({MaxPlayers} players).";
                return;
            }

            // Anything but a sensible token is a stranger, who can't get a seat back later.
            byte[] payload = request.Payload;
            string token = payload != null && payload.Length > 0 && payload.Length <= 64 ? Encoding.UTF8.GetString(payload) : Guid.NewGuid().ToString("N");
            if (roster.Banned(token))
            {
                response.Approved = false;
                response.Reason = PlayerRoster.Removed;
                return;
            }
            if (run != null && run.Run != null && !run.Run.HasRoomFor(roster.IdFor(token), roster.IsHere(token)))
            {
                response.Approved = false;
                response.Reason = "You still seem to be in this game. If you just dropped out, try again in half a minute.";
                return;
            }
            roster.Sit(request.ClientNetworkId, token);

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
            if (net.IsServer) roster.Leave(clientId);
            // On a client, this fires for ourselves when the host goes away or rejects us.
            if (!net.IsServer && clientId == net.LocalClientId)
                status = string.IsNullOrEmpty(net.DisconnectReason) ? "Disconnected from the host" : net.DisconnectReason;
        }

        void OnGUI()
        {
            GUILayout.BeginArea(new Rect(10, Screen.height - 150, 420, 140), GUI.skin.box);

            if (!net.IsListening)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Address", GUILayout.Width(60));
                address = GUILayout.TextField(address, GUILayout.Width(160));
                GUILayout.Label("Port", GUILayout.Width(32));
                portText = GUILayout.TextField(portText, GUILayout.Width(60));
                if (ushort.TryParse(portText, out ushort p)) port = p;
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Host")) Host();
                if (GUILayout.Button("Join")) Join();
                if (!string.IsNullOrEmpty(soloScene) && GUILayout.Button("Solo test")) OpenAlone(soloScene);
                if (hasMountain && GUILayout.Button("Mountain")) OpenAlone(mountainScene);
#if ENABLE_INPUT_SYSTEM
                if (GUILayout.Button("Controls")) Downhill.Controls.ControlsScreen.Toggle();
#endif
                if (GUILayout.Button("Settings")) SettingsScreen.Toggle();
                GUILayout.EndHorizontal();
            }
            else
            {
                string role = net.IsHost ? "Host" : "Client";
                string rtt = net.IsHost ? "" : $"  ping {transport.GetCurrentRtt(NetworkManager.ServerClientId)} ms";
                GUILayout.Label($"{role}  players {net.ConnectedClientsIds.Count}/{MaxPlayers}{rtt}");
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Leave")) Leave();
                if (GUILayout.Button("Settings")) SettingsScreen.Toggle();
                var panel = FindAnyObjectByType<RunPanel>();
                if (panel != null && GUILayout.Button("Run")) panel.visible = !panel.visible;
                GUILayout.EndHorizontal();
            }

            if (status.Length > 0) GUILayout.Label(status);
            GUILayout.EndArea();
        }

        static bool TryArg(string[] args, string name, out string value)
        {
            int i = Array.IndexOf(args, name);
            value = i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
            return value != null;
        }
    }
}

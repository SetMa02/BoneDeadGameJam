using System.Net;
using System.Net.Sockets;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace Bonedead
{
    /// Host/Join by direct IP, two-player limit, role assignment by connection id,
    /// spawning the single shared body and ending the session.
    public class SessionController : MonoBehaviour
    {
        public static SessionController Instance { get; private set; }

        [SerializeField] NetworkManager networkManager;
        [SerializeField] SharedBody bodyPrefab;
        [Tooltip("Only for the \"-bossAt x,z\" test flag; the real boss is placed in the map.")]
        [SerializeField] BossAI bossPrefab;
        public BossAI BossPrefab => bossPrefab;
        [Tooltip("Only for the \"-fogWallAt x,z,yaw[,width];...\" test flag; real fog walls are placed in the map.")]
        [SerializeField] BossFogWall fogWallPrefab;
        [SerializeField] Transform spawnPoint;
        public Transform SpawnPoint => spawnPoint;

        public string Address = "127.0.0.1";
        public string Port = "7777";

        /// Host's choice: simple walk (both press the same W/S) or the original take-turns walk.
        /// Starts from MovementConfig.Mode; the host can change it in the menu or during the session.
        public bool SimpleWalk { get; private set; }

        /// Last connection message shown in the menu (errors, disconnect reasons).
        public string Status { get; private set; } = "";

        ulong? partnerId;     // P2 once fully connected
        ulong? reservedId;    // P2 slot taken at approval time, so two simultaneous joins can't both pass
        string pendingEndReason;
        bool clientWasConnected;
        SharedBody body;

        public bool IsRunning => networkManager.IsListening || networkManager.ShutdownInProgress;
        public bool IsConnected => networkManager.IsConnectedClient || networkManager.IsServer;
        public bool IsHost => networkManager.IsServer;
        public bool PartnerConnected => partnerId.HasValue;
        public Side LocalSide => networkManager.IsServer ? Side.Left : Side.Right;

        void Awake()
        {
            Instance = this;
            Application.runInBackground = true; // the unfocused instance must keep the network alive
            SimpleWalk = bodyPrefab.Config.Mode == StepMode.Together;

            networkManager.ConnectionApprovalCallback = ApproveConnection;
            networkManager.OnClientConnectedCallback += OnClientConnected;
            networkManager.OnClientDisconnectCallback += OnClientDisconnected;
        }

        // Test aid: fog walls relative to the spawn (x m right, z m ahead, turned yaw deg), on every instance.
        void PlaceTestFogWalls(string[] args)
        {
            int i = System.Array.IndexOf(args, "-fogWallAt");
            if (i < 0 || i + 1 >= args.Length || fogWallPrefab == null || spawnPoint == null) return;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var wall in args[i + 1].Split(';'))
            {
                var v = System.Array.ConvertAll(wall.Split(','), p => float.Parse(p, inv));
                var w = Instantiate(fogWallPrefab, spawnPoint.position + spawnPoint.rotation * new Vector3(v[0], 0f, v[1]),
                    spawnPoint.rotation * Quaternion.Euler(0f, v[2], 0f));
                w.name = $"TestFogWall {wall}";
                if (v.Length > 3) { w.Size.x = v[3]; w.enabled = false; w.enabled = true; } // re-apply the size
            }
        }

        /// Optional command line: -port 7777, -host, -join 192.168.1.10
        void Start()
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string next = i + 1 < args.Length ? args[i + 1] : "";
                if (args[i] == "-port") Port = next;
                if (args[i] == "-join") Address = next;
            }
            if (System.Array.IndexOf(args, "-simpleWalk") >= 0) SimpleWalk = true;
            PlaceTestFogWalls(args);
            if (MenuLaunch.Pending != MenuLaunch.Mode.None)
            {
                var mode = MenuLaunch.Pending;
                MenuLaunch.Pending = MenuLaunch.Mode.None;
                Address = MenuLaunch.Address;
                Port = MenuLaunch.Port;
                if (mode == MenuLaunch.Mode.Host) StartHost(); else StartClient();
                if (!IsRunning) LeaveToMenu(Status); // bad IP / busy port: back with the reason
                return;
            }
            if (System.Array.IndexOf(args, "-host") >= 0) StartHost();
            else if (System.Array.IndexOf(args, "-join") >= 0) StartClient();
        }

        void OnDestroy()
        {
            if (networkManager == null) return;
            networkManager.ConnectionApprovalCallback = null;
            networkManager.OnClientConnectedCallback -= OnClientConnected;
            networkManager.OnClientDisconnectCallback -= OnClientDisconnected;
        }

        void Update()
        {
            // Shutdown is deferred out of NGO callbacks.
            if (pendingEndReason == null) return;
            string reason = pendingEndReason;
            pendingEndReason = null;
            EndSession(reason);
        }

        public Side SideOf(ulong clientId)
        {
            if (clientId == NetworkManager.ServerClientId) return Side.Left;
            if (partnerId == clientId) return Side.Right;
            return Side.None;
        }

        public void StartHost()
        {
            if (IsRunning || !TryParsePort(out ushort port)) return;
            if (!IsUdpPortFree(port))
            {
                Status = $"UDP port {port} is already in use (another host running?)";
                return;
            }
            Transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");
            ResetSessionState();
            if (!networkManager.StartHost())
            {
                networkManager.Shutdown();
                Status = $"Could not host on UDP port {port} (already in use?)";
                return;
            }

            body = Instantiate(bodyPrefab, spawnPoint.position, spawnPoint.rotation);
            body.NetworkObject.Spawn();
            body.SetSimpleWalk(SimpleWalk);
            Status = "";
            Debug.Log($"[Bonedead] Hosting on UDP {port} (listen 0.0.0.0)");
        }

        public void SetSimpleWalk(bool on)
        {
            if (IsRunning && !IsHost) return; // only the host decides
            SimpleWalk = on;
            if (body != null && body.IsSpawned) body.SetSimpleWalk(on);
        }

        public void StartClient()
        {
            if (IsRunning || !TryParsePort(out ushort port)) return;
            string address = Address.Trim();
            if (!IPAddress.TryParse(address, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork)
            {
                Status = $"Invalid IPv4 address: '{address}'";
                return;
            }
            if (address == "0.0.0.0")
            {
                Status = "Use the host's real IP (127.0.0.1 on the same PC), not 0.0.0.0";
                return;
            }

            Transport.SetConnectionData(address, port);
            ResetSessionState();
            Status = networkManager.StartClient() ? "" : $"Could not start client for {address}:{port}";
        }

        public void Disconnect() => EndSession("Disconnected");

        const string VictoryText = "Victory! The boss is defeated.";
        bool won;

        /// Host: the boss is dead, both players go back to the main menu.
        public void Victory()
        {
            if (!IsHost || won) return;
            won = true;
            if (partnerId.HasValue) networkManager.DisconnectClient(partnerId.Value, VictoryText);
            Invoke(nameof(EndWon), 0.5f); // let the reason reach the partner before the shutdown
        }

        void EndWon() => EndSession(VictoryText);

        UnityTransport Transport => (UnityTransport)networkManager.NetworkConfig.NetworkTransport;

        // Windows lets two processes share a UDP port, so the transport bind alone does not catch a busy port.
        static bool IsUdpPortFree(ushort port)
        {
            try
            {
                using var probe = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ExclusiveAddressUse = true };
                probe.Bind(new IPEndPoint(IPAddress.Any, port));
                return true;
            }
            catch (SocketException)
            {
                return false;
            }
        }

        bool TryParsePort(out ushort port)
        {
            if (ushort.TryParse(Port.Trim(), out port) && port > 0) return true;
            Status = $"Invalid port: '{Port}'";
            return false;
        }

        void ApproveConnection(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            response.CreatePlayerObject = false; // players have no bodies of their own
            if (request.ClientNetworkId == NetworkManager.ServerClientId)
            {
                response.Approved = true;
                return;
            }
            if (reservedId.HasValue)
            {
                response.Approved = false;
                response.Reason = "Session full";
                Debug.Log($"[Bonedead] Rejected client {request.ClientNetworkId}: session full");
                return;
            }
            reservedId = request.ClientNetworkId;
            response.Approved = true;
        }

        void OnClientConnected(ulong clientId)
        {
            if (!networkManager.IsServer)
            {
                clientWasConnected = true;
                return;
            }
            if (clientId == NetworkManager.ServerClientId) return;
            partnerId = clientId;
            Debug.Log($"[Bonedead] Partner {clientId} connected as Right Half; session active");
            if (body != null) body.SessionActive = true;
        }

        void OnClientDisconnected(ulong clientId)
        {
            if (networkManager.ShutdownInProgress) return; // our own shutdown, reason already set
            if (networkManager.IsServer)
            {
                if (clientId == reservedId) reservedId = null;
                if (clientId != partnerId) return; // e.g. a rejected third connection
                partnerId = null;
                if (body != null) body.SessionActive = false;
                if (!won) pendingEndReason = "Partner disconnected";
                return;
            }

            // Server-sent reasons (e.g. "Session full") are shown as is; transport internals get a plain message.
            string reason = networkManager.DisconnectReason;
            bool fromServer = !string.IsNullOrEmpty(reason) && !reason.StartsWith("[");
            pendingEndReason = fromServer ? reason
                : clientWasConnected ? "Host disconnected"
                : "Could not connect to host (check IP, port, firewall)";
        }

        void EndSession(string reason)
        {
            if (networkManager.IsServer && body != null && body.IsSpawned)
                body.NetworkObject.Despawn(true);
            body = null;
            if (networkManager.IsListening) networkManager.Shutdown();
            ResetSessionState();
            Status = reason;
            Debug.Log($"[Bonedead] Session ended: {reason}");
            if (MenuLaunch.Active) LeaveToMenu(reason);
        }

        // NetworkManager lives in DontDestroyOnLoad: it (and this whole Network object) goes, the menu scene comes.
        void LeaveToMenu(string reason)
        {
            MenuLaunch.Status = reason;
            Destroy(networkManager.gameObject);
            UnityEngine.SceneManagement.SceneManager.LoadScene(MenuLaunch.MenuScene);
        }

        void ResetSessionState()
        {
            partnerId = null;
            reservedId = null;
            pendingEndReason = null;
            clientWasConnected = false;
            won = false;
        }
    }
}

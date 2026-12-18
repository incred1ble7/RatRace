using System;
using System.Text;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MouseGame.Net
{
    [RequireComponent(typeof(NetworkManager))]
    public class ConnectionManager : MonoBehaviour
    {
        public static ConnectionManager Instance { get; private set; }

        [Header("Network prefabs")]
        [SerializeField] GameObject sessionPrefab;
        public GameObject matchPrefab;
        public GameObject playerPrefab;
        public GameObject foodPrefab;
        public GameObject trapPrefab;

        NetworkManager nm;
        public static string PlayerName
        {
            get
            {
                if (!PlayerPrefs.HasKey("player_name")) PlayerPrefs.SetString("player_name", "Mouse" + UnityEngine.Random.Range(10, 99));
                return PlayerPrefs.GetString("player_name");
            }
            set => PlayerPrefs.SetString("player_name", string.IsNullOrWhiteSpace(value) ? "Mouse" : value.Trim());
        }
        public static string LobbyName
        {
            get => PlayerPrefs.GetString("lobby_name", "");
            set => PlayerPrefs.SetString("lobby_name", value ?? "");
        }

        public static string PendingMenuMessage;

        public event Action<string> ConnectFailed;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            nm = GetComponent<NetworkManager>();
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;

            foreach (var p in new[] { sessionPrefab, matchPrefab, playerPrefab, foodPrefab, trapPrefab })
                if (p != null) nm.AddNetworkPrefab(p);

            nm.NetworkConfig.ConnectionApproval = true;
            nm.ConnectionApprovalCallback = Approve;
            nm.OnClientDisconnectCallback += OnClientDisconnect;
            nm.OnServerStarted += OnServerStarted;
            if (GetComponent<OnlineLobby>() == null) gameObject.AddComponent<OnlineLobby>();
            AutoTestClient.InstallIfRequested(gameObject);
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            if (nm != null)
            {
                nm.OnClientDisconnectCallback -= OnClientDisconnect;
                nm.OnServerStarted -= OnServerStarted;
            }
            Instance = null;
        }

        UnityTransport Transport => nm.GetComponent<UnityTransport>();

        public static string DisplayLobbyName => string.IsNullOrWhiteSpace(LobbyName) ? PlayerName + "'s game" : LobbyName;

        public string LastError { get; private set; }
        public async Task<bool> Host()
        {
            LastError = null;
            if (nm.IsListening) return false;
            nm.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(PlayerName);
            var online = OnlineLobby.Instance;
            if (!await online.Host(DisplayLobbyName))
            {
                LastError = online.LastError;
                ConnectFailed?.Invoke("online_failed");
                return false;
            }
            if (!nm.StartHost())
            {
                online.CloseHostedLobby();
                LastError = "conn_failed";
                ConnectFailed?.Invoke("conn_failed");
                return false;
            }
            return true;
        }

        public async Task<bool> Join(string roomCode)
        {
            LastError = null;
            if (nm.IsListening) return false;
            nm.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(PlayerName);
            var online = OnlineLobby.Instance;
            if (!await online.Join(roomCode))
            {
                LastError = online.LastError;
                ConnectFailed?.Invoke(LastError);
                return false;
            }
            if (!nm.StartClient())
            {
                LastError = "conn_failed";
                ConnectFailed?.Invoke("conn_failed");
                return false;
            }
            return true;
        }

        public void Leave(string reasonKey = null)
        {
            PendingMenuMessage = SceneManager.GetActiveScene().name == GameConfig.MenuScene ? null : reasonKey;
            OnlineLobby.Instance?.CloseHostedLobby();
            if (nm.IsListening) nm.Shutdown();
            if (SceneManager.GetActiveScene().name != GameConfig.MenuScene)
                SceneManager.LoadScene(GameConfig.MenuScene);
        }

        void OnServerStarted()
        {
            var session = Instantiate(sessionPrefab);
            session.GetComponent<NetworkObject>().Spawn(false);
            string code = OnlineLobby.Instance != null ? OnlineLobby.Instance.RoomCode : "";
            session.GetComponent<SessionManager>().InitHost(DisplayLobbyName, code);
            nm.SceneManager.LoadScene(GameConfig.LobbyScene, LoadSceneMode.Single);
        }

        void Approve(NetworkManager.ConnectionApprovalRequest req, NetworkManager.ConnectionApprovalResponse res)
        {
            res.CreatePlayerObject = false;
            var session = SessionManager.Instance;
            bool isHostItself = req.ClientNetworkId == NetworkManager.ServerClientId;
            if (!isHostItself && session != null)
            {
                if (session.PlayerCount >= GameConfig.MaxPlayers) { res.Approved = false; res.Reason = "full"; return; }
                if (session.Phase != SessionPhase.Lobby) { res.Approved = false; res.Reason = "started"; return; }
            }
            res.Approved = true;
            string name = req.Payload != null && req.Payload.Length > 0 ? Encoding.UTF8.GetString(req.Payload) : "Mouse";
            if (name.Length > 16) name = name.Substring(0, 16);
            PendingNames[req.ClientNetworkId] = name;
        }

        public static readonly System.Collections.Generic.Dictionary<ulong, string> PendingNames = new System.Collections.Generic.Dictionary<ulong, string>();

        void OnClientDisconnect(ulong clientId)
        {
            if (nm.IsServer) return;
            if (clientId != nm.LocalClientId && clientId != NetworkManager.ServerClientId) return;
            string reason = nm.DisconnectReason;
            string key = string.IsNullOrEmpty(reason) ? (SessionManager.Instance != null ? "host_left" : "conn_failed") : reason;
            Leave(key);
        }
    }
}

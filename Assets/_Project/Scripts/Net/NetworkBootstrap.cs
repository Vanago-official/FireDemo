using FireDemo.Core;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FireDemo.Net
{
    /// <summary>
    /// Запуск LAN-сесії: Host / Join за IP / Leave. Налаштовує транспорт і
    /// перевіряє підключення (ліміт гравців, точка спавну) на сервері.
    /// Лежить на одному GameObject з <see cref="NetworkManager"/>.
    /// Сесія скінчилась (вихід у меню, хост пропав) — сцена перезавантажується: світ після гри
    /// (знесені поверхи, калюжі, уламки) не повертається сам, а нова гра в ньому багувала б.
    /// </summary>
    [RequireComponent(typeof(NetworkManager), typeof(UnityTransport))]
    public sealed class NetworkBootstrap : MonoBehaviour
    {
        [SerializeField] LanConfig _config;
        [SerializeField] GameContext _context;

        NetworkManager _networkManager;
        UnityTransport _transport;
        bool _wasListening;

        // Статус переживає перезавантаження сцени (напр. «Disconnected: Server is full»).
        static string s_statusAfterReload;

        public LanConfig Config => _config;

        /// <summary>Короткий текст для меню: що зараз відбувається.</summary>
        public string Status { get; private set; } = "Offline";

        /// <summary>Сесія запущена (host або client), меню підключення ховаємо.</summary>
        public bool IsRunning => _networkManager.IsListening;

        /// <summary>Можна запускати нову сесію (попередня повністю зупинена).</summary>
        public bool CanStart => !_networkManager.IsListening && !_networkManager.ShutdownInProgress;

        void Awake()
        {
            _networkManager = GetComponent<NetworkManager>();
            _transport = GetComponent<UnityTransport>();
            _networkManager.NetworkConfig.ConnectionApproval = true;
            _networkManager.ConnectionApprovalCallback = ApproveConnection;
            if (s_statusAfterReload != null)
            {
                Status = s_statusAfterReload;
                s_statusAfterReload = null;
            }
        }

        void Update()
        {
            if (_networkManager.IsListening)
            {
                _wasListening = true;
                return;
            }
            if (!_wasListening || _networkManager.ShutdownInProgress) return;
            _wasListening = false;
            ReloadWorld();
        }

        /// <summary>Чиста сцена після сесії. NetworkManager живе в DontDestroyOnLoad — знищуємо, щоб не стало двох.</summary>
        void ReloadWorld()
        {
            Debug.Log("[Net] Session ended — reloading scene");
            s_statusAfterReload = Status;
            string scene = SceneManager.GetActiveScene().name;
            Destroy(gameObject);
            SceneManager.LoadScene(scene);
        }

        void OnEnable()
        {
            _networkManager.OnClientConnectedCallback += HandleClientConnected;
            _networkManager.OnClientDisconnectCallback += HandleClientDisconnected;
        }

        void OnDisable()
        {
            if (_networkManager == null) return;
            _networkManager.OnClientConnectedCallback -= HandleClientConnected;
            _networkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
        }

        /// <param name="localOnly">Одиночна гра: слухаємо лише 127.0.0.1 — ніхто з мережі не підключиться
        /// і фаєрвол не питає дозволу.</param>
        public bool StartHost(bool localOnly = false)
        {
            if (!CanStart) return false;
            _transport.SetConnectionData("127.0.0.1", _config.Port, localOnly ? "127.0.0.1" : _config.ListenAddress);
            bool ok = _networkManager.StartHost();
            Status = ok ? (localOnly ? "Solo game" : $"Hosting on port {_config.Port}") : "Failed to start host";
            Debug.Log($"[Net] {Status}");
            return ok;
        }

        public bool StartClient(string addressInput)
        {
            if (!CanStart) return false;
            if (!ConnectionAddress.TryParse(addressInput, _config.Port, out var address))
            {
                Status = "Invalid address";
                return false;
            }

            _transport.SetConnectionData(address.Ip, address.Port);
            bool ok = _networkManager.StartClient();
            Status = ok ? $"Connecting to {address}..." : "Failed to start client";
            Debug.Log($"[Net] {Status}");
            return ok;
        }

        public void Leave()
        {
            if (!_networkManager.IsListening) return;
            _networkManager.Shutdown();
            Status = "Offline";
            Debug.Log("[Net] Left session");
        }

        // [Server] Викликається для кожного, хто підключається, включно з самим хостом.
        void ApproveConnection(NetworkManager.ConnectionApprovalRequest request,
            NetworkManager.ConnectionApprovalResponse response)
        {
            int connected = _networkManager.ConnectedClientsIds.Count;
            if (connected >= _config.MaxPlayers)
            {
                response.Approved = false;
                response.Reason = "Server is full";
                Debug.Log($"[Net] Rejected client {request.ClientNetworkId}: server is full");
                return;
            }

            response.Approved = true;
            response.CreatePlayerObject = true;

            var points = _context != null ? _context.SpawnPoints : null;
            int index = SpawnPointSelector.Select(connected, points?.Length ?? 0);
            if (index >= 0 && points[index] != null)
            {
                response.Position = points[index].position;
                response.Rotation = points[index].rotation;
            }
        }

        void HandleClientConnected(ulong clientId)
        {
            if (_networkManager.IsServer)
            {
                Debug.Log($"[Net] Client {clientId} connected ({_networkManager.ConnectedClientsIds.Count}/{_config.MaxPlayers})");
            }
            else if (clientId == _networkManager.LocalClientId)
            {
                Status = "Connected";
                Debug.Log("[Net] Connected to host");
            }
        }

        void HandleClientDisconnected(ulong clientId)
        {
            if (_networkManager.IsServer)
            {
                Debug.Log($"[Net] Client {clientId} disconnected");
                return;
            }

            // На клієнті: від'єднали нас (хост вийшов, сервер повний, немає зв'язку).
            string reason = _networkManager.DisconnectReason;
            Status = string.IsNullOrEmpty(reason) ? "Disconnected" : $"Disconnected: {reason}";
            Debug.Log($"[Net] {Status}");
        }
    }
}

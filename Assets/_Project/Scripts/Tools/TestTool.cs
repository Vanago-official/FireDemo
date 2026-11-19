using FireDemo.Core;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Tools
{
    /// <summary>
    /// Тестовий інструмент-заглушка, щоб перевірити <see cref="ITool"/> по мережі.
    /// ЛКМ (утримання) — сервер стріляє променем і розсилає точку влучання, кожен клієнт
    /// малює маркер з пулу. ПКМ — приціл: власник наближає камеру (локально).
    /// </summary>
    public sealed class TestTool : NetworkBehaviour, ITool
    {
        const int PoolSize = 8;

        [Tooltip("Інтервал «пострілів» при утриманні ЛКМ, с.")]
        [SerializeField, Min(0.05f)] float _fireInterval = 0.25f;
        [SerializeField, Min(1f)] float _range = 30f;
        [SerializeField] Material _markerMaterial;
        [SerializeField, Min(0.1f)] float _markerLifetime = 1.5f;
        [Tooltip("Поле зору камери при прицілюванні, градуси.")]
        [SerializeField, Range(10f, 90f)] float _aimFov = 35f;

        readonly NetworkVariable<bool> _aiming = new();
        readonly NetworkVariable<ulong> _user = new(ulong.MaxValue);

        // Сервер
        bool _primaryHeld;
        ToolUseContext _context;
        float _nextFire;

        // Клієнт
        Transform[] _markers;
        float[] _markerExpire;
        int _nextMarker;
        Camera _camera;
        float _baseFov;
        bool _zoomApplied;

        public string UsageHint => "LMB — Ping · RMB — Aim";

        public override void OnNetworkSpawn()
        {
            _markers = new Transform[PoolSize];
            _markerExpire = new float[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                var m = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(m.GetComponent<Collider>());
                m.name = "PingMarker";
                m.transform.localScale = Vector3.one * 0.15f;
                if (_markerMaterial != null) m.GetComponent<Renderer>().sharedMaterial = _markerMaterial;
                m.SetActive(false);
                _markers[i] = m.transform;
            }

            var context = NetworkManager.GetComponent<GameContext>();
            _camera = context != null ? context.MainCamera : null;
            if (_camera != null) _baseFov = _camera.fieldOfView;
        }

        public override void OnNetworkDespawn()
        {
            RestoreZoom();
            if (_markers == null) return;
            foreach (var m in _markers)
            {
                if (m != null) Destroy(m.gameObject);
            }
        }

        // ---------- ITool (сервер) ----------

        public void Equip(ToolUseContext context)
        {
            _context = context;
            _user.Value = context.UserClientId;
        }

        public void Unequip()
        {
            _primaryHeld = false;
            _aiming.Value = false;
            _user.Value = ulong.MaxValue;
        }

        public void PrimaryStart(ToolUseContext context)
        {
            _context = context;
            _primaryHeld = true;
            _nextFire = 0f;
        }

        public void PrimaryStop(ToolUseContext context) => _primaryHeld = false;

        public void SecondaryStart(ToolUseContext context) => _aiming.Value = true;

        public void SecondaryStop(ToolUseContext context) => _aiming.Value = false;

        public void AimUpdated(ToolUseContext context) => _context = context;

        void Update()
        {
            if (!IsSpawned) return;

            if (IsServer && _primaryHeld && Time.time >= _nextFire)
            {
                _nextFire = Time.time + _fireInterval;
                var user = NetworkManager.ConnectedClients.TryGetValue(_context.UserClientId, out var client) && client.PlayerObject != null
                    ? client.PlayerObject.transform
                    : null;
                if (PhysicsQueries.RaycastIgnoring(user, _context.AimOrigin, _context.AimDirection, _range, out var hit))
                {
                    PingRpc(hit.point + hit.normal * 0.05f);
                }
            }

            UpdateMarkers();
            UpdateZoom();
        }

        // ---------- Клієнти ----------

        [Rpc(SendTo.ClientsAndHost)]
        void PingRpc(Vector3 point)
        {
            var marker = _markers[_nextMarker];
            _markerExpire[_nextMarker] = Time.time + _markerLifetime;
            _nextMarker = (_nextMarker + 1) % PoolSize;
            marker.position = point;
            marker.gameObject.SetActive(true);
        }

        void UpdateMarkers()
        {
            for (int i = 0; i < PoolSize; i++)
            {
                if (_markers[i].gameObject.activeSelf && Time.time >= _markerExpire[i])
                    _markers[i].gameObject.SetActive(false);
            }
        }

        // Наближення — лише в того, хто тримає інструмент.
        void UpdateZoom()
        {
            if (_camera == null) return;
            bool zoom = _aiming.Value && _user.Value == NetworkManager.LocalClientId;
            if (zoom)
            {
                _camera.fieldOfView = Mathf.MoveTowards(_camera.fieldOfView, _aimFov, 200f * Time.deltaTime);
                _zoomApplied = true;
            }
            else if (_zoomApplied)
            {
                _camera.fieldOfView = Mathf.MoveTowards(_camera.fieldOfView, _baseFov, 200f * Time.deltaTime);
                if (Mathf.Approximately(_camera.fieldOfView, _baseFov)) _zoomApplied = false;
            }
        }

        void RestoreZoom()
        {
            if (_zoomApplied && _camera != null) _camera.fieldOfView = _baseFov;
            _zoomApplied = false;
        }
    }
}

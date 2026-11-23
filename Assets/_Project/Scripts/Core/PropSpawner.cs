using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Core
{
    /// <summary>
    /// [Server] Спавнить динамічні предмети (каміння, ящики, інструменти) у точках сцени
    /// і перестворює їх при скиданні й на старті раунду. Так скидання не потребує пам'ятати стан кожного предмета.
    /// Запис з <see cref="Entry.MinPlayers"/> &gt; 1 з'являється лише в коопі (зайве спорядження соло не потрібне).
    /// </summary>
    public sealed class PropSpawner : NetworkBehaviour
    {
        [Serializable]
        public struct Entry
        {
            public NetworkObject Prefab;
            public Transform Point;
            [Tooltip("З'являється, лише якщо гравців у раунді не менше (1 — завжди).")]
            [Min(1)] public int MinPlayers;
            [Tooltip("З'являється, лише коли машини доїхали у вступі (GameEvents.VehiclesArrived): спорядження з пожежної, аптечка зі швидкої.")]
            public bool AfterVehicles;
        }

        [SerializeField] Entry[] _entries = new Entry[0];

        readonly List<NetworkObject> _spawned = new();
        // У лобі машини вже стоять; на старті раунду — ще їдуть.
        bool _vehiclesArrived = true;

        public override void OnNetworkSpawn()
        {
            if (!IsServer) return;
            GameEvents.RoundReset += HandleRoundReset;
            GameEvents.RoundStarted += HandleRoundStarted;
            GameEvents.VehiclesArrived += HandleVehiclesArrived;
            SpawnAll(vehicleEntries: true);
        }

        public override void OnNetworkDespawn()
        {
            if (!IsServer) return;
            GameEvents.RoundReset -= HandleRoundReset;
            GameEvents.RoundStarted -= HandleRoundStarted;
            GameEvents.VehiclesArrived -= HandleVehiclesArrived;
            _spawned.Clear();
        }

        void HandleRoundReset()
        {
            _vehiclesArrived = true;
            Respawn();
        }

        void HandleRoundStarted()
        {
            _vehiclesArrived = false;
            Respawn();
        }

        void HandleVehiclesArrived()
        {
            if (_vehiclesArrived) return;
            _vehiclesArrived = true;
            SpawnAll(vehicleEntries: true, otherEntries: false);
        }

        void Respawn()
        {
            foreach (var obj in _spawned)
            {
                if (obj != null && obj.IsSpawned) obj.Despawn(destroy: true);
            }
            _spawned.Clear();
            SpawnAll(vehicleEntries: _vehiclesArrived);
        }

        void SpawnAll(bool vehicleEntries, bool otherEntries = true)
        {
            int players = Mathf.Max(1, NetworkManager.ConnectedClientsIds.Count);
            int before = _spawned.Count;
            foreach (var e in _entries)
            {
                if (e.Prefab == null || e.Point == null || players < Mathf.Max(1, e.MinPlayers)) continue;
                if (e.AfterVehicles ? !vehicleEntries : !otherEntries) continue;
                var position = e.Point.position;
                var rotation = e.Point.rotation;
                var obj = Instantiate(e.Prefab, position, rotation);
                // Physics.autoSyncTransforms вимкнено: Rigidbody лишається в точці префаба (0,0,0)
                // і в наступному кадрі «перетягує» предмет туди. Ставимо позицію тілу явно.
                if (obj.TryGetComponent<Rigidbody>(out var body))
                {
                    body.position = position;
                    body.rotation = rotation;
                }
                obj.Spawn(destroyWithScene: true);
                _spawned.Add(obj);
            }
            Debug.Log($"[Game] Spawned {_spawned.Count - before} props for {players} player(s){(vehicleEntries && !otherEntries ? " (vehicles arrived)" : string.Empty)}");
        }
    }
}

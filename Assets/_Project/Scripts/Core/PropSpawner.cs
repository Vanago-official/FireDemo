using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Core
{
    /// <summary>
    /// [Server] Спавнить динамічні предмети (каміння, ящики, інструменти) у точках сцени
    /// і перестворює їх при скиданні раунду. Так скидання не потребує пам'ятати стан кожного предмета.
    /// </summary>
    public sealed class PropSpawner : NetworkBehaviour
    {
        [Serializable]
        public struct Entry
        {
            public NetworkObject Prefab;
            public Transform Point;
        }

        [SerializeField] Entry[] _entries = new Entry[0];

        readonly List<NetworkObject> _spawned = new();

        public override void OnNetworkSpawn()
        {
            if (!IsServer) return;
            GameEvents.RoundReset += Respawn;
            SpawnAll();
        }

        public override void OnNetworkDespawn()
        {
            if (!IsServer) return;
            GameEvents.RoundReset -= Respawn;
            _spawned.Clear();
        }

        void Respawn()
        {
            foreach (var obj in _spawned)
            {
                if (obj != null && obj.IsSpawned) obj.Despawn(destroy: true);
            }
            _spawned.Clear();
            SpawnAll();
        }

        void SpawnAll()
        {
            foreach (var e in _entries)
            {
                if (e.Prefab == null || e.Point == null) continue;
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
            Debug.Log($"[Game] Spawned {_spawned.Count} props");
        }
    }
}

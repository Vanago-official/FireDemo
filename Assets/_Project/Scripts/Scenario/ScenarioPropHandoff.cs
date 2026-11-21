using System;
using System.Collections.Generic;
using FireDemo.Core;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Scenario
{
    /// <summary>
    /// [Server] Коли вступ дійшов до повернення камери (огородження стоять), спавнить фізичні копії
    /// огороджень і конусів на місцях декорацій <see cref="ScenarioStage"/> (вона тоді ховає свої).
    /// Так «козли» й конуси можна тягати, а у вступі вони рухаються детерміновано без мережі.
    /// При скиданні раунду копії прибираються.
    /// </summary>
    public sealed class ScenarioPropHandoff : NetworkBehaviour
    {
        [Serializable]
        public struct Entry
        {
            public NetworkObject Prefab;
            [Tooltip("Декорація вступу: її поза (на місці) — точка спавну.")]
            public Transform Point;
        }

        [SerializeField] ScenarioDirector _director;
        [SerializeField] Entry[] _entries = new Entry[0];

        readonly List<NetworkObject> _spawned = new();
        Pose[] _poses;
        bool _handedOff;

        // Пози декорацій зі сцени (на місці). Під час вступу ScenarioStage опускає їх під землю,
        // тож у мить передачі живий transform ще може бути внизу.
        void Awake()
        {
            _poses = new Pose[_entries.Length];
            for (int i = 0; i < _entries.Length; i++)
            {
                var point = _entries[i].Point;
                if (point != null) _poses[i] = new Pose(point.position, point.rotation);
            }
        }

        /// <summary>Чи фізичні копії замінили декорації (рахується з кадру — однаково на сервері й клієнтах).</summary>
        public static bool IsHandoffPhase(ScenarioPhase phase) => phase is ScenarioPhase.Return or ScenarioPhase.Done;

        public override void OnNetworkSpawn()
        {
            if (!IsServer) return;
            GameEvents.RoundReset += Clear;
        }

        public override void OnNetworkDespawn()
        {
            if (!IsServer) return;
            GameEvents.RoundReset -= Clear;
            _spawned.Clear();
            _handedOff = false;
        }

        void Update()
        {
            if (!IsServer || !IsSpawned || _handedOff || _director == null) return;
            if (!IsHandoffPhase(_director.Frame.Phase)) return;
            _handedOff = true;
            for (int i = 0; i < _entries.Length; i++)
            {
                var e = _entries[i];
                if (e.Prefab == null || e.Point == null) continue;
                var pose = _poses[i];
                var obj = Instantiate(e.Prefab, pose.position, pose.rotation);
                // Physics.autoSyncTransforms вимкнено — тілу позу задаємо явно (як у PropSpawner).
                if (obj.TryGetComponent<Rigidbody>(out var body))
                {
                    body.position = pose.position;
                    body.rotation = pose.rotation;
                }
                obj.Spawn(destroyWithScene: true);
                _spawned.Add(obj);
            }
            Debug.Log($"[Scenario] Barriers handed off to {_spawned.Count} physical props");
        }

        void Clear()
        {
            foreach (var obj in _spawned)
            {
                if (obj != null && obj.IsSpawned) obj.Despawn(destroy: true);
            }
            _spawned.Clear();
            _handedOff = false;
        }
    }
}

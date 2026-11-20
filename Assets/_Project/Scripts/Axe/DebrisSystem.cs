using System.Collections.Generic;
using FireDemo.Core;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Axe
{
    /// <summary>
    /// [Server] Фізичні уламки: коли <see cref="Breakable"/> ламається, ріже його коробку на дошки
    /// (<see cref="FragmentSlicer"/>) і спавнить мережеві предмети — їх можна підняти, кинути, покласти в інвентар.
    /// Уламки не зникають протягом раунду; скидання раунду (двері відновлюються) прибирає всі.
    /// Лежить на <c>[Game]</c>.
    /// </summary>
    public sealed class DebrisSystem : NetworkBehaviour
    {
        const int MaxPiecesPerBreak = 16;

        [SerializeField] DebrisConfig _config;
        [Tooltip("Префаб уламка: куб 1×1×1 (розмір задає масштаб), NetworkTransform із синхронізацією масштабу.")]
        [SerializeField] NetworkObject _fragmentPrefab;

        readonly List<NetworkObject> _fragments = new();
        readonly Vector3[] _centers = new Vector3[MaxPiecesPerBreak];

        public override void OnNetworkSpawn()
        {
            if (!IsServer) return;
            Breakable.Broken += HandleBroken;
            GameEvents.RoundReset += Clear;
        }

        public override void OnNetworkDespawn()
        {
            if (!IsServer) return;
            Breakable.Broken -= HandleBroken;
            GameEvents.RoundReset -= Clear;
            _fragments.Clear();
        }

        void HandleBroken(Breakable breakable, Vector3 push)
        {
            var box = breakable.FragmentBox;
            if (box == null || _fragmentPrefab == null) return;

            var size = box.lossyScale;
            int count = Mathf.Min(breakable.FragmentCount, MaxPiecesPerBreak);
            var pieceSize = FragmentSlicer.Slice(size, count, _config.MaxThickness, _centers);
            float mass = FragmentSlicer.Mass(pieceSize, _config.Density, _config.MinMass, _config.MaxMass);

            for (int i = 0; i < count; i++)
            {
                var position = box.TransformPoint(_centers[i]);
                var velocity = push * _config.LaunchSpeed + Random.insideUnitSphere * _config.RandomSpeed;
                Spawn(position, box.rotation, pieceSize, mass, velocity);
            }
        }

        void Spawn(Vector3 position, Quaternion rotation, Vector3 scale, float mass, Vector3 velocity)
        {
            var obj = Instantiate(_fragmentPrefab, position, rotation);
            obj.transform.localScale = scale;
            if (obj.TryGetComponent<Rigidbody>(out var body))
            {
                // Physics.autoSyncTransforms вимкнено — ставимо позу тілу явно (як у PropSpawner).
                body.position = position;
                body.rotation = rotation;
                body.mass = mass;
            }
            obj.Spawn(destroyWithScene: true);
            if (body != null)
            {
                body.linearVelocity = velocity;
                body.angularVelocity = Random.insideUnitSphere * _config.RandomSpin;
            }
            _fragments.Add(obj);
        }

        void Clear()
        {
            foreach (var obj in _fragments)
            {
                if (obj != null && obj.IsSpawned) obj.Despawn(destroy: true);
            }
            _fragments.Clear();
        }
    }
}

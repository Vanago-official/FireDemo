using System.Collections.Generic;
using FireDemo.Core;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Axe
{
    /// <summary>
    /// [Server] Фізичні уламки: коли <see cref="Breakable"/> ламається, ріже його коробку на дошки
    /// (<see cref="FragmentSlicer"/>) і спавнить мережеві предмети — їх можна підняти, кинути, покласти в інвентар.
    /// Розбите скло лишає кілька великих мережевих шматків (<see cref="DebrisConfig.GlassShardCount"/>; не більше
    /// <see cref="DebrisConfig.MaxGlassShards"/> за раунд — старіші зникають).
    /// Уламки не зникають протягом раунду; скидання раунду (двері відновлюються) прибирає всі.
    /// Лежить на <c>[Game]</c>.
    /// </summary>
    public sealed class DebrisSystem : NetworkBehaviour
    {
        const int MaxPiecesPerBreak = 16;

        [SerializeField] DebrisConfig _config;
        [Tooltip("Префаб уламка: куб 1×1×1 (розмір задає масштаб), NetworkTransform із синхронізацією масштабу.")]
        [SerializeField] NetworkObject _fragmentPrefab;
        [Tooltip("Префаб шматка скла: куб 1×1×1 (розмір задає масштаб), NetworkTransform із синхронізацією масштабу.")]
        [SerializeField] NetworkObject _glassPrefab;

        readonly List<NetworkObject> _fragments = new();
        readonly Queue<NetworkObject> _glass = new();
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
            if (breakable.IsGlass)
            {
                SpawnGlass(breakable, push);
                return;
            }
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

        // Шибка (куб: масштаб = розмір, z — товщина) ріжеться на смуги вздовж довшого боку; кожна — трохи менша й повернута.
        void SpawnGlass(Breakable breakable, Vector3 push)
        {
            if (_glassPrefab == null || _config.GlassShardCount <= 0 || _config.MaxGlassShards <= 0) return;
            foreach (var r in breakable.Renderers)
            {
                if (r == null) continue;
                var pane = r.transform;
                var size = pane.lossyScale;
                bool alongX = size.x >= size.y;
                int count = _config.GlassShardCount;
                float strip = (alongX ? size.x : size.y) / count;
                float across = alongX ? size.y : size.x;
                for (int i = 0; i < count; i++)
                {
                    float offset = (i + 0.5f) / count - 0.5f;
                    var local = alongX ? new Vector3(offset, Random.Range(-0.1f, 0.1f), 0f) : new Vector3(Random.Range(-0.1f, 0.1f), offset, 0f);
                    float fill = _config.GlassShardFill * Random.Range(0.8f, 1.05f);
                    var scale = alongX
                        ? new Vector3(strip * fill, across * fill * Random.Range(0.45f, 0.7f), _config.GlassThickness)
                        : new Vector3(across * fill * Random.Range(0.45f, 0.7f), strip * fill, _config.GlassThickness);
                    var rotation = pane.rotation * Quaternion.Euler(0f, 0f, Random.Range(-25f, 25f));
                    var velocity = push * _config.LaunchSpeed + Random.insideUnitSphere * _config.RandomSpeed;
                    var obj = Spawn(_glassPrefab, pane.TransformPoint(local), rotation, scale, _config.GlassShardMass, velocity, track: false);
                    _glass.Enqueue(obj);
                    while (_glass.Count > _config.MaxGlassShards)
                    {
                        var old = _glass.Dequeue();
                        if (old != null && old.IsSpawned) old.Despawn(destroy: true);
                    }
                }
                break;
            }
        }

        void Spawn(Vector3 position, Quaternion rotation, Vector3 scale, float mass, Vector3 velocity) =>
            Spawn(_fragmentPrefab, position, rotation, scale, mass, velocity, track: true);

        NetworkObject Spawn(NetworkObject prefab, Vector3 position, Quaternion rotation, Vector3 scale, float mass, Vector3 velocity, bool track)
        {
            var obj = Instantiate(prefab, position, rotation);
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
            if (track) _fragments.Add(obj);
            return obj;
        }

        void Clear()
        {
            foreach (var obj in _fragments)
            {
                if (obj != null && obj.IsSpawned) obj.Despawn(destroy: true);
            }
            _fragments.Clear();
            foreach (var obj in _glass)
            {
                if (obj != null && obj.IsSpawned) obj.Despawn(destroy: true);
            }
            _glass.Clear();
        }
    }
}

using System;
using System.Collections.Generic;
using FireDemo.Core;
using FireDemo.Fire;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace FireDemo.Checkpoint
{
    /// <summary>
    /// [Server] Знімок світу для чекпойнта: стан усіх <see cref="ICheckpointState"/>, пози фізичних предметів і самі
    /// предмети, створені під час гри (зниклі спавняться знову, зайві прибираються). Живе лише в пам'яті сервера:
    /// клієнти бачать відкат через звичайні NetworkVariable.
    /// </summary>
    public sealed class WorldCheckpoint
    {
        sealed class Entry
        {
            public NetworkObject Object;
            public ulong Id;
            public uint Prefab;
            public bool Dynamic, Player, HasPose;
            public Vector3 Position, Scale, Velocity, AngularVelocity;
            public Quaternion Rotation;
            public float Mass;
            public object[] States;
        }

        readonly List<Entry> _entries = new();
        // Предмети, створені відкатом: їхній PropSpawner про них не знає — на новий раунд прибираємо самі.
        readonly List<NetworkObject> _respawned = new();
        readonly List<NetworkObject> _objects = new();
        readonly List<ICheckpointState> _states = new();
        readonly List<ICheckpointRelease> _releases = new();
        double _capturedAt;

        public bool HasSnapshot => _entries.Count > 0;

        /// <summary>Новий раунд: знімок більше не дійсний, створені відкатом предмети зникають.</summary>
        public void Reset()
        {
            _entries.Clear();
            foreach (var obj in _respawned)
            {
                if (obj != null && obj.IsSpawned) obj.Despawn(destroy: true);
            }
            _respawned.Clear();
        }

        public void Capture(NetworkManager network)
        {
            _entries.Clear();
            _capturedAt = network.ServerTime.Time;
            _objects.Clear();
            _objects.AddRange(network.SpawnManager.SpawnedObjectsList);
            foreach (var obj in _objects)
            {
                if (obj == null || !obj.IsSpawned) continue;
                bool hasBody = obj.TryGetComponent<Rigidbody>(out var body);
                var entry = new Entry
                {
                    Object = obj,
                    Id = obj.NetworkObjectId,
                    Prefab = obj.PrefabIdHash,
                    Player = obj.IsPlayerObject,
                    Dynamic = !obj.InScenePlaced && !obj.IsPlayerObject,
                };
                if (hasBody && !entry.Player && (entry.Dynamic || !body.isKinematic))
                {
                    entry.HasPose = true;
                    entry.Mass = obj.TryGetComponent<FlammableBody>(out var flammable) ? flammable.BaseMass : body.mass;
                    if (!body.isKinematic)
                    {
                        entry.Velocity = body.linearVelocity;
                        entry.AngularVelocity = body.angularVelocity;
                    }
                }
                entry.Position = obj.transform.position;
                entry.Rotation = obj.transform.rotation;
                entry.Scale = obj.transform.localScale;

                CollectStates(obj);
                entry.States = new object[_states.Count];
                for (int i = 0; i < _states.Count; i++) entry.States[i] = _states[i].CaptureCheckpoint();
                if (entry.Dynamic || entry.Player || entry.HasPose || entry.States.Length > 0) _entries.Add(entry);
            }
            Debug.Log($"[Checkpoint] Captured {_entries.Count} objects");
        }

        public void Restore(NetworkManager network)
        {
            if (!HasSnapshot) return;
            var context = new CheckpointContext(_capturedAt, network.ServerTime.Time);

            _objects.Clear();
            _objects.AddRange(network.SpawnManager.SpawnedObjectsList);
            foreach (var obj in _objects)
            {
                if (obj == null || !obj.IsSpawned) continue;
                _releases.Clear();
                foreach (var release in obj.GetComponentsInChildren<ICheckpointRelease>(true))
                {
                    if (OwnerOf((Component)release) == obj) _releases.Add(release);
                }
                foreach (var release in _releases) Guard(release.ReleaseForCheckpoint);
            }

            // Створене після знімка — прибрати.
            var kept = new HashSet<NetworkObject>();
            foreach (var entry in _entries)
            {
                if (entry.Object != null && entry.Object.IsSpawned) kept.Add(entry.Object);
            }
            int removed = 0;
            foreach (var obj in _objects)
            {
                if (obj == null || !obj.IsSpawned || obj.InScenePlaced || obj.IsPlayerObject || kept.Contains(obj)) continue;
                obj.Despawn(destroy: true);
                removed++;
            }

            // Зникле після знімка — створити знову.
            int respawned = 0;
            foreach (var entry in _entries)
            {
                if (entry.Object == null || !entry.Object.IsSpawned)
                {
                    entry.Object = entry.Dynamic ? Respawn(network, entry) : null;
                    if (entry.Object == null) continue;
                    respawned++;
                }
                context.Map(entry.Id, entry.Object);
            }

            foreach (var entry in _entries)
            {
                if (entry.HasPose && entry.Object != null) ApplyPose(entry);
            }
            Physics.SyncTransforms();

            // Гравці — останніми: беруть у руки вже відновлені предмети.
            RestoreStates(context, players: false);
            RestoreStates(context, players: true);
            Debug.Log($"[Checkpoint] Restored {_entries.Count} objects ({respawned} respawned, {removed} removed)");
        }

        void RestoreStates(CheckpointContext context, bool players)
        {
            foreach (var entry in _entries)
            {
                if (entry.Player != players || entry.Object == null || entry.States.Length == 0) continue;
                CollectStates(entry.Object);
                if (_states.Count != entry.States.Length)
                {
                    Debug.LogWarning($"[Checkpoint] {entry.Object.name}: state count changed, skipped");
                    continue;
                }
                for (int i = 0; i < _states.Count; i++)
                {
                    var target = _states[i];
                    var state = entry.States[i];
                    Guard(() => target.RestoreCheckpoint(state, context));
                }
            }
        }

        NetworkObject Respawn(NetworkManager network, Entry entry)
        {
            foreach (var prefab in network.NetworkConfig.Prefabs.Prefabs)
            {
                if (prefab?.Prefab == null || !prefab.Prefab.TryGetComponent<NetworkObject>(out var source) ||
                    source.PrefabIdHash != entry.Prefab) continue;
                var obj = UnityEngine.Object.Instantiate(source, entry.Position, entry.Rotation);
                obj.transform.localScale = entry.Scale;
                if (obj.TryGetComponent<Rigidbody>(out var body))
                {
                    // Physics.autoSyncTransforms вимкнено — тілу позу задаємо явно (як у PropSpawner).
                    body.position = entry.Position;
                    body.rotation = entry.Rotation;
                    if (entry.Mass > 0f) body.mass = entry.Mass;
                }
                obj.Spawn(destroyWithScene: true);
                _respawned.Add(obj);
                return obj;
            }
            Debug.LogWarning($"[Checkpoint] No prefab {entry.Prefab} to respawn");
            return null;
        }

        static void ApplyPose(Entry entry)
        {
            var obj = entry.Object;
            obj.transform.SetPositionAndRotation(entry.Position, entry.Rotation);
            if (obj.TryGetComponent<NetworkTransform>(out var transform) && transform.CanCommitToTransform)
                transform.Teleport(entry.Position, entry.Rotation, entry.Scale);
            if (!obj.TryGetComponent<Rigidbody>(out var body)) return;
            body.position = entry.Position;
            body.rotation = entry.Rotation;
            if (body.isKinematic) return;
            body.linearVelocity = entry.Velocity;
            body.angularVelocity = entry.AngularVelocity;
        }

        // Компоненти самого об'єкта — без предметів, почеплених на гравця (вони мають власний NetworkObject).
        void CollectStates(NetworkObject obj)
        {
            _states.Clear();
            foreach (var state in obj.GetComponentsInChildren<ICheckpointState>(true))
            {
                if (OwnerOf((Component)state) == obj) _states.Add(state);
            }
        }

        static NetworkObject OwnerOf(Component component) => component.GetComponentInParent<NetworkObject>(true);

        // Помилка однієї системи не має лишити гравців на екрані GAME OVER.
        static void Guard(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }
    }
}

using System.Collections.Generic;
using FireDemo.Core;
using FireDemo.Health;
using FireDemo.Interaction;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Building
{
    /// <summary>
    /// Дірка в підлозі, яку закладають дошками: край дірки — <see cref="IInteractable"/> («Покласти дошку»),
    /// над діркою — напівпрозорі «примари» слотів. Гравець з дошкою (<see cref="Plank"/>) у руках тисне E —
    /// дошка зникає з рук і лягає в наступний слот (сервер), по ній можна ходити. Скидання раунду прибирає дошки.
    /// Стан — кількість покладених дошок (NetworkVariable); вигляд кожна машина ставить сама.
    /// Порожній слот — не підлога: хто «стоїть» у ямі нижче рівня підлоги (на балці під нею, на уламках) довше
    /// за <see cref="BuildingConfig.HoleLingerSeconds"/>, зривається вниз (сервер).
    /// </summary>
    public sealed class PlankBridge : NetworkBehaviour, IInteractable, ICheckpointState
    {
        [Tooltip("Покладені дошки слотів (вмикаються по черзі).")]
        [SerializeField] Renderer[] _placed = new Renderer[0];
        [Tooltip("Колайдери покладених дошок (по них ходять).")]
        [SerializeField] Collider[] _placedColliders = new Collider[0];
        [Tooltip("«Примари» слотів (напівпрозорі контури).")]
        [SerializeField] Renderer[] _ghosts = new Renderer[0];
        [Tooltip("Налаштування будинку (яма). Порожньо — значення за замовчуванням.")]
        [SerializeField] BuildingConfig _config;

        readonly NetworkVariable<byte> _count = new();
        readonly List<PlayerHealth> _players = new();
        // [Server] Відколи гравець «стоїть у ямі».
        readonly Dictionary<ulong, float> _inHoleSince = new();
        BuildingConfig _defaultConfig;

        BuildingConfig Config => _config != null ? _config : _defaultConfig ??= ScriptableObject.CreateInstance<BuildingConfig>();

        int SlotCount => _placed.Length;

        public string Prompt => BuildingRules.PlankPrompt(_count.Value, SlotCount, LocalHoldsPlank());
        public bool CanInteract => IsSpawned && _count.Value < SlotCount;

        public override void OnNetworkSpawn()
        {
            _count.OnValueChanged += HandleCountChanged;
            if (IsServer)
            {
                _count.Value = 0;
                GameEvents.RoundReset += HandleRoundReset;
            }
            Apply();
        }

        public override void OnNetworkDespawn()
        {
            _count.OnValueChanged -= HandleCountChanged;
            if (IsServer) GameEvents.RoundReset -= HandleRoundReset;
        }

        void HandleRoundReset()
        {
            _count.Value = 0;
            _inHoleSince.Clear();
        }

        // ---------- Чекпойнт (сервер) ----------

        public object CaptureCheckpoint() => _count.Value;

        public void RestoreCheckpoint(object state, CheckpointContext context)
        {
            _count.Value = (byte)state;
            _inHoleSince.Clear();
        }

        void Update()
        {
            if (IsSpawned && IsServer) GuardHole();
        }

        // [Server] Хто затримався в ямі нижче підлоги — зривається вниз, трохи вбік (щоб не лишитись на вузькій балці).
        void GuardHole()
        {
            var config = Config;
            float now = Time.time;
            BuildingNet.Players(NetworkManager, _players);
            foreach (var p in _players)
            {
                ulong id = p.OwnerClientId;
                if (p.IsDown || !InOpenSlot(p.transform.position, config, out var slot))
                {
                    _inHoleSince.Remove(id);
                    continue;
                }
                if (!_inHoleSince.TryGetValue(id, out float since))
                {
                    _inHoleSince[id] = now;
                    continue;
                }
                if (now - since < config.HoleLingerSeconds) continue;
                _inHoleSince.Remove(id);
                var side = slot.right * (Random.value < 0.5f ? -0.6f : 0.6f);
                p.Knock((Vector3.down + side).normalized * config.HoleFallImpulse, config.HoleFallSeconds);
                Debug.Log($"[Building] Player {id} stood in the plank hole — falls through");
            }
        }

        bool InOpenSlot(Vector3 feet, BuildingConfig config, out Transform slot)
        {
            for (int i = _count.Value; i < _placed.Length; i++)
            {
                slot = _placed[i] != null ? _placed[i].transform : null;
                if (slot == null) continue;
                float top = slot.TransformPoint(new Vector3(0f, 0.5f, 0f)).y;
                if (BuildingRules.InOpenHole(slot.InverseTransformPoint(feet), feet.y, top, config.HoleFloorTolerance, config.HoleDepth))
                    return true;
            }
            slot = null;
            return false;
        }

        bool LocalHoldsPlank()
        {
            var local = NetworkManager != null ? NetworkManager.LocalClient : null;
            if (local == null || local.PlayerObject == null) return false;
            var interactor = local.PlayerObject.GetComponent<PlayerInteractor>();
            var held = interactor != null ? interactor.HeldItem : null;
            return held != null && held.GetComponent<Plank>() != null;
        }

        public void Interact(InteractionContext context)
        {
            if (!IsServer) return;
            int slot = BuildingRules.NextPlankSlot(_count.Value, SlotCount);
            if (slot < 0) return;
            if (!NetworkManager.ConnectedClients.TryGetValue(context.ClientId, out var client) || client.PlayerObject == null) return;
            var interactor = client.PlayerObject.GetComponent<PlayerInteractor>();
            var held = interactor != null ? interactor.HeldItem : null;
            if (held == null || held.GetComponent<Plank>() == null)
            {
                NoPlankRpc(RpcTarget.Single(context.ClientId, RpcTargetUse.Temp));
                return;
            }
            interactor.ForceDropAll();
            if (held.IsSpawned) held.NetworkObject.Despawn(destroy: true);
            _count.Value = (byte)(slot + 1);
            Debug.Log($"[Building] Plank placed {slot + 1}/{SlotCount} by player {context.ClientId}");
        }

        [Rpc(SendTo.SpecifiedInParams)]
        void NoPlankRpc(RpcParams rpcParams) => BuildingNet.Hint(this, "Візьми дошку в руки — вони лежать у кімнаті поруч.");

        void HandleCountChanged(byte previous, byte current)
        {
            Apply();
            if (current > previous && current > 0 && current - 1 < _placed.Length && _placed[current - 1] != null)
                this.PlaySound(SoundId.PlankPlace, _placed[current - 1].bounds.center);
        }

        void Apply()
        {
            int count = _count.Value;
            for (int i = 0; i < _placed.Length; i++)
            {
                bool on = i < count;
                if (_placed[i] != null) _placed[i].enabled = on;
                if (i < _placedColliders.Length && _placedColliders[i] != null) _placedColliders[i].enabled = on;
                if (i < _ghosts.Length && _ghosts[i] != null) _ghosts[i].enabled = !on;
            }
        }
    }
}

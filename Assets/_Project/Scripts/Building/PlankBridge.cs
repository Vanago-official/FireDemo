using FireDemo.Core;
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
    /// </summary>
    public sealed class PlankBridge : NetworkBehaviour, IInteractable
    {
        [Tooltip("Покладені дошки слотів (вмикаються по черзі).")]
        [SerializeField] Renderer[] _placed = new Renderer[0];
        [Tooltip("Колайдери покладених дошок (по них ходять).")]
        [SerializeField] Collider[] _placedColliders = new Collider[0];
        [Tooltip("«Примари» слотів (напівпрозорі контури).")]
        [SerializeField] Renderer[] _ghosts = new Renderer[0];

        readonly NetworkVariable<byte> _count = new();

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

        void HandleRoundReset() => _count.Value = 0;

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

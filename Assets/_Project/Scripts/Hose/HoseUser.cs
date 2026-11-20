using FireDemo.Core;
using FireDemo.Health;
using FireDemo.Interaction;
using FireDemo.Player;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Hose
{
    /// <summary>
    /// Шланг з боку гравця (компонент префаба гравця):
    /// <list type="bullet">
    /// <item>рукав не пускає власника далі за довжину від гідранта / машини, а зачеплений за кут — від зачепу
    /// на решту довжини (<see cref="IMovementConstraint"/>);</item>
    /// <item>E на гравці зі шлангом — допомогти тримати: руки помічника зайняті, напір не росте,
    /// поки помічник поруч; Q — відпустити.</item>
    /// </list>
    /// Хто кому допомагає — вирішує сервер.
    /// </summary>
    public sealed class HoseUser : NetworkBehaviour, IInteractable, IHandsBlocker, IMovementConstraint
    {
        [SerializeField] HoseConfig _config;
        [SerializeField] PlayerInputReader _input;
        [SerializeField] PlayerInteractor _interactor;
        [SerializeField] PlayerHealth _health;

        // Кому допомагаю тримати шланг.
        readonly NetworkVariable<NetworkObjectReference> _helping = new();

        /// <summary>Кому цей гравець допомагає (на будь-якій машині), або null.</summary>
        public HoseUser HelpTarget =>
            _helping.Value.TryGet(out NetworkObject obj, NetworkManager) ? obj.GetComponent<HoseUser>() : null;

        public bool IsHelping => HelpTarget != null;

        /// <summary>Шланг у руках цього гравця (на будь-якій машині), або null.</summary>
        public HoseTool HeldHose
        {
            get
            {
                var held = _interactor != null ? _interactor.HeldItem : null;
                return held != null ? held.GetComponent<HoseTool>() : null;
            }
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) GameEvents.RoundReset += StopHelping;
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer) GameEvents.RoundReset -= StopHelping;
        }

        void Update()
        {
            if (!IsSpawned) return;

            // Власник: Q — відпустити шланг товариша.
            if (IsOwner && _input.IsEnabled && CursorLock.IsLocked && _input.DropPressed && IsHelping)
                StopHelpingRpc();

            if (IsServer && !_helping.Value.Equals(default(NetworkObjectReference)) && !CanKeepHelping())
                StopHelping();
        }

        // ---------- IInteractable (на гравці зі шлангом) ----------

        public string Prompt => "Help hold the hose";

        // Лише коли гравець тримає підключений шланг.
        public bool CanInteract
        {
            get
            {
                var hose = HeldHose;
                return IsSpawned && hose != null && hose.IsConnected;
            }
        }

        public void Interact(InteractionContext context)
        {
            if (!IsServer || context.ClientId == OwnerClientId) return;
            if (!NetworkManager.ConnectedClients.TryGetValue(context.ClientId, out var client) || client.PlayerObject == null) return;
            var helper = client.PlayerObject.GetComponent<HoseUser>();
            if (helper != null) helper.TryHelp(this);
        }

        // ================= Сервер =================

        /// <summary>[Server] Почати допомагати <paramref name="target"/>. Лише з порожніми руками.</summary>
        public bool TryHelp(HoseUser target)
        {
            if (!IsServer || target == null || target == this || IsHelping) return false;
            if (_interactor.HeldItem != null || _interactor.HandsBlocked || !_health.CanAct) return false;
            var hose = target.HeldHose;
            if (hose == null || !hose.IsConnected) return false;
            _helping.Value = new NetworkObjectReference(target.NetworkObject);
            Debug.Log($"[Hose] Player {OwnerClientId} helps player {target.OwnerClientId} hold the hose");
            return true;
        }

        /// <summary>[Server] Відпустити шланг товариша.</summary>
        public void StopHelping()
        {
            if (!IsServer || _helping.Value.Equals(default(NetworkObjectReference))) return;
            _helping.Value = default;
            Debug.Log($"[Hose] Player {OwnerClientId} stopped helping");
        }

        // Товариш досі тримає підключений шланг, поруч, а помічник на ногах і з порожніми руками.
        bool CanKeepHelping()
        {
            var target = HelpTarget;
            if (target == null || !_health.CanAct || _interactor.HeldItem != null) return false;
            var hose = target.HeldHose;
            if (hose == null || !hose.IsConnected) return false;
            float range = _config.HelpRange;
            return (target.transform.position - transform.position).sqrMagnitude <= range * range;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void StopHelpingRpc() => StopHelping();

        // ---------- IHandsBlocker / IMovementConstraint ----------

        public bool HandsBlocked => IsHelping;

        public Vector3 Constrain(Vector3 position, Vector3 delta)
        {
            var hose = HeldHose;
            if (hose == null || !hose.TryGetLeash(out var pivot, out float remaining)) return delta;
            return HoseLeash.ConstrainDelta(pivot, remaining, position, delta);
        }
    }
}

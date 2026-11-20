using FireDemo.Core;
using FireDemo.Interaction;
using FireDemo.Player;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Health
{
    /// <summary>
    /// Гравець несе збитого товариша на плечі: руки зайняті, рух повільніший, бігти не можна.
    /// Q — покласти. До швидкої — див. <see cref="HealthSystem"/>. Стан змінює лише сервер.
    /// </summary>
    public sealed class PlayerCarrier : NetworkBehaviour, IHandsBlocker, IMovementModifier
    {
        [SerializeField] HealthConfig _config;
        [SerializeField] PlayerInputReader _input;
        [SerializeField] PlayerInteractor _interactor;
        [SerializeField] PlayerHealth _health;

        readonly NetworkVariable<NetworkObjectReference> _carried = new();

        /// <summary>Кого несе (на будь-якій машині), або null.</summary>
        public PlayerHealth Carried =>
            _carried.Value.TryGet(out NetworkObject obj, NetworkManager) ? obj.GetComponent<PlayerHealth>() : null;

        public bool IsCarrying => Carried != null;

        public override void OnNetworkSpawn()
        {
            if (IsServer) GameEvents.RoundReset += HandleRoundReset;
        }

        public override void OnNetworkDespawn()
        {
            if (!IsServer) return;
            GameEvents.RoundReset -= HandleRoundReset;
            DropCarried();
        }

        void Update()
        {
            if (!IsSpawned) return;

            // Власник: Q — покласти товариша.
            if (IsOwner && _input.IsEnabled && CursorLock.IsLocked && _input.DropPressed && IsCarrying)
                PutDownRpc();

            // Сервер: товариш зник (вийшов) або вже не «на плечі» — руки вільні.
            if (IsServer && !_carried.Value.Equals(default(NetworkObjectReference)))
            {
                var carried = Carried;
                if (carried == null || carried.Condition != PlayerCondition.Carried) _carried.Value = default;
            }
        }

        // ================= Сервер =================

        /// <summary>[Server] Підняти збитого товариша. Лише з порожніми руками.</summary>
        public bool TryCarry(PlayerHealth target)
        {
            if (!IsServer || IsCarrying || target == null) return false;
            if (_interactor.HeldItem != null || !_health.CanAct) return false;
            if (!target.PickUpBy(NetworkObject)) return false;
            _carried.Value = new NetworkObjectReference(target.NetworkObject);
            Debug.Log($"[Health] Player {OwnerClientId} picked up player {target.OwnerClientId}");
            return true;
        }

        /// <summary>[Server] Покласти (впустити) товариша, якщо несе.</summary>
        public void DropCarried()
        {
            if (!IsServer) return;
            var carried = Carried;
            _carried.Value = default;
            if (carried != null) carried.PutDown();
        }

        /// <summary>[Server] Товариша відновила швидка — руки вільні.</summary>
        public void ReleaseRevived() => _carried.Value = default;

        void HandleRoundReset() => _carried.Value = default;

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void PutDownRpc() => DropCarried();

        // ---------- IHandsBlocker / IMovementModifier ----------

        public bool HandsBlocked => IsCarrying;
        public float SpeedMultiplier => IsCarrying ? _config.CarrySpeedMultiplier : 1f;
        public bool CanSprint => !IsCarrying;
    }
}

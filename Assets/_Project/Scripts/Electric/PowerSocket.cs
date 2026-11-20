using FireDemo.Core;
using FireDemo.Interaction;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Electric
{
    /// <summary>
    /// Розетка. E з феном у руках — вставити вилку (фен лишається в руках, на шнурі);
    /// E на розетці з феном — вилка вискакує. Відійти далі за шнур або сховати фен в інвентар — вилка виймається.
    /// Шнур від розетки до фена кожна машина малює сама.
    /// </summary>
    public sealed class PowerSocket : NetworkBehaviour, IInteractable
    {
        const int CordPoints = 10;

        [SerializeField] ElectricConfig _config;
        [SerializeField] ElectricPanel _panel;
        [Tooltip("Точка, де вилка входить у розетку.")]
        [SerializeField] Transform _plugPoint;
        [SerializeField] LineRenderer _cord;

        readonly NetworkVariable<NetworkObjectReference> _plugged = new();
        readonly Vector3[] _points = new Vector3[CordPoints];

        /// <summary>Фен у розетці (на будь-якій машині), або null.</summary>
        public HairDryer Plugged =>
            _plugged.Value.TryGet(out NetworkObject obj, NetworkManager) ? obj.GetComponent<HairDryer>() : null;

        public bool IsPowered => _panel != null && _panel.IsOn;

        public override void OnNetworkSpawn()
        {
            if (IsServer) GameEvents.RoundReset += Unplug;
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer) GameEvents.RoundReset -= Unplug;
        }

        // ---------- IInteractable ----------

        public string Prompt
        {
            get
            {
                if (Plugged != null) return "Unplug hair dryer";
                return LocalHeldDryer() != null ? "Plug in hair dryer" : "Power socket — bring a hair dryer";
            }
        }

        public bool CanInteract => IsSpawned;

        public void Interact(InteractionContext context)
        {
            if (!IsServer) return;
            if (Plugged != null)
            {
                Unplug();
                return;
            }
            if (!NetworkManager.ConnectedClients.TryGetValue(context.ClientId, out var client) || client.PlayerObject == null) return;
            var dryer = HeldDryer(client.PlayerObject);
            if (dryer == null || dryer.IsPlugged) return;
            _plugged.Value = new NetworkObjectReference(dryer.NetworkObject);
            dryer.SetPlugged(true);
            Debug.Log("[Electric] Hair dryer plugged in");
        }

        // ================= Сервер =================

        void Update()
        {
            if (!IsSpawned || !IsServer || _plugged.Value.Equals(default(NetworkObjectReference))) return;
            var dryer = Plugged;
            if (dryer == null)
            {
                _plugged.Value = default;
                return;
            }
            // Сховали фен в інвентар — вилка одразу виймається.
            var pickup = dryer.GetComponent<PickupItem>();
            if (pickup != null && pickup.IsStowed)
            {
                Unplug();
                return;
            }
            // Відійшли далі за шнур — вилка висмикується.
            if (Vector3.Distance(_plugPoint.position, dryer.CordAnchor) > _config.DryerCordLength) Unplug();
        }

        /// <summary>[Server] Вилка вискакує з розетки.</summary>
        public void Unplug()
        {
            if (!IsServer) return;
            var dryer = Plugged;
            _plugged.Value = default;
            if (dryer != null)
            {
                dryer.SetPlugged(false);
                Debug.Log("[Electric] Hair dryer unplugged");
            }
        }

        // ================= Усі машини =================

        void LateUpdate()
        {
            if (_cord == null) return;
            var dryer = IsSpawned ? Plugged : null;
            if (_cord.enabled != (dryer != null)) _cord.enabled = dryer != null;
            if (dryer == null) return;
            CableMath.Fill(_plugPoint.position, dryer.CordAnchor, _config.DryerCordLength, _points);
            _cord.positionCount = CordPoints;
            _cord.SetPositions(_points);
        }

        HairDryer LocalHeldDryer()
        {
            var local = NetworkManager != null ? NetworkManager.LocalClient : null;
            return local != null && local.PlayerObject != null ? HeldDryer(local.PlayerObject) : null;
        }

        static HairDryer HeldDryer(NetworkObject player)
        {
            var interactor = player.GetComponent<PlayerInteractor>();
            var held = interactor != null ? interactor.HeldItem : null;
            return held != null ? held.GetComponent<HairDryer>() : null;
        }
    }
}

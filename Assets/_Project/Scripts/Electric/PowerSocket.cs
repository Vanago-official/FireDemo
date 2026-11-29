using FireDemo.Core;
using FireDemo.Interaction;
using FireDemo.Rope;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Electric
{
    /// <summary>
    /// Розетка. E з феном у руках — вставити вилку (фен лишається в руках, на шнурі);
    /// E на розетці з феном — вилка вискакує. Відійти далі за шнур або сховати фен в інвентар — вилка виймається.
    /// Шнур від розетки до фена — фізична мотузка (<see cref="RopeRunner"/>), кожна машина симулює сама:
    /// чіпляється за кути й меблі, зачеплений «коротшає».
    /// Тікає (<see cref="GameTicker"/>) лише поки фен у розетці (будить зміна вилки).
    /// </summary>
    public sealed class PowerSocket : NetworkBehaviour, IInteractable, ITickable, ILateTickable, IFixedTickable, ICheckpointState, ICheckpointRelease
    {
        const int CordPoints = 10;

        [SerializeField] ElectricConfig _config;
        [SerializeField] ElectricPanel _panel;
        [Tooltip("Точка, де вилка входить у розетку.")]
        [SerializeField] Transform _plugPoint;
        [SerializeField] LineRenderer _cord;
        [SerializeField] RopeConfig _rope;
        [Tooltip("Шнур можна схопити в будь-якій точці.")]
        [SerializeField] RopeHandle _handle;

        readonly NetworkVariable<NetworkObjectReference> _plugged = new();
        readonly Vector3[] _points = new Vector3[CordPoints];
        RopeRunner _cordRope;
        HairDryer _ropeDryer;
        GameTicker _ticker;

        /// <summary>Фен у розетці (на будь-якій машині), або null.</summary>
        public HairDryer Plugged =>
            _plugged.Value.TryGet(out NetworkObject obj, NetworkManager) ? obj.GetComponent<HairDryer>() : null;

        public bool IsPowered => _panel != null && _panel.IsPowered;

        public override void OnNetworkSpawn()
        {
            if (IsServer) GameEvents.RoundReset += Unplug;
            _cordRope = new RopeRunner(_rope, _cord != null ? _cord.widthMultiplier * 0.5f : 0.015f, _config.DryerCordStiffness);
            if (_handle != null) _handle.Bind(_cordRope);
            _ticker = this.Ticker();
            _plugged.OnValueChanged += OnPluggedChanged;
            Wake();
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer) GameEvents.RoundReset -= Unplug;
            _plugged.OnValueChanged -= OnPluggedChanged;
            if (_ticker != null)
            {
                _ticker.Remove((ITickable)this);
                _ticker.Remove((ILateTickable)this);
                _ticker.Remove((IFixedTickable)this);
            }
            _cordRope?.Dispose();
            _cordRope = null;
        }

        void OnPluggedChanged(NetworkObjectReference previous, NetworkObjectReference current) => Wake();

        /// <summary>Тікати, поки фен у розетці; після виймання — ще один тік, щоб сховати шнур.</summary>
        void Wake()
        {
            if (_ticker == null) return;
            _ticker.Add((IFixedTickable)this);
            _ticker.Add((ILateTickable)this);
            if (IsServer) _ticker.Add((ITickable)this);
        }

        // Шнур симулює кожна машина.
        public void FixedTick(float dt)
        {
            if (!IsSpawned || _cordRope == null)
            {
                _ticker.Remove((IFixedTickable)this);
                return;
            }
            var dryer = Plugged;
            if (dryer == null)
            {
                _ropeDryer = null;
                _cordRope.Clear();
                _ticker.Remove((IFixedTickable)this);
                return;
            }
            if (_ropeDryer != dryer)
            {
                _ropeDryer = dryer;
                _cordRope.SetIgnore(transform, dryer.transform);
            }
            _cordRope.Step(_plugPoint.position, dryer.CordAnchor, _config.DryerCordLength, dt);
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

        public void Tick(float dt)
        {
            if (!IsSpawned || !IsServer || _plugged.Value.Equals(default(NetworkObjectReference)))
            {
                _ticker.Remove((ITickable)this);
                return;
            }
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
            // Відійшли далі за шнур (від останнього зачепу — на решту довжини) — вилка висмикується.
            var pivot = _plugPoint.position;
            float remaining = _config.DryerCordLength;
            if (_cordRope != null) _cordRope.GetLeash(_plugPoint.position, _config.DryerCordLength, out pivot, out remaining);
            if (Vector3.Distance(pivot, dryer.CordAnchor) > remaining) Unplug();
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

        // ---------- Чекпойнт (сервер) ----------

        public void ReleaseForCheckpoint() => Unplug();

        public object CaptureCheckpoint() => Plugged != null ? Plugged.NetworkObjectId : ulong.MaxValue;

        public void RestoreCheckpoint(object state, CheckpointContext context)
        {
            var dryer = context.Find<HairDryer>((ulong)state);
            if (dryer == null) return;
            _plugged.Value = new NetworkObjectReference(dryer.NetworkObject);
            dryer.SetPlugged(true);
        }

        // ================= Усі машини =================

        public void LateTick(float dt)
        {
            var dryer = IsSpawned ? Plugged : null;
            if (_cord != null && _cord.enabled != (dryer != null)) _cord.enabled = dryer != null;
            if (_cord == null || dryer == null)
            {
                _ticker.Remove((ILateTickable)this);
                return;
            }
            if (_cordRope != null && _cordRope.Draw(_cord, _plugPoint.position, dryer.CordAnchor)) return;
            CableMath.Fill(_plugPoint.position, dryer.CordAnchor, _config.DryerCordLength, _points);
            _cordRope?.DrawPoints(_cord, _points, CordPoints);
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

using System.Collections.Generic;
using FireDemo.Core;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Rope
{
    /// <summary>
    /// За мотузку (рукав, дріт, шнур) можна схопитися в будь-якій точці. Лежить поруч із власником мотузки
    /// (<c>HoseTool</c>, <c>LiveWire</c>, <c>PowerSocket</c>), який прив'язує свій <see cref="RopeRunner"/> через <see cref="Bind"/>.
    /// Хто тримає і за яку точку — вирішує сервер (NetworkVariable). Позицію руки кожна машина бере
    /// з <see cref="RopeGrabber"/> гравця, тож симуляція мотузки, як і раніше, локальна.
    /// Усі мотузки сцени — у <see cref="All"/> (щоб <see cref="RopeGrabber"/> знайшов їх без пошуку по сцені).
    /// Сервер тікає (<see cref="GameTicker"/>) лише поки мотузку тримають.
    /// </summary>
    public sealed class RopeHandle : NetworkBehaviour, IFixedTickable, ICheckpointRelease
    {
        static readonly List<RopeHandle> s_all = new();

        [Tooltip("Назва для підказки: hose, wire, cord.")]
        [SerializeField] string _displayName = "hose";
        [SerializeField] RopeConfig _config;

        readonly NetworkVariable<NetworkObjectReference> _grabber = new();
        readonly NetworkVariable<short> _point = new(-1);

        RopeRunner _runner;

        /// <summary>Усі заспавнені мотузки.</summary>
        public static IReadOnlyList<RopeHandle> All => s_all;

        public string DisplayName => _displayName;
        public RopeRunner Runner => _runner;
        public bool IsGrabbed => _point.Value >= 0 && Grabber != null;
        public int GrabbedPoint => _point.Value;

        /// <summary>Хто тримає (на будь-якій машині), або null.</summary>
        public RopeGrabber Grabber =>
            NetworkManager != null && _grabber.Value.TryGet(out NetworkObject obj, NetworkManager)
                ? obj.GetComponent<RopeGrabber>()
                : null;

        public bool IsGrabbedBy(RopeGrabber grabber) => grabber != null && _point.Value >= 0 && Grabber == grabber;

        /// <summary>Власник мотузки віддає свій раннер (усі машини).</summary>
        public void Bind(RopeRunner runner)
        {
            _runner = runner;
            if (runner != null) runner.Handle = this;
        }

        public void ReleaseForCheckpoint() => ForceRelease();

        public override void OnNetworkSpawn()
        {
            if (!s_all.Contains(this)) s_all.Add(this);
            if (IsServer) GameEvents.RoundReset += ForceRelease;
        }

        public override void OnNetworkDespawn()
        {
            s_all.Remove(this);
            if (IsServer) GameEvents.RoundReset -= ForceRelease;
            this.Ticker()?.Remove(this);
        }

        public override void OnDestroy()
        {
            s_all.Remove(this);
            base.OnDestroy();
        }

        /// <summary>Точка, яку тримають, і де рука (будь-яка машина). false — ніхто не тримає.</summary>
        public bool TryGetPin(out int index, out Vector3 position)
        {
            index = _point.Value;
            position = default;
            if (index < 0) return false;
            var grabber = Grabber;
            if (grabber == null) return false;
            position = grabber.HandPoint;
            return true;
        }

        // ================= Сервер =================

        /// <summary>[Server] Схопити точку <paramref name="index"/>. Рука має бути поруч із нею (на сервері).</summary>
        public bool TryGrab(RopeGrabber grabber, int index, Vector3 hand, float reach)
        {
            if (!IsServer || grabber == null || _runner == null) return false;
            var sim = _runner.Simulation;
            if (!sim.IsInitialized || index <= 0 || index >= sim.Count - 1) return false;
            if (IsGrabbed && Grabber != grabber) return false;
            if ((sim[index] - hand).sqrMagnitude > reach * reach) return false;

            _grabber.Value = new NetworkObjectReference(grabber.NetworkObject);
            _point.Value = (short)index;
            this.Ticker()?.Add(this);
            Debug.Log($"[Rope] Player {grabber.OwnerClientId} grabbed {_displayName} at point {index}");
            return true;
        }

        /// <summary>[Server] Відпустити (лише той, хто тримає).</summary>
        public void Release(RopeGrabber grabber)
        {
            if (IsServer && IsGrabbedBy(grabber)) ForceRelease();
        }

        /// <summary>[Server] Відпустити незалежно від того, хто тримає.</summary>
        public void ForceRelease()
        {
            if (!IsServer || _point.Value < 0) return;
            _point.Value = -1;
            _grabber.Value = default;
        }

        public void FixedTick(float dt)
        {
            if (!IsSpawned || !IsServer || _point.Value < 0)
            {
                this.Ticker()?.Remove(this);
                return;
            }
            var sim = _runner != null ? _runner.Simulation : null;
            // Мотузки вже немає (від'єднали, вилка вискочила) або гравець зник.
            if (sim == null || !sim.IsInitialized || Grabber == null)
            {
                ForceRelease();
                return;
            }
            // Тягнуть далі, ніж мотузка дає (кінець b закріплений чи застряг), — вислизає з рук.
            if (sim.TotalStretch() > _config.GrabSlipStretch)
            {
                Debug.Log($"[Rope] {_displayName} slipped out of hands");
                ForceRelease();
            }
        }
    }
}

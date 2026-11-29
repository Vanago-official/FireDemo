using FireDemo.Core;
using FireDemo.Health;
using FireDemo.Interaction;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Building
{
    /// <summary>
    /// Просіла балка над завалом (кооп, 3-й поверх): затисни ЛКМ — тримаєш її (вона трохи піднімається),
    /// і поки тримаєш, товариш може рубати завал (<see cref="CeilingCollapse"/>). Відійшов далі
    /// за <see cref="BuildingConfig.BeamHoldReach"/>, упав чи відпустив — балка знову тисне.
    /// Сама не рухається фізично: стан — хто тримає (NetworkVariable), підйом кожна машина малює сама.
    /// </summary>
    public sealed class SaggingBeam : NetworkBehaviour, IGrabbable, ICheckpointRelease
    {
        const ulong NoHolder = ulong.MaxValue;

        [SerializeField] BuildingConfig _config;
        [Tooltip("Що піднімається, коли тримають (візуал балки).")]
        [SerializeField] Transform _visual;

        readonly NetworkVariable<ulong> _holder = new(NoHolder);
        Vector3 _restLocal;
        float _lift;

        public bool IsHeld => _holder.Value != NoHolder;
        public string DisplayName => "балку";
        public float Mass => 120f;

        void Awake()
        {
            if (_visual != null) _restLocal = _visual.localPosition;
        }

        public override void OnNetworkSpawn()
        {
            _holder.OnValueChanged += HandleHolderChanged;
            if (!IsServer) return;
            _holder.Value = NoHolder;
            GameEvents.RoundReset += ForceRelease;
        }

        public override void OnNetworkDespawn()
        {
            _holder.OnValueChanged -= HandleHolderChanged;
            if (IsServer) GameEvents.RoundReset -= ForceRelease;
        }

        void HandleHolderChanged(ulong previous, ulong current) =>
            this.PlaySound(SoundId.BeamCreak, transform.position, 1f, current == NoHolder ? 0.8f : 1.1f);

        public bool CanGrab(ulong clientId) => !IsHeld || _holder.Value == clientId;

        public bool TryBeginGrab(ulong clientId, Vector3 aimOrigin, Vector3 aimDirection)
        {
            if (!IsServer || !CanGrab(clientId)) return false;
            _holder.Value = clientId;
            Debug.Log($"[Building] Player {clientId} holds the beam");
            return true;
        }

        public void UpdateAim(ulong clientId, Vector3 aimOrigin, Vector3 aimDirection) { }

        public void EndGrab(ulong clientId)
        {
            if (IsServer && _holder.Value == clientId) _holder.Value = NoHolder;
        }

        public void Throw(ulong clientId, Vector3 velocity) => EndGrab(clientId);

        public void ForceRelease()
        {
            if (IsServer && _holder.Value != NoHolder) _holder.Value = NoHolder;
        }

        public void ReleaseForCheckpoint() => ForceRelease();

        void Update()
        {
            if (!IsSpawned) return;
            if (IsServer && IsHeld) CheckHolder();
            if (_visual == null || _config == null) return;
            float target = IsHeld ? _config.BeamLift : 0f;
            _lift = Mathf.MoveTowards(_lift, target, Time.deltaTime * 0.8f);
            _visual.localPosition = _restLocal + Vector3.up * _lift;
        }

        // [Server] Тримач має бути поруч і на ногах.
        void CheckHolder()
        {
            if (!NetworkManager.ConnectedClients.TryGetValue(_holder.Value, out var client) || client.PlayerObject == null)
            {
                ForceRelease();
                return;
            }
            var health = client.PlayerObject.GetComponent<PlayerHealth>();
            float reach = _config != null ? _config.BeamHoldReach : 3.2f;
            var closest = transform.position;
            var collider = GetComponentInChildren<Collider>();
            var eyes = client.PlayerObject.transform.position + Vector3.up * 1.6f;
            if (collider != null && collider.enabled) closest = collider.ClosestPoint(eyes);
            if ((health != null && !health.CanAct) || Vector3.Distance(eyes, closest) > reach) ForceRelease();
        }
    }
}

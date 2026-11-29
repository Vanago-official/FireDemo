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
    public sealed class HoseUser : NetworkBehaviour, IInteractable, IHandsBlocker, IMovementConstraint, ICheckpointRelease,
        IMovementPush, ILookDisturbance, IRagdollForce
    {
        [SerializeField] HoseConfig _config;
        [SerializeField] PlayerInputReader _input;
        [SerializeField] PlayerInteractor _interactor;
        [SerializeField] PlayerHealth _health;
        [SerializeField] PlayerFeedback _feedback;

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

        // ---------- Напір у руках (власник) ----------

        NozzleWobble _wobble;
        PlayerController _controller;
        Vector2 _lastNozzleAngle;
        Vector2 _lookStep;
        int _steppedFrame = -1;

        void Awake() => _controller = GetComponent<PlayerController>();

        /// <summary>[Owner] Шланг у руках ллє і ще під контролем — повертає напір 0..1, інакше −1.</summary>
        float ActivePressure()
        {
            if (!IsOwner) return -1f;
            var hose = HeldHose;
            if (hose == null || !hose.IsFlowing || hose.IsOverpowered) return -1f;
            return hose.Pressure;
        }

        // [Owner] Один крок моделі наконечника на кадр (його питають і рух, і погляд).
        void StepNozzle()
        {
            if (_steppedFrame == Time.frameCount) return;
            _steppedFrame = Time.frameCount;
            _wobble ??= new NozzleWobble(_config, OwnerClientId * 13.1f + 3.3f);

            float p = ActivePressure();
            // Вода не йде — руки повертають наконечник на приціл.
            _wobble.Step(Mathf.Max(0f, p), Time.deltaTime);
            var angle = _wobble.Angle;
            // Камеру тягне за наконечником: зсув кута за кадр, а не сам кут — інакше приціл «прилипав би».
            _lookStep = (angle - _lastNozzleAngle) * _config.LookCoupling;
            _lastNozzleAngle = angle;

            if (p >= 0f && _feedback != null)
                _feedback.LocalHold(Mathf.Lerp(_config.HoldShake.x, _config.HoldShake.y, p) + _wobble.Yank * _config.YankShake, 18f, 0.15f);
        }

        Quaternion AimRotation => _controller != null && _controller.Head != null ? _controller.Head.rotation : transform.rotation;

        /// <summary>[Owner] Реакція струменя: штовхає проти наконечника — відвело вбік, тягне вбік.</summary>
        public Vector3 PushAcceleration
        {
            get
            {
                StepNozzle();
                float p = ActivePressure();
                if (p < 0f) return Vector3.zero;
                var nozzle = _wobble.Direction(AimRotation);
                var push = Vector3.ProjectOnPlane(-nozzle, Vector3.up);
                return push * _config.ReactionAcceleration * Mathf.Lerp(_config.RecoilBase, 1f, p);
            }
        }

        /// <summary>[Owner] Наконечник тягне за собою погляд.</summary>
        public Vector2 LookDelta(float deltaTime)
        {
            StepNozzle();
            return _lookStep;
        }

        /// <summary>[Owner] Шланг переміг: наконечник хльоще і волочить тіло; рукав не пускає далі.</summary>
        public bool TryGetRagdollForce(out Vector3 acceleration, out Vector3 point)
        {
            acceleration = default;
            point = default;
            if (!IsOwner) return false;
            var hose = HeldHose;
            if (hose == null || !hose.IsFlowing || !hose.IsOverpowered) return false;

            float t = Time.time * _config.OverpowerWhipFrequency;
            float seed = OwnerClientId * 7.3f + 1.1f;
            float yaw = Mathf.PerlinNoise(t, seed) * 720f;
            float pitch = Mathf.Lerp(-35f, 30f, Mathf.PerlinNoise(seed, t));
            var nozzle = Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;
            acceleration = -nozzle * _config.OverpowerAcceleration;

            float lift = Mathf.PerlinNoise(seed * 2f, t * 2.3f);
            if (lift > 0.55f) acceleration += Vector3.up * _config.OverpowerLift * (lift - 0.55f) / 0.45f;

            if (hose.TryGetLeash(out var pivot, out float remaining))
            {
                var offset = Vector3.ProjectOnPlane(transform.position - pivot, Vector3.up);
                float over = offset.magnitude - remaining;
                if (over > 0f) acceleration -= offset.normalized * over * _config.LeashSpring;
            }
            // Сила — у руках (груди), тож тіло ще й крутить.
            point = transform.position + transform.up * 1.2f;
            return true;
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
            if (IsOwner) StepNozzle();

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

        public void ReleaseForCheckpoint() => StopHelping();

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

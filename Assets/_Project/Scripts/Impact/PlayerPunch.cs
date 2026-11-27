using System.Collections.Generic;
using FireDemo.Axe;
using FireDemo.Core;
using FireDemo.Health;
using FireDemo.Interaction;
using FireDemo.Player;
using FireDemo.Tools;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Impact
{
    /// <summary>
    /// Удар порожньою рукою (ПКМ). Власник шле намір, сервер перевіряє паузу й відстань і б'є:
    /// предмет чи стулку — штовхає (<see cref="ImpactPush"/>), ламке з низьким порогом (скло) — ламає,
    /// гравця — ранить трохи й штовхає без нокдауну, а N-й удар серії збиває з ніг.
    /// Поштовх гравця — у власника, через <see cref="IMovementPush"/> (рух owner-authoritative).
    /// Кулак кожна машина анімує сама. На префабі гравця.
    /// </summary>
    public sealed class PlayerPunch : NetworkBehaviour, IMovementPush
    {
        [SerializeField] ImpactConfig _config;
        [SerializeField] PlayerInputReader _input;
        [SerializeField] PlayerInteractor _interactor;
        [SerializeField] ToolHolder _tools;
        [SerializeField] PlayerPhysicsBody _physicsBody;
        [SerializeField] PlayerHealth _health;
        [SerializeField] PlayerFeedback _feedback;
        [Tooltip("Точка очей гравця (Head) — звідти летить удар.")]
        [SerializeField] Transform _eyes;
        [Tooltip("Кулак (видно лише під час удару). Вилітає вперед уздовж локальної +Z батька.")]
        [SerializeField] Transform _fist;

        // Власник
        float _nextLocal;
        Vector3 _pushAcceleration;
        float _pushUntil;

        // Сервер
        float _nextServer;
        readonly Dictionary<ulong, (int count, float time)> _combo = new();

        // Усі машини
        float _swingStart = float.NegativeInfinity;
        Vector3 _fistRest;
        Renderer[] _fistRenderers = new Renderer[0];

        public Vector3 PushAcceleration => Time.time < _pushUntil ? _pushAcceleration : Vector3.zero;

        /// <summary>Наскільки кулак зараз висунутий, 0..1 (на всіх машинах) — для анімації рукавиці.</summary>
        public float FistExtension => _config == null ? 0f
            : PunchRules.FistExtension((Time.time - _swingStart) / _config.PunchDuration);

        /// <summary>На скільки метрів вилітає кулак.</summary>
        public float FistTravel => _config != null ? _config.PunchFistTravel : 0f;

        void Awake()
        {
            if (_fist == null) return;
            _fistRest = _fist.localPosition;
            _fistRenderers = _fist.GetComponentsInChildren<Renderer>(true);
            SetFistVisible(false);
        }

        // ================= Власник =================

        void Update()
        {
            if (!IsSpawned || !IsOwner || !_input.IsEnabled || _config == null) return;
            if (!CursorLock.IsLocked || !_input.SecondaryPressed || Time.time < _nextLocal) return;
            if (!HandsFree()) return;

            _nextLocal = Time.time + _config.PunchCooldown;
            _swingStart = Time.time;
            if (_feedback != null) _feedback.LocalShake(_config.PunchShake, 12f);
            this.PlaySound(SoundId.PunchSwing, _eyes.position + _eyes.forward * 0.5f);
            PunchRpc(_eyes.position, _eyes.forward);
        }

        /// <summary>[Owner] Руки порожні й гравець на ногах: нічого не тримає, не несе й не тягне.</summary>
        bool HandsFree()
        {
            if (_physicsBody != null && !_physicsBody.IsWalking) return false;
            if (_tools != null && _tools.Current != null) return false;
            if (_interactor != null && (_interactor.HeldItem != null || _interactor.HandsBlocked)) return false;
            // ЛКМ затиснута — щось тримаємо на пружині (тіло, стулку, мотузку).
            return !_input.PrimaryHeld;
        }

        [Rpc(SendTo.Owner)]
        void PushRpc(Vector3 velocityChange)
        {
            velocityChange.y = 0f;
            _pushAcceleration = velocityChange / _config.PunchPushSeconds;
            _pushUntil = Time.time + _config.PunchPushSeconds;
        }

        // ================= Сервер =================

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void PunchRpc(Vector3 origin, Vector3 direction)
        {
            if (!IsServer || _config == null) return;
            // Пауза трохи коротша, ніж у власника, — щоб затримки мережі не з'їдали удари.
            if (Time.time < _nextServer) return;
            if (_health != null && !_health.CanAct) return;
            if ((origin - _eyes.position).sqrMagnitude > 1.5f * 1.5f || direction.sqrMagnitude < 1e-4f) return;
            _nextServer = Time.time + _config.PunchCooldown * 0.8f;
            direction.Normalize();
            SwingRpc();

            if (!PhysicsQueries.RaycastIgnoring(transform, origin, direction, _config.PunchReach, out var hit)) return;
            // Ламке звучить само; решта — глухий удар кулаком.
            if (hit.collider.GetComponentInParent<Breakable>() == null) PunchHitRpc(hit.point);

            var victim = hit.collider.GetComponentInParent<PlayerHealth>();
            if (victim != null)
            {
                HitPlayer(victim, direction);
                return;
            }

            var impulse = ImpactRules.StrikeDirection(direction, _config.PunchLift) * _config.PunchImpulse;
            var breakable = hit.collider.GetComponentInParent<Breakable>();
            if (breakable != null && !breakable.IsBroken &&
                (PunchRules.Breaks(_config.PunchImpulse, breakable.MinImpactImpulse) || breakable.BreaksInOneHitFor(OwnerClientId)))
            {
                bool broken = breakable.Hit(direction, OwnerClientId);
                Debug.Log($"[Impact] Player {OwnerClientId} punched {breakable.name}{(broken ? " — broken" : string.Empty)}");
                if (broken) return;
            }

            ImpactPush.Apply(hit.collider, impulse, hit.point, OwnerClientId);
        }

        void HitPlayer(PlayerHealth victim, Vector3 direction)
        {
            if (victim == _health || victim.IsDown) return;

            ulong id = victim.OwnerClientId;
            float since = _combo.TryGetValue(id, out var last) ? Time.time - last.time : float.MaxValue;
            int count = PunchRules.NextCombo(last.count, since, _config.PunchComboWindow);
            _combo[id] = (count, Time.time);
            bool knock = PunchRules.ComboKnocks(count, _config.PunchComboKnock);

            Debug.Log($"[Impact] Player {OwnerClientId} punched player {id} (#{count}): -{_config.PunchDamage:0} HP{(knock ? ", knocked" : string.Empty)}");
            if (_config.PunchDamage > 0f) victim.ApplyDamage(_config.PunchDamage);

            if (knock)
            {
                _combo.Remove(id);
                victim.Knock(ImpactRules.KnockVelocity(direction, _config.KnockPush), _config.PunchKnockSeconds);
                return;
            }

            var push = Vector3.ProjectOnPlane(direction, Vector3.up);
            if (push.sqrMagnitude > 1e-4f && victim.TryGetComponent<PlayerPunch>(out var target))
                target.PushRpc(push.normalized * _config.PunchPlayerPush);
            if (victim.TryGetComponent<PlayerFeedback>(out var feedback))
                feedback.Shake(Mathf.Clamp01(_config.PunchShake * 2f), 14f);
        }

        /// <summary>Анімація кулака на всіх, крім власника (він уже почав сам).</summary>
        [Rpc(SendTo.NotOwner)]
        void SwingRpc()
        {
            _swingStart = Time.time;
            this.PlaySound(SoundId.PunchSwing, _eyes.position + _eyes.forward * 0.5f);
        }

        [Rpc(SendTo.Everyone)]
        void PunchHitRpc(Vector3 point) => this.PlaySound(SoundId.PunchHit, point);

        // ================= Усі машини =================

        void LateUpdate()
        {
            if (_fist == null || _config == null) return;
            float t = (Time.time - _swingStart) / _config.PunchDuration;
            bool swinging = t >= 0f && t < 1f;
            SetFistVisible(swinging);
            _fist.localPosition = _fistRest + Vector3.forward * (PunchRules.FistExtension(t) * _config.PunchFistTravel);
        }

        void SetFistVisible(bool visible)
        {
            foreach (var r in _fistRenderers)
            {
                if (r != null && r.enabled != visible) r.enabled = visible;
            }
        }
    }
}

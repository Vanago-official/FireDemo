using FireDemo.Core;
using FireDemo.Health;
using FireDemo.Hose;
using FireDemo.Impact;
using FireDemo.Interaction;
using FireDemo.Tools;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Axe
{
    /// <summary>
    /// Сокира. ЛКМ — удар (з паузою): ламає дошки й скло (<see cref="Breakable"/>), ранить гравця
    /// (<see cref="AxeRules.Damage"/> + короткий нокдаун), з шансом розриває гідрант, а предмет чи стулку,
    /// у які влучила (і ламке, що встояло), штовхає імпульсом <see cref="AxeConfig.HitImpulse"/>.
    /// Кинута сильно (Q з зарядом) — летить лезом уперед із закрутом «через голову», і перше
    /// влучання діє як удар — і по самому кидачеві (кинув угору — впала на голову).
    /// Усе вирішує сервер; змах кожна машина анімує сама за <c>SwingRpc</c>.
    /// </summary>
    [RequireComponent(typeof(PickupItem))]
    public sealed class AxeTool : NetworkBehaviour, ITool, IReleaseHandler
    {
        [SerializeField] AxeConfig _config;
        [Tooltip("Візуальна частина, що обертається при змаху (руків'я і лезо). Корінь не чіпаємо — його позу в руках задає PickupItem.")]
        [SerializeField] Transform _pivot;

        // Сервер
        ToolUseContext _context;
        ulong _user = ulong.MaxValue;
        ulong _lastUser = ulong.MaxValue;
        float _nextSwing;
        bool _thrown;
        ulong _thrower;
        float _thrownUntil;
        float _throwerGraceUntil;
        Rigidbody _body;
        PickupItem _pickup;

        // Усі машини
        float _swingStart = float.NegativeInfinity;
        Quaternion _pivotRest;

        public string UsageHint => "LMB — Swing axe";

        void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _pickup = GetComponent<PickupItem>();
            if (_pivot != null) _pivotRest = _pivot.localRotation;
            // За замовчуванням Unity обмежує обертання 7 рад/с — закрут був би кволим.
            if (_body != null && _config != null) _body.maxAngularVelocity = Mathf.Max(_body.maxAngularVelocity, _config.ThrowSpin * 1.5f);
        }

        // ---------- ITool (сервер) ----------

        public void Equip(ToolUseContext context)
        {
            _context = context;
            _user = context.UserClientId;
            _lastUser = _user;
            _thrown = false;
        }

        public void Unequip() => _user = ulong.MaxValue;

        public void PrimaryStart(ToolUseContext context)
        {
            _context = context;
            if (!IsServer || Time.time < _nextSwing) return;
            _nextSwing = Time.time + _config.SwingCooldown;
            SwingRpc();

            var user = UserObject(_user);
            var ignore = user != null ? user.transform : transform;
            if (PhysicsQueries.RaycastIgnoring(ignore, context.AimOrigin, context.AimDirection, _config.Reach, out var hit))
                HitTarget(hit.collider, context.AimOrigin, _user, "swing", allowSelf: false, hit.point);
        }

        public void PrimaryStop(ToolUseContext context) { }

        public void SecondaryStart(ToolUseContext context) { }

        public void SecondaryStop(ToolUseContext context) { }

        public void AimUpdated(ToolUseContext context) => _context = context;

        // ---------- Кидок ----------

        public void OnReleased(Vector3 velocity)
        {
            if (!IsServer || velocity.magnitude < _config.ThrowMinSpeed) return;

            // Лезом уперед (вісь +Z предмета), руків'я вертикально, обертання навколо бічної осі:
            // верх (лезо) іде вперед — сокира летить «через голову».
            var flat = Vector3.ProjectOnPlane(velocity, Vector3.up);
            var forward = flat.sqrMagnitude > 1e-4f ? flat.normalized : transform.forward;
            var rotation = Quaternion.LookRotation(forward, Vector3.up);
            transform.rotation = rotation;
            _body.rotation = rotation;
            _body.angularVelocity = rotation * Vector3.right * _config.ThrowSpin;

            _thrown = true;
            _thrower = _lastUser;
            _thrownUntil = Time.time + _config.ThrowHitWindow;
            _throwerGraceUntil = Time.time + _config.ThrowerGraceSeconds;
            Debug.Log($"[Axe] Thrown by player {_thrower}");
        }

        void OnCollisionEnter(Collision collision)
        {
            if (!IsServer || !IsSpawned || !_thrown) return;
            if (Time.time > _thrownUntil || _pickup.IsHeld)
            {
                _thrown = false;
                return;
            }
            // Відразу після відпускання кидача не чіпаємо (і кидок на ньому не закінчується).
            var thrower = UserObject(_thrower);
            if (thrower != null && Time.time < _throwerGraceUntil &&
                collision.collider.transform.IsChildOf(thrower.transform)) return;

            _thrown = false;
            if (collision.relativeVelocity.magnitude < _config.ThrowHitMinSpeed) return;
            HitTarget(collision.collider, transform.position - collision.relativeVelocity.normalized, _thrower, "throw",
                allowSelf: true, pushPoint: null);
        }

        // ================= Сервер =================

        /// <param name="pushPoint">Точка влучання змаху — туди штовхаємо. null — кидок: кинута сокира й так
        /// передала імпульс зіткненням, другий поштовх зайвий.</param>
        void HitTarget(Collider collider, Vector3 from, ulong attacker, string how, bool allowSelf, Vector3? pushPoint)
        {
            var breakable = collider.GetComponentInParent<Breakable>();
            if (breakable != null)
            {
                var push = collider.ClosestPoint(from) - from;
                var direction = push.sqrMagnitude > 1e-6f ? push.normalized : Vector3.zero;
                bool broken = breakable.Hit(direction);
                if (!broken && pushPoint.HasValue)
                    ImpactPush.Apply(collider, ImpactRules.StrikeDirection(direction, _config.HitLift) * _config.HitImpulse,
                        pushPoint.Value, attacker);
                return;
            }

            var health = collider.GetComponentInParent<PlayerHealth>();
            if (health != null)
            {
                if ((!allowSelf && health.OwnerClientId == attacker) || health.IsDown) return;
                float damage = AxeRules.Damage(health.Health, health.MaxHealth,
                    _config.LeaveHealthFraction, _config.KillAtOrBelowFraction);
                Debug.Log($"[Axe] Player {attacker} hit player {health.OwnerClientId} ({how}): {health.Health:0} → {health.Health - damage:0} HP");
                health.ApplyDamage(damage);
                var away = health.transform.position - from;
                away.y = 0f;
                away = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.forward;
                health.Knock((away + Vector3.up * 0.5f).normalized * _config.KnockImpulse, _config.KnockSeconds);
                HitSoundRpc(pushPoint ?? health.transform.position + Vector3.up, SoundId.PunchHit);
                return;
            }

            var connector = collider.GetComponentInParent<HoseConnector>();
            if (connector != null)
            {
                bool burst = connector.TryBurst(_config.HydrantBurstChance);
                Debug.Log($"[Axe] {connector.DisplayName} hit ({how}){(burst ? " — it burst!" : string.Empty)}");
                HitSoundRpc(pushPoint ?? transform.position, SoundId.PropImpactMetal);
                return;
            }

            if (pushPoint.HasValue)
            {
                HitSoundRpc(pushPoint.Value, SoundId.AxeHit);
                var direction = pushPoint.Value - from;
                if (direction.sqrMagnitude > 1e-6f)
                    ImpactPush.Apply(collider, ImpactRules.StrikeDirection(direction, _config.HitLift) * _config.HitImpulse,
                        pushPoint.Value, attacker);
            }
        }

        NetworkObject UserObject(ulong clientId)
        {
            if (clientId == ulong.MaxValue) return null;
            return NetworkManager.ConnectedClients.TryGetValue(clientId, out var client) ? client.PlayerObject : null;
        }

        [Rpc(SendTo.Everyone)]
        void SwingRpc()
        {
            _swingStart = Time.time;
            this.PlaySound(SoundId.AxeSwing, transform.position);
        }

        /// <summary>Звук влучання в те, що саме не звучить (гравець, гідрант, стіна). Ламке звучить само.</summary>
        [Rpc(SendTo.Everyone)]
        void HitSoundRpc(Vector3 point, SoundId sound) => this.PlaySound(sound, point);

        // ================= Усі машини =================

        void LateUpdate()
        {
            if (_pivot == null) return;
            float t = (Time.time - _swingStart) / _config.SwingDuration;
            bool swinging = IsSpawned && _pickup.IsHeld && t >= 0f && t < 1f;
            _pivot.localRotation = swinging ? _pivotRest * Quaternion.Euler(AxeRules.SwingAngle(t), 0f, 0f) : _pivotRest;
        }
    }
}

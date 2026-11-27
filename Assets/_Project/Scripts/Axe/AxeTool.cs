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
    /// Усе вирішує сервер; змах кожна машина анімує сама за <c>SwingRpc</c>. Удар зараховується, коли лезо на анімації
    /// доходить до цілі (<see cref="AxeRules.StrikeMoment"/>), влучання — віддача (<c>StrikeRpc</c>).
    /// </summary>
    [RequireComponent(typeof(PickupItem))]
    public sealed class AxeTool : NetworkBehaviour, ITool, IReleaseHandler, IHandGrip
    {
        [SerializeField] AxeConfig _config;
        [Tooltip("Візуальна частина, що обертається при змаху (руків'я і лезо). Корінь не чіпаємо — його позу в руках задає PickupItem.")]
        [SerializeField] Transform _pivot;

        // Сервер
        ToolUseContext _context;
        ulong _user = ulong.MaxValue;
        ulong _lastUser = ulong.MaxValue;
        float _nextSwing;
        float _pendingHitAt = float.PositiveInfinity;
        ulong _pendingUser = ulong.MaxValue;
        bool _thrown;
        ulong _thrower;
        float _thrownUntil;
        float _throwerGraceUntil;
        Rigidbody _body;
        PickupItem _pickup;

        // Усі машини
        float _swingStart = float.NegativeInfinity;
        float _recoilStart = float.NegativeInfinity;
        Quaternion _pivotRest;
        Vector3 _pivotRestPosition;

        public string UsageHint => "LMB — Swing axe";

        void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _pickup = GetComponent<PickupItem>();
            if (_pivot != null)
            {
                _pivotRest = _pivot.localRotation;
                _pivotRestPosition = _pivot.localPosition;
            }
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
            _nextSwing = Time.time + Mathf.Max(_config.SwingCooldown, _config.SwingDuration);
            SwingRpc();
            // Б'ємо, коли лезо на анімації доходить до цілі — куди гравець цілиться в той момент.
            _pendingHitAt = Time.time + _config.SwingDuration * AxeRules.StrikeMoment;
            _pendingUser = _user;
        }

        void Update()
        {
            UpdatePose();
            if (!IsSpawned || !IsServer || Time.time < _pendingHitAt) return;
            _pendingHitAt = float.PositiveInfinity;
            // Встиг кинути чи впустити — удару немає.
            if (_user != _pendingUser || _user == ulong.MaxValue || !_pickup.IsHeld) return;
            var user = UserObject(_user);
            var ignore = user != null ? user.transform : transform;
            if (PhysicsQueries.RaycastIgnoring(ignore, _context.AimOrigin, _context.AimDirection, _config.Reach, out var hit))
            {
                StrikeRpc();
                if (user != null && user.TryGetComponent<Player.PlayerFeedback>(out var feedback)) feedback.Shake(_config.HitShake, 16f);
                HitTarget(hit.collider, _context.AimOrigin, _user, "swing", allowSelf: false, hit.point);
            }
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
                bool broken = breakable.Hit(direction, attacker);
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

        /// <summary>Лезо влучило: віддача анімації.</summary>
        [Rpc(SendTo.Everyone)]
        void StrikeRpc() => _recoilStart = Time.time;

        /// <summary>Звук влучання в те, що саме не звучить (гравець, гідрант, стіна). Ламке звучить само.</summary>
        [Rpc(SendTo.Everyone)]
        void HitSoundRpc(Vector3 point, SoundId sound) => this.PlaySound(sound, point);

        // ================= Усі машини =================

        // Хват на руків'ї (локально в pivot): права нижче, ліва вище — дворучний.
        static readonly Vector3 RightGrip = new(0f, 0.12f, 0f), LeftGrip = new(0f, 0.34f, 0f);

        public bool TryGetGrip(int side, out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = default;
            if (_pivot == null) return false;
            position = _pivot.TransformPoint(side > 0 ? RightGrip : LeftGrip);
            rotation = _pivot.rotation;
            return true;
        }

        // Поза — в Update, щоб рукавиці (PlayerAvatar, LateUpdate) брали вже цьогокадрову.
        void UpdatePose()
        {
            if (_pivot == null) return;
            bool held = IsSpawned && _pickup.IsHeld;
            var pose = held ? AxeRules.SwingPose((Time.time - _swingStart) / _config.SwingDuration) : default;
            // Влучив — замість добивання вниз лезо відскакує від цілі.
            float sinceRecoil = Time.time - _recoilStart;
            if (held && sinceRecoil >= 0f && sinceRecoil < _config.RecoilDuration)
            {
                var recoil = AxeRules.RecoilPose(sinceRecoil, _config.RecoilDuration);
                var strike = AxeRules.SwingPose(AxeRules.StrikeMoment - 1e-4f);
                float blend = 1f - sinceRecoil / _config.RecoilDuration;
                pose.Euler = Vector3.Lerp(pose.Euler, strike.Euler * 0.85f, blend) + recoil.Euler;
                pose.Offset = Vector3.Lerp(pose.Offset, strike.Offset * 0.85f, blend) + recoil.Offset;
            }
            _pivot.localRotation = _pivotRest * Quaternion.Euler(pose.Euler);
            _pivot.localPosition = _pivotRestPosition + pose.Offset;
        }
    }
}

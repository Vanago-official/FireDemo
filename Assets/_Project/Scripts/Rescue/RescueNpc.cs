using FireDemo.Avatar;
using FireDemo.Core;
using FireDemo.Health;
using FireDemo.Interaction;
using FireDemo.Player;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using HumanPose = FireDemo.Avatar.HumanPose;

namespace FireDemo.Rescue
{
    /// <summary>
    /// NPC, якого треба «врятувати»: у шоці відмовляється йти, на спробу взяти — б'ється, після кількох ударів
    /// (кулак ПКМ, сокира, кинутий предмет) знепритомнює; мляве тіло можна схопити ЛКМ, нести й викинути у вікно.
    /// Вилетів з будинку — <see cref="MissionEvents.RaiseNpcRescued"/> і зникає після приземлення.
    /// Через <see cref="RescueConfig.WakeSeconds"/> без тями прокидається і знову б'ється.
    /// <para>Мережа: усе вирішує сервер (стан — <see cref="NetworkVariable{T}"/>, тіло — NetworkTransform/NetworkRigidbody
    /// з авторитетом сервера). Поза, погляд, репліки, звук — кожна машина сама.</para>
    /// Удари отримує як <see cref="IShoveable"/>: кулак і сокира штовхають через <c>ImpactPush</c> з нульовою швидкістю штовхача.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class RescueNpc : NetworkBehaviour, IInteractable, IGrabbable, IShoveable, ICheckpointState, ICheckpointRelease
    {
        const ulong NoClient = ulong.MaxValue;

        [SerializeField] RescueConfig _config;
        [SerializeField] HumanRig _rig;
        [Tooltip("Поверх NPC (з 1) — для події порятунку й висоти «вилетів».")]
        [SerializeField, Min(1)] int _floor = 3;
        [Tooltip("Висота підлоги поверху NPC, м.")]
        [SerializeField] float _floorY;

        readonly NetworkVariable<NpcState> _state = new(NpcState.Cower);
        /// <summary>З ким б'ється / на кого дивиться (NoClient — ні на кого).</summary>
        readonly NetworkVariable<ulong> _focus = new(NoClient);
        readonly NetworkVariable<ulong> _carrier = new(NoClient);
        /// <summary>Врятований і вже приземлився — тіло сховане на всіх машинах.</summary>
        readonly NetworkVariable<bool> _hidden = new(false);

        Rigidbody _body;
        NetworkRigidbody _networkBody;
        Collider[] _colliders = new Collider[0];
        Renderer[] _renderers = new Renderer[0];
        GameContext _context;

        // Сервер
        RescueNpcBrain _brain;
        Vector3 _homePosition;
        Quaternion _homeRotation;
        float _defaultMass;
        float _punchAt = -1f;
        int _punchCount;
        Vector3 _dodgeVelocity;
        float _dodgeUntil;
        float _rescuedAt;
        bool _vanished;
        // Знесений ракетою разом із поверхом — до кінця раунду нікого немає.
        bool _removed;
        Vector3 _lastStrikeDirection;
        // Перенесення
        Vector3 _aimOrigin, _aimDirection, _lastTarget, _targetVelocity, _localGrabPoint;
        bool _hasLastTarget;
        double _lastAimTime;

        // Усі машини
        Vector3 _lastVisualPosition;
        NpcState _shownState = (NpcState)255;

        public NpcState State => _state.Value;
        public int Floor => _floor;

        // ---------- IInteractable ----------
        public string Prompt => "Вивести з будинку";
        public bool CanInteract => _state.Value == NpcState.Cower;

        // ---------- IGrabbable / IShoveable ----------
        public string DisplayName => _state.Value == NpcState.KnockedOut ? "мешканця" : "мешканця (б'ється!)";
        public float Mass => _body != null ? _body.mass : 60f;
        public bool CanGrab(ulong clientId) =>
            _state.Value == NpcState.Fight || _state.Value == NpcState.Cower ||
            (_state.Value == NpcState.KnockedOut && (_carrier.Value == NoClient || _carrier.Value == clientId));

        void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _networkBody = GetComponent<NetworkRigidbody>();
            _colliders = GetComponentsInChildren<Collider>(true);
            _renderers = GetComponentsInChildren<Renderer>(true);
            _homePosition = transform.position;
            _homeRotation = transform.rotation;
            _defaultMass = _body.mass;
            _lastVisualPosition = transform.position;
            if (_config != null) _brain = new RescueNpcBrain(_config);
        }

        public override void OnNetworkSpawn()
        {
            _context = NetworkManager != null ? NetworkManager.GetComponent<GameContext>() : null;
            _state.OnValueChanged += OnStateChanged;
            ApplyVisualState(_state.Value);
            if (!IsServer) return;
            GameEvents.RoundReset += ResetNpc;
            MissionEvents.FloorsRemoved += HandleFloorsRemoved;
            ResetNpc();
        }

        public override void OnNetworkDespawn()
        {
            _state.OnValueChanged -= OnStateChanged;
            if (!IsServer) return;
            GameEvents.RoundReset -= ResetNpc;
            MissionEvents.FloorsRemoved -= HandleFloorsRemoved;
        }

        // ================= Сервер =================

        void ResetNpc()
        {
            if (!IsServer || _brain == null) return;
            _brain.Reset();
            _carrier.Value = NoClient;
            _focus.Value = NoClient;
            _punchAt = -1f;
            _punchCount = 0;
            _vanished = false;
            _removed = false;
            _hidden.Value = false;
            SetLimp(false);
            transform.SetPositionAndRotation(_homePosition, _homeRotation);
            _body.position = _homePosition;
            _body.rotation = _homeRotation;
            _state.Value = NpcState.Cower;
        }

        // [Server] Ракета знесла поверх, де лишився мешканець (не врятований і не в руках) — зникає без звуку.
        void HandleFloorsRemoved(Bounds region)
        {
            if (_brain == null || _removed || _vanished || _carrier.Value != NoClient) return;
            if (!region.Contains(_body != null ? _body.position : transform.position)) return;
            _removed = true;
            _vanished = true;
            _hidden.Value = true;
            _focus.Value = NoClient;
            SetLimp(false);
            _body.position = _homePosition + Vector3.down * 50f;
            Debug.Log($"[Npc] {name} (floor {_floor}) removed with the floor");
        }

        // ---------- Чекпойнт (сервер) ----------

        sealed record Checkpoint(RescueNpcBrain.Snapshot Brain, Vector3 Position, Quaternion Rotation, Vector3 Home,
            ulong Focus, int PunchCount, bool Vanished, bool Removed, bool Hidden);

        public void ReleaseForCheckpoint() => ForceRelease();

        public object CaptureCheckpoint() => _brain == null ? null : new Checkpoint(_brain.Capture(), _body.position, _body.rotation,
            _homePosition, _focus.Value, _punchCount, _vanished, _removed, _hidden.Value);

        public void RestoreCheckpoint(object state, CheckpointContext context)
        {
            if (state is not Checkpoint s) return;
            _brain.Restore(s.Brain);
            _homePosition = s.Home;
            _focus.Value = s.Focus;
            _punchAt = -1f;
            _punchCount = s.PunchCount;
            _dodgeUntil = 0f;
            _vanished = s.Vanished;
            _removed = s.Removed;
            _rescuedAt = Time.time;
            _hidden.Value = s.Hidden;
            SetLimp(false);
            transform.SetPositionAndRotation(s.Position, s.Rotation);
            if (TryGetComponent<NetworkTransform>(out var networkTransform))
                networkTransform.Teleport(s.Position, s.Rotation, transform.localScale);
            _body.position = s.Position;
            _body.rotation = s.Rotation;
            if (!s.Vanished && (s.Brain.State is NpcState.KnockedOut or NpcState.Rescued)) SetLimp(true);
            Publish();
        }

        public void Interact(InteractionContext context)
        {
            if (!IsServer || _brain == null) return;
            bool fight = _brain.Persuade();
            _focus.Value = context.ClientId;
            if (fight) Debug.Log($"[Npc] {name}: player {context.ClientId} insisted — fight!");
            SayRpc(fight ? VoiceLine.Fight : VoiceLine.Refuse, Random.Range(0, 8));
            Publish();
        }

        public void Shove(ulong byClient, Vector3 impulse, Vector3 point, Vector3 pusherVelocity)
        {
            if (!IsServer || _brain == null) return;
            var state = _brain.State;
            if (state == NpcState.Rescued) return;
            if (state == NpcState.KnockedOut)
            {
                if (!_body.isKinematic) _body.AddForceAtPosition(impulse, point, ForceMode.Impulse);
                return;
            }

            float damage = RescueNpcRules.StrikeDamage(impulse.magnitude, pusherVelocity,
                _config.HeavyStrikeImpulse, _config.HeavyStrikeDamage);
            if (damage <= 0f)
            {
                // Врізався тілом: сильно — провокація.
                if (impulse.magnitude >= _config.ShoveProvokeImpulse) Provoke(byClient);
                return;
            }
            Strike(byClient, damage, impulse);
        }

        void Strike(ulong byClient, float damage, Vector3 impulse)
        {
            _lastStrikeDirection = impulse.sqrMagnitude > 1e-6f ? impulse.normalized : -transform.forward;
            bool knocked = _brain.Strike(damage);
            if (byClient != NoClient) _focus.Value = byClient;
            Debug.Log($"[Npc] {name} hit by player {byClient}: -{damage:0.#} (left {_brain.Endurance:0.#}){(knocked ? " — knocked out" : string.Empty)}");
            if (knocked)
            {
                KnockOut();
                return;
            }
            SayRpc(VoiceLine.Hurt, Random.Range(0, 8));
            Publish();
        }

        void Provoke(ulong byClient)
        {
            if (_brain.State == NpcState.Cower) SayRpc(VoiceLine.Fight, Random.Range(0, 8));
            _brain.Provoke();
            if (byClient != NoClient) _focus.Value = byClient;
            Publish();
        }

        void KnockOut()
        {
            _punchAt = -1f;
            SetLimp(true);
            var push = _lastStrikeDirection;
            push.y = 0f;
            push = push.sqrMagnitude > 1e-4f ? push.normalized : -transform.forward;
            _body.linearVelocity = (push + Vector3.up * 0.4f) * _config.KnockoutPush;
            _body.angularVelocity = Vector3.Cross(Vector3.up, push) * 3f;
            HurtThudRpc();
            Publish();
        }

        /// <summary>Мляве тіло (фізика) або на ногах (кінематика, рух задає сервер).</summary>
        void SetLimp(bool limp)
        {
            _body.mass = limp ? _config.KnockedMass : _defaultMass;
            _body.constraints = RigidbodyConstraints.None;
            // Швидкість обнуляємо, поки тіло ще динамічне (кінематичному її задавати не можна).
            if (!limp && !_body.isKinematic)
            {
                _body.linearVelocity = Vector3.zero;
                _body.angularVelocity = Vector3.zero;
            }
            if (_networkBody != null) _networkBody.SetIsKinematic(!limp);
            else _body.isKinematic = !limp;
        }

        void Publish()
        {
            if (_state.Value != _brain.State) _state.Value = _brain.State;
        }

        void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || _brain == null || _removed) return;
            float dt = Time.fixedDeltaTime;

            if (_brain.State == NpcState.Rescued)
            {
                TickRescued();
                return;
            }

            // Вилетів з будинку (без тями — інакше туди не потрапити).
            if (_brain.State == NpcState.KnockedOut && RescueNpcRules.IsOutsideBuilding(transform.position,
                    _config.BuildingMin, _config.BuildingMax, _floorY, _config.RescueDrop))
            {
                Rescue();
                return;
            }

            var nearest = NearestPlayer(out float nearestDistance);
            var target = FocusPlayer();
            float targetDistance = target != null && !target.IsDown
                ? HorizontalDistance(target.transform.position, transform.position)
                : float.PositiveInfinity;

            var output = _brain.Tick(dt, nearestDistance, targetDistance, _carrier.Value != NoClient);
            if (output.SayRefuse)
            {
                if (nearest != null) _focus.Value = nearest.OwnerClientId;
                SayRpc(VoiceLine.Refuse, Random.Range(0, 8));
            }
            if (output.WokeUp) WakeUp();
            if (output.CalmedDown) Debug.Log($"[Npc] {name} calmed down");
            if (output.StartPunch && target != null) BeginPunch();
            Publish();

            switch (_brain.State)
            {
                case NpcState.Cower:
                    TickCower(dt, nearest);
                    break;
                case NpcState.Fight:
                    TickFight(dt, target);
                    break;
                case NpcState.KnockedOut:
                    TickCarry();
                    break;
            }
        }

        void TickCower(float dt, PlayerHealth nearest)
        {
            // Повертається на своє місце і дивиться на найближчого гравця.
            var back = _homePosition - transform.position;
            back.y = 0f;
            var velocity = back.magnitude > 0.2f ? back.normalized * (_config.ChaseSpeed * 0.5f) : Vector3.zero;
            var face = nearest != null && HorizontalDistance(nearest.transform.position, transform.position) < _config.RefuseRadius * 1.5f
                ? nearest.transform.position - transform.position
                : velocity.sqrMagnitude > 0.01f ? velocity : _homeRotation * Vector3.forward;
            Move(velocity, face, dt);
        }

        void TickFight(float dt, PlayerHealth target)
        {
            if (target == null)
            {
                Move(Vector3.zero, transform.forward, dt);
                return;
            }
            var position = transform.position;
            var targetPosition = target.transform.position;
            var velocity = Time.time < _dodgeUntil
                ? _dodgeVelocity
                : RescueNpcRules.ChaseVelocity(position, targetPosition, _homePosition, _config.PunchRange, _config.LeashRadius, _config.ChaseSpeed);
            Move(velocity, targetPosition - position, dt);

            // Замах закінчився — влучання, якщо ціль досі поруч і спереду.
            if (_punchAt > 0f && Time.time >= _punchAt)
            {
                _punchAt = -1f;
                LandPunch(target);
            }
        }

        void BeginPunch()
        {
            _punchAt = Time.time + _config.PunchWindup;
            PunchSwingRpc();
        }

        void LandPunch(PlayerHealth target)
        {
            var to = target.transform.position - transform.position;
            to.y = 0f;
            if (to.magnitude > _config.PunchRange + 0.4f || target.IsDown) return;
            if (Vector3.Dot(to.normalized, transform.forward) < 0.3f) return;

            _punchCount++;
            target.ApplyDamage(_config.PunchDamage);
            PunchHitRpc(target.transform.position + Vector3.up * 1.4f);
            if (RescueNpcRules.PunchKnocks(_punchCount, _config.PunchKnockEvery))
            {
                var push = to.sqrMagnitude > 1e-4f ? to.normalized : transform.forward;
                target.Knock((push + Vector3.up * 0.4f).normalized * _config.PunchKnockPush, _config.PunchKnockSeconds);
            }
            else if (target.TryGetComponent<PlayerFeedback>(out var feedback))
            {
                feedback.Shake(_config.PunchShake, 14f);
            }
            Debug.Log($"[Npc] {name} punched player {target.OwnerClientId} (#{_punchCount}): -{_config.PunchDamage:0} HP");

            // Іноді відскакує вбік після удару — ухиляється від відповіді.
            if (Random.value < _config.DodgeChance)
            {
                var side = Vector3.Cross(Vector3.up, to.normalized) * (Random.value < 0.5f ? -1f : 1f);
                _dodgeVelocity = (side - to.normalized * 0.5f).normalized * _config.DodgeSpeed;
                _dodgeUntil = Time.time + _config.DodgeSeconds;
            }
        }

        /// <summary>Кінематичний рух по підлозі свого поверху: не крізь стіни, не далі повідця.</summary>
        void Move(Vector3 velocity, Vector3 face, float dt)
        {
            var position = _body.position;
            var step = velocity * dt;
            if (step.sqrMagnitude > 1e-8f)
            {
                var chest = position + Vector3.up * 1f;
                if (PhysicsQueries.RaycastIgnoring(transform, chest, step.normalized, step.magnitude + 0.35f, out var hit)
                    && hit.collider.attachedRigidbody == null)
                    step = Vector3.zero;
                var next = position + step;
                var fromHome = next - _homePosition;
                fromHome.y = 0f;
                if (fromHome.magnitude > _config.LeashRadius) next = position;
                next.y = _homePosition.y;
                _body.MovePosition(next);
            }
            face.y = 0f;
            if (face.sqrMagnitude > 1e-4f)
            {
                var want = Quaternion.LookRotation(face.normalized, Vector3.up);
                _body.MoveRotation(Quaternion.RotateTowards(_body.rotation, want, 360f * dt));
            }
        }

        void WakeUp()
        {
            // Встає там, де лежить (на підлогу під собою), обличчям до кривдника.
            var position = transform.position;
            if (Physics.Raycast(position + Vector3.up * 0.5f, Vector3.down, out var ground, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                position.y = ground.point.y;
            _carrier.Value = NoClient;
            SetLimp(false);
            var yaw = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            _body.position = position;
            _body.rotation = yaw;
            transform.SetPositionAndRotation(position, yaw);
            // Новий «дім» — де прокинувся (щоб не телепортувався назад через стіни).
            _homePosition = position;
            _punchCount = 0;
            Debug.Log($"[Npc] {name} woke up — angry");
            SayRpc(VoiceLine.Fight, Random.Range(0, 8));
        }

        void Rescue()
        {
            if (!_brain.MarkRescued()) return;
            _carrier.Value = NoClient;
            _rescuedAt = Time.time;
            Publish();
            Debug.Log($"[Npc] {name} (floor {_floor}) thrown out — rescued!");
            MissionEvents.RaiseNpcRescued(_floor);
        }

        void TickRescued()
        {
            if (_vanished) return;
            bool landed = _body.linearVelocity.sqrMagnitude < 1f && Time.time - _rescuedAt > 0.5f;
            if (!landed && Time.time - _rescuedAt < _config.VanishAfter) return;
            _vanished = true;
            _hidden.Value = true;
            VanishRpc(transform.position);
            SetLimp(false);
            // Ховаємо під землю: стан Rescued — і візуал, і колайдери вимкнені на всіх машинах.
            _body.position = _homePosition + Vector3.down * 50f;
        }

        // ---------- Перенесення (IGrabbable) ----------

        public bool TryBeginGrab(ulong clientId, Vector3 aimOrigin, Vector3 aimDirection)
        {
            if (!IsServer || _brain == null) return false;
            if (_brain.State == NpcState.Cower || _brain.State == NpcState.Fight)
            {
                // Пробує взяти живого — той відбивається.
                Provoke(clientId);
                return false;
            }
            if (_brain.State != NpcState.KnockedOut || !CanGrab(clientId)) return false;

            var direction = aimDirection.sqrMagnitude > 1e-6f ? aimDirection.normalized : Vector3.forward;
            _localGrabPoint = transform.InverseTransformPoint(GrabPoint(aimOrigin, direction));
            _carrier.Value = clientId;
            _hasLastTarget = false;
            UpdateAim(clientId, aimOrigin, direction);
            _body.WakeUp();
            return true;
        }

        Vector3 GrabPoint(Vector3 origin, Vector3 direction)
        {
            var ray = new Ray(origin, direction);
            foreach (var c in _colliders)
            {
                if (c != null && c.enabled && !c.isTrigger && c.Raycast(ray, out var hit, 6f)) return hit.point;
            }
            return _body.worldCenterOfMass + Vector3.up * 0.3f;
        }

        public void UpdateAim(ulong clientId, Vector3 aimOrigin, Vector3 aimDirection)
        {
            if (!IsServer || _carrier.Value != clientId) return;
            _aimOrigin = aimOrigin;
            _aimDirection = aimDirection.sqrMagnitude > 1e-6f ? aimDirection.normalized : Vector3.forward;
            _lastAimTime = NetworkManager.ServerTime.Time;
        }

        public void EndGrab(ulong clientId)
        {
            if (!IsServer || _carrier.Value != clientId) return;
            ForceRelease();
        }

        public void Throw(ulong clientId, Vector3 velocity)
        {
            if (!IsServer || _carrier.Value != clientId) return;
            ForceRelease();
            if (_body.isKinematic) return;
            _body.linearVelocity = velocity + _body.linearVelocity * 0.5f;
            _body.WakeUp();
            Debug.Log($"[Npc] {name} thrown by player {clientId} at {velocity.magnitude:0.0} m/s");
        }

        public void ForceRelease()
        {
            if (!IsServer) return;
            _carrier.Value = NoClient;
        }

        void TickCarry()
        {
            if (_carrier.Value == NoClient || _body.isKinematic) return;
            if (NetworkManager.ServerTime.Time - _lastAimTime > _config.CarryTimeout)
            {
                ForceRelease();
                return;
            }
            float dt = Time.fixedDeltaTime;
            var target = _aimOrigin + _aimDirection * _config.CarryDistance;
            if (_hasLastTarget) _targetVelocity = Vector3.Lerp(_targetVelocity, (target - _lastTarget) / dt, 0.25f);
            else _targetVelocity = Vector3.zero;
            _lastTarget = target;
            _hasLastTarget = true;

            var point = transform.TransformPoint(_localGrabPoint);
            var offset = target - point;
            if (offset.sqrMagnitude > _config.CarryBreakDistance * _config.CarryBreakDistance)
            {
                ForceRelease();
                return;
            }
            var force = InteractionRules.GrabForce(offset, _body.GetPointVelocity(point) - _targetVelocity,
                Physics.gravity, _body.mass, _config.GrabStiffness, _config.GrabDamping, _config.GrabMaxForce);
            _body.AddForceAtPosition(force, point, ForceMode.Force);
            _body.angularVelocity *= Mathf.Clamp01(1f - _config.GrabAngularDamping * dt);
        }

        void OnCollisionEnter(Collision collision)
        {
            if (!IsServer || _brain == null || _config == null) return;
            if (_brain.State != NpcState.Cower && _brain.State != NpcState.Fight) return;
            // Влучили кинутим предметом (сокира, вогнегасник) — це удар.
            var other = collision.rigidbody;
            if (other == null || other.isKinematic || other.mass < 0.5f) return;
            if (collision.relativeVelocity.magnitude < _config.ThrownHitSpeed) return;
            float damage = other.mass >= 3f ? _config.HeavyStrikeDamage : 1f;
            Strike(NoClient, damage, -collision.relativeVelocity * other.mass);
        }

        // ---------- Пошук гравців ----------

        PlayerHealth NearestPlayer(out float distance)
        {
            distance = float.PositiveInfinity;
            PlayerHealth best = null;
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                var player = client.PlayerObject;
                if (player == null || !player.TryGetComponent<PlayerHealth>(out var health) || health.IsDown) continue;
                float d = HorizontalDistance(player.transform.position, transform.position);
                if (Mathf.Abs(player.transform.position.y - transform.position.y) > 2.5f) continue;
                if (d < distance)
                {
                    distance = d;
                    best = health;
                }
            }
            return best;
        }

        PlayerHealth FocusPlayer()
        {
            if (_focus.Value != NoClient && NetworkManager.ConnectedClients.TryGetValue(_focus.Value, out var client) &&
                client.PlayerObject != null && client.PlayerObject.TryGetComponent<PlayerHealth>(out var health) && !health.IsDown)
                return health;
            // Кривдник пішов чи лежить — б'ємо найближчого.
            var nearest = NearestPlayer(out float d);
            if (nearest != null && d < _config.LeashRadius)
            {
                _focus.Value = nearest.OwnerClientId;
                return nearest;
            }
            return null;
        }

        static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            a.y = b.y = 0f;
            return Vector3.Distance(a, b);
        }

        // ================= Події (усі машини) =================

        enum VoiceLine : byte { Refuse, Fight, Hurt }

        [Rpc(SendTo.Everyone)]
        void SayRpc(VoiceLine line, int variant)
        {
            var position = transform.position + Vector3.up * 1.6f;
            var (sound, lines) = line switch
            {
                VoiceLine.Fight => (SoundId.VoiceNpcFight, _config.FightLines),
                VoiceLine.Hurt => (SoundId.VoiceNpcHurt, _config.HurtLines),
                _ => (SoundId.VoiceNpcRefuse, _config.RefuseLines),
            };
            this.PlaySound(sound, position);
            if (_context == null || _context.Subtitles == null || lines == null || lines.Length == 0) return;
            var camera = _context.MainCamera;
            if (camera != null && Vector3.Distance(camera.transform.position, position) > _config.SubtitleRadius) return;
            _context.Subtitles.Show(_config.SpeakerName, lines[Mathf.Abs(variant) % lines.Length], _config.SubtitleSeconds);
        }

        [Rpc(SendTo.Everyone)]
        void PunchSwingRpc()
        {
            if (_rig != null) _rig.TriggerPunch();
            this.PlaySound(SoundId.PunchSwing, transform.position + Vector3.up * 1.3f);
        }

        [Rpc(SendTo.Everyone)]
        void PunchHitRpc(Vector3 point) => this.PlaySound(SoundId.PunchHit, point);

        [Rpc(SendTo.Everyone)]
        void HurtThudRpc()
        {
            var position = transform.position + Vector3.up;
            this.PlaySound(SoundId.PunchHit, position);
            this.PlaySound(SoundId.BodyThud, position);
        }

        [Rpc(SendTo.Everyone)]
        void VanishRpc(Vector3 position)
        {
            // Смішний «бум» на приземленні — і нікого.
            this.PlaySound(SoundId.BodyThud, position, 1f, 0.7f);
            this.PlaySound(SoundId.RubbleImpact, position, 0.6f, 1.4f);
        }

        // ================= Візуал (усі машини) =================

        void OnStateChanged(NpcState previous, NpcState current) => ApplyVisualState(current);

        void ApplyVisualState(NpcState state)
        {
            if (state == _shownState) return;
            _shownState = state;
            // Без тями — без погляду; прокинувся — рахуємо швидкість заново (без ривка пози).
            _lastVisualPosition = transform.position;
        }

        void LateUpdate()
        {
            var state = _state.Value;
            bool hidden = _hidden.Value;
            foreach (var r in _renderers)
            {
                if (r != null && r.enabled == hidden) r.enabled = !hidden;
            }
            if (_rig == null) return;

            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            var velocity = (transform.position - _lastVisualPosition) / dt;
            _lastVisualPosition = transform.position;
            bool carried = _carrier.Value != NoClient;
            _rig.SetMotion(state == NpcState.KnockedOut || state == NpcState.Rescued ? Vector3.zero : velocity);
            var horizontal = new Vector3(velocity.x, 0f, velocity.z).magnitude;
            _rig.SetPose(state switch
            {
                NpcState.Fight => horizontal > 0.4f ? HumanPose.Run : HumanPose.Fight,
                NpcState.KnockedOut => carried ? HumanPose.Carried : HumanPose.KnockedOut,
                NpcState.Rescued => HumanPose.KnockedOut,
                _ => horizontal > 0.3f ? HumanPose.Walk : HumanPose.Cower,
            });

            Vector3? look = null;
            if ((state == NpcState.Cower || state == NpcState.Fight) && _focus.Value != NoClient && NetworkManager != null)
            {
                var player = NetworkManager.SpawnManager?.GetPlayerNetworkObject(_focus.Value);
                if (player != null && Vector3.Distance(player.transform.position, transform.position) < 8f)
                    look = player.transform.position + Vector3.up * 1.6f;
            }
            _rig.LookAt(look);
        }
    }
}

using FireDemo.Core;
using FireDemo.Electric;
using FireDemo.Fire;
using FireDemo.Health;
using FireDemo.Interaction;
using FireDemo.Rope;
using FireDemo.Tools;
using FireDemo.Water;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Hose
{
    /// <summary>
    /// Пожежний шланг у руках (важкий предмет, руки зайняті). Підключається до <see cref="HoseConnector"/>
    /// (E на гідранті / машині). ЛКМ перемикає наконечник — тримати кнопку не треба.
    /// Поки вода йде, росте напір (<see cref="HosePressure"/>); повний — гравця кидає, закрити
    /// наконечник не можна, лише відпустити (Q). Товариш (<see cref="HoseUser"/>) не дає напору рости.
    /// Відпущений відкритий шланг сервер «смикає» силами в межах рукава, доки вентиль не закриють.
    /// Струмінь, напір, кидки, політ — сервер; рукав і частинки кожна машина малює сама.
    /// Рукав — фізична мотузка (<see cref="RopeRunner"/>), кожна машина симулює сама: чіпляється за кути,
    /// стовпи, ящики; зачеплений — «коротшає» (<see cref="TryGetLeash"/>).
    /// </summary>
    public sealed class HoseTool : NetworkBehaviour, ITool, IToolGauge, IContinuousAimTool, ICheckpointState
    {
        const int PathPoints = 24;

        [SerializeField] HoseConfig _config;
        [Tooltip("Наконечник: forward — напрямок струменя.")]
        [SerializeField] Transform _nozzle;
        [Tooltip("Звідки на предметі виходить рукав.")]
        [SerializeField] Transform _tail;
        [Tooltip("Рукав (World space).")]
        [SerializeField] LineRenderer _line;
        [Tooltip("Частинки струменя — дитина наконечника (World simulation space).")]
        [SerializeField] ParticleSystem _particles;
        [SerializeField] PickupItem _pickup;
        [SerializeField] RopeConfig _rope;
        [Tooltip("Рукав можна схопити в будь-якій точці.")]
        [SerializeField] RopeHandle _handle;

        readonly NetworkVariable<NetworkBehaviourReference> _connector = new();
        readonly NetworkVariable<bool> _nozzleOpen = new();
        readonly NetworkVariable<bool> _flowing = new();
        readonly NetworkVariable<bool> _overpowered = new();
        readonly NetworkVariable<byte> _pressureValue = new();
        readonly NetworkVariable<ulong> _user = new(ulong.MaxValue);
        readonly NetworkVariable<Vector3> _aimDirection = new(Vector3.forward);

        readonly Vector3[] _points = new Vector3[PathPoints];

        // Сервер
        readonly HosePressure _pressure = new();
        ToolUseContext _context;
        float _nextTick;
        float _nextFling;
        Rigidbody _body;
        FireSystem _fire;
        PuddleSystem _puddles;
        ElectricSystem _electric;

        // Клієнт
        Camera _camera;

        // Усі машини: рукав.
        RopeRunner _hose;
        HoseConnector _ropeConnector;
        Vector3[] _pendingRope;

        /// <summary>Куди підключений (на будь-якій машині), або null.</summary>
        public HoseConnector Connector =>
            NetworkManager != null && _connector.Value.TryGet(out HoseConnector connector, NetworkManager) ? connector : null;

        public bool IsConnected => Connector != null;
        public bool IsOverpowered => _overpowered.Value;

        /// <summary>Вода йде з наконечника (будь-яка машина).</summary>
        public bool IsFlowing => _flowing.Value;

        /// <summary>Напір 0..1 (будь-яка машина).</summary>
        public float Pressure => HosePressure.Decode(_pressureValue.Value);

        /// <summary>Хто тримає (clientId), або <see cref="ulong.MaxValue"/>.</summary>
        public ulong User => _user.Value;

        void Awake()
        {
            _body = GetComponent<Rigidbody>();
            if (_body != null && _config != null) _body.maxAngularVelocity = Mathf.Max(_body.maxAngularVelocity, _config.LooseMaxAngularVelocity);
        }

        public override void OnNetworkSpawn()
        {
            // Струмінь малюється поверх вогню (див. WaterSorting).
            if (_particles != null) FireDemo.Water.WaterSorting.Apply(_particles);
            var context = NetworkManager.GetComponent<GameContext>();
            _camera = context != null ? context.MainCamera : null;
            _hose = new RopeRunner(_rope, _line != null ? _line.widthMultiplier * 0.5f : 0.1f, _config.HoseStiffness)
            {
                IgnoreExtentBelow = _config.IgnoreObstaclesBelow,
                SelfCollisionOverride = _config.SelfCollision,
            };
            if (_handle != null) _handle.Bind(_hose);

            if (IsServer)
            {
                var game = context != null ? context.GameState : null;
                if (game != null)
                {
                    _fire = game.GetComponent<FireSystem>();
                    _puddles = game.GetComponent<PuddleSystem>();
                    _electric = game.GetComponent<ElectricSystem>();
                }
                GameEvents.RoundReset += HandleRoundReset;
            }
            ApplyVisuals();
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer) GameEvents.RoundReset -= HandleRoundReset;
            if (_particles != null) _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (_line != null) _line.enabled = false;
            _flowLoop?.Release();
            _flowLoop = null;
            _hose?.Dispose();
            _hose = null;
        }

        /// <summary>
        /// Рукав як повідець (будь-яка машина): від точки <paramref name="pivot"/> лишилось <paramref name="remaining"/> м.
        /// Без зачепів — від гідранта / машини на всю довжину. false — не підключений.
        /// </summary>
        public bool TryGetLeash(out Vector3 pivot, out float remaining)
        {
            var connector = Connector;
            pivot = connector != null ? connector.Anchor : transform.position;
            remaining = _config.HoseLength;
            if (connector == null) return false;
            if (_config.LeashWrapsCorners && _hose != null && _hose.GetLeash(connector.Anchor, _config.HoseLength, out var wrapPivot, out float left))
            {
                pivot = wrapPivot;
                // Запас: зачеп за кут не смикає одразу — рукав ще трохи «підтягується» з-за кута.
                remaining = left + _config.LeashSlack;
            }
            return true;
        }

        // ---------- ITool (сервер) ----------

        public string UsageHint
        {
            get
            {
                var connector = Connector;
                if (connector == null) return "E on hydrant or fire truck — Connect hose";
                if (_overpowered.Value) return "Too much pressure! Q — Let go";
                string action = _nozzleOpen.Value ? "LMB — Close nozzle" : "LMB — Open nozzle";
                string valve = connector.IsValveOpen ? string.Empty : $" · {connector.DisplayName} valve closed";
                return $"{action}{valve}\nTeammate: E on you — help hold";
            }
        }

        public void Equip(ToolUseContext context)
        {
            _context = context;
            _user.Value = context.UserClientId;
            _nextFling = 0f;
        }

        // Наконечник лишається, як був: відпущений відкритий шланг «літає».
        public void Unequip() => _user.Value = ulong.MaxValue;

        public void PrimaryStart(ToolUseContext context)
        {
            AimUpdated(context);
            // Шланг переміг — закрити не вдається.
            if (!IsConnected || _pressure.Overpowered) return;
            _nozzleOpen.Value = !_nozzleOpen.Value;
        }

        public void PrimaryStop(ToolUseContext context) { }

        public void SecondaryStart(ToolUseContext context) { }

        public void SecondaryStop(ToolUseContext context) { }

        public void AimUpdated(ToolUseContext context)
        {
            _context = context;
            if (IsServer && (_aimDirection.Value - context.AimDirection).sqrMagnitude > 1e-4f)
                _aimDirection.Value = context.AimDirection;
        }

        // ---------- IToolGauge / IContinuousAimTool (будь-яка машина) ----------

        public bool TryGetGauge(out float value)
        {
            value = HosePressure.Decode(_pressureValue.Value);
            return IsConnected;
        }

        public bool WantsAim => _nozzleOpen.Value && IsConnected;

        /// <summary>[Server] Рукав підключили до гідранта / машини.</summary>
        public void ConnectTo(HoseConnector connector)
        {
            if (!IsServer || connector == null) return;
            _connector.Value = new NetworkBehaviourReference(connector);
        }

        /// <summary>[Server] Рукав від'єднали: шланг знову звичайний предмет, напір скинуто.</summary>
        public void Disconnect()
        {
            if (!IsServer) return;
            _connector.Value = default;
            _pressure.Reset();
            _pressureValue.Value = 0;
            _overpowered.Value = false;
        }

        // ---------- Цикл ----------

        void Update()
        {
            if (!IsSpawned || !IsServer) return;
            ServerTick(Time.deltaTime);
        }

        void FixedUpdate()
        {
            if (!IsSpawned) return;
            StepHose(Time.fixedDeltaTime);
            if (IsServer) ServerLoosePhysics();
        }

        // Рукав симулює кожна машина: від патрубка до хвоста шланга.
        void StepHose(float dt)
        {
            if (_hose == null || _tail == null) return;
            var connector = Connector;
            if (connector == null)
            {
                _ropeConnector = null;
                _hose.Clear();
                return;
            }
            if (_ropeConnector != connector)
            {
                _ropeConnector = connector;
                _hose.SetIgnore(connector.transform, transform);
            }
            if (_pendingRope != null)
            {
                _hose.Simulation.SetPoints(_pendingRope);
                _pendingRope = null;
            }
            _hose.Step(connector.Outlet, _tail.position, _config.HoseLength, dt);
        }

        void LateUpdate()
        {
            if (!IsSpawned) return;
            ApplyVisuals();
            ApplySound();
        }

        ISoundLoop _flowLoop;

        // Шум струменя: що більший напір, то гучніше й вище.
        void ApplySound()
        {
            bool on = _flowing.Value;
            if (_flowLoop == null)
            {
                if (!on) return;
                _flowLoop = this.Sounds().StartLoopOrNull(SoundId.HoseLoop, _particles != null ? _particles.transform : transform);
                if (_flowLoop == null) return;
            }
            float pressure = Pressure;
            _flowLoop.Volume = on ? Mathf.Lerp(0.55f, 1f, pressure) : 0f;
            _flowLoop.Pitch = Mathf.Lerp(0.85f, 1.2f, pressure);
        }

        // ================= Сервер =================

        void ServerTick(float dt)
        {
            var connector = Connector;
            bool flowing = connector != null && connector.IsValveOpen && _nozzleOpen.Value;
            if (_flowing.Value != flowing) _flowing.Value = flowing;

            var holder = HolderObject();
            var health = holder != null ? holder.GetComponent<PlayerHealth>() : null;
            bool helped = holder != null && IsHelped(holder);

            bool wasOverpowered = _pressure.Overpowered;
            bool overpowered = _pressure.Step(flowing, helped, dt, _config.PressureFillSeconds,
                _config.PressureDecaySeconds, _config.ControlRegainLevel);
            if (overpowered != wasOverpowered)
                Debug.Log($"[Hose] {(overpowered ? "Pressure overpowered the hose" : "Hose under control again")}");
            if (_overpowered.Value != overpowered) _overpowered.Value = overpowered;
            byte encoded = HosePressure.Encode(_pressure.Value);
            if (_pressureValue.Value != encoded) _pressureValue.Value = encoded;

            if (overpowered && health != null && Time.time >= _nextFling)
            {
                _nextFling = Time.time + _config.FlingInterval;
                Fling(health, connector);
            }

            if (!flowing || Time.time < _nextTick) return;
            _nextTick = Time.time + _config.TickInterval;
            Stream(holder, health, overpowered, _config.TickInterval);
        }

        // Струмінь: охолодження вогню, калюжі, удар струмом тому, хто тримає.
        void Stream(NetworkObject holder, PlayerHealth health, bool overpowered, float dt)
        {
            // У руках і під контролем — куди дивиться гравець; інакше — куди дивиться наконечник.
            bool aimed = holder != null && !overpowered;
            var origin = aimed ? _context.AimOrigin : _nozzle.position;
            var direction = aimed ? _context.AimDirection : _nozzle.forward;
            var ignore = holder != null ? holder.transform : transform;
            // Краплі — із самого наконечника (не з камери), куди б'є струмінь.
            var flow = new StreamFlow
            {
                Nozzle = _nozzle.position,
                Velocity = direction * _config.StreamSpeed,
                Water = _config.WaterPerSecond * dt,
                Duration = dt,
                Spread = _config.StreamSpread,
            };
            var stream = HoseWater.Pour(_fire, _puddles, ignore, origin, direction, _config.Range,
                _config.CoolingRadius, _config.CoolingPerSecond * dt, flow);

            if (_config.ConductsElectricity && _electric != null && health != null)
            {
                if (!_electric.TryShockFromElectricalFire(health, stream.Cooling, dt, stream.End) && stream.HasHit)
                    _electric.TryShockFromWaterStream(health, stream.Floor, dt);
            }
        }

        // Шланг переміг: тримаємо гравця в нокдауні (таймер подовжується); волочить і крутить тіло власник
        // (HoseUser як IRagdollForce) — рух owner-authoritative.
        void Fling(PlayerHealth health, HoseConnector connector)
        {
            health.Knock(Vector3.up * _config.FlingImpulse, _config.FlingKnockSeconds);
        }

        // Відпущений шланг: реактивна сила струменя, смикання і рукав, що не пускає далі.
        void ServerLoosePhysics()
        {
            if (_pickup.IsHeld || _body == null || _body.isKinematic) return;
            var connector = Connector;
            if (connector == null) return;

            if (_flowing.Value)
            {
                // Напір росте й без власника: що довше ллється — то дикіше.
                float power = 0.7f + 0.3f * _pressure.Value;
                var forward = _nozzle.forward;
                _body.AddForceAtPosition(-forward * _config.LooseThrust * power, _nozzle.position);
                _body.AddForce(Random.insideUnitSphere * _config.LooseJitter * power);

                // Хльостання: вісь крутного моменту плавно обертається навколо наконечника (шум Перліна),
                // тож шланг б'є дугами з боку в бік, а не дрижить на місці.
                float t = Time.time * _config.LooseWhipFrequency;
                float angle = Mathf.PerlinNoise(t, NetworkObjectId * 0.37f) * Mathf.PI * 4f;
                var side = Vector3.Cross(forward, Vector3.up);
                if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(forward, Vector3.right);
                side.Normalize();
                var up = Vector3.Cross(side, forward);
                var axis = side * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                _body.AddTorque(axis * _config.LooseWhipTorque * power);

                // Ривки: шум вище порогу — короткий сильний удар моментом у бік поточного хльостання.
                float spike = Mathf.PerlinNoise(Time.time * _config.LooseYankFrequency, NetworkObjectId * 0.53f + 9f);
                if (spike > _config.LooseYankThreshold)
                {
                    float yank = (spike - _config.LooseYankThreshold) / (1f - _config.LooseYankThreshold);
                    _body.AddTorque(axis * _config.LooseYankTorque * yank * power);
                }
                // Обертання навколо власної осі — рукав скручується.
                _body.AddTorque(forward * _config.LooseRollTorque * (Mathf.PerlinNoise(t * 0.5f, 3.3f) * 2f - 1f) * power);

                // Підкидає: шланг злітає й гупає об землю.
                float lift = Mathf.PerlinNoise(NetworkObjectId * 0.71f, t * 1.7f);
                if (lift > 0.55f) _body.AddForceAtPosition(Vector3.up * _config.LooseLift * power * (lift - 0.55f) / 0.45f, _nozzle.position);
            }
            var velocity = _body.linearVelocity;
            TryGetLeash(out var pivot, out float remaining);
            var constrained = HoseLeash.ConstrainVelocity(pivot, remaining, _body.position, velocity);
            // Присвоюємо лише за потреби — інакше тіло ніколи не засне.
            if (constrained != velocity) _body.linearVelocity = constrained;
        }

        NetworkObject HolderObject()
        {
            if (_user.Value == ulong.MaxValue || !_pickup.IsHeld) return null;
            return NetworkManager.ConnectedClients.TryGetValue(_user.Value, out var client) ? client.PlayerObject : null;
        }

        // Хтось із гравців допомагає тримати саме цього.
        bool IsHelped(NetworkObject holder)
        {
            var holderUser = holder.GetComponent<HoseUser>();
            if (holderUser == null) return false;
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                if (client.PlayerObject == null || client.PlayerObject == holder) continue;
                var helper = client.PlayerObject.GetComponent<HoseUser>();
                if (helper != null && helper.HelpTarget == holderUser) return true;
            }
            return false;
        }

        // ---------- Чекпойнт (сервер) ----------

        sealed record Checkpoint(bool Nozzle, float Pressure, bool Overpowered, Vector3 Aim, Vector3[] Rope);

        public object CaptureCheckpoint() => new Checkpoint(_nozzleOpen.Value, _pressure.Value, _pressure.Overpowered,
            _aimDirection.Value, IsConnected && _hose != null ? _hose.Simulation.CopyPoints() : System.Array.Empty<Vector3>());

        // Підключення повертає HoseConnector.
        public void RestoreCheckpoint(object state, CheckpointContext context)
        {
            var s = (Checkpoint)state;
            _nozzleOpen.Value = s.Nozzle;
            _pressure.Restore(s.Pressure, s.Overpowered);
            _pressureValue.Value = HosePressure.Encode(s.Pressure);
            _overpowered.Value = s.Overpowered;
            _aimDirection.Value = s.Aim;
            _nextFling = 0f;
            LayRopeRpc(s.Rope);
        }

        // Рукав кожна машина симулює сама — кладемо його, як лежав, а не прямою крізь стіни й перекриття.
        [Rpc(SendTo.Everyone)]
        void LayRopeRpc(Vector3[] points) => _pendingRope = points;

        void HandleRoundReset()
        {
            _connector.Value = default;
            _nozzleOpen.Value = false;
            _flowing.Value = false;
            _pressure.Reset();
            _pressureValue.Value = 0;
            _overpowered.Value = false;
        }

        // ================= Усі машини =================

        void ApplyVisuals()
        {
            DrawHose();
            ApplyParticles();
        }

        void DrawHose()
        {
            if (_line == null || _tail == null) return;
            if (!_line.enabled) _line.enabled = true;
            var connector = Connector;
            var tail = _tail.position;
            if (connector != null)
            {
                // Фізичний рукав; до першого кроку симуляції — параболою.
                if (_hose != null && _hose.Draw(_line, connector.Outlet, tail)) return;
                HoseLeash.FillPath(connector.Outlet, tail, _config.HoseLength, connector.Anchor.y + 0.04f, _points);
            }
            else
            {
                // Не підключений: короткий хвіст звисає позаду.
                var end = tail - transform.forward * 0.3f + Vector3.down * 0.45f;
                HoseLeash.FillPath(tail, end, 0.9f, float.MinValue, _points);
            }
            // Трубою, як і фізичний рукав.
            _hose?.DrawPoints(_line, _points, PathPoints);
        }

        // Частинки: у власника під контролем — за камерою, в інших — за прицілом із сервера;
        // шланг переміг або відпущений — куди дивиться наконечник.
        void ApplyParticles()
        {
            if (_particles == null) return;
            if (_flowing.Value)
            {
                bool held = _user.Value != ulong.MaxValue && !_overpowered.Value;
                bool mine = held && _user.Value == NetworkManager.LocalClientId && _camera != null;
                var direction = mine ? _camera.transform.forward : held ? _aimDirection.Value : _nozzle.forward;
                if (direction.sqrMagnitude > 1e-4f) _particles.transform.rotation = Quaternion.LookRotation(direction);
                if (!_particles.isEmitting) _particles.Play(true);
            }
            else if (_particles.isEmitting)
            {
                _particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }
}

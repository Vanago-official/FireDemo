using FireDemo.Core;
using FireDemo.Electric;
using FireDemo.Fire;
using FireDemo.Health;
using FireDemo.Tools;
using FireDemo.Water;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Extinguish
{
    /// <summary>
    /// Спрей у руках: пульверизатор, водяний або пінний вогнегасник (різниця — у <see cref="SprayConfig"/>).
    /// ЛКМ (утримання) — розпилювати. Якщо інструмент заряджається і приціл на джерелі води
    /// (<see cref="WaterSource"/>) — ЛКМ набирає воду замість розпилення.
    /// Сервер рахує струмінь (охолодження вогню, краплі води чи піни з сопла, удар струмом) і заряд;
    /// клієнти малюють частинки за станом <c>_spraying</c> і напрямком прицілу.
    /// </summary>
    public sealed class SprayTool : NetworkBehaviour, ITool, ICheckpointState
    {
        [SerializeField] SprayConfig _config;
        [Tooltip("Частинки струменя біля сопла (World simulation space).")]
        [SerializeField] ParticleSystem _particles;

        readonly NetworkVariable<bool> _spraying = new();
        readonly NetworkVariable<byte> _charge = new(255);
        readonly NetworkVariable<ulong> _user = new(ulong.MaxValue);
        readonly NetworkVariable<Vector3> _aimDirection = new(Vector3.forward);

        // Сервер
        SprayCharge _state;
        bool _primaryHeld;
        bool _refilling;
        ToolUseContext _context;
        float _nextTick;
        FireSystem _fire;
        PuddleSystem _puddles;
        PuddleSystem _foam;
        ElectricSystem _electric;

        // Клієнт
        Camera _camera;
        Rigidbody _body;

        public string UsageHint
        {
            get
            {
                int percent = Mathf.RoundToInt(SprayCharge.Decode(_charge.Value) * 100f);
                if (_config != null && _config.Refillable)
                    return $"LMB — Spray · {percent}%\nLMB at tap / well / pond — Refill";
                return percent > 0 ? $"LMB — Spray · {percent}%" : "Empty";
            }
        }

        public override void OnNetworkSpawn()
        {
            var context = NetworkManager.GetComponent<GameContext>();
            // Струмінь малюється поверх вогню (див. WaterSorting).
            if (_particles != null) FireDemo.Water.WaterSorting.Apply(_particles);
            _camera = context != null ? context.MainCamera : null;
            _body = GetComponent<Rigidbody>();

            if (IsServer)
            {
                // Системи гри лежать на одному об'єкті з ігровим циклом.
                var game = context != null ? context.GameState : null;
                if (game != null)
                {
                    _fire = game.GetComponent<FireSystem>();
                    _puddles = PuddleSystem.Find(game.gameObject, FluidKind.Water);
                    _foam = PuddleSystem.Find(game.gameObject, FluidKind.Foam);
                    _electric = game.GetComponent<ElectricSystem>();
                }
                float capacity = SprayCharge.RollCapacity(_config.Capacity, _config.CapacitySpread, Random.value);
                _state = new SprayCharge(capacity);
                _charge.Value = SprayCharge.Encode(_state.Fraction);
            }
            ApplyVfx();
        }

        public override void OnNetworkDespawn()
        {
            if (_particles != null) _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _sprayLoop?.Release();
            _sprayLoop = null;
        }

        // ---------- ITool (сервер) ----------

        public void Equip(ToolUseContext context)
        {
            _context = context;
            _user.Value = context.UserClientId;
        }

        public void Unequip()
        {
            _primaryHeld = false;
            _refilling = false;
            _spraying.Value = false;
            _user.Value = ulong.MaxValue;
        }

        public void PrimaryStart(ToolUseContext context)
        {
            AimUpdated(context);
            _primaryHeld = true;
            _nextTick = 0f;
        }

        public void PrimaryStop(ToolUseContext context)
        {
            _primaryHeld = false;
            _refilling = false;
            _spraying.Value = false;
        }

        public void SecondaryStart(ToolUseContext context) { }

        public void SecondaryStop(ToolUseContext context) { }

        public void AimUpdated(ToolUseContext context)
        {
            _context = context;
            if (IsServer && (_aimDirection.Value - context.AimDirection).sqrMagnitude > 1e-4f)
                _aimDirection.Value = context.AimDirection;
        }

        // ---------- Цикл ----------

        void Update()
        {
            if (!IsSpawned) return;
            if (IsServer) ServerTick();
        }

        void LateUpdate()
        {
            if (!IsSpawned) return;
            ApplyVfx();
            ApplySound();
        }

        // ================= Сервер =================

        void ServerTick()
        {
            if (!_primaryHeld || Time.time < _nextTick) return;
            float dt = _config.TickInterval;
            _nextTick = Time.time + dt;

            var user = UserObject();
            var origin = _context.AimOrigin;
            var direction = _context.AimDirection;
            bool hasHit = PhysicsQueries.RaycastIgnoring(user != null ? user.transform : null, origin, direction,
                _config.Range, out var hit);

            var health = user != null ? user.GetComponent<PlayerHealth>() : null;
            var waterSource = hasHit ? WaterSource.Of(hit.collider) : null;

            // Набір води: приціл на джерелі, достатньо близько. Джерело під струмом — удар.
            if (_config.Refillable && waterSource != null && hit.distance <= _config.RefillReach)
            {
                if (!_refilling) Debug.Log($"[Extinguish] {name} refilling from {waterSource.DisplayName}");
                _refilling = true;
                _spraying.Value = false;
                if (_electric != null && health != null && _electric.IsElectrified(waterSource))
                {
                    _electric.Shock(health, hit.point);
                    return;
                }
                _state.Refill(_config.RefillPerSecond * dt);
                PublishCharge();
                return;
            }
            _refilling = false;

            float used = _state.Consume(dt);
            _spraying.Value = used > 0f;
            PublishCharge();
            if (used <= 0f) return;

            var end = hasHit ? hit.point : origin + direction * _config.Range;
            var result = Cool(origin, end, used);
            if (_fire != null) _fire.ReportAgent(origin, end, _config.CoolingRadius, Agent);

            // Вода й піна — краплі рідини із сопла: летять дугою, б'ються об стіни й гравців, стікають у калюжу.
            var nozzle = _particles != null ? _particles.transform.position : origin;
            var velocity = direction * _config.StreamSpeed;
            if (_config.WaterPerSecond > 0f && _puddles != null)
                _puddles.EmitStream(nozzle, velocity, _config.WaterPerSecond * used, dt, _config.StreamSpread);
            if (_config.FoamPerSecond > 0f && _foam != null)
                _foam.EmitStream(nozzle, velocity, _config.FoamPerSecond * used, dt, _config.StreamSpread);

            // Куди дістав струмінь (для удару струмом з наелектризованої води).
            var floor = end;
            if (hasHit)
            {
                if (waterSource != null) floor = hit.point;
                else if (!TryFindFloor(hit, out floor)) floor = end;
            }

            // Вода проводить струм: електричний вогонь або наелектризована вода на кінці струменя.
            if (_config.ConductsElectricity && _electric != null && health != null)
            {
                if (!_electric.TryShockFromElectricalFire(health, result, used, end) && hasHit)
                    _electric.TryShockFromWaterStream(health, floor, used);
            }
        }

        /// <summary>
        /// Охолодити перший вогонь, повз який проходить струмінь (вузли на підлозі, а приціл
        /// зазвичай у полум'я або стіну за ним); якщо такого немає — точку, куди дістав струмінь.
        /// </summary>
        // Піна в заряді — піна; вода — вода; ні того, ні іншого — порошок.
        CoolingAgent Agent => _config.FoamPerSecond > 0f ? CoolingAgent.Foam
            : _config.WaterPerSecond > 0f ? CoolingAgent.Water : CoolingAgent.Powder;

        CoolingResult Cool(Vector3 origin, Vector3 end, float seconds)
        {
            if (_fire == null) return default;
            float radius = _config.CoolingRadius;
            var point = end;
            float bestAlong = float.MaxValue;
            for (int i = 0; i < _fire.NodeCount; i++)
            {
                if (_fire.GetNodeState(i, out _) != FireNodeState.Burning) continue;
                if (!SprayMath.PassesNear(origin, end, _fire.NodePosition(i), radius, out float along, out var closest)) continue;
                if (along >= bestAlong) continue;
                bestAlong = along;
                point = closest;
            }
            return _fire.ApplyCooling(point, radius, _config.CoolingPerSecond * seconds, Agent);
        }

        // Вода падає на підлогу під точкою влучання. Також використовує шланг.
        internal static bool TryFindFloor(RaycastHit hit, out Vector3 floor)
        {
            if (hit.normal.y > 0.6f)
            {
                floor = hit.point;
                return true;
            }
            var start = hit.point + hit.normal * 0.1f;
            if (Physics.Raycast(start, Vector3.down, out var down, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                floor = down.point;
                return true;
            }
            floor = default;
            return false;
        }

        // ---------- Чекпойнт (сервер) ----------

        public object CaptureCheckpoint() => (_state.Capacity, _state.Amount);

        public void RestoreCheckpoint(object state, CheckpointContext context)
        {
            var (capacity, amount) = ((float, float))state;
            _state = new SprayCharge(capacity, full: false);
            _state.Refill(amount);
            _primaryHeld = false;
            _refilling = false;
            _spraying.Value = false;
            PublishCharge();
        }

        // ================= Тріскання =================

        // [Server] Сильний удар (кинули, впав, хтось влетів) — балон може тріснути: увесь залишок виходить разом.
        void OnCollisionEnter(Collision collision)
        {
            if (!IsServer || !IsSpawned || _state == null || _config.BurstImpulse <= 0f || _state.IsEmpty) return;
            float impulse = collision.impulse.magnitude;
            if (impulse < 1e-3f && _body != null) impulse = _body.mass * collision.relativeVelocity.magnitude;
            if (impulse < _config.BurstImpulse || Random.value >= _config.BurstChance) return;
            Burst(collision.contactCount > 0 ? collision.GetContact(0).point : transform.position);
        }

        void Burst(Vector3 point)
        {
            float amount = _state.Consume(_state.Amount);
            PublishCharge();
            Debug.Log($"[Extinguish] {name} burst at {point} ({amount:0.0} s of charge)");

            if (_fire != null)
            {
                _fire.ApplyCooling(point, _config.BurstRadius, _config.CoolingPerSecond * amount * _config.BurstCoolingMultiplier, Agent);
                _fire.ReportAgent(point, point, _config.BurstRadius, Agent);
            }
            // Залишок води вибухає з балона на всі боки й падає, де впаде.
            if (_config.WaterPerSecond > 0f && _puddles != null)
                _puddles.PourWater(point + Vector3.up * 0.1f, Vector3.up * 2.5f, _config.WaterPerSecond * amount);
            if (_config.FoamPerSecond > 0f && _foam != null)
                _foam.PourWater(point + Vector3.up * 0.1f, Vector3.up * 2.5f, _config.FoamPerSecond * amount);

            // Балон відлітає, як ракета.
            if (_body != null && !_body.isKinematic)
            {
                _body.AddForce((Random.onUnitSphere + Vector3.up * 0.5f).normalized * _config.BurstKick, ForceMode.VelocityChange);
                _body.AddTorque(Random.insideUnitSphere * 15f, ForceMode.VelocityChange);
            }
            BurstRpc(point);
        }

        // Бризки води / піни на всі боки — кожна машина випускає сама.
        [Rpc(SendTo.Everyone)]
        void BurstRpc(Vector3 point)
        {
            this.PlaySound(SoundId.CanisterBurst, point);
            if (_particles == null) return;
            float speed = _particles.main.startSpeed.constantMax;
            var emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < 60; i++)
            {
                emit.position = point;
                emit.velocity = Random.onUnitSphere * speed * Random.Range(0.3f, 1f);
                _particles.Emit(emit, 1);
            }
        }

        NetworkObject UserObject() =>
            NetworkManager.ConnectedClients.TryGetValue(_context.UserClientId, out var client) ? client.PlayerObject : null;

        void PublishCharge()
        {
            byte value = SprayCharge.Encode(_state.Fraction);
            if (_charge.Value != value) _charge.Value = value;
        }

        // ================= Клієнти =================

        ISoundLoop _sprayLoop;

        // Шипіння струменя: петля створюється з першим пуском і живе, поки предмет у грі.
        void ApplySound()
        {
            bool on = _spraying.Value;
            if (_sprayLoop == null)
            {
                if (!on) return;
                var id = Agent == CoolingAgent.Powder ? SoundId.PowderSprayLoop : SoundId.WaterSprayLoop;
                _sprayLoop = this.Sounds().StartLoopOrNull(id, _particles != null ? _particles.transform : transform);
                if (_sprayLoop == null) return;
                // Піна — густіша, нижче.
                _sprayLoop.Pitch = Agent == CoolingAgent.Foam ? 0.8f : 1f;
            }
            _sprayLoop.Volume = on ? 1f : 0f;
        }

        // Частинки: у того, хто тримає, — за камерою (без затримки), в інших — за прицілом із сервера.
        void ApplyVfx()
        {
            if (_particles == null) return;
            bool on = _spraying.Value;
            if (on)
            {
                bool mine = _user.Value == NetworkManager.LocalClientId && _camera != null;
                var direction = mine ? _camera.transform.forward : _aimDirection.Value;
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

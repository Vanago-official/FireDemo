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
    public enum BucketContent : byte { Empty, Water, Sand }

    /// <summary>
    /// Відро: порожнє + ЛКМ на джерелі води (<see cref="WaterSource"/>) — набирає за <see cref="BucketConfig.FillTime"/>,
    /// на пісочниці (<see cref="SandSource"/>) — одразу, одним кліком; повне + ЛКМ —
    /// вихлюп дугою. Сервер рахує набір, точку падіння, гасіння, калюжу й удар струмом;
    /// бризки кожна машина малює сама з RPC (початок і швидкість дуги).
    /// Анімація (лише візуал, кожна машина сама): вихлюп — за <c>SplashStartRpc</c> (вода вилітає на
    /// <see cref="BucketRules.SplashMoment"/>), зачерпування — коли вміст з порожнього став повним, хлюпання —
    /// поки повне відро несуть. Анімується створений у рантаймі pivot з візуальними дітьми; корінь не чіпаємо
    /// (його позу в руках задає PickupItem).
    /// </summary>
    public sealed class BucketTool : NetworkBehaviour, ITool, FireDemo.Interaction.IHandGrip, ICheckpointState
    {
        const int MaxPathPoints = 64;
        const int SplashParticles = 40;

        [SerializeField] BucketConfig _config;
        [Tooltip("Диск усередині відра: видно, що набрано.")]
        [SerializeField] Renderer _contentRenderer;
        [SerializeField] Material _waterMaterial;
        [SerializeField] Material _sandMaterial;
        [Tooltip("Бризки води / піску (World simulation space).")]
        [SerializeField] ParticleSystem _waterSplash;
        [SerializeField] ParticleSystem _sandSplash;

        readonly NetworkVariable<BucketContent> _content = new();

        // Сервер
        readonly Vector3[] _path = new Vector3[MaxPathPoints];
        ToolUseContext _context;
        bool _primaryHeld;
        BucketContent _filling;
        float _fillDone;
        float _pendingSplashAt = float.PositiveInfinity;
        FireSystem _fire;
        PuddleSystem _puddles;
        ElectricSystem _electric;

        // Усі машини: анімація
        Transform _pivot;
        FireDemo.Interaction.PickupItem _pickup;
        float _splashStart = float.NegativeInfinity, _scoopStart = float.NegativeInfinity;
        Vector3 _lastPosition, _lastVelocity;
        Vector2 _sloshTilt, _sloshVelocity;
        bool _hasLastPosition;

        public string UsageHint => _content.Value switch
        {
            BucketContent.Water => "LMB — Splash water",
            BucketContent.Sand => "LMB — Throw sand",
            _ => "Hold LMB at tap / pond — Fill water; LMB at sand — Fill sand",
        };

        void Awake()
        {
            _pickup = GetComponent<FireDemo.Interaction.PickupItem>();
            // Pivot для анімації: візуальні діти (не частинки) переїжджають під нього, у спокої — та сама поза.
            var pivot = new GameObject("AnimPivot").transform;
            pivot.SetParent(transform, false);
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i);
                if (child == pivot || child.GetComponent<ParticleSystem>() != null || child.GetComponent<NetworkObject>() != null) continue;
                child.SetParent(pivot, false);
            }
            _pivot = pivot;
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                var context = NetworkManager.GetComponent<GameContext>();
                var game = context != null ? context.GameState : null;
                if (game != null)
                {
                    _fire = game.GetComponent<FireSystem>();
                    _puddles = game.GetComponent<PuddleSystem>();
                    _electric = game.GetComponent<ElectricSystem>();
                }
            }
            float gravity = _config.Gravity / Mathf.Abs(Physics.gravity.y);
            SetGravity(_waterSplash, gravity);
            SetGravity(_sandSplash, gravity);
            _content.OnValueChanged += HandleContentChanged;
            ApplyContent(_content.Value);
        }

        public override void OnNetworkDespawn()
        {
            _content.OnValueChanged -= HandleContentChanged;
        }

        // ---------- Чекпойнт (сервер) ----------

        public object CaptureCheckpoint() => _content.Value;

        public void RestoreCheckpoint(object state, CheckpointContext context)
        {
            _content.Value = (BucketContent)state;
            _primaryHeld = false;
            _filling = BucketContent.Empty;
            _fillDone = 0f;
            _pendingSplashAt = float.PositiveInfinity;
        }

        // ---------- ITool (сервер) ----------

        public void Equip(ToolUseContext context) => _context = context;

        public void Unequip()
        {
            _primaryHeld = false;
            _filling = BucketContent.Empty;
        }

        public void PrimaryStart(ToolUseContext context)
        {
            _context = context;
            _primaryHeld = true;
            if (_content.Value != BucketContent.Empty)
            {
                if (_pendingSplashAt < float.PositiveInfinity) return;
                // Спершу замах — вода вилітає, коли відро на анімації перекидається.
                SplashStartRpc();
                _pendingSplashAt = Time.time + _config.SplashAnimDuration * BucketRules.SplashMoment;
                // Одне натискання — одна дія: не починаємо одразу набирати знову.
                _primaryHeld = false;
                return;
            }
            TryStartFill();
        }

        public void PrimaryStop(ToolUseContext context)
        {
            _primaryHeld = false;
            _filling = BucketContent.Empty;
        }

        public void SecondaryStart(ToolUseContext context) { }

        public void SecondaryStop(ToolUseContext context) { }

        public void AimUpdated(ToolUseContext context) => _context = context;

        void Update()
        {
            UpdatePose();
            if (!IsSpawned || !IsServer) return;
            if (Time.time >= _pendingSplashAt)
            {
                _pendingSplashAt = float.PositiveInfinity;
                // Встиг кинути чи впустити — вихлюпу немає.
                if (_content.Value != BucketContent.Empty && _pickup != null && _pickup.IsHeld) Splash();
            }
            if (!_primaryHeld || _content.Value != BucketContent.Empty) return;
            // Тримає ЛКМ, але ще не набирає (відвернувся від джерела) — пробуємо знову.
            if (_filling == BucketContent.Empty)
            {
                TryStartFill();
                return;
            }
            if (Time.time < _fillDone) return;
            // Перевіряємо, що досі цілиться в те саме джерело.
            if (AimedSource(out _, out _) == _filling)
            {
                _content.Value = _filling;
                Debug.Log($"[Extinguish] {name} filled with {_filling}");
            }
            _filling = BucketContent.Empty;
        }

        // ================= Сервер =================

        void TryStartFill()
        {
            var kind = AimedSource(out var water, out var hit);
            if (kind == BucketContent.Empty) return;
            if (water != null && _electric != null && _electric.IsElectrified(water))
            {
                var health = UserHealth();
                if (health != null) _electric.Shock(health, hit.point);
                _primaryHeld = false;
                return;
            }
            // Пісок — одним кліком, без утримання.
            if (kind == BucketContent.Sand)
            {
                _content.Value = BucketContent.Sand;
                _primaryHeld = false;
                Debug.Log($"[Extinguish] {name} filled with Sand");
                return;
            }
            _filling = kind;
            _fillDone = Time.time + _config.FillTime;
        }

        /// <summary>У що цілиться гравець у межах досяжності: вода, пісок або нічого.</summary>
        BucketContent AimedSource(out WaterSource water, out RaycastHit hit)
        {
            water = null;
            var user = UserObject();
            if (!PhysicsQueries.RaycastIgnoring(user != null ? user.transform : null, _context.AimOrigin,
                    _context.AimDirection, _config.Reach, out hit))
                return BucketContent.Empty;
            water = WaterSource.Of(hit.collider);
            if (water != null) return BucketContent.Water;
            return SandSource.Of(hit.collider) != null ? BucketContent.Sand : BucketContent.Empty;
        }

        void Splash()
        {
            var kind = _content.Value;
            _content.Value = BucketContent.Empty;

            var user = UserObject();
            var origin = _context.AimOrigin + _context.AimDirection * 0.4f;
            var velocity = _context.AimDirection * _config.ThrowSpeed + Vector3.up * _config.ThrowUp;
            SplashRpc(origin, velocity, kind);

            bool landed = FindLanding(user != null ? user.transform : null, origin, velocity, out var landing, out var hit);
            Debug.Log($"[Extinguish] {name} splashed {kind}");

            bool water = kind == BucketContent.Water;
            float radius = water ? _config.WaterRadius : _config.SandRadius;
            float cooling = water ? _config.WaterCooling : _config.SandCooling;
            var result = _fire != null ? _fire.ApplyCooling(landing, radius, cooling, water ? CoolingAgent.Water : CoolingAgent.Sand) : default;
            if (_fire != null) _fire.ReportAgent(landing, landing, radius, water ? CoolingAgent.Water : CoolingAgent.Sand);
            if (!water) return;

            // Вода у водойму (ставок, колодязь) калюжі не робить.
            bool intoSource = landed && WaterSource.Of(hit.collider) != null;
            if (!intoSource && _puddles != null && TryFindFloor(landing, out var floor))
                // Вода падає хвилею й біжить далі в бік вихлюпу.
                _puddles.AddWater(floor, _config.WaterVolume, Vector3.ProjectOnPlane(velocity, Vector3.up) * 0.5f);

            var health = UserHealth();
            if (_electric != null && health != null)
            {
                float exposure = _config.ShockExposureSeconds;
                if (!_electric.TryShockFromElectricalFire(health, result, exposure, landing))
                    _electric.TryShockFromWaterStream(health, landing, exposure);
            }
        }

        /// <summary>Перша перешкода на дузі; якщо дуга нікуди не влучила — її кінець.</summary>
        bool FindLanding(Transform ignore, Vector3 origin, Vector3 velocity, out Vector3 landing, out RaycastHit hit)
        {
            int count = SplashPath.Sample(origin, velocity, _config.Gravity, _config.PathStep, _config.MaxFlightTime, _path);
            for (int i = 1; i < count; i++)
            {
                var segment = _path[i] - _path[i - 1];
                float length = segment.magnitude;
                if (length < 1e-4f) continue;
                if (PhysicsQueries.RaycastIgnoring(ignore, _path[i - 1], segment / length, length, out hit))
                {
                    landing = hit.point;
                    return true;
                }
            }
            hit = default;
            landing = count > 0 ? _path[count - 1] : origin;
            return false;
        }

        static bool TryFindFloor(Vector3 point, out Vector3 floor)
        {
            if (Physics.Raycast(point + Vector3.up * 0.1f, Vector3.down, out var down, 4f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                floor = down.point;
                return true;
            }
            floor = default;
            return false;
        }

        NetworkObject UserObject() =>
            NetworkManager.ConnectedClients.TryGetValue(_context.UserClientId, out var client) ? client.PlayerObject : null;

        PlayerHealth UserHealth()
        {
            var user = UserObject();
            return user != null ? user.GetComponent<PlayerHealth>() : null;
        }

        // ================= Усі машини =================

        [Rpc(SendTo.ClientsAndHost)]
        void SplashStartRpc()
        {
            _splashStart = Time.time;
            _scoopStart = float.NegativeInfinity;
        }

        [Rpc(SendTo.ClientsAndHost)]
        void SplashRpc(Vector3 origin, Vector3 velocity, BucketContent kind)
        {
            this.PlaySound(kind == BucketContent.Sand ? SoundId.SandSplash : SoundId.BucketSplash, origin);
            var system = kind == BucketContent.Sand ? _sandSplash : _waterSplash;
            if (system == null) return;
            var emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < SplashParticles; i++)
            {
                emit.position = origin + Random.insideUnitSphere * 0.1f;
                emit.velocity = velocity * Random.Range(0.75f, 1.1f) + Random.insideUnitSphere * 1.2f;
                system.Emit(emit, 1);
            }
        }

        void HandleContentChanged(BucketContent previous, BucketContent current)
        {
            ApplyContent(current);
            // Набрали — хлюп води чи шурхіт піску.
            if (previous == BucketContent.Empty && current != BucketContent.Empty)
            {
                this.PlaySound(current == BucketContent.Sand ? SoundId.SandSplash : SoundId.WaterDrip, transform.position, 0.6f);
                // Зачерпнули: анімація набору і поштовх хлюпання.
                _scoopStart = Time.time;
                _sloshVelocity += new Vector2(-60f, 25f);
            }
        }

        void ApplyContent(BucketContent content)
        {
            if (_contentRenderer == null) return;
            _contentRenderer.enabled = content != BucketContent.Empty;
            if (content == BucketContent.Water && _waterMaterial != null) _contentRenderer.sharedMaterial = _waterMaterial;
            else if (content == BucketContent.Sand && _sandMaterial != null) _contentRenderer.sharedMaterial = _sandMaterial;
        }

        // Обидві руки на дужці (локально в pivot).
        static readonly Vector3 RightGrip = new(0.07f, 0.2f, 0f), LeftGrip = new(-0.07f, 0.2f, 0f);

        public bool TryGetGrip(int side, out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = default;
            if (_pivot == null) return false;
            position = _pivot.TransformPoint(side > 0 ? RightGrip : LeftGrip);
            rotation = _pivot.rotation;
            return true;
        }

        // Поза — в Update (через UpdatePose), щоб рукавиці (PlayerAvatar, LateUpdate) брали вже цьогокадрову.
        void UpdatePose()
        {
            if (_pivot == null || _config == null) return;
            bool held = IsSpawned && _pickup != null && _pickup.IsHeld;
            float dt = Time.deltaTime;

            // Хлюпання: прискорення відра (як його несуть) у локальних осях → нахил пружиною.
            var position = transform.position;
            var velocity = _hasLastPosition && dt > 1e-5f ? (position - _lastPosition) / dt : Vector3.zero;
            var acceleration = dt > 1e-5f ? (velocity - _lastVelocity) / dt : Vector3.zero;
            _lastPosition = position;
            _lastVelocity = velocity;
            _hasLastPosition = true;
            bool full = held && _content.Value != BucketContent.Empty;
            if (full)
            {
                var local = transform.InverseTransformDirection(Vector3.ClampMagnitude(acceleration, 40f));
                BucketRules.StepSlosh(ref _sloshTilt, ref _sloshVelocity, new Vector2(local.z, -local.x), dt,
                    _config.SloshStiffness, _config.SloshDamping, _config.SloshResponse, _config.SloshMaxAngle);
            }
            else
            {
                _sloshTilt = Vector2.MoveTowards(_sloshTilt, Vector2.zero, 90f * dt);
                _sloshVelocity = Vector2.zero;
            }

            var pose = default(BucketRules.Pose);
            if (held)
            {
                var splash = BucketRules.SplashPose((Time.time - _splashStart) / _config.SplashAnimDuration);
                var scoop = BucketRules.ScoopPose((Time.time - _scoopStart) / _config.ScoopAnimDuration);
                pose.Euler = splash.Euler + scoop.Euler;
                pose.Offset = splash.Offset + scoop.Offset;
            }
            var euler = pose.Euler + new Vector3(_sloshTilt.x, 0f, _sloshTilt.y);
            if (full)
            {
                // Важке: повільне погойдування й легке провисання.
                float t = Time.time;
                euler += new Vector3(Mathf.Sin(t * 1.7f), 0f, Mathf.Sin(t * 1.1f + 0.7f)) * _config.HeavySway;
                pose.Offset += new Vector3(0f, -0.03f + 0.01f * Mathf.Sin(t * 3.4f), 0f);
            }
            _pivot.localRotation = Quaternion.Euler(euler);
            _pivot.localPosition = pose.Offset;
        }

        static void SetGravity(ParticleSystem system, float modifier)
        {
            if (system == null) return;
            var main = system.main;
            main.gravityModifier = modifier;
        }
    }
}

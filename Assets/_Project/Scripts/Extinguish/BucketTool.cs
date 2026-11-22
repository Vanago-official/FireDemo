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
    /// Відро: порожнє + ЛКМ на джерелі води (<see cref="WaterSource"/>) або пісочниці
    /// (<see cref="SandSource"/>) — набирає за <see cref="BucketConfig.FillTime"/>; повне + ЛКМ —
    /// вихлюп дугою. Сервер рахує набір, точку падіння, гасіння, калюжу й удар струмом;
    /// бризки кожна машина малює сама з RPC (початок і швидкість дуги).
    /// </summary>
    public sealed class BucketTool : NetworkBehaviour, ITool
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
        FireSystem _fire;
        PuddleSystem _puddles;
        ElectricSystem _electric;

        public string UsageHint => _content.Value switch
        {
            BucketContent.Water => "LMB — Splash water",
            BucketContent.Sand => "LMB — Throw sand",
            _ => "Hold LMB at tap / well / pond / sandbox — Fill",
        };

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
                Splash();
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
            if (!IsSpawned || !IsServer || !_primaryHeld || _content.Value != BucketContent.Empty) return;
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
                this.PlaySound(current == BucketContent.Sand ? SoundId.SandSplash : SoundId.WaterDrip, transform.position, 0.6f);
        }

        void ApplyContent(BucketContent content)
        {
            if (_contentRenderer == null) return;
            _contentRenderer.enabled = content != BucketContent.Empty;
            if (content == BucketContent.Water && _waterMaterial != null) _contentRenderer.sharedMaterial = _waterMaterial;
            else if (content == BucketContent.Sand && _sandMaterial != null) _contentRenderer.sharedMaterial = _sandMaterial;
        }

        static void SetGravity(ParticleSystem system, float modifier)
        {
            if (system == null) return;
            var main = system.main;
            main.gravityModifier = modifier;
        }
    }
}

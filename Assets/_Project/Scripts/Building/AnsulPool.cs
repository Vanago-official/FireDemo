using System.Collections.Generic;
using FireDemo.Electric;
using FireDemo.Health;
using FireDemo.Water;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.Building
{
    /// <summary>
    /// Калюжа у вузькому місці поверху після Ansul: статична (без фізики рідини), але з того самого мешу й шейдера,
    /// що й фізична вода (<see cref="FluidSurfaceMesh"/>, FluidWater): контур, піна, відблиски, сяйво під струмом.
    /// Розтікається з центру за <see cref="BuildingConfig.PoolSpreadSeconds"/> і стоїть до кінця раунду.
    /// Під струмом, поки живий дріт у ній (<see cref="FallenWire"/>, щиток будинку): сервер б'є кожного, хто в ній стоїть.
    /// Форму й рівень кожна машина рахує сама з часу натиску важеля (синхронізований у <see cref="AnsulLever"/>).
    /// </summary>
    public sealed class AnsulPool : MonoBehaviour
    {
        [SerializeField] BuildingConfig _config;
        [SerializeField] AnsulLever _lever;
        [SerializeField] ElectricSystem _electric;
        [Tooltip("Дріт у калюжі: вода під струмом, поки він живий.")]
        [SerializeField] FallenWire _wire;
        [Tooltip("Розміри вигляду води (ті самі, що в FluidSurfaceVfx).")]
        [SerializeField] WaterVfxConfig _vfx;
        [SerializeField] Material _wetMaterial;
        [SerializeField] Material _waterMaterial;
        [Tooltip("Півосі плями (x, z), м.")]
        [SerializeField] Vector2 _radius = new(2f, 2f);
        [Tooltip("Межі, за які вода не виходить (стіни): мінімум x/z і максимум x/z.")]
        [SerializeField] Vector2 _clipMin = new(-1000f, -1000f), _clipMax = new(1000f, 1000f);
        [Tooltip("Зерно форми краю (різні калюжі — різні обриси).")]
        [SerializeField] int _seed;

        readonly List<PlayerHealth> _players = new();
        FluidSurfaceMesh _surface;
        Mesh _mesh;
        MeshRenderer _renderer;
        float _shownSpread = -1f;
        bool _shownElectric;
        float _phaseA, _phaseB;

        /// <summary>Частка розтікання 0..1 (0 — сухо).</summary>
        public float Spread { get; private set; }

        /// <summary>Вода під струмом.</summary>
        public bool IsElectrified { get; private set; }

        void Start()
        {
            var random = new System.Random(_seed * 7919 + 13);
            _phaseA = (float)random.NextDouble() * Mathf.PI * 2f;
            _phaseB = (float)random.NextDouble() * Mathf.PI * 2f;
            if (_vfx == null || _waterMaterial == null) return;
            _surface = new FluidSurfaceMesh(new FluidSurfaceMesh.Settings
            {
                Spacing = _vfx.SurfaceSpacing,
                Radius = _vfx.SurfaceRadius,
                RestThickness = _vfx.SurfaceRestThickness,
                Threshold = _vfx.SurfaceThreshold,
                LevelHeight = _vfx.SurfaceLevelHeight,
                TrailSeconds = _vfx.WetTrailSeconds,
                Bulge = _vfx.SurfaceBulge,
                Lift = 0.012f,
            });
            var go = new GameObject("PoolSurface");
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.transform.localScale = Vector3.one;
            _mesh = new Mesh { name = "AnsulPool", indexFormat = IndexFormat.UInt32 };
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = go.AddComponent<MeshRenderer>();
            _renderer.sharedMaterials = _wetMaterial != null ? new[] { _wetMaterial, _waterMaterial } : new[] { _waterMaterial };
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            _renderer.sortingOrder = WaterSorting.Order;
            var block = new MaterialPropertyBlock();
            block.SetFloat("_Threshold", _vfx.SurfaceThreshold);
            _renderer.SetPropertyBlock(block);
        }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
        }

        void Update()
        {
            if (_config == null || _lever == null || !_lever.IsSpawned) return;
            float since = _lever.SinceSprayStart();
            Spread = float.IsNaN(since) || since < 0f ? 0f : Mathf.SmoothStep(0f, 1f, since / Mathf.Max(0.1f, _config.PoolSpreadSeconds));
            IsElectrified = Spread > 0.05f && _wire != null && _wire.IsSpawned && _wire.IsLive;
            UpdateSurface();
            if (_lever.IsServer && IsElectrified) ShockPlayers();
        }

        /// <summary>Чи точка у воді (за формою плями зараз).</summary>
        public bool Contains(Vector3 point) => Spread > 0.05f && Inside(point.x, point.z, Spread, 0f);

        // Обрис: еліпс із хвилястим краєм, обрізаний стінами.
        bool Inside(float x, float z, float spread, float margin) => Depth(x, z, spread, margin) >= 0f;

        // 1 — центр, 0 — край, від'ємне — поза плямою.
        float Depth(float x, float z, float spread, float margin)
        {
            if (x < _clipMin.x || x > _clipMax.x || z < _clipMin.y || z > _clipMax.y) return -1f;
            var c = transform.position;
            float dx = (x - c.x) / Mathf.Max(0.1f, _radius.x), dz = (z - c.z) / Mathf.Max(0.1f, _radius.y);
            float angle = Mathf.Atan2(dz, dx);
            float wobble = 1f + 0.12f * Mathf.Sin(3f * angle + _phaseA) + 0.07f * Mathf.Sin(5f * angle + _phaseB);
            float edge = spread * wobble + margin;
            return edge <= 0f ? -1f : 1f - Mathf.Sqrt(dx * dx + dz * dz) / edge;
        }

        void UpdateSurface()
        {
            if (_surface == null) return;
            // Перебудова — лише коли пляма росте або змінився струм.
            if (Mathf.Abs(Spread - _shownSpread) < 0.01f && IsElectrified == _shownElectric) return;
            _shownSpread = Spread;
            _shownElectric = IsElectrified;
            _surface.ClearTrail();
            _surface.Begin();
            if (Spread > 0.02f)
            {
                var c = transform.position;
                float step = _config.PoolSplatStep;
                float y = c.y;
                for (float x = c.x - _radius.x * 1.3f; x <= c.x + _radius.x * 1.3f; x += step)
                for (float z = c.z - _radius.y * 1.3f; z <= c.z + _radius.y * 1.3f; z += step)
                {
                    float depth = Depth(x, z, Spread, 0f);
                    if (depth < 0f) continue;
                    // Глибше в центрі: смуги мілко/глибоко шейдера, як у справжньої калюжі.
                    _surface.Splat(new Vector3(x, y, z), _config.PoolSplatVolume * (0.45f + 0.75f * depth), IsElectrified);
                }
            }
            _surface.Build(0f);
            _mesh.Clear();
            if (_surface.Triangles.Count == 0)
            {
                _renderer.enabled = false;
                return;
            }
            _renderer.enabled = true;
            _mesh.SetVertices(_surface.Vertices);
            _mesh.SetNormals(_surface.Normals);
            _mesh.SetUVs(0, _surface.Uv0);
            _mesh.SetUVs(1, _surface.Uv1);
            // Один сабмеш, два матеріали (мокра підлога й вода малюють ту саму сітку) — як у FluidSurfaceVfx.
            _mesh.SetTriangles(_surface.Triangles, 0, false);
            _mesh.RecalculateBounds();
        }

        // [Server] Кожен, хто стоїть у калюжі (ноги на рівні підлоги), отримує удар.
        void ShockPlayers()
        {
            if (_electric == null) return;
            float floorY = transform.position.y;
            BuildingNet.Players(_lever.NetworkManager, _players);
            foreach (var health in _players)
            {
                if (health == null || health.Condition == PlayerCondition.Carried) continue;
                var feet = health.transform.position;
                if (feet.y < floorY - 0.3f || feet.y > floorY + _config.PoolShockHeight) continue;
                if (!Inside(feet.x, feet.z, Spread, _config.PoolShockMargin)) continue;
                _electric.Shock(health, new Vector3(feet.x, floorY, feet.z));
            }
        }
    }
}

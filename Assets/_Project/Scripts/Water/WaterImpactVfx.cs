using FireDemo.Core;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>
    /// Локальний вигляд влучань води (нічого не синхронізує; кожна машина рахує зі своїх частинок).
    /// Краплі струменя (<see cref="WaterStreamVfx"/>) повідомляють, куди влучили: звідти летять бризки
    /// й мряка, на калюжі чи водоймі розходяться кола, а на стінах і предметах лишається мокра
    /// пляма з патьоками (<see cref="WetSpots"/>), що висихає. Пляма на рухомому предметі їде з ним.
    /// Лежить на <c>[Game]</c> поряд із <see cref="PuddleSystem"/>.
    /// </summary>
    public sealed class WaterImpactVfx : MonoBehaviour
    {
        static readonly int QuadId = Shader.PropertyToID("_Quad");
        static readonly int WetId = Shader.PropertyToID("_Wet");
        static readonly int DripId = Shader.PropertyToID("_Drip");
        static readonly int SeedId = Shader.PropertyToID("_Seed");

        /// <summary>Пляма відступає від поверхні, щоб не мерехтіла, м.</summary>
        const float SurfaceOffset = 0.004f;
        /// <summary>Нормаль крутіша за це — підлога (там калюжі, а не патьоки).</summary>
        const float FloorNormalY = 0.7f;

        [SerializeField] WaterVfxConfig _config;
        [Tooltip("Калюжі: крапля в калюжу — кола на воді, а не пляма. Може бути порожнім.")]
        [SerializeField] PuddleSystem _puddles;
        [Tooltip("Квад мокрої плями (матеріал FireDemo/WetSurface), без колайдера.")]
        [SerializeField] GameObject _spotPrefab;
        [Tooltip("Бризки (краплі, World simulation space, без емісії).")]
        [SerializeField] ParticleSystem _splashPrefab;
        [Tooltip("Клубки дрібної мряки від удару струменя.")]
        [SerializeField] ParticleSystem _mistPrefab;
        [Tooltip("Кола на воді (пласкі частинки).")]
        [SerializeField] ParticleSystem _ripplePrefab;

        WetSpots _spots;
        Transform[] _quads;
        Renderer[] _renderers;
        Transform[] _anchors;
        Vector3[] _localPositions;
        Vector3[] _localNormals;
        float[] _seeds;
        MaterialPropertyBlock _block;
        ParticleSystem _splash;
        ParticleSystem _mist;
        ParticleSystem _ripples;
        int _frame = -1;
        int _impactsThisFrame;
        float _nextRipple;

        void Awake()
        {
            _block = new MaterialPropertyBlock();
            _spots = new WetSpots(_config);
            int n = _spots.Capacity;
            _quads = new Transform[n];
            _renderers = new Renderer[n];
            _anchors = new Transform[n];
            _localPositions = new Vector3[n];
            _localNormals = new Vector3[n];
            _seeds = new float[n];
            for (int i = 0; i < n; i++)
            {
                var quad = Instantiate(_spotPrefab, transform);
                quad.SetActive(false);
                _quads[i] = quad.transform;
                _renderers[i] = quad.GetComponentInChildren<Renderer>();
                WaterSorting.Apply(quad.transform);
            }
            _splash = Spawn(_splashPrefab);
            _mist = Spawn(_mistPrefab);
            _ripples = Spawn(_ripplePrefab);
            WaterSorting.Apply(_splash);
            WaterSorting.Apply(_mist);
            WaterSorting.Apply(_ripples);
        }

        void OnEnable()
        {
            GameEvents.RoundReset += Clear;
            if (_puddles != null) _puddles.Landed += HandleLanded;
        }

        void OnDisable()
        {
            GameEvents.RoundReset -= Clear;
            if (_puddles != null) _puddles.Landed -= HandleLanded;
        }

        // Рідина впала з висоти (з краю, вихлюп, розрив балона): бризки й кола.
        void HandleLanded(Vector3 point)
        {
            if (_frame != Time.frameCount)
            {
                _frame = Time.frameCount;
                _impactsThisFrame = 0;
            }
            if (++_impactsThisFrame > _config.ImpactsPerFrame) return;
            EmitSplash(point, Vector3.up, Vector3.down * 3f);
            EmitRipple(point + Vector3.up * 0.02f);
        }

        ParticleSystem Spawn(ParticleSystem prefab)
        {
            if (prefab == null) return null;
            var system = Instantiate(prefab, transform);
            system.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            system.Play(true);
            return system;
        }

        /// <summary>
        /// Крапля води влучила в поверхню. <paramref name="velocity"/> — швидкість краплі перед ударом.
        /// <paramref name="collider"/> може бути null (тоді пляма не їде за предметом).
        /// </summary>
        public void Impact(Vector3 point, Vector3 normal, Vector3 velocity, Collider collider)
        {
            if (_frame != Time.frameCount)
            {
                _frame = Time.frameCount;
                _impactsThisFrame = 0;
            }
            if (++_impactsThisFrame > _config.ImpactsPerFrame) return;
            if (normal.sqrMagnitude < 1e-6f) normal = Vector3.up;

            EmitSplash(point, normal, velocity);

            // У воду (калюжа, ставок, колодязь) — кола, а не мокра пляма.
            bool floor = normal.y > FloorNormalY;
            if (collider != null && WaterSource.Of(collider) != null)
            {
                EmitRipple(point + Vector3.up * 0.01f);
                return;
            }
            if (floor && _puddles != null && _puddles.WaterAt(point, out _, out var water))
            {
                EmitRipple(new Vector3(point.x, water.y + 0.02f, point.z));
                return;
            }
            // Гравців не мочимо плямами: квад на рухомому тілі виглядає наліпкою.
            if (collider != null)
            {
                var networkObject = collider.GetComponentInParent<NetworkObject>();
                if (networkObject != null && networkObject.IsPlayerObject) return;
            }
            AddSpot(point, normal, collider != null ? collider.transform : null);
        }

        void AddSpot(Vector3 point, Vector3 normal, Transform anchor)
        {
            int i = _spots.Hit(point, normal, out bool created);
            if (!created) return;
            _anchors[i] = anchor;
            _seeds[i] = Random.Range(0f, 100f);
            if (anchor != null)
            {
                _localPositions[i] = anchor.InverseTransformPoint(point);
                _localNormals[i] = anchor.InverseTransformDirection(normal);
            }
        }

        void EmitSplash(Vector3 point, Vector3 normal, Vector3 velocity)
        {
            if (_splash != null && _config.SplashPerImpact > 0)
            {
                var bounce = Vector3.Reflect(velocity, normal) * _config.SplashBounce;
                var emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
                for (int k = 0; k < _config.SplashPerImpact; k++)
                {
                    var spread = (normal * Random.Range(0.6f, 1.4f) + Random.insideUnitSphere).normalized;
                    emit.position = point + normal * 0.02f;
                    emit.velocity = bounce + spread * _config.SplashSpeed * Random.Range(0.4f, 1f);
                    _splash.Emit(emit, 1);
                }
            }
            if (_mist != null && Random.value < _config.MistChance)
            {
                var emit = new ParticleSystem.EmitParams
                {
                    applyShapeToPosition = false,
                    position = point + normal * 0.08f,
                    velocity = normal * Random.Range(0.2f, 0.6f) + Random.insideUnitSphere * 0.3f,
                };
                _mist.Emit(emit, 1);
            }
        }

        void EmitRipple(Vector3 point)
        {
            if (_ripples == null || Time.time < _nextRipple) return;
            _nextRipple = Time.time + _config.RippleInterval;
            var emit = new ParticleSystem.EmitParams { applyShapeToPosition = false, position = point, velocity = Vector3.zero };
            _ripples.Emit(emit, 1);
        }

        void Update()
        {
            _spots.Tick(Time.deltaTime);
            for (int i = 0; i < _quads.Length; i++)
            {
                var spot = _spots[i];
                if (spot.Active && _anchors[i] != null)
                {
                    var anchor = _anchors[i];
                    _spots.Move(i, anchor.TransformPoint(_localPositions[i]), anchor.TransformDirection(_localNormals[i]).normalized);
                    spot = _spots[i];
                }
                else if (spot.Active && !ReferenceEquals(_anchors[i], null))
                {
                    // Предмет знищено — пляма зникає разом із ним.
                    _spots.Remove(i);
                    spot = default;
                }

                var quad = _quads[i];
                if (quad.gameObject.activeSelf != spot.Active) quad.gameObject.SetActive(spot.Active);
                if (!spot.Active)
                {
                    _anchors[i] = null;
                    continue;
                }
                Place(i, spot);
            }
        }

        void Place(int i, WetSpots.Spot spot)
        {
            var n = spot.Normal;
            bool wall = Mathf.Abs(n.y) < FloorNormalY;
            var up = Vector3.ProjectOnPlane(wall ? Vector3.up : Vector3.forward, n);
            if (up.sqrMagnitude < 1e-4f) up = Vector3.ProjectOnPlane(Vector3.right, n);
            up.Normalize();

            float size = spot.Size;
            float width = size * 2.3f;
            float below = wall ? size * (1.1f + _config.DripLength) : size * 1.15f;
            float above = size * 1.15f;
            float height = above + below;
            float centerY = below / height;

            var quad = _quads[i];
            quad.SetPositionAndRotation(spot.Position + up * ((0.5f - centerY) * height) + n * SurfaceOffset,
                Quaternion.LookRotation(-n, up));
            quad.localScale = new Vector3(width, height, 1f);

            _block.SetVector(QuadId, new Vector4(width, height, centerY, size));
            _block.SetFloat(WetId, Mathf.Clamp01(spot.Wetness));
            _block.SetFloat(DripId, wall ? spot.Drip : 0f);
            _block.SetFloat(SeedId, _seeds[i]);
            _renderers[i].SetPropertyBlock(_block);
        }

        void Clear()
        {
            _spots.Clear();
            for (int i = 0; i < _anchors.Length; i++) _anchors[i] = null;
        }
    }
}

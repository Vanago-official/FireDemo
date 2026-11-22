using System.Collections.Generic;
using FireDemo.Core;
using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>
    /// Візуал вогню (локально, зі стану <see cref="FireSystem"/>). Сам вогонь — мальована піктограма (система Markers)
    /// на кожному вогнищі: стилізовано й одразу видно, де горить і куди гасити. Навколо — дві спільні системи частинок
    /// (дим, іскри), у які скрипт сам випускає частинки (<c>Emit</c>) з палаючих клітинок і поверхонь предметів.
    /// Сотні вогнищ — один draw call на систему; густина падає з відстанню, межа — maxParticles систем.
    /// Світло — пул точкових ламп без тіней на найсильніших кластерах вогню біля камери.
    /// </summary>
    public sealed class FireEmitters : MonoBehaviour
    {
        [SerializeField] FireSystem _fire;
        [SerializeField] GameContext _context;
        [SerializeField] FireVfxConfig _config;
        [Tooltip("Префаб з дочірніми системами Markers, MarkersElectric, Smoke, Embers.")]
        [SerializeField] GameObject _particlesPrefab;

        enum Kind : byte { Cell, Object }

        struct Source
        {
            public Kind Kind;
            public Vector3 Position;
            public Flammable Object;
            public float Intensity;
            public bool Electrical;
            public bool Burning;
            public float FlameHeight;
            public float Smoke;
            public float Area;
            public float Detail;
        }

        ParticleSystem _smoke, _embers, _markers, _electricMarkers;
        ParticleSystem.Particle[] _markerParticles = new ParticleSystem.Particle[256];
        ParticleSystem.Particle[] _electricParticles = new ParticleSystem.Particle[64];
        readonly List<Source> _sources = new();
        readonly List<Renderer> _renderers = new();
        float _refreshTimer;
        Camera _camera;

        // Світло
        Light[] _lights;
        Vector3[] _lightTargets;
        float[] _lightStrength;
        readonly Dictionary<(int, int, int), (Vector3 sum, float weight, int count)> _clusters = new();
        readonly List<(Vector3 center, float score, float weight, int count)> _ranked = new();

        void Start()
        {
            if (_particlesPrefab != null)
            {
                var root = Instantiate(_particlesPrefab, transform);
                root.transform.position = Vector3.zero;
                _smoke = Find(root, "Smoke");
                _embers = Find(root, "Embers");
                _markers = Find(root, "Markers");
                _electricMarkers = Find(root, "MarkersElectric");
            }

            int lights = _fire.Config.MaxFireLights;
            _lights = new Light[lights];
            _lightTargets = new Vector3[lights];
            _lightStrength = new float[lights];
            for (int i = 0; i < lights; i++)
            {
                var go = new GameObject($"FireLight{i}");
                go.transform.SetParent(transform, false);
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = _config.LightColor;
                light.shadows = LightShadows.None;
                light.enabled = false;
                _lights[i] = light;
            }
        }

        static ParticleSystem Find(GameObject root, string name)
        {
            var t = root.transform.Find(name);
            return t != null ? t.GetComponent<ParticleSystem>() : null;
        }

        void Update()
        {
            _camera = _context != null ? _context.MainCamera : null;
            if (_fire == null || !_fire.IsSpawned || _camera == null)
            {
                if (_sources.Count > 0) _sources.Clear();
                UpdateLights(0f);
                UpdateMarkers();
                return;
            }

            _refreshTimer -= Time.deltaTime;
            if (_refreshTimer <= 0f)
            {
                _refreshTimer = _config.RefreshInterval;
                Refresh();
            }
            Emit(Time.deltaTime);
            UpdateLights(Time.deltaTime);
            UpdateMarkers();
        }

        // ---------- Піктограми ----------

        /// <summary>
        /// Одна мальована піктограма вогню на кожне палаюче вогнище: розмір — від сили вогню й розміру предмета,
        /// трохи «дихає» й гойдається. Електричний вогонь — синя піктограма (окрема система MarkersElectric).
        /// Частинки задаються щокадру (не живуть самі).
        /// </summary>
        void UpdateMarkers()
        {
            if (_markers == null) return;
            int count = 0, electric = 0;
            float t = Time.time;
            foreach (var s in _sources)
            {
                if (!s.Burning) continue;

                // Стале випадкове число вогнища з його позиції: зсув, фаза.
                uint h = (uint)(s.Position.x * 73856093f) ^ (uint)(s.Position.y * 19349663f) ^ (uint)(s.Position.z * 83492791f);
                float r1 = (h & 0xFFFF) / 65535f, r2 = ((h >> 16) & 0xFFFF) / 65535f;
                float size = s.Kind == Kind.Cell
                    ? _config.MarkerSize
                    : Mathf.Clamp(Mathf.Sqrt(s.Area) * 0.8f, _config.MarkerSize, _config.MarkerSize * 2f);
                // Різний розмір: сталий множник вогнища + повільне «дихання» зі своєю фазою + дрібне тремтіння.
                float r3 = Mathf.Repeat(r1 * 7.31f + r2 * 3.17f, 1f);
                float variation = Mathf.Lerp(_config.MarkerSizeRange.x, _config.MarkerSizeRange.y, r3);
                float breath = 1f + _config.MarkerBreath * Mathf.Sin(t * (0.8f + r2 * 1.2f) + r1 * 40f);
                size *= Mathf.Lerp(0.6f, 1f, s.Intensity) * variation * breath * (1f + 0.05f * Mathf.Sin(t * 6f + r1 * 20f));
                Vector3 basePoint;
                if (s.Kind == Kind.Cell)
                {
                    float j = _fire.Config.CellSize * 0.25f;
                    basePoint = s.Position + new Vector3((r1 - 0.5f) * j, -FireCellLayout.CellLift, (r2 - 0.5f) * j);
                }
                else
                {
                    var b = s.Object.WorldBounds();
                    basePoint = new Vector3(b.center.x, b.max.y - size * 0.25f, b.center.z);
                }
                bool blue = s.Electrical && _electricMarkers != null;
                if (blue && electric == _electricParticles.Length) System.Array.Resize(ref _electricParticles, electric * 2);
                if (!blue && count == _markerParticles.Length) System.Array.Resize(ref _markerParticles, count * 2);
                ref var p = ref blue ? ref _electricParticles[electric++] : ref _markerParticles[count++];
                p.position = basePoint + Vector3.up * (size * 0.5f);
                p.startSize = size;
                p.rotation = Mathf.Sin(t * 2.3f + r2 * 30f) * 5f;
                p.startColor = new Color(1f, 1f, 1f, _config.MarkerAlpha);
                p.startLifetime = 1f;
                p.remainingLifetime = 1f;
                p.velocity = Vector3.zero;
                // Своя фаза колихання в шейдері (StableRandom).
                p.randomSeed = h;
            }
            _markers.SetParticles(_markerParticles, count);
            if (_electricMarkers != null) _electricMarkers.SetParticles(_electricParticles, electric);
        }

        // ---------- Що горить ----------

        void Refresh()
        {
            _sources.Clear();
            var eye = _camera.transform.position;
            float maxSqr = _config.MaxDistance * _config.MaxDistance;
            float cellArea = _fire.Config.CellSize * _fire.Config.CellSize;

            for (int i = 0; i < _fire.CellCount; i++)
            {
                var view = _fire.GetNodeView(i);
                bool burning = view.State == FireNodeState.Burning;
                if (!burning && !(view.State == FireNodeState.Intact && view.Heat > 0.4f)) continue;
                var position = _fire.NodePosition(i);
                float sqr = (position - eye).sqrMagnitude;
                if (sqr > maxSqr) continue;
                var material = _fire.NodeMaterial(i);
                _sources.Add(new Source
                {
                    Kind = Kind.Cell,
                    Position = position,
                    Intensity = burning ? view.Intensity : view.Heat,
                    Electrical = view.Electrical,
                    Burning = burning,
                    FlameHeight = material != null ? material.FlameHeight : 1f,
                    Smoke = material != null ? material.Smoke : 1f,
                    Area = cellArea,
                    Detail = Detail(sqr),
                });
            }

            foreach (var obj in _fire.StaticObjects) AddObject(obj, eye, maxSqr);
            foreach (var body in _fire.Bodies) AddObject(body.Flammable, eye, maxSqr);
        }

        void AddObject(Flammable obj, Vector3 eye, float maxSqr)
        {
            if (obj == null) return;
            var view = obj.View;
            bool burning = view.State == FireNodeState.Burning;
            if (!burning && !(view.State == FireNodeState.Intact && view.Heat > 0.4f)) return;
            var bounds = obj.WorldBounds();
            float sqr = bounds.SqrDistance(eye);
            if (sqr > maxSqr) return;
            var size = bounds.size;
            var material = obj.Material;
            _sources.Add(new Source
            {
                Kind = Kind.Object,
                Position = bounds.center,
                Object = obj,
                Intensity = burning ? view.Intensity : view.Heat,
                Electrical = view.Electrical,
                Burning = burning,
                FlameHeight = material != null ? material.FlameHeight : 1f,
                Smoke = material != null ? material.Smoke : 1f,
                // Верх + половина боків: полум'я переважно на верхніх поверхнях.
                Area = size.x * size.z + (size.x + size.z) * size.y,
                Detail = Detail(sqr),
            });
        }

        float Detail(float sqrDistance)
        {
            float full = _config.FullDetailDistance;
            return sqrDistance <= full * full ? 1f : full * full / sqrDistance;
        }

        // ---------- Частинки ----------

        void Emit(float dt)
        {
            var eye = _camera.transform.position;
            var forward = _camera.transform.forward;
            float cellArea = _fire.Config.CellSize * _fire.Config.CellSize;

            foreach (var s in _sources)
            {
                // За спиною (і не впритул) — лише дим, він видно, коли обернешся.
                var toSource = s.Position - eye;
                bool behind = Vector3.Dot(toSource, forward) < -2f;
                float detail = s.Detail;

                if (!s.Burning)
                {
                    // Тліє: тонкий світлий дим.
                    Emit(_smoke, Count(_config.SmolderSmokeRate * s.Smoke * (s.Area / cellArea) * detail, dt), s, smolder: true);
                    continue;
                }

                float areaFactor = s.Kind == Kind.Cell ? 1f : Mathf.Max(0.3f, s.Area / cellArea);
                if (!behind)
                {
                    Emit(_embers, Count(_config.EmberRatePerCell * areaFactor * s.Intensity * detail
                        + (s.Electrical ? _config.ElectricalSparkRate * detail : 0f), dt), s);
                }
                Emit(_smoke, Count(_config.SmokeRatePerCell * areaFactor * s.Smoke * s.Intensity * Mathf.Sqrt(detail), dt), s);
            }
        }

        static int Count(float rate, float dt)
        {
            float exact = rate * dt;
            int n = (int)exact;
            if (Random.value < exact - n) n++;
            return n;
        }

        void Emit(ParticleSystem system, int count, in Source s, bool smolder = false)
        {
            if (system == null || count <= 0) return;
            for (int k = 0; k < count; k++)
            {
                var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
                var origin = SamplePoint(s);
                float strength = Mathf.Lerp(0.45f, 1f, s.Intensity);
                if (system == _smoke)
                {
                    float lift = smolder ? 0.1f : 0.8f * s.FlameHeight * strength;
                    p.position = origin + Vector3.up * lift + Random.insideUnitSphere * 0.15f;
                    var rise = Random.Range(_config.SmokeRise.x, _config.SmokeRise.y) * (smolder ? 0.5f : 1f);
                    p.velocity = new Vector3(Random.Range(-0.15f, 0.15f), rise, Random.Range(-0.15f, 0.15f));
                    p.startSize = Random.Range(_config.SmokeSize.x, _config.SmokeSize.y) * (smolder ? 0.6f : 1f);
                    p.startLifetime = Random.Range(_config.SmokeLifetime.x, _config.SmokeLifetime.y) * (smolder ? 0.6f : 1f);
                    p.startColor = smolder ? _config.SmolderSmokeColor : _config.SmokeColor;
                    p.rotation = Random.Range(0f, 360f);
                }
                else
                {
                    bool spark = s.Electrical && Random.value < 0.6f;
                    p.position = origin + Vector3.up * Random.Range(0.1f, 0.6f) * s.FlameHeight;
                    p.velocity = spark
                        ? Random.insideUnitSphere * 3.5f + Vector3.up * 1.5f
                        : new Vector3(Random.Range(-0.5f, 0.5f), Random.Range(1f, 2.6f), Random.Range(-0.5f, 0.5f));
                    p.startSize = Random.Range(0.025f, 0.06f);
                    p.startLifetime = spark ? Random.Range(0.25f, 0.6f) : Random.Range(1f, 2.4f);
                    p.startColor = spark ? new Color(0.75f, 0.9f, 1f) : new Color(1f, Random.Range(0.45f, 0.7f), 0.15f);
                }
                system.Emit(p, 1);
            }
        }

        Vector3 SamplePoint(in Source s)
        {
            if (s.Kind == Kind.Cell)
            {
                float h = _fire.Config.CellSize * 0.55f;
                return s.Position + new Vector3(Random.Range(-h, h), -FireCellLayout.CellLift + 0.02f, Random.Range(-h, h));
            }

            // Поверхня предмета: випадковий рендерер, точка на його локальній коробці — верх або верхні дві третини боків.
            _renderers.Clear();
            foreach (var r in s.Object.Renderers)
            {
                if (r != null && r.enabled && !(r is ParticleSystemRenderer)) _renderers.Add(r);
            }
            if (_renderers.Count == 0) return s.Position;
            var renderer = _renderers[Random.Range(0, _renderers.Count)];
            var b = renderer.localBounds;
            Vector3 min = b.min, max = b.max;
            Vector3 local;
            if (Random.value < 0.5f)
            {
                local = new Vector3(Random.Range(min.x, max.x), max.y, Random.Range(min.z, max.z));
            }
            else
            {
                float y = Mathf.Lerp(min.y, max.y, Mathf.Sqrt(Random.Range(0.1f, 1f)));
                local = Random.Range(0, 4) switch
                {
                    0 => new Vector3(min.x, y, Random.Range(min.z, max.z)),
                    1 => new Vector3(max.x, y, Random.Range(min.z, max.z)),
                    2 => new Vector3(Random.Range(min.x, max.x), y, min.z),
                    _ => new Vector3(Random.Range(min.x, max.x), y, max.z),
                };
            }
            return renderer.localToWorldMatrix.MultiplyPoint3x4(local);
        }

        // ---------- Світло ----------

        void UpdateLights(float dt)
        {
            if (_lights == null) return;
            _clusters.Clear();
            _ranked.Clear();
            if (_camera != null)
            {
                float size = _config.LightCluster;
                foreach (var s in _sources)
                {
                    if (!s.Burning) continue;
                    var key = (Mathf.FloorToInt(s.Position.x / size), Mathf.FloorToInt(s.Position.y / 3f), Mathf.FloorToInt(s.Position.z / size));
                    float w = s.Intensity * (s.Kind == Kind.Cell ? 1f : Mathf.Max(0.5f, s.Area));
                    _clusters.TryGetValue(key, out var c);
                    _clusters[key] = (c.sum + s.Position * w, c.weight + w, c.count + 1);
                }
                var eye = _camera.transform.position;
                foreach (var c in _clusters.Values)
                {
                    var center = c.sum / c.weight;
                    float score = c.weight / (1f + (center - eye).sqrMagnitude / 100f);
                    _ranked.Add((center, score, c.weight, c.count));
                }
                _ranked.Sort((a, b) => b.score.CompareTo(a.score));
            }

            float t = Time.time;
            for (int i = 0; i < _lights.Length; i++)
            {
                var light = _lights[i];
                bool on = i < _ranked.Count;
                // Плавно: світло не стрибає між кластерами.
                _lightStrength[i] = Mathf.MoveTowards(_lightStrength[i], on ? 1f : 0f, dt * 2f);
                if (on)
                {
                    var target = _ranked[i].center + Vector3.up * 1f;
                    _lightTargets[i] = light.enabled ? Vector3.Lerp(_lightTargets[i], target, dt * 3f) : target;
                    light.range = Mathf.Min(_config.MaxLightRange, _config.LightRange * Mathf.Sqrt(_ranked[i].count));
                }
                light.enabled = _lightStrength[i] > 0.01f;
                if (!light.enabled) continue;
                light.transform.position = _lightTargets[i];
                float noise = Mathf.PerlinNoise(t * 7f, i * 3.7f) * 0.6f + Mathf.PerlinNoise(t * 17f, i * 1.3f) * 0.4f;
                light.intensity = _config.LightIntensity * _lightStrength[i] * Mathf.Lerp(0.65f, 1.15f, noise);
            }
        }
    }
}

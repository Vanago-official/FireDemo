using System.Collections.Generic;
using FireDemo.Core;
using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>
    /// Частинки вогню (локально, зі стану <see cref="FireSystem"/>): чотири спільні системи — полум'я, дим, іскри, марево —
    /// і скрипт сам випускає в них частинки (<c>Emit</c>) з кожної палаючої клітинки й з поверхні кожного палаючого
    /// предмета. Сотні вогнищ — один draw call на систему; густина падає з відстанню, межа — maxParticles систем.
    /// Світло — пул точкових ламп без тіней на найсильніших кластерах вогню біля камери.
    /// </summary>
    public sealed class FireEmitters : MonoBehaviour
    {
        [SerializeField] FireSystem _fire;
        [SerializeField] GameContext _context;
        [SerializeField] FireVfxConfig _config;
        [Tooltip("Префаб з дочірніми системами Flames, Smoke, Embers, Haze.")]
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

        ParticleSystem _flames, _smoke, _embers, _haze;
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
                _flames = Find(root, "Flames");
                _smoke = Find(root, "Smoke");
                _embers = Find(root, "Embers");
                _haze = Find(root, "Haze");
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
            float hazeSqr = _config.HazeDistance * _config.HazeDistance;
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
                float flameRate = s.Kind == Kind.Cell
                    ? _config.FlameRatePerCell
                    : _config.FlameRatePerM2 * s.Area;
                if (!behind)
                {
                    Emit(_flames, Count(flameRate * Mathf.Lerp(0.35f, 1f, s.Intensity) * detail, dt), s);
                    Emit(_embers, Count(_config.EmberRatePerCell * areaFactor * s.Intensity * detail
                        + (s.Electrical ? _config.ElectricalSparkRate * detail : 0f), dt), s);
                    if (toSource.sqrMagnitude < hazeSqr)
                        Emit(_haze, Count(_config.HazeRatePerCell * areaFactor * s.Intensity, dt), s);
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
                if (system == _flames)
                {
                    float size = Random.Range(_config.FlameSize.x, _config.FlameSize.y) * strength * s.FlameHeight;
                    // Білборд стоїть на точці основою: центр — на пів розміру вище.
                    p.position = origin + Vector3.up * (size * 0.4f);
                    p.velocity = new Vector3(Random.Range(-0.1f, 0.1f), Random.Range(_config.FlameRise.x, _config.FlameRise.y) * strength, Random.Range(-0.1f, 0.1f));
                    p.startSize = size;
                    p.startLifetime = Random.Range(_config.FlameLifetime.x, _config.FlameLifetime.y);
                    p.startColor = s.Electrical ? _config.ElectricalTint : _config.FlameTint;
                }
                else if (system == _smoke)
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
                else if (system == _embers)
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
                else
                {
                    p.position = origin + Vector3.up * (0.9f * s.FlameHeight * strength);
                    p.velocity = Vector3.up * Random.Range(0.4f, 0.8f);
                    p.startSize = Random.Range(1.1f, 1.8f) * strength * s.FlameHeight;
                    p.startLifetime = Random.Range(0.9f, 1.4f);
                    p.startColor = new Color(1f, 1f, 1f, strength);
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

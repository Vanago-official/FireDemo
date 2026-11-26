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
            /// <summary>Множник розміру піктограми (0 = 1): полум'я з вікна більше.</summary>
            public float MarkerScale;

            /// <summary>Клітинка + 1 (0 — не клітинка): сталі дані й накопичувачі живуть у кеші клітинки.</summary>
            public int CellSlot;

            // Кеш, що рахується в Refresh (щокадру — лише анімація).
            public float SmokeRate, EmberRate;
            public float SmokeAccum, EmberAccum;
            public float Variation;
            public uint Hash, ExtraHash;
            /// <summary>Розмір піктограми без «дихання» й тремтіння.</summary>
            public float MarkerSize;
            public float BreathRate, BreathPhase, TremblePhase, SwayPhase;
            /// <summary>Основа піктограми клітинки (для предмета — рахується щокадру з меж).</summary>
            public Vector3 MarkerBase;
            /// <summary>Другий, менший язик поруч (0 — немає): частка розміру й зсув основи.</summary>
            public float ExtraScale;
            public Vector3 ExtraOffset;
        }

        ParticleSystem _smoke, _embers, _markers, _electricMarkers;
        ParticleSystem.Particle[] _markerParticles = new ParticleSystem.Particle[256];
        ParticleSystem.Particle[] _electricParticles = new ParticleSystem.Particle[64];
        Source[] _sources = new Source[256];
        int _sourceCount;

        /// <summary>Стале для клітинки (з її позиції) — рахується раз, коли клітинка вперше загорілась чи нагрілась.</summary>
        struct CellCache
        {
            public bool Ready;
            public Source Static;
        }

        CellCache[] _cellCache;
        // Джерела змінились (Refresh): сталі поля частинок-піктограм треба переписати.
        bool _markersDirty = true;
        float _refreshTimer;
        Camera _camera;

        // Світло
        Light[] _lights;
        Vector3[] _lightTargets;
        float[] _lightStrength;
        // Кластери: ключ клітинки кластера → індекс у _clusterSums.
        readonly Dictionary<long, int> _clusterIndex = new();
        (Vector3 sum, float weight, int count)[] _clusterSums = new (Vector3, float, int)[64];
        static readonly System.Comparison<(Vector3 center, float score, float weight, int count)> ByScore = (a, b) => b.score.CompareTo(a.score);
        readonly List<(Vector3 center, float score, float weight, int count)> _ranked = new();
        // Висота стелі над кластером (локальний промінь угору, кеш за кліткою кластера).
        readonly Dictionary<long, float> _ceilings = new();
        // Клітинки біля кожного вікна (рахуються раз, локально).
        readonly Dictionary<FireVent, int[]> _ventCells = new();
        readonly List<int> _found = new();
        Vector3[] _cellPositions;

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
                if (_smoke != null) _smokeMax = _smoke.main.maxParticles;
                if (_embers != null) _embersMax = _embers.main.maxParticles;
                Density = _density;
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

        /// <summary>
        /// Множник кількості частинок диму й іскор (налаштування графіки), 0..1. Масштабує і темп, і стелю
        /// частинок: дим зазвичай упирається в стелю, тож лише темп нічого б не змінив.
        /// </summary>
        public float Density
        {
            get => _density;
            set
            {
                _density = Mathf.Clamp01(value);
                ApplyDensityCap(_smoke, _smokeMax);
                ApplyDensityCap(_embers, _embersMax);
            }
        }

        float _density = 1f;
        int _smokeMax, _embersMax;

        void ApplyDensityCap(ParticleSystem system, int max)
        {
            if (system == null || max <= 0) return;
            var main = system.main;
            main.maxParticles = Mathf.Max(1, Mathf.RoundToInt(max * _density));
        }

        /// <summary>
        /// Сховати весь вогонь локально (піктограми, дим, іскри, світло) — напр. у повторі катсцени до влучання.
        /// Стан вогню не змінюється.
        /// </summary>
        public bool Hidden
        {
            get => _hidden;
            set
            {
                if (_hidden == value) return;
                _hidden = value;
                if (!value) return;
                if (_smoke != null) _smoke.Clear();
                if (_embers != null) _embers.Clear();
            }
        }

        bool _hidden;

        void Update()
        {
            _camera = _context != null ? _context.MainCamera : null;
            if (_fire == null || !_fire.IsSpawned || _camera == null || _hidden)
            {
                _sourceCount = 0;
                _ranked.Clear();
                _markersDirty = true;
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
            EmitCeilingSmoke(Time.deltaTime);
            UpdateMarkers();
        }

        /// <summary>
        /// Шар диму під стелею: над кожним кластером вогню під стелею накопичуються пласкі клуби, що повільно
        /// розтікаються вбік. Більше вогню — шар густіший і опускається нижче; загасили — розходиться сам.
        /// </summary>
        void EmitCeilingSmoke(float dt)
        {
            if (_smoke == null || _config.CeilingSmokeRate <= 0f) return;
            float size = _config.LightCluster;
            foreach (var c in _ranked)
            {
                long key = ClusterKey(Mathf.FloorToInt(c.center.x / size), Mathf.FloorToInt(c.center.y / 3f), Mathf.FloorToInt(c.center.z / size));
                if (!_ceilings.TryGetValue(key, out float ceiling))
                {
                    ceiling = Physics.Raycast(c.center + Vector3.up * 0.3f, Vector3.up, out var hit, 8f, ~0, QueryTriggerInteraction.Ignore)
                        ? hit.point.y
                        : c.center.y + 3f;
                    _ceilings[key] = ceiling;
                }
                float depth = Mathf.Min(_config.CeilingSmokeMaxDepth, 0.25f + 0.04f * c.count);
                int n = Count(_config.CeilingSmokeRate * Mathf.Min(c.count, 40), dt);
                for (int k = 0; k < n; k++)
                {
                    var offset = Random.insideUnitCircle * size * 0.6f;
                    var p = new ParticleSystem.EmitParams
                    {
                        applyShapeToPosition = false,
                        position = new Vector3(c.center.x + offset.x, ceiling - Random.Range(0.15f, depth), c.center.z + offset.y),
                        velocity = new Vector3(offset.x, 0f, offset.y).normalized * Random.Range(0.1f, 0.35f) + Vector3.down * 0.02f,
                        startSize = Random.Range(0.8f, 1.3f),
                        startLifetime = Random.Range(_config.CeilingSmokeLifetime.x, _config.CeilingSmokeLifetime.y),
                        startColor = _config.CeilingSmokeColor,
                        rotation = Random.Range(0f, 360f),
                    };
                    _smoke.Emit(p, 1);
                }
            }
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
            var color = new Color(1f, 1f, 1f, _config.MarkerAlpha);
            bool dirty = _markersDirty;
            for (int i = 0; i < _sourceCount; i++)
            {
                ref var s = ref _sources[i];
                if (!s.Burning) continue;

                // Повільне «дихання» зі своєю фазою + дрібне тремтіння.
                float breath = 1f + _config.MarkerBreath * Mathf.Sin(t * s.BreathRate + s.BreathPhase);
                float size = s.MarkerSize * breath * (1f + 0.05f * Mathf.Sin(t * 6f + s.TremblePhase));
                Vector3 basePoint = s.MarkerBase;
                if (s.Kind == Kind.Object)
                {
                    var b = s.Object.WorldBounds();
                    basePoint = new Vector3(b.center.x, b.max.y - size * 0.25f, b.center.z);
                }
                bool blue = s.Electrical && _electricMarkers != null;
                float rotation = Mathf.Sin(t * 2.3f + s.SwayPhase) * 5f;
                ref var p = ref NextMarker(blue, ref count, ref electric);
                // Своя фаза колихання в шейдері (StableRandom).
                if (dirty) InitMarker(ref p, color, s.Hash);
                p.position = basePoint + Vector3.up * (size * 0.5f);
                p.startSize = size;
                p.rotation = rotation;

                // Подекуди поруч — ще один, менший язик: купки замість рівних рядів.
                if (s.ExtraScale <= 0f) continue;
                ref var q = ref NextMarker(blue, ref count, ref electric);
                if (dirty) InitMarker(ref q, color, s.ExtraHash);
                float small = size * s.ExtraScale;
                q.position = basePoint + s.ExtraOffset + Vector3.up * (small * 0.5f);
                q.startSize = small;
                q.rotation = rotation;
            }
            _markersDirty = false;
            _markers.SetParticles(_markerParticles, count);
            if (_electricMarkers != null) _electricMarkers.SetParticles(_electricParticles, electric);
        }

        /// <summary>Сталі поля частинки-піктограми (до наступного Refresh не змінюються).</summary>
        static void InitMarker(ref ParticleSystem.Particle p, Color color, uint seed)
        {
            p.startColor = color;
            p.startLifetime = 1f;
            p.remainingLifetime = 1f;
            p.velocity = Vector3.zero;
            p.randomSeed = seed;
        }

        ref ParticleSystem.Particle NextMarker(bool blue, ref int count, ref int electric)
        {
            if (blue)
            {
                if (electric == _electricParticles.Length) System.Array.Resize(ref _electricParticles, electric * 2);
                return ref _electricParticles[electric++];
            }
            if (count == _markerParticles.Length) System.Array.Resize(ref _markerParticles, count * 2);
            return ref _markerParticles[count++];
        }

        /// <summary>Стале на час життя вогнища: випадкові числа з позиції, розмір піктограми, швидкості частинок.</summary>
        void Prepare(ref Source s, float cellArea)
        {
            if (s.CellSlot > 0)
            {
                if (_cellCache == null || _cellCache.Length != _fire.CellCount) _cellCache = new CellCache[_fire.CellCount];
                ref var cache = ref _cellCache[s.CellSlot - 1];
                if (!cache.Ready)
                {
                    cache.Static = s;
                    PrepareStatic(ref cache.Static);
                    cache.Ready = true;
                }
                ref var c = ref cache.Static;
                s.Hash = c.Hash;
                s.BreathRate = c.BreathRate;
                s.BreathPhase = c.BreathPhase;
                s.TremblePhase = c.TremblePhase;
                s.SwayPhase = c.SwayPhase;
                s.Variation = c.Variation;
                s.MarkerBase = c.MarkerBase;
                s.ExtraHash = c.ExtraHash;
                s.ExtraScale = c.ExtraScale;
                s.ExtraOffset = c.ExtraOffset;
            }
            else
            {
                PrepareStatic(ref s);
            }

            // Різний розмір: сталий множник вогнища + сила вогню.
            float size = s.Kind == Kind.Cell
                ? _config.MarkerSize
                : Mathf.Clamp(Mathf.Sqrt(s.Area) * 0.8f, _config.MarkerSize, _config.MarkerSize * 2f);
            if (s.MarkerScale > 0f) size *= s.MarkerScale;
            s.MarkerSize = size * Mathf.Lerp(0.6f, 1f, s.Intensity) * s.Variation;

            // Частинок за секунду (без відстані до камери — множник Detail уже в джерелі).
            float detail = s.Detail;
            if (!s.Burning)
            {
                // Тліє: тонкий світлий дим.
                s.SmokeRate = _config.SmolderSmokeRate * s.Smoke * (s.Area / cellArea) * detail;
                s.EmberRate = 0f;
            }
            else
            {
                float areaFactor = s.Kind == Kind.Cell ? 1f : Mathf.Max(0.3f, s.Area / cellArea);
                s.EmberRate = _config.EmberRatePerCell * areaFactor * s.Intensity * detail
                    + (s.Electrical ? _config.ElectricalSparkRate * detail : 0f);
                s.SmokeRate = _config.SmokeRatePerCell * areaFactor * s.Smoke * s.Intensity * Mathf.Sqrt(detail);
            }
        }

        /// <summary>Випадкові числа з позиції: фази анімації, множник розміру, основа й другий язик клітинки; старт накопичувачів.</summary>
        void PrepareStatic(ref Source s)
        {
            // Випадковий старт накопичувачів: вогнища не випускають частинки в один кадр.
            s.SmokeAccum = Random.value;
            s.EmberAccum = Random.value;
            uint h = StableHash(s.Position);
            float r1 = (h & 0xFFFF) / 65535f, r2 = ((h >> 16) & 0xFFFF) / 65535f;
            s.Hash = h;
            s.BreathRate = 0.8f + r2 * 1.2f;
            s.BreathPhase = r1 * 40f;
            s.TremblePhase = r1 * 20f;
            s.SwayPhase = r2 * 30f;
            float r3 = Mathf.Repeat(r1 * 7.31f + r2 * 3.17f, 1f);
            s.Variation = Mathf.Lerp(_config.MarkerSizeRange.x, _config.MarkerSizeRange.y, r3);

            s.ExtraScale = 0f;
            if (s.Kind != Kind.Cell) return;
            float j = _fire.Config.CellSize * _config.MarkerJitter;
            s.MarkerBase = s.Position + new Vector3((r1 - 0.5f) * j, -FireCellLayout.CellLift, (r2 - 0.5f) * j);
            uint h2 = h * 2654435761u + 0x9E3779B9u;
            float r4 = (h2 & 0xFFFF) / 65535f, r5 = ((h2 >> 16) & 0xFFFF) / 65535f;
            if (r4 >= _config.MarkerExtraChance) return;
            s.ExtraHash = h2;
            s.ExtraScale = Mathf.Lerp(0.45f, 0.7f, r5);
            float angle = r5 * Mathf.PI * 2f, reach = _fire.Config.CellSize * 0.45f;
            s.ExtraOffset = new Vector3(Mathf.Cos(angle) * reach, 0f, Mathf.Sin(angle) * reach);
        }

        // ---------- Що горить ----------

        void Refresh()
        {
            _sourceCount = 0;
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
                Add(new Source
                {
                    Kind = Kind.Cell,
                    CellSlot = i + 1,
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
            AddWindowFlames(eye, maxSqr, cellArea);

            for (int i = 0; i < _sourceCount; i++) Prepare(ref _sources[i], cellArea);
            RankClusters(eye);
            _markersDirty = true;
        }

        void Add(in Source source)
        {
            if (_sourceCount == _sources.Length) System.Array.Resize(ref _sources, _sourceCount * 2);
            _sources[_sourceCount++] = source;
        }

        /// <summary>
        /// Полум'я з вікна: вікно відкрите чи розбите, а біля нього в кімнаті горить — вогонь б'є назовні
        /// (піктограма, іскри, дим на зовнішньому боці прорізу). Стан вікна — локальна фізика, стан вогню — мережевий.
        /// </summary>
        void AddWindowFlames(Vector3 eye, float maxSqr, float cellArea)
        {
            foreach (var vent in _fire.Vents)
            {
                if (vent == null || vent.AlwaysOpen) continue;
                var outside = vent.OutsidePoint;
                float sqr = (outside - eye).sqrMagnitude;
                if (sqr > maxSqr) continue;
                if (!_ventCells.TryGetValue(vent, out var cells))
                {
                    if (_cellPositions == null || _cellPositions.Length != _fire.CellCount)
                    {
                        _cellPositions = new Vector3[_fire.CellCount];
                        for (int i = 0; i < _cellPositions.Length; i++) _cellPositions[i] = _fire.NodePosition(i);
                    }
                    FireVentRules.FindCells(_cellPositions, _cellPositions.Length, vent.InsidePoint, _fire.Config.VentSearchRadius, -1.6f, 0.4f, _found);
                    cells = _found.ToArray();
                    _ventCells[vent] = cells;
                }
                float best = 0f;
                bool electrical = false, burning = false;
                foreach (int c in cells)
                {
                    var view = _fire.GetNodeView(c);
                    if (view.State != FireNodeState.Burning || view.Intensity < best) continue;
                    burning = true;
                    best = view.Intensity;
                    electrical = view.Electrical;
                }
                if (!burning || !vent.IsOpen()) continue;
                Add(new Source
                {
                    Kind = Kind.Cell,
                    // Основа піктограми — на рівні підвіконня з зовнішнього боку.
                    Position = outside + Vector3.up * (FireCellLayout.CellLift - 0.3f),
                    Intensity = best,
                    Electrical = electrical,
                    Burning = true,
                    FlameHeight = 1.3f,
                    Smoke = 1f,
                    Area = cellArea,
                    Detail = Detail(sqr),
                    MarkerScale = 1.6f,
                });
            }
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
            Add(new Source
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
            float scale = Density * dt;

            for (int i = 0; i < _sourceCount; i++)
            {
                ref var s = ref _sources[i];
                // Накопичувачі клітинки переживають Refresh (у кеші), решти — живуть у джерелі.
                ref var acc = ref s.CellSlot > 0 ? ref _cellCache[s.CellSlot - 1].Static : ref s;
                acc.SmokeAccum += s.SmokeRate * scale;
                if (acc.SmokeAccum >= 1f)
                {
                    int n = (int)acc.SmokeAccum;
                    acc.SmokeAccum -= n;
                    Emit(_smoke, n, s, smolder: !s.Burning);
                }
                if (s.EmberRate <= 0f) continue;
                acc.EmberAccum += s.EmberRate * scale;
                if (acc.EmberAccum < 1f) continue;
                int embers = (int)acc.EmberAccum;
                acc.EmberAccum -= embers;
                // За спиною (і не впритул) — лише дим, він видно, коли обернешся.
                if (Vector3.Dot(s.Position - eye, forward) < -2f) continue;
                Emit(_embers, embers, s);
            }
        }

        /// <summary>Скільки частинок випустити за кадр при сталій швидкості (дробова частина — з імовірністю).</summary>
        int Count(float rate, float dt)
        {
            float exact = rate * Density * dt;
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

            // Поверхня предмета: випадковий рендерер (вибір з потоку без списку),
            // точка на його локальній коробці — верх або верхні дві третини боків.
            Renderer renderer = null;
            int seen = 0;
            foreach (var r in s.Object.Renderers)
            {
                if (r == null || !r.enabled || r is ParticleSystemRenderer) continue;
                if (Random.Range(0, ++seen) == 0) renderer = r;
            }
            if (renderer == null) return s.Position;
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

        /// <summary>Кластери вогню й їхній рейтинг для ламп і диму під стелею (раз на Refresh).</summary>
        void RankClusters(Vector3 eye)
        {
            _clusterIndex.Clear();
            _ranked.Clear();
            float size = _config.LightCluster;
            int clusters = 0;
            for (int i = 0; i < _sourceCount; i++)
            {
                ref var s = ref _sources[i];
                if (!s.Burning) continue;
                long key = ClusterKey(Mathf.FloorToInt(s.Position.x / size), Mathf.FloorToInt(s.Position.y / 3f), Mathf.FloorToInt(s.Position.z / size));
                if (!_clusterIndex.TryGetValue(key, out int index))
                {
                    if (clusters == _clusterSums.Length) System.Array.Resize(ref _clusterSums, clusters * 2);
                    index = clusters++;
                    _clusterIndex.Add(key, index);
                    _clusterSums[index] = default;
                }
                float w = s.Intensity * (s.Kind == Kind.Cell ? 1f : Mathf.Max(0.5f, s.Area));
                ref var c = ref _clusterSums[index];
                c.sum += s.Position * w;
                c.weight += w;
                c.count++;
            }
            for (int i = 0; i < clusters; i++)
            {
                var c = _clusterSums[i];
                var center = c.sum / c.weight;
                float score = c.weight / (1f + (center - eye).sqrMagnitude / 100f);
                _ranked.Add((center, score, c.weight, c.count));
            }
            _ranked.Sort(ByScore);
        }

        /// <summary>Ключ клітинки кластера: 21 біт на вісь (зі знаком).</summary>
        static long ClusterKey(int x, int y, int z) =>
            ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (long)(z & 0x1FFFFF);

        void UpdateLights(float dt)
        {
            if (_lights == null) return;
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

        /// <summary>Стале псевдовипадкове число з позиції (ціла решітка 5 см, без переповнення float→uint).</summary>
        static uint StableHash(Vector3 p)
        {
            unchecked
            {
                uint h = (uint)Mathf.RoundToInt(p.x * 20f) * 73856093u;
                h ^= (uint)Mathf.RoundToInt(p.y * 20f) * 19349663u;
                h ^= (uint)Mathf.RoundToInt(p.z * 20f) * 83492791u;
                h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
                return h;
            }
        }
    }
}

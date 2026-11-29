using System;
using System.Collections.Generic;
using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>Що зустріла частинка на шляху.</summary>
    public struct FluidHit
    {
        public Vector3 Point;
        public Vector3 Normal;
        public float Distance;
        /// <summary>Водойма (ставок, колодязь): вода вливається й зникає.</summary>
        public bool Sink;
        /// <summary>Гравець (або те, що він тримає): крапля відскакує й стікає, а не лягає на нього.</summary>
        public bool Body;
    }

    /// <summary>Світ для рідини: підлога й перешкоди. У грі — фізика Unity, у тестах — проста геометрія.</summary>
    public interface IFluidWorld
    {
        /// <summary>Промінь униз із <paramref name="from"/> на <paramref name="maxDistance"/>: де підлога.</summary>
        /// <paramref name="sink"/> — під точкою водойма (вода вливається).
        bool ProbeFloor(Vector3 from, float maxDistance, out Vector3 point, out Vector3 normal, out bool sink);

        /// <summary>Сфера радіуса <paramref name="radius"/> з <paramref name="from"/> до <paramref name="to"/>: що зачепила першим.</summary>
        bool Cast(Vector3 from, Vector3 to, float radius, out FluidHit hit);

        /// <summary>
        /// Те саме для краплі в польоті: бачить і гравців (<see cref="FluidHit.Body"/>) — струмінь об них
        /// розбивається. Вода на підлозі гравців не бачить (її розштовхує <see cref="FluidSimulation.Push"/>).
        /// </summary>
        bool CastAirborne(Vector3 from, Vector3 to, float radius, out FluidHit hit) => Cast(from, to, radius, out hit);
    }

    /// <summary>
    /// Чиста логіка рідини з частинок. Частинка або лежить на поверхні (тече по підлозі, сходах, схилах),
    /// або летить (впала з краю, вилита з відра). Частинки на поверхні взаємодіють — подвійна густина
    /// (Clavet et al. 2005): густо — розштовхуються (вода розтікається), рідко — стягуються (поверхневий натяг:
    /// круглі краї, калюжі, що торкнулися, зливаються в одну), плюс в'язкість (тече потоком).
    /// Об'єм зберігається: понад ліміт частинок нова вода доливається в найближчу.
    /// </summary>
    public sealed class FluidSimulation
    {
        /// <summary>Наскільки вище підлоги шукаються стіни для частинки на поверхні, м.</summary>
        const float WallProbeLift = 0.06f;
        /// <summary>
        /// Частинка зрушила більше за це від останньої перевірки підлоги — перевірити знову, м.
        /// Між перевірками висота береться з площини підлоги (промені — найдорожче в симуляції).
        /// </summary>
        const float ReprobeDistance = 0.08f;
        /// <summary>
        /// Стіни перевіряються, лише коли частинка зрушила більше за це від останньої перевірки, м:
        /// SphereCast іде по всьому шляху з тієї точки, тож крізь стіну вода не просочиться, а спокійна
        /// калюжа, що ледь ворушиться, не робить жодного запиту до фізики.
        /// </summary>
        const float CastSkip = 0.02f;
        /// <summary>Найбільше сусідів на частинку: решта не враховується (дешевше, у спокійній калюжі їх ~15).</summary>
        const int MaxNeighbors = 24;

        readonly FluidConfig _config;
        readonly IFluidWorld _world;
        readonly System.Random _random;

        Vector3[] _position;
        Vector3[] _previous;
        Vector3[] _velocity;
        Vector3[] _normal;
        Vector3[] _probed;
        Vector3[] _cast;
        Vector3[] _stepStart;
        float[] _volume;
        bool[] _airborne;
        bool[] _electrified;
        bool[] _dead;
        int[] _id;
        int[] _island;
        int _count;
        int _nextId = 1;
        int _islandCount;
        Bounds[] _islandBounds = new Bounds[0];

        // Просторовий хеш і списки сусідів (лише частинки на поверхні).
        // Таблиця з відкритим ланцюжком: кошик = хеш клітинки; у кошику можуть бути чужі клітинки,
        // тож кожна частинка пам'ятає ключ своєї клітинки (_cellKey) і чужих пропускаємо.
        int[] _table;
        int _tableMask;
        long[] _cellKey;
        int[] _cellNext;
        int[] _neighborStart;
        int[] _neighborCount;
        int[] _neighbors;
        float[] _neighborR;
        int[] _parent;

        /// <summary>Id частинок, що зникли (влились у водойму, висохли, злились). Читає й чистить мережа.</summary>
        public readonly List<int> RemovedIds = new();

        /// <summary>Де частинки впали на підлогу з польоту (для бризок). Читає й чистить вигляд.</summary>
        public readonly List<Vector3> Landings = new();

        public FluidSimulation(FluidConfig config, IFluidWorld world, int seed = 12345)
        {
            _config = config;
            _world = world;
            _random = new System.Random(seed);
            int n = Mathf.Max(1, config.MaxParticles);
            _position = new Vector3[n];
            _previous = new Vector3[n];
            _velocity = new Vector3[n];
            _normal = new Vector3[n];
            _probed = new Vector3[n];
            _cast = new Vector3[n];
            _stepStart = new Vector3[n];
            _volume = new float[n];
            _airborne = new bool[n];
            _electrified = new bool[n];
            _dead = new bool[n];
            _id = new int[n];
            _island = new int[n];
            _cellNext = new int[n];
            _cellKey = new long[n];
            _table = new int[Mathf.NextPowerOfTwo(n * 2)];
            _tableMask = _table.Length - 1;
            // Порожня таблиця — усі кошики -1. Нулі (за замовчуванням) означали б «частинка 0»,
            // а _cellNext[0] = 0 — вічний цикл у запитах до першого кроку.
            Array.Fill(_table, -1);
            _neighborStart = new int[n];
            _neighborCount = new int[n];
            _neighbors = new int[n * MaxNeighbors];
            _neighborR = new float[n * MaxNeighbors];
            _parent = new int[n];
        }

        /// <summary>Відстань між частинками у спокійній калюжі, м (оцінка для розкиду нової води).</summary>
        float RestSpacing => _config.InteractionRadius * 0.45f;

        public int Count => _count;
        public int Capacity => _position.Length;

        int _limit = int.MaxValue;

        /// <summary>
        /// Скільки частинок дозволено (налаштування «вода на карті»), не більше за <see cref="Capacity"/>.
        /// Понад ліміт зникає найстаріша вода: нова завжди з'являється. Порядок у масивах — від найстаріших.
        /// </summary>
        public int Limit
        {
            get => Mathf.Min(_limit, Capacity);
            set => _limit = Mathf.Max(1, value);
        }
        public int IslandCount => _islandCount;
        /// <summary>Межі острова (для пошуку тіл, що його топчуть).</summary>
        public Bounds IslandBounds(int island) => _islandBounds[island];
        public Vector3 Position(int i) => _position[i];

        /// <summary>
        /// Позиція для показу між кроками: від початку останнього кроку (<paramref name="t"/> = 0) до кінця (1).
        /// Симуляція крокує рідше за кадри — так вода рухається плавно щокадру.
        /// </summary>
        public Vector3 DisplayPosition(int i, float t) => Vector3.LerpUnclamped(_stepStart[i], _position[i], t);
        public Vector3 Velocity(int i) => _velocity[i];
        public Vector3 Normal(int i) => _normal[i];
        public float Volume(int i) => _volume[i];
        public bool Airborne(int i) => _airborne[i];
        /// <summary>Під струмом (ставить електрика по островах).</summary>
        public bool Electrified(int i) => _electrified[i];
        public void SetElectrified(int i, bool value) => _electrified[i] = value;
        public int Id(int i) => _id[i];
        /// <summary>Острів (зв'язана вода) частинки; -1 — у польоті. Актуально після <see cref="RebuildIslands"/>.</summary>
        public int Island(int i) => _island[i];

        public float TotalVolume
        {
            get
            {
                float sum = 0f;
                for (int i = 0; i < _count; i++) sum += _volume[i];
                return sum;
            }
        }

        // ================= Додавання =================

        /// <summary>
        /// Додати воду. <paramref name="grounded"/> — точка на підлозі з нормаллю <paramref name="normal"/>
        /// (вода одразу тече); інакше вода летить зі швидкістю <paramref name="velocity"/>.
        /// Порція ділиться на частинки з легким розкидом.
        /// </summary>
        public void Add(Vector3 point, Vector3 velocity, float volume, bool grounded, Vector3 normal, float spread = 0.4f)
        {
            if (volume <= 0f) return;
            int n = Mathf.Max(1, Mathf.RoundToInt(volume / _config.ParticleVolume));
            float each = volume / n;
            if (normal.sqrMagnitude < 1e-6f) normal = Vector3.up;
            normal.Normalize();
            // Порція одразу займає приблизно свою площу спокою — без «вибуху» від тиску.
            float jitter = RestSpacing * 0.6f * Mathf.Sqrt(n);

            for (int k = 0; k < n; k++)
            {
                var offset = Tangent(RandomInsideCircle() * jitter, normal);
                var radial = offset.sqrMagnitude > 1e-8f ? offset.normalized : Tangent(RandomOnCircle(), normal);
                var v = velocity + radial * (spread * (0.5f + 0.5f * (float)_random.NextDouble()));
                var p = point + offset;

                if (_count >= Limit) RemoveOldest(_count - Limit + 1);

                int i = _count++;
                _position[i] = p;
                _previous[i] = p;
                _probed[i] = p;
                _cast[i] = p;
                _stepStart[i] = p;
                _velocity[i] = grounded ? Tangent(v, normal) : v;
                _normal[i] = normal;
                _volume[i] = each;
                _airborne[i] = !grounded;
                _electrified[i] = false;
                _dead[i] = false;
                _id[i] = _nextId++;
                _island[i] = -1;
                if (_nextId >= 0xFFFF) _nextId = 1; // id влазить у ushort мережі
            }
        }

        /// <summary>
        /// Струмінь: за останні <paramref name="duration"/> с із сопла <paramref name="origin"/> вилетіло
        /// <paramref name="volume"/> води зі швидкістю <paramref name="velocity"/>. Частинки розкладаються
        /// вздовж дуги за свій «вік» (струмінь суцільний, а не пачками раз на тік); якщо на шляху від сопла
        /// щось є (стіна, гравець) — частинка стартує із сопла, і зіткнення рахує звичайний політ.
        /// <paramref name="spread"/> — розкид швидкості поперек струменя, м/с.
        /// </summary>
        public void AddStream(Vector3 origin, Vector3 velocity, float volume, float duration, float spread)
        {
            if (volume <= 0f) return;
            // Частинки цілі: дрібна порція (пульверизатор — соті літра за тік) дає частинку з імовірністю
            // за об'ємом, а не крихітну частинку щотіку. Об'єм зберігається в середньому.
            float exact = volume / _config.ParticleVolume;
            int n = Mathf.FloorToInt(exact + (float)_random.NextDouble());
            if (n <= 0) return;
            float each = exact >= 1f ? volume / n : _config.ParticleVolume;
            var g = new Vector3(0f, -_config.Gravity, 0f);
            var forward = velocity.sqrMagnitude > 1e-6f ? velocity.normalized : Vector3.up;
            for (int k = 0; k < n; k++)
            {
                float age = duration * (k + (float)_random.NextDouble()) / n;
                var jitter = RandomInsideSphere() * spread;
                jitter -= Vector3.Dot(jitter, forward) * forward;
                var v0 = velocity + jitter;
                var p = origin + v0 * age + g * (0.5f * age * age);
                var v = v0 + g * age;
                if (_world.CastAirborne(origin, p, _config.CollisionRadius, out _))
                {
                    p = origin;
                    v = v0;
                }
                Add(p, v, each, false, Vector3.up, 0f);
            }
        }

        /// <summary>Оновити хеш після додавання (запити бачать нову воду ще до кроку).</summary>
        public void RefreshQueries() => BuildHash();

        /// <summary>
        /// Тіло (гравець, ящик) проходить крізь воду: штовхає частинки в радіусі по горизонталі.
        /// <paramref name="center"/> — низ або центр тіла: вода береться від 1.3 м нижче до 0.5 м вище.
        /// </summary>
        public void Push(Vector3 center, float radius, Vector3 bodyVelocity, float strength)
        {
            float r2 = radius * radius;
            for (int i = 0; i < _count; i++)
            {
                if (_airborne[i]) continue;
                var d = _position[i] - center;
                if (d.y < -1.3f || d.y > 0.5f) continue;
                d.y = 0f;
                float sqr = d.sqrMagnitude;
                if (sqr > r2) continue;
                float w = 1f - Mathf.Sqrt(sqr) / radius;
                var away = sqr > 1e-6f ? d / Mathf.Sqrt(sqr) : Tangent(RandomOnCircle(), _normal[i]);
                var push = Tangent(bodyVelocity, _normal[i]) + away * bodyVelocity.magnitude * 0.5f;
                _velocity[i] = Vector3.Lerp(_velocity[i], push, Mathf.Clamp01(w * strength));
                _probed[i] = new Vector3(float.MaxValue, 0f, 0f); // перевірити підлогу
            }
        }

        public void Clear()
        {
            for (int i = 0; i < _count; i++) RemovedIds.Add(_id[i]);
            _count = 0;
            _islandCount = 0;
            BuildHash();
        }

        /// <summary>Частинка для чекпойнта.</summary>
        public readonly struct ParticleSnapshot
        {
            public readonly Vector3 Position, Velocity, Normal;
            public readonly float Volume;
            public readonly bool Airborne;

            public ParticleSnapshot(Vector3 position, Vector3 velocity, Vector3 normal, float volume, bool airborne)
            {
                Position = position;
                Velocity = velocity;
                Normal = normal;
                Volume = volume;
                Airborne = airborne;
            }
        }

        public ParticleSnapshot[] Capture()
        {
            var result = new ParticleSnapshot[_count];
            for (int i = 0; i < _count; i++)
                result[i] = new ParticleSnapshot(_position[i], _velocity[i], _normal[i], _volume[i], _airborne[i]);
            return result;
        }

        /// <summary>Повернути знімок (замість поточної води; частинки — з новими id). Понад <see cref="Limit"/> — без найстаріших.</summary>
        public void Restore(ParticleSnapshot[] snapshot)
        {
            Clear();
            for (int k = Mathf.Max(0, snapshot.Length - Limit); k < snapshot.Length; k++)
            {
                var s = snapshot[k];
                int i = _count++;
                _position[i] = _previous[i] = _probed[i] = _cast[i] = _stepStart[i] = s.Position;
                _velocity[i] = s.Velocity;
                _normal[i] = s.Normal;
                _volume[i] = s.Volume;
                _airborne[i] = s.Airborne;
                _electrified[i] = false;
                _dead[i] = false;
                _id[i] = _nextId++;
                _island[i] = -1;
                if (_nextId >= 0xFFFF) _nextId = 1;
            }
            RebuildIslands();
        }

        // ================= Крок =================

        public void Step(float dt)
        {
            if (dt <= 0f || _count == 0) return;
            EnforceLimit();
            Array.Copy(_position, _stepStart, _count);
            int substeps = Mathf.Clamp(Mathf.CeilToInt(dt / _config.MaxSubstep), 1, _config.MaxSubsteps);
            float h = Mathf.Min(dt / substeps, _config.MaxSubstep);
            for (int s = 0; s < substeps; s++) Substep(h);
            BuildHash();
        }

        // Понад ліміт (вода прибула або ліміт зменшили) — зникає найстаріша вода.
        void EnforceLimit()
        {
            if (_count > Limit) RemoveOldest(_count - Limit);
        }

        // Прибрати count найстаріших частинок (початок масивів: Compact зберігає порядок додавання).
        void RemoveOldest(int count)
        {
            count = Mathf.Min(count, _count);
            if (count <= 0) return;
            for (int i = 0; i < count; i++) _dead[i] = true;
            Compact();
        }

        void Substep(float dt)
        {
            ApplyForces(dt);
            // Сусіди — раз на підкрок: за підкрок частинка зсувається на сантиметри при радіусі
            // взаємодії в десятки сантиметрів, а відстані в'язкість і тиск рахують наново.
            BuildNeighbors();
            ApplyViscosity(dt);

            for (int i = 0; i < _count; i++)
            {
                _previous[i] = _position[i];
                _position[i] += _velocity[i] * dt;
            }

            Relax(dt);

            for (int i = 0; i < _count; i++)
            {
                if (_airborne[i]) MoveAirborne(i, dt);
                else MoveGrounded(i, dt);
            }

            if (_config.EvaporationPerSecond > 0f)
            {
                for (int i = 0; i < _count; i++)
                {
                    _volume[i] -= _config.EvaporationPerSecond * dt;
                    if (_volume[i] <= 0f) _dead[i] = true;
                }
            }
            Compact();
        }

        // Гравітація: у польоті — повна, на поверхні — вздовж схилу (якщо він крутіший за поріг); тертя.
        void ApplyForces(float dt)
        {
            var g = new Vector3(0f, -_config.Gravity, 0f);
            float damping = 1f / (1f + _config.Friction * dt);
            for (int i = 0; i < _count; i++)
            {
                if (_airborne[i])
                {
                    _velocity[i] += g * dt;
                    continue;
                }
                var n = _normal[i];
                var slope = g - Vector3.Dot(g, n) * n;
                if (slope.magnitude > _config.SlopeStaticAccel) _velocity[i] += slope * dt;
                _velocity[i] = Tangent(_velocity[i], n) * damping;
            }
        }

        // В'язкість (Clavet): сусіди, що зближуються, гасять відносну швидкість.
        void ApplyViscosity(float dt)
        {
            // Скалярна арифметика замість операторів Vector3 — у Mono це помітно швидше.
            float radius = _config.InteractionRadius;
            float invRadius = 1f / radius;
            float linear = _config.ViscosityLinear, quadratic = _config.ViscosityQuadratic;
            for (int i = 0; i < _count; i++)
            {
                if (_airborne[i]) continue;
                int start = _neighborStart[i], end = start + _neighborCount[i];
                var pi = _position[i];
                for (int k = start; k < end; k++)
                {
                    int j = _neighbors[k];
                    if (j <= i) continue;
                    float r = _neighborR[k];
                    if (r < 1e-5f || r >= radius) continue;
                    var pj = _position[j];
                    float inv = 1f / r;
                    float dx = (pj.x - pi.x) * inv, dy = (pj.y - pi.y) * inv, dz = (pj.z - pi.z) * inv;
                    var vi = _velocity[i];
                    var vj = _velocity[j];
                    float u = (vi.x - vj.x) * dx + (vi.y - vj.y) * dy + (vi.z - vj.z) * dz;
                    if (u <= 0f) continue;
                    float impulse = dt * (1f - r * invRadius) * (linear * u + quadratic * u * u);
                    float mi = _volume[i], mj = _volume[j], sum = mi + mj;
                    float a = impulse * (mj / sum), b = impulse * (mi / sum);
                    _velocity[i] = new Vector3(vi.x - dx * a, vi.y - dy * a, vi.z - dz * a);
                    _velocity[j] = new Vector3(vj.x + dx * b, vj.y + dy * b, vj.z + dz * b);
                }
            }
        }

        // Подвійна густина (Clavet): тиск розсуває густе, від'ємний тиск стягує рідке; ближній тиск не дає злипнутись у точку.
        void Relax(float dt)
        {
            float radius = _config.InteractionRadius;
            float invRadius = 1f / radius;
            float m0 = _config.ParticleVolume;
            float dt2 = dt * dt;
            for (int i = 0; i < _count; i++)
            {
                if (_airborne[i]) continue;
                int start = _neighborStart[i], end = start + _neighborCount[i];
                float density = 0f, near = 0f;
                var pi = _position[i];
                for (int k = start; k < end; k++)
                {
                    int j = _neighbors[k];
                    var pj = _position[j];
                    float dx = pj.x - pi.x, dy = pj.y - pi.y, dz = pj.z - pi.z;
                    float r = Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
                    // Відстань знадобиться ще раз нижче (позиції між циклами не змінюються).
                    _neighborR[k] = r;
                    if (r >= radius) continue;
                    float q = 1f - r * invRadius;
                    float w = _volume[j] / m0;
                    density += w * q * q;
                    near += w * q * q * q;
                }
                // Своя маса теж «густина»: важка (злита) частинка займає більше місця.
                density += Mathf.Max(0f, _volume[i] / m0 - 1f);

                float pressure = _config.Stiffness * (density - _config.RestDensity);
                float nearPressure = _config.NearStiffness * near;
                float sx = 0f, sy = 0f, sz = 0f;
                var n = _normal[i];
                float mi = _volume[i];
                for (int k = start; k < end; k++)
                {
                    int j = _neighbors[k];
                    float r = _neighborR[k];
                    if (r >= radius) continue;
                    var pj = _position[j];
                    float dx = pj.x - pi.x, dy = pj.y - pi.y, dz = pj.z - pi.z;
                    float q = 1f - r * invRadius;
                    if (r < 1e-5f)
                    {
                        // Частинки в одній точці — розвести у випадковий бік.
                        var random = Tangent(RandomOnCircle(), n);
                        dx = random.x; dy = random.y; dz = random.z;
                        r = 1f;
                    }
                    float a = dt2 * (pressure * q + nearPressure * q * q) / r;
                    // Зсув уздовж поверхні: прибрати складову по нормалі.
                    dx *= a; dy *= a; dz *= a;
                    float along = dx * n.x + dy * n.y + dz * n.z;
                    dx -= n.x * along; dy -= n.y * along; dz -= n.z * along;
                    float mj = _volume[j], sum = mi + mj;
                    float wj = mi / sum, wi = mj / sum;
                    _position[j] = new Vector3(pj.x + dx * wj, pj.y + dy * wj, pj.z + dz * wj);
                    sx -= dx * wi; sy -= dy * wi; sz -= dz * wi;
                }
                var self = new Vector3(sx, sy, sz);
                // Обмеження зсуву за крок: густо налита вода розтікається, а не «вибухає».
                float maxShift = radius * 0.08f;
                if (self.sqrMagnitude > maxShift * maxShift) self = self.normalized * maxShift;
                _position[i] += self;
            }
        }

        void MoveGrounded(int i, float dt)
        {
            var n = _normal[i];
            var from = _previous[i];
            var to = _position[i];
            var move = to - from;

            // Стіни й предмети — трохи над підлогою, щоб низький поріг не зупиняв воду.
            // Шлях — від останньої перевіреної точки (див. CastSkip), а не лише за цей крок.
            var checkedFrom = _cast[i];
            var path = to - checkedFrom;
            if (path.sqrMagnitude > CastSkip * CastSkip)
            {
                var lift = n * WallProbeLift;
                var checkedTo = to;
                if (_world.Cast(checkedFrom + lift, to + lift, _config.CollisionRadius, out var hit))
                {
                    if (hit.Sink)
                    {
                        _dead[i] = true;
                        return;
                    }
                    if (hit.Normal.y < _config.FloorNormalY)
                    {
                        float length = path.magnitude;
                        var stop = checkedFrom + path * (Mathf.Max(0f, hit.Distance - 0.002f) / length);
                        // Ковзання вздовж стіни: прибрати складову руху в стіну.
                        var rest = to - stop;
                        var wallNormal = Tangent(hit.Normal, n);
                        if (wallNormal.sqrMagnitude > 1e-6f)
                        {
                            wallNormal.Normalize();
                            float into = Vector3.Dot(rest, wallNormal);
                            if (into < 0f) rest -= into * wallNormal;
                            to = stop + rest * 0.5f;
                        }
                        else
                        {
                            to = stop;
                        }
                        checkedTo = stop;
                    }
                }
                _cast[i] = checkedTo;
            }

            var fromProbe = to - _probed[i];
            fromProbe.y = 0f;
            if (fromProbe.sqrMagnitude > ReprobeDistance * ReprobeDistance)
            {
                float lift = _config.StepUp;
                bool found = _world.ProbeFloor(to + Vector3.up * lift, lift + _config.StepDown, out var floor, out var floorNormal, out bool sink);
                if (found && sink)
                {
                    _dead[i] = true;
                    return;
                }
                if (found && floorNormal.y >= _config.FloorNormalY)
                {
                    to = floor;
                    _normal[i] = floorNormal;
                    _probed[i] = to;
                }
                else
                {
                    // Край: сходинка, отвір, край поверху — далі вода летить.
                    _airborne[i] = true;
                    _position[i] = to;
                    _velocity[i] = (to - from) / dt;
                    return;
                }
            }
            else
            {
                // Висота — з площини підлоги, знайденої останньою перевіркою.
                var p0 = _probed[i];
                to.y = n.y > 1e-3f ? p0.y - (n.x * (to.x - p0.x) + n.z * (to.z - p0.z)) / n.y : p0.y;
            }
            _position[i] = to;
            _velocity[i] = Tangent((to - from) / dt, _normal[i]);
        }

        void MoveAirborne(int i, float dt)
        {
            var from = _previous[i];
            var to = _position[i];
            var velocity = _velocity[i];
            if (_world.CastAirborne(from, to, _config.CollisionRadius, out var hit))
            {
                if (hit.Sink)
                {
                    _dead[i] = true;
                    return;
                }
                if (hit.Body)
                {
                    // Гравець: струмінь розбивається бризками й стікає вниз, на ньому вода не лежить.
                    _position[i] = hit.Point + hit.Normal * _config.CollisionRadius;
                    var bounce = Vector3.Reflect(velocity, hit.Normal) * _config.BodyBounce;
                    _velocity[i] = bounce + Tangent(RandomOnCircle(), Vector3.up) * (_config.BodyBounce * velocity.magnitude * 0.3f);
                    return;
                }
                if (hit.Normal.y >= _config.FloorNormalY)
                {
                    // Впала на підлогу: далі тече, частина швидкості лишається.
                    _airborne[i] = false;
                    _normal[i] = hit.Normal;
                    var landing = hit.Point;
                    if (_world.ProbeFloor(hit.Point + hit.Normal * 0.05f, 0.2f, out var floor, out var floorNormal, out _))
                    {
                        landing = floor;
                        _normal[i] = floorNormal;
                    }
                    _position[i] = landing;
                    _probed[i] = landing;
                    _cast[i] = landing;
                    _velocity[i] = Tangent(velocity, _normal[i]) * _config.LandingKeep;
                    Landings.Add(landing);
                    return;
                }
                // Стіна: відскок, далі падає.
                _position[i] = hit.Point + hit.Normal * _config.CollisionRadius;
                _velocity[i] = Vector3.Reflect(velocity, hit.Normal) * _config.WallBounce;
                return;
            }
            if (to.y < _config.KillY) _dead[i] = true;
        }

        // ================= Сусіди =================

        long Key(int x, int y, int z) => ((long)(x + (1 << 20)) << 42) | ((long)(y + (1 << 20)) << 21) | (long)(z + (1 << 20));

        // Клітинки лише по горизонталі (вода на поверхні — «2.5D»): сусідів шукаємо в 9 клітинках,
        // а не в 27; частинки іншого поверху в тій самій клітинці відсіює допуск рівня.
        void Cell(Vector3 p, out int x, out int y, out int z)
        {
            float size = _config.InteractionRadius;
            x = Mathf.FloorToInt(p.x / size);
            y = 0;
            z = Mathf.FloorToInt(p.z / size);
        }

        int Bucket(int x, int y, int z) => ((x * 73856093) ^ (y * 19349663) ^ (z * 83492791)) & _tableMask;

        /// <summary>Перша частинка в кошику клітинки (далі — <c>_cellNext</c>, звіряючи <c>_cellKey</c>).</summary>
        int Head(int x, int y, int z) => _table[Bucket(x, y, z)];

        void BuildHash()
        {
            Array.Fill(_table, -1);
            for (int i = 0; i < _count; i++)
            {
                _cellNext[i] = -1;
                _cellKey[i] = long.MinValue;
                if (_airborne[i] || _dead[i]) continue;
                Cell(_position[i], out int x, out int y, out int z);
                _cellKey[i] = Key(x, y, z);
                int bucket = Bucket(x, y, z);
                _cellNext[i] = _table[bucket];
                _table[bucket] = i;
            }
        }

        void BuildNeighbors()
        {
            BuildHash();
            float radius = _config.InteractionRadius;
            float r2 = radius * radius;
            float level = _config.LevelTolerance;
            for (int i = 0; i < _count; i++)
            {
                int start = i * MaxNeighbors;
                _neighborStart[i] = start;
                _neighborCount[i] = 0;
                if (_airborne[i] || _dead[i]) continue;
                var p = _position[i];
                Cell(p, out int cx, out int cy, out int cz);
                int found = 0;
                for (int dx = -1; dx <= 1 && found < MaxNeighbors; dx++)
                for (int dz = -1; dz <= 1 && found < MaxNeighbors; dz++)
                {
                    long key = Key(cx + dx, cy, cz + dz);
                    for (int j = Head(cx + dx, cy, cz + dz); j >= 0 && found < MaxNeighbors; j = _cellNext[j])
                    {
                        if (j == i || _cellKey[j] != key) continue;
                        var q = _position[j];
                        float ex = q.x - p.x, ey = q.y - p.y, ez = q.z - p.z;
                        float d2 = ex * ex + ey * ey + ez * ez;
                        if (ey > level || ey < -level || d2 >= r2) continue;
                        // Відстань — для в'язкості (позиції до неї не змінюються).
                        _neighborR[start + found] = Mathf.Sqrt(d2);
                        _neighbors[start + found++] = j;
                    }
                }
                _neighborCount[i] = found;
            }
        }

        // ================= Запити =================

        /// <summary>
        /// Найближча частинка на поверхні (не далі <paramref name="maxDistance"/> по горизонталі,
        /// з різницею висот ≤ <paramref name="levelTolerance"/>), або -1.
        /// Для відстаней до радіуса взаємодії — через хеш (актуальний після <see cref="Step"/>).
        /// </summary>
        public int Nearest(Vector3 point, float maxDistance, float levelTolerance, bool includeAirborne = false)
        {
            if (!includeAirborne && maxDistance <= _config.InteractionRadius * 2f)
            {
                int found = -1;
                float bestSqr = maxDistance * maxDistance;
                ForEachNear(point, maxDistance, levelTolerance, (i, sqr) =>
                {
                    if (sqr > bestSqr) return;
                    bestSqr = sqr;
                    found = i;
                });
                return found;
            }
            int best = -1;
            float best2 = maxDistance < float.MaxValue ? maxDistance * maxDistance : float.MaxValue;
            for (int i = 0; i < _count; i++)
            {
                if (_dead[i] || (!includeAirborne && _airborne[i])) continue;
                var d = _position[i] - point;
                if (Mathf.Abs(d.y) > levelTolerance) continue;
                float sqr = d.x * d.x + d.z * d.z;
                if (sqr <= best2)
                {
                    best2 = sqr;
                    best = i;
                }
            }
            return best;
        }

        /// <summary>Скільки води на квадратному метрі під точкою, л/м² (= мм глибини).</summary>
        public float DepthAt(Vector3 point)
        {
            float radius = _config.InteractionRadius;
            float r2 = radius * radius;
            // Ядро poly6 на площині: інтеграл = 1.
            float norm = 4f / (Mathf.PI * Mathf.Pow(radius, 8f));
            float sum = 0f;
            ForEachNear(point, radius, _config.LevelTolerance, (i, sqr) =>
            {
                float t = r2 - sqr;
                sum += _volume[i] * norm * t * t * t;
            });
            return sum;
        }

        /// <summary>Частинки на поверхні в радіусі (по горизонталі) від точки: (індекс, квадрат відстані).</summary>
        public void ForEachNear(Vector3 point, float radius, float levelTolerance, Action<int, float> visit)
        {
            float size = _config.InteractionRadius;
            int reach = Mathf.Max(1, Mathf.CeilToInt(radius / size));
            Cell(point, out int cx, out int cy, out int cz);
            float r2 = radius * radius;
            for (int dx = -reach; dx <= reach; dx++)
            for (int dz = -reach; dz <= reach; dz++)
            {
                long key = Key(cx + dx, cy, cz + dz);
                for (int j = Head(cx + dx, cy, cz + dz); j >= 0; j = _cellNext[j])
                {
                    if (j >= _count || _cellKey[j] != key) continue;
                    var d = _position[j] - point;
                    if (Mathf.Abs(d.y) > levelTolerance) continue;
                    float sqr = d.x * d.x + d.z * d.z;
                    if (sqr < r2) visit(j, sqr);
                }
            }
        }

        /// <summary>Острови: частинки, ближчі за <see cref="FluidConfig.IslandLink"/>, — одна вода.</summary>
        public void RebuildIslands()
        {
            float link = _config.IslandLink * _config.InteractionRadius;
            float link2 = link * link;
            BuildNeighbors();
            for (int i = 0; i < _count; i++) _parent[i] = i;
            for (int i = 0; i < _count; i++)
            {
                if (_airborne[i]) continue;
                int start = _neighborStart[i], end = start + _neighborCount[i];
                for (int k = start; k < end; k++)
                {
                    int j = _neighbors[k];
                    if (j <= i || _airborne[j]) continue;
                    if ((_position[j] - _position[i]).sqrMagnitude > link2) continue;
                    Union(i, j);
                }
            }
            // Компактні номери островів.
            _islandCount = 0;
            for (int i = 0; i < _count; i++) _island[i] = -1;
            for (int i = 0; i < _count; i++)
            {
                if (_airborne[i]) continue;
                int root = Find(i);
                if (_island[root] < 0) _island[root] = _islandCount++;
                _island[i] = _island[root];
            }
            if (_islandBounds.Length < _islandCount) _islandBounds = new Bounds[Mathf.Max(_islandCount, _islandBounds.Length * 2)];
            var seen = new bool[_islandCount];
            for (int i = 0; i < _count; i++)
            {
                int island = _island[i];
                if (island < 0) continue;
                if (!seen[island])
                {
                    seen[island] = true;
                    _islandBounds[island] = new Bounds(_position[i], Vector3.zero);
                }
                else _islandBounds[island].Encapsulate(_position[i]);
            }
        }

        int Find(int i)
        {
            while (_parent[i] != i)
            {
                _parent[i] = _parent[_parent[i]];
                i = _parent[i];
            }
            return i;
        }

        void Union(int a, int b)
        {
            a = Find(a);
            b = Find(b);
            if (a != b) _parent[b] = a;
        }

        // ================= Службове =================

        void Compact()
        {
            int write = 0;
            for (int read = 0; read < _count; read++)
            {
                if (_dead[read])
                {
                    RemovedIds.Add(_id[read]);
                    continue;
                }
                if (write != read)
                {
                    _position[write] = _position[read];
                    _previous[write] = _previous[read];
                    _velocity[write] = _velocity[read];
                    _normal[write] = _normal[read];
                    _probed[write] = _probed[read];
                    _cast[write] = _cast[read];
                    _stepStart[write] = _stepStart[read];
                    _volume[write] = _volume[read];
                    _airborne[write] = _airborne[read];
                    _electrified[write] = _electrified[read];
                    _id[write] = _id[read];
                    _island[write] = _island[read];
                }
                _dead[write] = false;
                write++;
            }
            _count = write;
        }

        static Vector3 Tangent(Vector3 v, Vector3 n) => v - Vector3.Dot(v, n) * n;

        Vector3 RandomInsideCircle()
        {
            double a = _random.NextDouble() * Math.PI * 2.0;
            double r = Math.Sqrt(_random.NextDouble());
            return new Vector3((float)(Math.Cos(a) * r), 0f, (float)(Math.Sin(a) * r));
        }

        Vector3 RandomInsideSphere()
        {
            while (true)
            {
                var v = new Vector3((float)_random.NextDouble() * 2f - 1f, (float)_random.NextDouble() * 2f - 1f, (float)_random.NextDouble() * 2f - 1f);
                if (v.sqrMagnitude <= 1f) return v;
            }
        }

        Vector3 RandomOnCircle()
        {
            double a = _random.NextDouble() * Math.PI * 2.0;
            return new Vector3((float)Math.Cos(a), 0f, (float)Math.Sin(a));
        }
    }
}

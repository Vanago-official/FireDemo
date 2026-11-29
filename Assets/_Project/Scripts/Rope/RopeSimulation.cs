using UnityEngine;

namespace FireDemo.Rope
{
    /// <summary>Колізії точки мотузки зі світом.</summary>
    public interface IRopeCollision
    {
        /// <summary>Точка влізла в щось — виштовхнути. true — виштовхнуто; normal — куди.</summary>
        bool Resolve(ref Vector3 point, float radius, out Vector3 normal);

        /// <summary>
        /// Точка рухається з <paramref name="from"/> у <paramref name="to"/>: якщо на шляху поверхня — зупинити
        /// перед нею (щоб тонку підлогу не проскочити за крок). true — зупинено; normal — нормаль поверхні.
        /// </summary>
        bool Sweep(Vector3 from, ref Vector3 to, float radius, out Vector3 normal);
    }

    /// <summary>Параметри симуляції (з <see cref="RopeConfig"/>).</summary>
    public struct RopeSettings
    {
        public float Radius;
        /// <summary>
        /// Жорсткість на згин (0..1): точки через одну не ближчі за 2 × сегмент × це. 0 — шнурок, 0.9 — пожежний рукав.
        /// </summary>
        public float Stiffness;
        /// <summary>Мотузка не проходить сама крізь себе.</summary>
        public bool SelfCollision;
        public int Iterations;
        public Vector3 Gravity;
        /// <summary>Скільки швидкості лишається за крок (0..1).</summary>
        public float Damping;
        /// <summary>Тертя об поверхню (0..1): наскільки гаситься ковзання точки, що торкається.</summary>
        public float Friction;
        /// <summary>Дотик вважається «зачепом за кут», якщо |normal.y| менше за це (не підлога).</summary>
        public float WrapMaxNormalY;
        /// <summary>Нижче цього зсуву за крок (м) точка вважається нерухомою.</summary>
        public float SleepThreshold;
        /// <summary>Кінець стрибнув далі за це (м) — мотузку перекладаємо заново.</summary>
        public float TeleportDistance;
    }

    /// <summary>
    /// Мотузка (шланг, дріт, шнур) — verlet-точки між двома закріпленими кінцями. Чиста логіка:
    /// колізії ззовні (<see cref="IRopeCollision"/>). Сегменти не розтягуються, але можуть провисати.
    /// Точки, що вперлися збоку (у кут, стовп, ящик), — «зачепи»: по них рахується, скільки мотузки
    /// вже витрачено (<see cref="GetLeash"/>), — так зачеплений рукав «коротшає».
    /// </summary>
    public sealed class RopeSimulation
    {
        const int SleepSteps = 10;

        Vector3[] _pos = new Vector3[0];
        Vector3[] _prev = new Vector3[0];
        Vector3[] _start = new Vector3[0];
        bool[] _wrap = new bool[0];
        int _count;
        float _segment;
        int _quietSteps;
        int _pinIndex = -1;
        Vector3 _pinPosition;

        public int Count => _count;
        public bool IsInitialized => _count >= 2;
        public bool IsSleeping => _quietSteps >= SleepSteps;
        public Vector3 this[int index] => _pos[index];
        public bool IsWrapped(int index) => _wrap[index];
        public int PinIndex => _pinIndex;
        public float SegmentLength => _segment;

        /// <summary>
        /// Тримати точку <paramref name="index"/> у <paramref name="position"/> (гравець схопив мотузку).
        /// Кінці (0 і останню) тримати не можна — вони й так закріплені.
        /// </summary>
        public void SetPin(int index, Vector3 position)
        {
            if (index <= 0 || (IsInitialized && index >= _count - 1)) { ClearPin(); return; }
            if (_pinIndex != index || (_pinPosition - position).sqrMagnitude > 1e-8f) _quietSteps = 0;
            _pinIndex = index;
            _pinPosition = position;
        }

        public void ClearPin()
        {
            if (_pinIndex >= 0) _quietSteps = 0;
            _pinIndex = -1;
        }

        /// <summary>
        /// На скільки вся мотузка довша за норму, м (сума надлишків сегментів): мотузку тягнуть сильніше, ніж вона дає.
        /// </summary>
        public float TotalStretch()
        {
            if (!IsInitialized) return 0f;
            float stretch = 0f;
            for (int i = 0; i < _count - 1; i++)
                stretch += Mathf.Max(0f, Vector3.Distance(_pos[i], _pos[i + 1]) - _segment);
            return stretch;
        }

        /// <summary>
        /// Точка мотузки, найближча до променя (приціл): не далі <paramref name="maxRadius"/> від променя і
        /// не далі <paramref name="maxDistance"/> вздовж нього. Кінці не беруться. -1 — немає.
        /// </summary>
        public int ClosestToRay(Vector3 origin, Vector3 direction, float maxDistance, float maxRadius, out float alongRay)
        {
            alongRay = 0f;
            if (!IsInitialized) return -1;
            direction = direction.normalized;
            int best = -1;
            float bestScore = float.MaxValue;
            for (int i = 1; i < _count - 1; i++)
            {
                var toPoint = _pos[i] - origin;
                float along = Vector3.Dot(toPoint, direction);
                if (along < 0f || along > maxDistance) continue;
                float off = (toPoint - direction * along).sqrMagnitude;
                if (off > maxRadius * maxRadius) continue;
                // Ближче до променя важливіше, ближче до очей — трохи.
                float score = off + along * 0.001f;
                if (score >= bestScore) continue;
                bestScore = score;
                best = i;
                alongRay = along;
            }
            return best;
        }

        /// <summary>Скинути: наступний крок перекладе мотузку заново.</summary>
        public void Clear()
        {
            _count = 0;
            _quietSteps = 0;
        }

        /// <summary>Копія точок (чекпойнт).</summary>
        public Vector3[] CopyPoints()
        {
            var points = new Vector3[_count];
            System.Array.Copy(_pos, points, _count);
            return points;
        }

        /// <summary>Покласти мотузку точно по точках, нерухомо. Менше двох — скинути (<see cref="Clear"/>).</summary>
        public void SetPoints(Vector3[] points)
        {
            if (points == null || points.Length < 2)
            {
                Clear();
                return;
            }
            Reset(points[0], points[^1], 1f, points.Length);
            for (int i = 0; i < points.Length; i++) _pos[i] = _prev[i] = _start[i] = points[i];
        }

        /// <summary>
        /// Покласти мотузку від a до b прямою. Без провису: про підлогу симуляція тут не знає, а провис нижче
        /// за неї лишив би точки під підлогою назавжди. Провисне сама — гравітацією, з колізіями.
        /// </summary>
        public void Reset(Vector3 a, Vector3 b, float length, int count)
        {
            count = Mathf.Max(2, count);
            if (_pos.Length != count)
            {
                _pos = new Vector3[count];
                _prev = new Vector3[count];
                _start = new Vector3[count];
                _wrap = new bool[count];
            }
            _count = count;
            _segment = Mathf.Max(0.01f, length) / (count - 1);
            for (int i = 0; i < count; i++)
            {
                var p = Vector3.Lerp(a, b, i / (float)(count - 1));
                _pos[i] = _prev[i] = _start[i] = p;
                _wrap[i] = false;
            }
            _quietSteps = 0;
        }

        /// <summary>Крок симуляції. Кінці — у a і b. Якщо змінилась кількість точок чи кінець стрибнув — перекладає.</summary>
        public void Step(Vector3 a, Vector3 b, float length, int count, float dt, in RopeSettings s, IRopeCollision collision)
        {
            count = Mathf.Max(2, count);
            if (!IsInitialized || _count != count ||
                (a - _pos[0]).sqrMagnitude > s.TeleportDistance * s.TeleportDistance ||
                (b - _pos[_count - 1]).sqrMagnitude > s.TeleportDistance * s.TeleportDistance)
            {
                Reset(a, b, length, count);
            }
            _segment = Mathf.Max(0.01f, length) / (_count - 1);

            float eps = s.SleepThreshold * s.SleepThreshold;
            bool endsMoved = (a - _pos[0]).sqrMagnitude > eps || (b - _pos[_count - 1]).sqrMagnitude > eps;
            if (_pinIndex >= _count - 1) _pinIndex = -1;
            if (_pinIndex > 0 && (_pinPosition - _pos[_pinIndex]).sqrMagnitude > eps) endsMoved = true;
            if (endsMoved) _quietSteps = 0;
            else if (IsSleeping) return;

            int last = _count - 1;
            var gravityStep = s.Gravity * (dt * dt);
            for (int i = 1; i < last; i++)
            {
                var velocity = (_pos[i] - _prev[i]) * s.Damping;
                _prev[i] = _start[i] = _pos[i];
                _pos[i] += velocity + gravityStep;
            }
            _pos[0] = _prev[0] = a;
            _pos[last] = _prev[last] = b;
            if (_pinIndex > 0)
            {
                // Рука не тягне далі, ніж дає мотузка від закріпленого кінця a: інакше вона розтягується, як гума.
                var pin = _pinPosition;
                float reach = _pinIndex * _segment;
                var fromA = pin - a;
                if (fromA.sqrMagnitude > reach * reach) pin = a + fromA.normalized * reach;
                _pos[_pinIndex] = _prev[_pinIndex] = _start[_pinIndex] = pin;
            }

            int iterations = Mathf.Max(1, s.Iterations);
            for (int it = 0; it < iterations; it++)
            {
                SolveLengths();
                SolveBending(s.Stiffness);
                // Колізії — посередині й наприкінці ітерацій: дешевше, ніж щоразу, і мотузка не провалюється.
                if (collision != null && (it == iterations / 2 || it == iterations - 1))
                    Collide(collision, s, record: it == iterations - 1);
                // Сама з собою — кожну другу ітерацію: петлі лягають одна на одну, а не крізь.
                if (s.SelfCollision && (it & 1) == 1) CollideSelf(s.Radius);
            }

            float maxMove = 0f;
            for (int i = 1; i < last; i++) maxMove = Mathf.Max(maxMove, (_pos[i] - _prev[i]).sqrMagnitude);
            _quietSteps = maxMove < eps ? _quietSteps + 1 : 0;
        }

        // Сегмент довший за норму — стягуємо (коротший — ні: мотузка провисає, а не пружинить).
        void SolveLengths()
        {
            int last = _count - 1;
            for (int i = 0; i < last; i++)
            {
                var delta = _pos[i + 1] - _pos[i];
                float distance = delta.magnitude;
                if (distance <= _segment || distance < 1e-6f) continue;
                var correction = delta * ((distance - _segment) / distance);
                bool pinnedA = IsPinned(i), pinnedB = IsPinned(i + 1);
                if (pinnedA && pinnedB) continue;
                if (pinnedA) _pos[i + 1] -= correction;
                else if (pinnedB) _pos[i] += correction;
                else
                {
                    _pos[i] += correction * 0.5f;
                    _pos[i + 1] -= correction * 0.5f;
                }
            }
        }

        // Згин: точки через одну розсуваємо, якщо вони ближчі за мінімум — мотузка не складається хвилями.
        void SolveBending(float stiffness)
        {
            if (stiffness <= 0f) return;
            float min = 2f * _segment * Mathf.Clamp01(stiffness);
            for (int i = 0; i + 2 < _count; i++)
            {
                var delta = _pos[i + 2] - _pos[i];
                float distance = delta.magnitude;
                if (distance >= min || distance < 1e-6f) continue;
                var correction = delta * ((min - distance) / distance * 0.5f);
                bool pinnedA = IsPinned(i), pinnedB = IsPinned(i + 2);
                if (pinnedA && pinnedB) continue;
                if (pinnedA) _pos[i + 2] += correction * 2f;
                else if (pinnedB) _pos[i] -= correction * 2f;
                else
                {
                    _pos[i] -= correction;
                    _pos[i + 2] += correction;
                }
            }
        }

        bool IsPinned(int i) => i == 0 || i == _count - 1 || i == _pinIndex;

        // Сегменти, що не сусідять, не ближче за товщину мотузки (найближчі точки двох відрізків).
        void CollideSelf(float radius)
        {
            float minDistance = radius * 2f;
            float minSq = minDistance * minDistance;
            float reach = _segment + minDistance;
            float reachSq = reach * reach;
            int segments = _count - 1;
            for (int i = 0; i < segments; i++)
            {
                var midI = (_pos[i] + _pos[i + 1]) * 0.5f;
                for (int j = i + 2; j < segments; j++)
                {
                    var midJ = (_pos[j] + _pos[j + 1]) * 0.5f;
                    if ((midI - midJ).sqrMagnitude > reachSq) continue;
                    ClosestOnSegments(_pos[i], _pos[i + 1], _pos[j], _pos[j + 1], out float u, out float v);
                    var pi = Vector3.Lerp(_pos[i], _pos[i + 1], u);
                    var pj = Vector3.Lerp(_pos[j], _pos[j + 1], v);
                    var delta = pi - pj;
                    float sq = delta.sqrMagnitude;
                    if (sq >= minSq) continue;
                    float distance = Mathf.Sqrt(sq);
                    // Збіглися точно — розводимо вгору.
                    var normal = distance > 1e-5f ? delta / distance : Vector3.up;
                    var push = normal * ((minDistance - distance) * 0.5f);
                    Move(i, push * (1f - u));
                    Move(i + 1, push * u);
                    Move(j, -push * (1f - v));
                    Move(j + 1, -push * v);
                }
            }
        }

        void Move(int i, Vector3 delta)
        {
            if (!IsPinned(i)) _pos[i] += delta;
        }

        // Параметри u, v (0..1) найближчих точок відрізків p1-q1 і p2-q2.
        static void ClosestOnSegments(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out float u, out float v)
        {
            var d1 = q1 - p1;
            var d2 = q2 - p2;
            var r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            if (a < 1e-10f && e < 1e-10f) { u = v = 0f; return; }
            if (a < 1e-10f) { u = 0f; v = Mathf.Clamp01(f / e); return; }
            float c = Vector3.Dot(d1, r);
            if (e < 1e-10f) { v = 0f; u = Mathf.Clamp01(-c / a); return; }
            float b = Vector3.Dot(d1, d2);
            float denom = a * e - b * b;
            u = denom > 1e-10f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
            v = (b * u + f) / e;
            if (v < 0f) { v = 0f; u = Mathf.Clamp01(-c / a); }
            else if (v > 1f) { v = 1f; u = Mathf.Clamp01((b - c) / a); }
        }

        void Collide(IRopeCollision collision, in RopeSettings s, bool record)
        {
            int last = _count - 1;
            float sweepMin = s.Radius * 0.5f;
            for (int i = 1; i < last; i++)
            {
                if (i == _pinIndex) { if (record) _wrap[i] = false; continue; }
                // Спершу — шлях від початку кроку: не проскочити тонку підлогу чи стіну.
                var sweepNormal = Vector3.zero;
                bool swept = (_pos[i] - _start[i]).sqrMagnitude > sweepMin * sweepMin &&
                             collision.Sweep(_start[i], ref _pos[i], s.Radius, out sweepNormal);
                bool hit = collision.Resolve(ref _pos[i], s.Radius, out var normal);
                if (swept && !hit)
                {
                    hit = true;
                    normal = sweepNormal;
                }
                if (hit)
                {
                    // Тертя: точка, що торкається, менше ковзає — тому мотузка й чіпляється.
                    _prev[i] = Vector3.Lerp(_prev[i], _pos[i], s.Friction);
                }
                if (record) _wrap[i] = hit && Mathf.Abs(normal.y) < s.WrapMaxNormalY;
            }

            // Середини сегментів: кут ящика чи тонкий стовп не проскочить між точками.
            for (int i = 0; i < last; i++)
            {
                var mid = (_pos[i] + _pos[i + 1]) * 0.5f;
                var pushed = mid;
                if (!collision.Resolve(ref pushed, s.Radius, out var midNormal)) continue;
                var push = pushed - mid;
                bool pinnedA = IsPinned(i), pinnedB = IsPinned(i + 1);
                if (pinnedA && pinnedB) continue;
                // Штовхаємо обидва кінці сегмента (закріплений — не рухаємо, вільному — подвійно).
                if (pinnedA) _pos[i + 1] += push * 2f;
                else if (pinnedB) _pos[i] += push * 2f;
                else
                {
                    _pos[i] += push;
                    _pos[i + 1] += push;
                }
                if (record && Mathf.Abs(midNormal.y) < s.WrapMaxNormalY)
                {
                    if (!pinnedA) _wrap[i] = true;
                    if (!pinnedB) _wrap[i + 1] = true;
                }
            }
        }

        /// <summary>
        /// Повідець: від останнього зачепу (найближчого до кінця b) лишилось <paramref name="remaining"/> мотузки.
        /// Витрачене — натягнутий шлях a → зачепи → pivot. Без зачепів — pivot = a, remaining = length. true — є зачеп.
        /// </summary>
        public bool GetLeash(float length, out Vector3 pivot, out float remaining)
        {
            pivot = IsInitialized ? _pos[0] : Vector3.zero;
            remaining = length;
            if (!IsInitialized) return false;

            // Мотузку тримає гравець — повідець рахується від руки: решта мотузки тягнеться за нею.
            int start = _pinIndex > 0 && _pinIndex < _count - 1 ? _pinIndex : 0;
            int lastWrap = -1;
            for (int i = _count - 2; i > start; i--)
            {
                if (_wrap[i]) { lastWrap = i; break; }
            }
            if (lastWrap < 0)
            {
                if (start == 0) return false;
                pivot = _pos[start];
                remaining = Mathf.Max(0f, length - start * _segment);
                return true;
            }

            float used = start * _segment;
            var from = _pos[start];
            for (int i = start + 1; i <= lastWrap; i++)
            {
                if (!_wrap[i]) continue;
                used += Vector3.Distance(from, _pos[i]);
                from = _pos[i];
            }
            pivot = _pos[lastWrap];
            remaining = Mathf.Max(0f, length - used);
            return true;
        }

        /// <summary>Скільки точок для мотузки такої довжини.</summary>
        public static int PointCount(float length, float segmentLength, int min, int max) =>
            Mathf.Clamp(Mathf.CeilToInt(length / Mathf.Max(0.05f, segmentLength)) + 1, min, max);
    }
}

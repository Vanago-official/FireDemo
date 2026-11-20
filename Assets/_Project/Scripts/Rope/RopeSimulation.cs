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

        public int Count => _count;
        public bool IsInitialized => _count >= 2;
        public bool IsSleeping => _quietSteps >= SleepSteps;
        public Vector3 this[int index] => _pos[index];
        public bool IsWrapped(int index) => _wrap[index];

        /// <summary>Скинути: наступний крок перекладе мотузку заново.</summary>
        public void Clear()
        {
            _count = 0;
            _quietSteps = 0;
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

            int iterations = Mathf.Max(1, s.Iterations);
            for (int it = 0; it < iterations; it++)
            {
                SolveLengths();
                // Колізії — посередині й наприкінці ітерацій: дешевше, ніж щоразу, і мотузка не провалюється.
                if (collision != null && (it == iterations / 2 || it == iterations - 1))
                    Collide(collision, s, record: it == iterations - 1);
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
                bool pinnedA = i == 0, pinnedB = i + 1 == last;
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

        void Collide(IRopeCollision collision, in RopeSettings s, bool record)
        {
            int last = _count - 1;
            float sweepMin = s.Radius * 0.5f;
            for (int i = 1; i < last; i++)
            {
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
                bool pinnedA = i == 0, pinnedB = i + 1 == last;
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

            int lastWrap = -1;
            for (int i = _count - 2; i >= 1; i--)
            {
                if (_wrap[i]) { lastWrap = i; break; }
            }
            if (lastWrap < 0) return false;

            float used = 0f;
            var from = _pos[0];
            for (int i = 1; i <= lastWrap; i++)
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

using System.Collections.Generic;

namespace FireDemo.Core
{
    /// <summary>Тікається в Update через <see cref="GameTicker"/> (лише поки зареєстрований).</summary>
    public interface ITickable { void Tick(float dt); }

    /// <summary>Тікається в LateUpdate через <see cref="GameTicker"/>.</summary>
    public interface ILateTickable { void LateTick(float dt); }

    /// <summary>Тікається у FixedUpdate через <see cref="GameTicker"/>.</summary>
    public interface IFixedTickable { void FixedTick(float dt); }

    /// <summary>
    /// Список підписників на тік (чиста логіка). Додавання й видалення — O(1) і безпечні під час обходу:
    /// доданий посеред обходу тікає з наступного разу, видалений — більше не тікає в цьому обході.
    /// Повторне додавання чи видалення відсутнього нічого не робить.
    /// </summary>
    public sealed class TickList<T> where T : class
    {
        readonly List<T> _items = new();
        readonly Dictionary<T, int> _index = new();
        int _iterating;
        bool _hasHoles;

        public int Count => _index.Count;

        public bool Contains(T item) => item != null && _index.ContainsKey(item);

        public void Add(T item)
        {
            if (item == null || _index.ContainsKey(item)) return;
            _index.Add(item, _items.Count);
            _items.Add(item);
        }

        public void Remove(T item)
        {
            if (item == null || !_index.TryGetValue(item, out int i)) return;
            _index.Remove(item);
            if (_iterating > 0)
            {
                // Посеред обходу — лише дірка, ущільнюємо після.
                _items[i] = null;
                _hasHoles = true;
                return;
            }
            RemoveAt(i);
        }

        /// <summary>Викликати <paramref name="action"/> для кожного; виняток одного не зупиняє решту.</summary>
        public void ForEach(System.Action<T> action, System.Action<System.Exception> onError)
        {
            _iterating++;
            int count = _items.Count;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    var item = _items[i];
                    if (item == null) continue;
                    try { action(item); }
                    catch (System.Exception e) { onError?.Invoke(e); }
                }
            }
            finally
            {
                _iterating--;
                if (_iterating == 0 && _hasHoles) Compact();
            }
        }

        void RemoveAt(int i)
        {
            int last = _items.Count - 1;
            if (i != last)
            {
                var moved = _items[last];
                _items[i] = moved;
                if (moved != null) _index[moved] = i;
            }
            _items.RemoveAt(last);
        }

        void Compact()
        {
            _hasHoles = false;
            int write = 0;
            for (int read = 0; read < _items.Count; read++)
            {
                var item = _items[read];
                if (item == null) continue;
                _items[write] = item;
                _index[item] = write;
                write++;
            }
            _items.RemoveRange(write, _items.Count - write);
        }
    }
}

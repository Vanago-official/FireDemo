using System.Collections.Generic;

namespace FireDemo.UI
{
    /// <summary>
    /// Черга субтитрів (чиста логіка): репліки показуються по черзі, кожна — свій час;
    /// довга черга не накопичується (старі зайві викидаються). Час — ззовні.
    /// </summary>
    public sealed class SubtitleQueue
    {
        public readonly struct Line
        {
            public readonly string Speaker, Text;
            public readonly float Seconds;

            public Line(string speaker, string text, float seconds)
            {
                Speaker = speaker;
                Text = text;
                Seconds = seconds;
            }

            /// <summary>«Мовець: текст» (без мовця — лише текст).</summary>
            public string Formatted => string.IsNullOrEmpty(Speaker) ? Text : $"{Speaker}: {Text}";
        }

        readonly Queue<Line> _pending = new();
        readonly int _maxPending;
        float _elapsed;

        public SubtitleQueue(int maxPending = 3) => _maxPending = maxPending < 1 ? 1 : maxPending;

        /// <summary>Поточна репліка (null — нічого не показується).</summary>
        public Line? Current { get; private set; }

        /// <summary>Скільки секунд поточна репліка вже на екрані.</summary>
        public float Elapsed => _elapsed;

        public void Enqueue(string speaker, string text, float seconds)
        {
            if (string.IsNullOrEmpty(text)) return;
            var line = new Line(speaker, text, seconds < 0.5f ? 0.5f : seconds);
            // Та сама репліка, що й зараз на екрані, — лише продовжуємо її.
            if (Current.HasValue && Current.Value.Text == text && Current.Value.Speaker == speaker)
            {
                _elapsed = 0f;
                return;
            }
            if (!Current.HasValue)
            {
                Current = line;
                _elapsed = 0f;
                return;
            }
            while (_pending.Count >= _maxPending) _pending.Dequeue();
            _pending.Enqueue(line);
        }

        /// <summary>Просунути час. Повертає true, якщо репліка змінилась.</summary>
        public bool Tick(float dt)
        {
            if (!Current.HasValue) return false;
            _elapsed += dt;
            // Якщо в черзі вже чекають — поточну скорочуємо до 60%, щоб не відставати від звуку.
            float limit = Current.Value.Seconds * (_pending.Count > 0 ? 0.6f : 1f);
            if (_elapsed < limit) return false;
            _elapsed = 0f;
            Current = _pending.Count > 0 ? _pending.Dequeue() : (Line?)null;
            return true;
        }

        public void Clear()
        {
            _pending.Clear();
            Current = null;
            _elapsed = 0f;
        }
    }
}

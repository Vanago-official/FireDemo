namespace FireDemo.UI
{
    /// <summary>
    /// Середній FPS за інтервал. Чиста логіка: адаптер передає час кадру.
    /// </summary>
    public sealed class FpsMeter
    {
        readonly float _interval;
        float _elapsed;
        int _frames;

        /// <summary>Останнє виміряне значення (0, поки не минув перший інтервал).</summary>
        public float Fps { get; private set; }

        /// <summary>Найдовший кадр за інтервал, мс — видно ривки, які середнє ховає.</summary>
        public float WorstFrameMs { get; private set; }

        float _worstInInterval;

        public FpsMeter(float interval)
        {
            _interval = interval > 0f ? interval : 0.5f;
        }

        /// <summary>
        /// Додає кадр.
        /// </summary>
        /// <param name="deltaTime">Час кадру, с (unscaled).</param>
        /// <returns><c>true</c>, якщо значення оновилось і текст треба перемалювати.</returns>
        public bool Tick(float deltaTime)
        {
            _elapsed += deltaTime;
            _frames++;
            if (deltaTime > _worstInInterval) _worstInInterval = deltaTime;
            if (_elapsed < _interval) return false;

            Fps = _frames / _elapsed;
            WorstFrameMs = _worstInInterval * 1000f;
            _elapsed = 0f;
            _frames = 0;
            _worstInInterval = 0f;
            return true;
        }
    }
}

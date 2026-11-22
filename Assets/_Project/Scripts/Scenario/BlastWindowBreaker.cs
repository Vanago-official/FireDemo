using FireDemo.Axe;
using UnityEngine;

namespace FireDemo.Scenario
{
    /// <summary>
    /// [Server] Вибух вибиває найближчі вікна хвилею: кожне — коли до нього дійде хвиля
    /// (<see cref="BlastSequence.WindowBreakDelay"/>), удар від центру вибуху. Звичайний <see cref="Breakable.Hit"/> —
    /// стан синхронізує Breakable, скло кожна машина розсипає сама (<see cref="GlassShatter"/>).
    /// Список вікон у радіусі збирає ScenarioBuilder. Пропущений вступ — вибиває все одразу.
    /// </summary>
    public sealed class BlastWindowBreaker : MonoBehaviour
    {
        [SerializeField] ScenarioDirector _director;
        [Tooltip("Вікна в радіусі від точки вибуху (крім вікна вибуху — його б'є режисер).")]
        [SerializeField] Breakable[] _windows = new Breakable[0];

        float[] _delays;
        bool[] _done;

        void Update()
        {
            if (_director == null || _director.Config == null || _director.ExplosionPoint == null) return;
            if (!_director.IsSpawned || !_director.IsServer) return;
            var config = _director.Config;
            var frame = _director.Frame;
            if (_delays == null) Prepare(config);

            if (!frame.Exploded)
            {
                // Нове коло: вікна відремонтує скидання раунду, тут — лише дозволити бити знову.
                System.Array.Clear(_done, 0, _done.Length);
                return;
            }
            var center = _director.ExplosionPoint.position;
            for (int i = 0; i < _windows.Length; i++)
            {
                if (_done[i] || frame.SinceExplosion < _delays[i]) continue;
                _done[i] = true;
                var window = _windows[i];
                if (window == null || window.IsBroken) continue;
                var push = window.Center - center;
                push = push.sqrMagnitude > 1e-4f ? push.normalized : _director.ExplosionPoint.forward;
                // Скло летить назовні, а не в квартиру.
                push = (push + _director.ExplosionPoint.forward).normalized;
                window.Hit(push * config.WindowBreakPush);
            }
        }

        void Prepare(ScenarioConfig config)
        {
            _delays = new float[_windows.Length];
            _done = new bool[_windows.Length];
            var center = _director.ExplosionPoint.position;
            for (int i = 0; i < _windows.Length; i++)
            {
                if (_windows[i] == null) continue;
                _delays[i] = BlastSequence.WindowBreakDelay(Vector3.Distance(_windows[i].Center, center), config);
            }
        }
    }
}

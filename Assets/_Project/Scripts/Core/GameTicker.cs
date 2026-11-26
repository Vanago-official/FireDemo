using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Core
{
    /// <summary>
    /// Центральний тік для об'єктів, яких у сцені багато, а працюють вони зрідка (вікна, двері, переносні тіла,
    /// розетки, звук ударів): реєструються лише поки активні, тож простоюючі не коштують навіть виклику.
    /// Лежить на одному GameObject з <see cref="GameContext"/> (мережеві об'єкти — <c>this.Ticker()</c>).
    /// Не синглтон. Системи-одинаки лишаються на своїх Update — їм тік нічого не дає.
    /// </summary>
    public sealed class GameTicker : MonoBehaviour
    {
        readonly TickList<ITickable> _update = new();
        readonly TickList<ILateTickable> _late = new();
        readonly TickList<IFixedTickable> _fixed = new();

        float _dt;
        System.Action<ITickable> _tick;
        System.Action<ILateTickable> _lateTick;
        System.Action<IFixedTickable> _fixedTick;
        System.Action<System.Exception> _onError;

        /// <summary>Скільки зараз підписано (Update, LateUpdate, FixedUpdate) — для діагностики.</summary>
        public (int update, int late, int fixedStep) Counts => (_update.Count, _late.Count, _fixed.Count);

        void Awake()
        {
            // Делегати — раз, щоб обхід не виділяв пам'ять.
            _tick = t => t.Tick(_dt);
            _lateTick = t => t.LateTick(_dt);
            _fixedTick = t => t.FixedTick(_dt);
            _onError = Debug.LogException;
        }

        public void Add(ITickable item) => _update.Add(item);
        public void Remove(ITickable item) => _update.Remove(item);
        public void Add(ILateTickable item) => _late.Add(item);
        public void Remove(ILateTickable item) => _late.Remove(item);
        public void Add(IFixedTickable item) => _fixed.Add(item);
        public void Remove(IFixedTickable item) => _fixed.Remove(item);
        public bool Contains(ITickable item) => _update.Contains(item);
        public bool Contains(ILateTickable item) => _late.Contains(item);
        public bool Contains(IFixedTickable item) => _fixed.Contains(item);

        void Update()
        {
            _dt = Time.deltaTime;
            _update.ForEach(_tick, _onError);
        }

        void LateUpdate()
        {
            _dt = Time.deltaTime;
            _late.ForEach(_lateTick, _onError);
        }

        void FixedUpdate()
        {
            _dt = Time.fixedDeltaTime;
            _fixed.ForEach(_fixedTick, _onError);
        }
    }

    public static class GameTickerExtensions
    {
        /// <summary>Центральний тік для мережевого об'єкта (через <see cref="GameContext"/> поруч із NetworkManager).</summary>
        public static GameTicker Ticker(this NetworkBehaviour behaviour)
        {
            var manager = behaviour.NetworkManager;
            if (manager == null) return null;
            var context = manager.GetComponent<GameContext>();
            return context != null ? context.Ticker : null;
        }
    }
}

using FireDemo.Core;
using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>
    /// Вікно з підйомною стулкою: E — нижня стулка плавно їде вгору (за верхню нерухому) і назад.
    /// Стан — <see cref="ToggleInteractable"/> (змінює сервер), рух кожна машина рахує сама.
    /// Стулка — кінематичне тіло: штовхає предмети, а не проходить крізь них.
    /// Коли скло розбите (колайдер стулки вимкнений), вікно не відчиняється — у пролом можна вилізти.
    /// Тікає (<see cref="GameTicker"/>) лише поки стулка їде.
    /// </summary>
    public sealed class SlidingWindow : ToggleInteractable, IFixedTickable
    {
        [SerializeField] OpenableConfig _config;
        [Tooltip("Рухома (нижня) стулка; рухається вздовж локальної осі Y батька.")]
        [SerializeField] Transform _sash;
        [SerializeField] Rigidbody _sashBody;
        [Tooltip("Скло рухомої стулки: вимкнений колайдер = розбите.")]
        [SerializeField] Collider _sashGlass;
        [Tooltip("Наскільки стулка піднімається, м.")]
        [SerializeField, Min(0.1f)] float _travel = 1.2f;

        Vector3 _closedLocal;
        float _offset;

        public override string Prompt => IsOn ? "Close window" : "Open window";
        public override bool CanInteract => base.CanInteract && (_sashGlass == null || _sashGlass.enabled);

        void Awake()
        {
            if (_sash != null) _closedLocal = _sash.localPosition;
        }

        protected override SoundId ToggleSound => SoundId.DoorCreak;

        protected override void OnStateChanged(bool isOn, bool instant)
        {
            if (!instant)
            {
                this.Ticker()?.Add(this);
                return;
            }
            _offset = SlidingWindowMotion.Target(isOn, _travel);
            Apply();
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            this.Ticker()?.Remove(this);
        }

        public void FixedTick(float dt)
        {
            float target = SlidingWindowMotion.Target(IsOn, _travel);
            if (_sash == null || _config == null || Mathf.Approximately(_offset, target))
            {
                this.Ticker()?.Remove(this);
                return;
            }
            _offset = SlidingWindowMotion.Step(_offset, target, _config.WindowSlideSpeed, dt);
            Apply();
        }

        void Apply()
        {
            if (_sash == null) return;
            var local = _closedLocal + Vector3.up * _offset;
            var parent = _sash.parent;
            if (_sashBody != null && parent != null && Application.isPlaying)
                _sashBody.MovePosition(parent.TransformPoint(local));
            else
                _sash.localPosition = local;
        }
    }

    /// <summary>Рух підйомної стулки. Чиста логіка.</summary>
    public static class SlidingWindowMotion
    {
        public static float Target(bool isOpen, float travel) => isOpen ? travel : 0f;

        /// <summary>Крок до цілі зі сталою швидкістю, м/с; плавний старт і кінець — у межах останніх 15 см.</summary>
        public static float Step(float offset, float target, float speed, float dt)
        {
            float distance = Mathf.Abs(target - offset);
            float slow = Mathf.Clamp(distance / 0.15f, 0.25f, 1f);
            return Mathf.MoveTowards(offset, target, speed * slow * dt);
        }
    }
}

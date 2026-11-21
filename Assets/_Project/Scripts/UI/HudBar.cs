using UnityEngine;
using UnityEngine.UI;

namespace FireDemo.UI
{
    /// <summary>
    /// Смужка HUD (злегка заокруглена): градієнтна заливка під маскою, світлий слід «наздоганяння», біла іконка.
    /// Шкода: заливка падає одразу, слід наздоганяє після паузи, смужка спалахує й тремтить.
    /// Лікування: слід (аванс) стрибає одразу, заливка доростає до нього.
    /// Значення задає <see cref="Hud"/> щокадру через <see cref="SetValue"/>; анімує себе сама.
    /// </summary>
    public sealed class HudBar : MonoBehaviour
    {
        [Tooltip("Що тремтить від шкоди (уся смужка).")]
        [SerializeField] RectTransform _body;
        [Tooltip("Маска заливки: її ширина (anchorMax.x) = значення.")]
        [SerializeField] RectTransform _fill;
        [Tooltip("Світлий слід: ширина = слід.")]
        [SerializeField] RectTransform _ghost;
        [Tooltip("Градієнт заливки (тонується пульсом).")]
        [SerializeField] Image _gradient;
        [Tooltip("Білий спалах поверх заливки після шкоди.")]
        [SerializeField] Image _flash;
        [Tooltip("Іконка (пульсує на низькому значенні).")]
        [SerializeField] RectTransform _icon;
        [Tooltip("Колір градієнта на піку пульсу.")]
        [SerializeField] Color _pulseColor = new(1f, 0.85f, 0.85f);
        [Tooltip("Нижче цього значення смужка пульсує. 0 — без пульсу.")]
        [Range(0f, 1f)] [SerializeField] float _lowThreshold = 0.3f;
        [Tooltip("Пауза перед наздоганянням, с.")]
        [SerializeField] float _chaseDelay = 0.5f;
        [Tooltip("Швидкість наздоганяння, частка смужки за секунду.")]
        [SerializeField] float _chaseSpeed = 0.55f;
        [SerializeField] float _pulseFrequency = 1.6f;
        [Tooltip("Струс від шкоди: амплітуда (px) на шкоду в усю смужку.")]
        [SerializeField] float _shakePerUnit = 40f;
        [SerializeField] float _shakeDuration = 0.35f;
        [Tooltip("Удар (струс, спалах) — падіння більше за це.")]
        [SerializeField] float _bigStep = 0.03f;
        [Tooltip("Пауза наздоганяння стартує, лише якщо до зміни стільки секунд значення не мінялося.")]
        [SerializeField] float _quietTime = 0.3f;

        float _target = 1f;
        float _shown = 1f;
        float _ghostValue = 1f;
        // Окремо для падіння (слід) і зростання (заливка).
        float _sinceDrop = 10f;
        float _sinceRise = 10f;
        float _sinceAnyChange = 10f;
        int _framesSinceChange = 100;
        float _sinceHit = 10f;
        float _hitSize;
        Vector2 _bodyRest;

        void Awake()
        {
            if (_body != null) _bodyRest = _body.anchoredPosition;
        }

        public void SetValue(float value)
        {
            value = Mathf.Clamp01(value);
            if (value == _target) return;
            float delta = value - _target;
            bool restart = HudBarRules.RestartsDelay(_sinceAnyChange, _framesSinceChange, _quietTime, 3);
            _sinceAnyChange = 0f;
            _framesSinceChange = 0;
            if (delta < 0f)
            {
                if (restart) _sinceDrop = 0f;
                // Струс і спалах — лише від відчутного удару, не від щокадрового жару.
                if (-delta > _bigStep)
                {
                    // Кілька ударів поспіль — струс не слабшає, поки б'ють.
                    _hitSize = _sinceHit < _shakeDuration ? _hitSize - delta : -delta;
                    _sinceHit = 0f;
                }
            }
            else if (restart)
            {
                _sinceRise = 0f;
            }
            _target = value;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            _sinceDrop += dt;
            _sinceRise += dt;
            _sinceAnyChange += dt;
            _framesSinceChange++;
            _sinceHit += dt;
            _shown = HudBarRules.Fill(_shown, _target, _sinceRise, _chaseDelay, _chaseSpeed, dt);
            _ghostValue = HudBarRules.Ghost(_ghostValue, _target, _sinceDrop, _chaseDelay, _chaseSpeed, dt);

            SetWidth(_fill, _shown);
            SetWidth(_ghost, _ghostValue);

            float pulse = HudBarRules.Pulse(_target, _lowThreshold, Time.time, _pulseFrequency);
            if (_gradient != null) _gradient.color = Color.Lerp(Color.white, _pulseColor, pulse);
            if (_flash != null)
            {
                float flash = Mathf.Clamp01(1f - _sinceHit / 0.25f);
                _flash.color = new Color(1f, 1f, 1f, 0.7f * flash * flash);
            }
            if (_icon != null) _icon.localScale = Vector3.one * (1f + 0.2f * pulse);
            if (_body != null)
            {
                float amplitude = Mathf.Min(_shakePerUnit * _hitSize, 10f) + 1.5f;
                _body.anchoredPosition = _bodyRest + new Vector2(HudBarRules.Shake(_sinceHit, _shakeDuration, amplitude, 22f), 0f);
            }
        }

        static void SetWidth(RectTransform rect, float value)
        {
            if (rect == null) return;
            rect.anchorMax = new Vector2(value, 1f);
            // Порожня — ховаємо: смужка нульової ширини лишає крапку.
            bool visible = value > 0.005f;
            if (rect.gameObject.activeSelf != visible) rect.gameObject.SetActive(visible);
        }
    }
}

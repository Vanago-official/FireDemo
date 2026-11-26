using FireDemo.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FireDemo.UI
{
    /// <summary>
    /// Екранні ефекти локального гравця: віньєтка жару, червона віньєтка з пульсом при малому здоров'ї,
    /// полум'я по краях екрана й тепла мерехтлива віньєтка, поки гравець горить, синій спалах і блискавки при ударі струмом. Стан читає з <see cref="GameContext.LocalStatus"/>,
    /// удар отримує через <see cref="IScreenEffects"/>. Лише локально — нічого не синхронізує.
    /// Пише в копію профілю окремого Volume (ассет профілю не змінюється).
    /// </summary>
    public sealed class ScreenEffectsDriver : MonoBehaviour, IScreenEffects
    {
        [SerializeField] GameContext _context;
        [SerializeField] ScreenEffectsConfig _config;
        [Tooltip("Глобальний Volume ефектів (вищий пріоритет за базовий вигляд).")]
        [SerializeField] Volume _volume;
        [Tooltip("Блискавки на екрані.")]
        [SerializeField] LightningGraphic _lightning;
        [Tooltip("Полум'я по краях екрана, поки гравець горить.")]
        [SerializeField] FlameOverlayGraphic _flames;

        Vignette _vignette;
        ColorAdjustments _color;
        readonly System.Random _random = new();
        float _heat, _phase, _flash, _shockUntil = float.NegativeInfinity, _nextBolt, _burn;

        void OnEnable()
        {
            if (_context != null) _context.ScreenEffects = this;
            if (_volume != null)
            {
                // volume.profile — копія для цієї сцени; ассет лишається нейтральним.
                var profile = _volume.profile;
                profile.TryGet(out _vignette);
                profile.TryGet(out _color);
            }
            if (_lightning != null) _lightning.enabled = false;
            if (_flames != null) _flames.enabled = false;
        }

        void OnDisable()
        {
            if (_context != null && ReferenceEquals(_context.ScreenEffects, this)) _context.ScreenEffects = null;
        }

        public bool NeedsPostProcessing { get; private set; }

        public void Shock(float seconds)
        {
            _flash = 1f;
            _shockUntil = Mathf.Max(_shockUntil, Time.time + seconds);
            _nextBolt = 0f;
        }

        void Update()
        {
            if (_config == null) return;
            float dt = Time.deltaTime;
            var status = _context != null ? _context.LocalStatus : null;
            float heatTarget = status != null ? status.Heat01 : 0f;
            float health = status != null ? status.Health01 : 1f;
            bool burning = status != null && status.Burning;
            _burn = Mathf.MoveTowards(_burn, burning ? 1f : 0f, _config.BurnFade * dt);

            _heat = Mathf.MoveTowards(_heat, heatTarget, _config.HeatResponse * dt);
            float low = ScreenEffectRules.LowHealth(health, _config.LowHealthThreshold);
            _phase += ScreenEffectRules.PulseRate(low, _config.PulseBpmMin, _config.PulseBpmMax) * dt;
            if (_phase > 1000f) _phase -= 1000f;
            _flash *= Mathf.Exp(-_config.ShockFlashDecay * dt);

            bool shocked = Time.time < _shockUntil;
            // Поки б'є струм — легкий синій відтінок лишається, спалах — лише в мить удару.
            float shock = Mathf.Max(_flash, shocked ? 0.3f : 0f);
            // Мерехтіння полум'я: суміш синусів різних частот (−1..1).
            float t = Time.time;
            float flicker = (Mathf.Sin(t * 13f) + Mathf.Sin(t * 7.3f + 1.7f) * 0.6f + Mathf.Sin(t * 23f + 0.4f) * 0.3f) / 1.9f;
            var frame = ScreenEffectRules.Evaluate(_config, _heat, health, _phase, shock, _burn, flicker);

            NeedsPostProcessing = frame.Vignette > 0.001f || Mathf.Abs(frame.Exposure) > 0.001f || frame.Tint != Color.white;
            if (_vignette != null)
            {
                _vignette.intensity.value = frame.Vignette;
                _vignette.color.value = frame.VignetteColor;
            }
            if (_color != null)
            {
                _color.postExposure.value = frame.Exposure;
                _color.colorFilter.value = frame.Tint;
            }
            UpdateLightning(shocked);
            UpdateFlames(t);
        }

        void UpdateFlames(float time)
        {
            if (_flames == null) return;
            bool visible = _burn > 0.001f;
            if (_flames.enabled != visible) _flames.enabled = visible;
            if (visible) _flames.SetState(time, _burn, _config.FlameHeight);
        }

        void UpdateLightning(bool shocked)
        {
            if (_lightning == null) return;
            if (!shocked)
            {
                if (_lightning.enabled) _lightning.enabled = false;
                return;
            }
            if (Time.time < _nextBolt) return;
            _nextBolt = Time.time + _config.LightningRefresh;
            bool visible = _random.NextDouble() < _config.LightningFlicker;
            _lightning.enabled = visible;
            if (visible) _lightning.Regenerate(_random.Next(), _config.LightningBolts);
        }
    }
}

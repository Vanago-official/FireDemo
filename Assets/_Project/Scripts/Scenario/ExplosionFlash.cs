using UnityEngine;
using UnityEngine.UI;

namespace FireDemo.Scenario
{
    /// <summary>
    /// Локальне світло вибуху: спалах точкового світла, вулиця фарбується в червоно-жовтий (ambient і сонце),
    /// повноекранний спалах і звук вибуху. Грає і в мить вибуху, і в сповільненому повторі катсцени
    /// (<see cref="ScenarioBeats.BlastAge"/>). Після згасання повертає освітлення сцени як було.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class ExplosionFlash : MonoBehaviour
    {
        [SerializeField] ScenarioDirector _director;
        [Tooltip("Точкове світло вибуху (вимкнене поза спалахом).")]
        [SerializeField] Light _light;
        [Tooltip("Повноекранний спалах (Image на весь екран).")]
        [SerializeField] Image _screen;
        [Tooltip("Звук вибуху (одноразовий). Кліп можна не задавати.")]
        [SerializeField] AudioSource _boom;
        [Tooltip("Наскільки нижчий звук вибуху у сповільненому повторі (множник висоти тону).")]
        [SerializeField, Range(0.2f, 1f)] float _replayPitch = 0.5f;

        // Оригінальне освітлення сцени, поки діє відтінок.
        bool _tinted;
        Color _sky, _equator, _ground, _sunColor;
        float _sunIntensity;
        Light _sun;
        float _lastAge = -1f;

        void OnDisable() => RestoreLighting();

        void Update()
        {
            if (_director == null || _director.Config == null) return;
            var config = _director.Config;
            float age = ScenarioBeats.BlastAge(_director.Frame, config, out bool replay);

            // Звук — у мить вибуху (не після пропуску вступу).
            if (age >= 0f && (_lastAge < 0f || age < _lastAge) && age < 0.5f) PlayBoom(replay);
            _lastAge = age;

            float flash = ScenarioBeats.FlashEnvelope(age, config.FlashDuration);
            if (_light != null)
            {
                bool on = flash > 0f;
                if (_light.enabled != on) _light.enabled = on;
                if (on)
                {
                    float flicker = 0.85f + 0.3f * Mathf.PerlinNoise(Time.time * 14f, 0.37f);
                    _light.intensity = config.FlashIntensity * flash * flicker;
                    _light.range = config.FlashRange;
                    _light.color = config.FlashColor.Evaluate(Mathf.Clamp01(age / config.FlashDuration));
                }
            }

            float tint = ScenarioBeats.TintEnvelope(age, config.StreetTintDuration) * config.StreetTintStrength;
            if (tint > 0f) ApplyTint(tint, config);
            else RestoreLighting();

            if (_screen != null)
            {
                float white = ScenarioBeats.ScreenFlash(age) * (age < config.StreetTintDuration ? 1f : 0f);
                float glow = ScenarioBeats.TintEnvelope(age, config.StreetTintDuration);
                var flashColor = config.ScreenFlashColor;
                var glowColor = config.ScreenGlowColor;
                float alpha = Mathf.Max(white * flashColor.a, glow * glowColor.a);
                bool show = alpha > 0.002f;
                if (_screen.enabled != show) _screen.enabled = show;
                if (show)
                {
                    var rgb = Color.Lerp(glowColor, flashColor, white);
                    _screen.color = new Color(rgb.r, rgb.g, rgb.b, alpha);
                }
            }
        }

        void PlayBoom(bool replay)
        {
            if (_boom == null || _boom.clip == null) return;
            _boom.pitch = replay ? _replayPitch : 1f;
            _boom.Stop();
            _boom.Play();
        }

        void ApplyTint(float k, ScenarioConfig config)
        {
            if (!_tinted)
            {
                _tinted = true;
                _sky = RenderSettings.ambientSkyColor;
                _equator = RenderSettings.ambientEquatorColor;
                _ground = RenderSettings.ambientGroundColor;
                _sun = RenderSettings.sun;
                if (_sun != null)
                {
                    _sunColor = _sun.color;
                    _sunIntensity = _sun.intensity;
                }
            }
            var tint = config.StreetTint;
            // Небо світиться заревом, земля — відбитим вогнем.
            RenderSettings.ambientSkyColor = Color.Lerp(_sky, tint * 1.3f, k);
            RenderSettings.ambientEquatorColor = Color.Lerp(_equator, tint * 1.1f, k);
            RenderSettings.ambientGroundColor = Color.Lerp(_ground, tint * 0.7f, k);
            if (_sun != null)
            {
                _sun.color = Color.Lerp(_sunColor, tint, k);
                _sun.intensity = _sunIntensity * (1f + 0.4f * k);
            }
        }

        void RestoreLighting()
        {
            if (!_tinted) return;
            _tinted = false;
            RenderSettings.ambientSkyColor = _sky;
            RenderSettings.ambientEquatorColor = _equator;
            RenderSettings.ambientGroundColor = _ground;
            if (_sun != null)
            {
                _sun.color = _sunColor;
                _sun.intensity = _sunIntensity;
            }
        }
    }
}

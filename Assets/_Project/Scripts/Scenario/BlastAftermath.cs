using FireDemo.Core;
using UnityEngine;

namespace FireDemo.Scenario
{
    /// <summary>
    /// Як вибух б'є по гравцю (локально): ударна хвиля штовхає поле зору камери, звук глухне (фільтр на слухачі)
    /// і повільно повертається, у вухах пищить. Працює і в повторі катсцени (вік сповільнений), писк — лише наживо.
    /// Поле зору змінює на дельту поверх того, що виставили інші, і прибирає її за собою.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class BlastAftermath : MonoBehaviour
    {
        const float ClearCutoff = 22000f;

        [SerializeField] ScenarioDirector _director;
        [SerializeField] GameContext _context;
        [Tooltip("Писк у вухах (2D, оминає фільтр слухача). Кліп можна не задавати.")]
        [SerializeField] AudioSource _earRing;

        Camera _camera;
        AudioLowPassFilter _filter;
        float _appliedFov;
        float _lastAge = -1f;

        void OnDisable()
        {
            if (_camera != null) _camera.fieldOfView -= _appliedFov;
            _appliedFov = 0f;
            if (_filter != null) _filter.enabled = false;
        }

        void LateUpdate()
        {
            if (_director == null || _director.Config == null) return;
            BindCamera();
            var config = _director.Config;
            float age = ScenarioBeats.BlastAge(_director.Frame, config, out bool replay);

            if (_camera != null)
            {
                float kick = BlastSequence.FovKick(age, config);
                _camera.fieldOfView += kick - _appliedFov;
                _appliedFov = kick;
            }

            if (_filter != null)
            {
                float cutoff = BlastSequence.DeafCutoff(age, config);
                bool deaf = cutoff < ClearCutoff - 1f;
                if (_filter.enabled != deaf) _filter.enabled = deaf;
                if (deaf) _filter.cutoffFrequency = cutoff;
            }

            // Писк — у мить справжнього вибуху (не після пропуску вступу і не в повторі).
            if (_earRing != null && _earRing.clip != null)
            {
                if (!replay && age >= 0f && _lastAge < 0f && age < 0.5f)
                {
                    _earRing.volume = config.EarRingVolume;
                    _earRing.Play();
                }
                if (replay && _earRing.isPlaying) _earRing.Stop();
            }
            _lastAge = replay ? _lastAge : age;
        }

        // Камера сцени (на ній слухач) може з'явитися не одразу.
        void BindCamera()
        {
            if (_camera != null || _context == null || _context.MainCamera == null) return;
            _camera = _context.MainCamera;
            _appliedFov = 0f;
            if (!_camera.TryGetComponent<AudioListener>(out _)) return;
            if (!_camera.TryGetComponent(out _filter)) _filter = _camera.gameObject.AddComponent<AudioLowPassFilter>();
            _filter.lowpassResonanceQ = 1.2f;
            _filter.cutoffFrequency = ClearCutoff;
            _filter.enabled = false;
        }
    }
}

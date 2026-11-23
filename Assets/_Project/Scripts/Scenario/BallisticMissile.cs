using UnityEngine;

namespace FireDemo.Scenario
{
    /// <summary>
    /// Локальна балістична ракета вступу: круто падає з неба в будинок за <see cref="MissileFlight"/>
    /// (живий підліт і сповільнений повтор у катсцені — <see cref="ScenarioBeats.DroneProgress"/>), за нею — вогняний слід
    /// і білий інверсійний хвіст; свист наростає і обривається у мить влучання. Нічого не синхронізує —
    /// усі машини рахують однаково за серверним часом. Компонент — на корені моделі (forward — ніс).
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class BallisticMissile : MonoBehaviour
    {
        [SerializeField] ScenarioDirector _director;
        [Tooltip("Свист падіння (одноразовий кліп, пік — наприкінці). Кліп можна не задавати.")]
        [SerializeField] AudioSource _whistle;
        [Tooltip("Вогняний слід із сопла (частинки у світових координатах, за відстанню).")]
        [SerializeField] ParticleSystem _flameTrail;
        [Tooltip("Інверсійний хвіст (білий дим, живе довше).")]
        [SerializeField] ParticleSystem _smokeTrail;
        [Tooltip("Обертання навколо поздовжньої осі, градусів/с.")]
        [SerializeField] float _spin = 220f;
        [Tooltip("Наскільки нижчий свист у сповільненому повторі (множник висоти тону).")]
        [SerializeField, Range(0.2f, 1f)] float _replayPitch = 0.5f;

        MissileFlight _flight;
        Renderer[] _renderers;
        bool _visible = true, _whistlePlayed, _trailing;

        void Awake()
        {
            _renderers = GetComponentsInChildren<Renderer>(true);
            SetVisible(false);
        }

        void Update()
        {
            if (_director == null || _director.Config == null) return;
            var config = _director.Config;
            var frame = _director.Frame;
            if (_flight == null && _director.ExplosionPoint != null)
                _flight = MissileFlight.FromConfig(_director.ExplosionPoint.position, _director.ExplosionPoint.forward, config);

            float progress = ScenarioBeats.DroneProgress(frame, config);
            bool show = progress >= 0f && _flight != null;
            bool replay = ScenarioBeats.IsReplay(frame, config);
            UpdateWhistle(show, progress, replay, config);
            if (show)
            {
                // Поза — до ввімкнення сліду, щоб він не протягнувся від старого місця.
                var direction = _flight.Direction(progress);
                transform.SetPositionAndRotation(_flight.Evaluate(progress),
                    Quaternion.LookRotation(direction, Vector3.up) * Quaternion.Euler(0f, 0f, Time.time * _spin));
            }
            SetVisible(show);
            SetTrailing(show);
        }

        // Свист: стартує з початком підльоту так, щоб кінець кліпу припав на влучання; у повторі — нижчий.
        void UpdateWhistle(bool flying, float progress, bool replay, ScenarioConfig config)
        {
            if (_whistle == null || _whistle.clip == null) return;
            if (!flying)
            {
                _whistlePlayed = false;
                if (_whistle.isPlaying) _whistle.Stop();
                return;
            }
            _whistle.volume = Mathf.Lerp(config.WhistleVolume.x, config.WhistleVolume.y, progress * progress);
            _whistle.pitch = replay ? _replayPitch : 1f;
            if (_whistlePlayed) return;
            _whistlePlayed = true;
            float left = replay ? _whistle.clip.length * 0.5f : (1f - progress) * config.ApproachDuration;
            _whistle.time = Mathf.Clamp(_whistle.clip.length - left, 0f, _whistle.clip.length - 0.05f);
            _whistle.Play();
        }

        void SetTrailing(bool value)
        {
            if (_trailing == value) return;
            _trailing = value;
            foreach (var trail in new[] { _flameTrail, _smokeTrail })
            {
                if (trail == null) continue;
                if (value)
                {
                    trail.Clear(true);
                    trail.Play(true);
                }
                else trail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        void SetVisible(bool value)
        {
            if (_visible == value) return;
            _visible = value;
            foreach (var r in _renderers)
            {
                if (r is ParticleSystemRenderer) continue;
                r.enabled = value;
            }
        }
    }
}

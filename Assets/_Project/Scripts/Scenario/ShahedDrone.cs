using UnityEngine;

namespace FireDemo.Scenario
{
    /// <summary>
    /// Локальний шахед вступу: летить по <see cref="ShahedFlight"/> за <see cref="ScenarioDirector.Frame"/>
    /// (підліт перед вибухом і сповільнений повтор у катсцені) і гуде дедалі голосніше. Нічого не синхронізує —
    /// усі машини рахують однаково за серверним часом. Компонент — на корені моделі (forward — ніс).
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class ShahedDrone : MonoBehaviour
    {
        [SerializeField] ScenarioDirector _director;
        [Tooltip("Гвинт (обертається навколо своєї осі Z).")]
        [SerializeField] Transform _propeller;
        [Tooltip("Гудіння двигуна (зациклене). Кліп можна не задавати — тоді шахед летить беззвучно.")]
        [SerializeField] AudioSource _buzz;
        [Tooltip("Свист пікірування перед влучанням (одноразовий). Кліп можна не задавати.")]
        [SerializeField] AudioSource _dive;
        [Tooltip("Швидкість обертання гвинта, градусів/с.")]
        [SerializeField] float _propellerSpeed = 2400f;
        [Tooltip("Розгойдування по крену, градусів.")]
        [SerializeField] float _wobble = 4f;
        [Tooltip("Наскільки повільніше гуде у сповільненому повторі (множник висоти тону).")]
        [SerializeField, Range(0.2f, 1f)] float _replayPitch = 0.55f;

        ShahedFlight _flight;
        // Частка траєкторії, де шахед торкається будинку: прогрес 0..1 мапимо на 0.._touch — вибухає на дотику
        // до фасаду, а не пролітає крізь стіну до точки вибуху.
        float _touch = 1f;
        Renderer[] _renderers;
        bool _visible = true;
        bool _divePlayed;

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
            {
                _flight = ShahedFlight.FromConfig(_director.ExplosionPoint.position, _director.ExplosionPoint.forward, config);
                _touch = FindTouch(_flight);
            }

            float progress = ScenarioBeats.DroneProgress(frame, config);
            bool show = progress >= 0f && _flight != null;
            SetVisible(show);
            bool replay = ScenarioBeats.IsReplay(frame, config);
            UpdateBuzz(show, progress, replay, config);
            UpdateDive(show && !replay, progress, config);
            if (!show) return;

            float roll = Mathf.Sin(Time.time * 1.7f) * _wobble;
            float along = progress * _touch;
            transform.SetPositionAndRotation(_flight.Evaluate(along),
                Quaternion.LookRotation(_flight.Direction(along), Vector3.up) * Quaternion.Euler(0f, 0f, roll));
            if (_propeller != null) _propeller.Rotate(0f, 0f, _propellerSpeed * Time.deltaTime, Space.Self);
        }

        void UpdateBuzz(bool show, float progress, bool replay, ScenarioConfig config)
        {
            if (_buzz == null || _buzz.clip == null) return;
            if (!show)
            {
                if (_buzz.isPlaying) _buzz.Stop();
                return;
            }
            _buzz.volume = replay ? config.BuzzVolumeEnd : ScenarioBeats.BuzzVolume(progress, config);
            float pitch = Mathf.Lerp(config.BuzzPitch.x, config.BuzzPitch.y, progress);
            _buzz.pitch = replay ? pitch * _replayPitch : pitch;
            if (!_buzz.isPlaying) _buzz.Play();
        }

        // Свист — коли до влучання лишилось DiveLead секунд (лише наживо, не в повторі).
        void UpdateDive(bool flying, float progress, ScenarioConfig config)
        {
            if (!flying)
            {
                _divePlayed = false;
                return;
            }
            float left = (1f - progress) * config.ApproachDuration;
            if (_divePlayed || left > config.DiveLead) return;
            _divePlayed = true;
            if (_dive == null || _dive.clip == null) return;
            // Кліп триває довше за лід — стартуємо з такого місця, щоб пік свисту припав на влучання.
            _dive.time = Mathf.Clamp(_dive.clip.length - 0.15f - left, 0f, _dive.clip.length - 0.05f);
            _dive.Play();
        }

        /// <summary>
        /// Перший дотик траєкторії до статичної геометрії (фасад, рама вікна) — частка 0..1. Гравці, вільні тіла
        /// й тригери не рахуються. Нічого не зачепило — 1 (точка вибуху).
        /// </summary>
        static float FindTouch(ShahedFlight flight)
        {
            const int steps = 240;
            const float noseReach = 0.6f;
            var previous = flight.Evaluate(0f);
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                var point = flight.Evaluate(t);
                var delta = point - previous;
                float length = delta.magnitude;
                if (length > 1e-4f && t > 0.5f)
                {
                    foreach (var hit in Physics.RaycastAll(previous, delta / length, length + noseReach, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (hit.collider is CharacterController) continue;
                        var body = hit.collider.attachedRigidbody;
                        if (body != null && !body.isKinematic) continue;
                        float back = Mathf.Max(0f, hit.distance - noseReach) / length;
                        return Mathf.Clamp01((i - 1 + back) / steps);
                    }
                }
                previous = point;
            }
            return 1f;
        }

        void SetVisible(bool value)
        {
            if (_visible == value) return;
            _visible = value;
            foreach (var r in _renderers) r.enabled = value;
        }
    }
}

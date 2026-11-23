using FireDemo.Fire;
using UnityEngine;

namespace FireDemo.Scenario
{
    /// <summary>
    /// Локальна «сцена» вступу за <see cref="ScenarioDirector.Frame"/>: машини заїжджають по прямій до місця
    /// стоянки, огородження піднімаються з-під землі, вибух і дим з вікна. Нічого не синхронізує —
    /// усі машини рахують однаковий кадр за серверним часом. Колайдери машин і огороджень — кінематичні.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class ScenarioStage : MonoBehaviour
    {
        [SerializeField] ScenarioDirector _director;
        [Tooltip("Машини в порядку приїзду. Поточна позиція в сцені — місце стоянки; forward — напрямок руху.")]
        [SerializeField] Transform[] _vehicles = new Transform[0];
        [Tooltip("Огородження. Поточна позиція в сцені — на місці (піднятими).")]
        [SerializeField] Transform[] _barriers = new Transform[0];
        [Tooltip("Спалах вибуху (одноразові частинки, дочірні системи грають разом).")]
        [SerializeField] ParticleSystem _blast;
        [Tooltip("Дим з вікна після вибуху (зациклений).")]
        [SerializeField] ParticleSystem _smoke;
        [Tooltip("Візуал вогню: у повторі катсцени ховається, поки шахед не влучив. Може бути порожнім.")]
        [SerializeField] FireEmitters _fireVisuals;

        Pose[] _vehicleParks, _barrierPoses;
        Renderer[][] _vehicleRenderers, _barrierRenderers;
        Collider[][] _barrierColliders;
        bool _blastPlayed, _replayPlayed, _replayCleared, _smokeOn;
        ParticleSystem[] _blastSystems;

        void Awake()
        {
            _vehicleParks = Capture(_vehicles);
            _barrierPoses = Capture(_barriers);
            _vehicleRenderers = new Renderer[_vehicles.Length][];
            for (int i = 0; i < _vehicles.Length; i++) _vehicleRenderers[i] = _vehicles[i].GetComponentsInChildren<Renderer>(true);
            _barrierRenderers = new Renderer[_barriers.Length][];
            _barrierColliders = new Collider[_barriers.Length][];
            for (int i = 0; i < _barriers.Length; i++)
            {
                _barrierRenderers[i] = _barriers[i].GetComponentsInChildren<Renderer>(true);
                _barrierColliders[i] = _barriers[i].GetComponentsInChildren<Collider>(true);
            }
            _blastSystems = _blast != null ? _blast.GetComponentsInChildren<ParticleSystem>(true) : new ParticleSystem[0];
        }

        static Pose[] Capture(Transform[] items)
        {
            var poses = new Pose[items.Length];
            for (int i = 0; i < items.Length; i++) poses[i] = new Pose(items[i].position, items[i].rotation);
            return poses;
        }

        void Update()
        {
            if (_director == null) return;
            var frame = _director.Frame;
            var config = _director.Config;

            // Машини: кожна зі своїм запізненням, гальмує до зупинки.
            for (int i = 0; i < _vehicles.Length; i++)
            {
                float lag = config.ArrivalLags != null && i < config.ArrivalLags.Length ? config.ArrivalLags[i] : 0f;
                float p = ScenarioTimeline.Lagged(frame.VehicleProgress, lag);
                float eased = ScenarioTimeline.EaseOut(p);
                var park = _vehicleParks[i];
                _vehicles[i].position = park.position - park.forward * (config.VehicleTravel * (1f - eased));
                SetEnabled(_vehicleRenderers[i], p > 0f);
            }

            // Огородження по черзі виїжджають з-під землі. Після катсцени їх замінюють фізичні копії
            // (ScenarioPropHandoff) — декорації ховаються.
            bool handedOff = _director.IsSpawned && ScenarioPropHandoff.IsHandoffPhase(frame.Phase);
            for (int i = 0; i < _barriers.Length; i++)
            {
                float p = ScenarioTimeline.Lagged(frame.BarrierProgress, Mathf.Min(0.9f, i * config.BarrierStagger));
                float eased = ScenarioTimeline.EaseOut(p);
                _barriers[i].position = _barrierPoses[i].position - Vector3.up * (config.BarrierRise * (1f - eased));
                bool visible = p > 0f && !handedOff;
                SetEnabled(_barrierRenderers[i], visible);
                foreach (var c in _barrierColliders[i])
                {
                    if (c.enabled != visible) c.enabled = visible;
                }
            }

            UpdateExplosion(frame, config);
        }

        void UpdateExplosion(ScenarioFrame frame, ScenarioConfig config)
        {
            if (!frame.Exploded)
            {
                if (_fireVisuals != null) _fireVisuals.Hidden = false;
                _blastPlayed = _replayPlayed = _replayCleared = false;
                if (_smokeOn) StopSmoke();
                return;
            }
            // Спалах — у мить вибуху (не після пропуску), повтор — у своєму кадрі, сповільнено,
            // коли шахед у повторі долетить до вікна.
            if (!_blastPlayed)
            {
                _blastPlayed = true;
                if (frame.SinceExplosion < 1f) PlayBlast(1f);
            }
            bool inReplay = ScenarioBeats.IsReplay(frame, config);
            bool replayBlasted = inReplay && ScenarioBeats.BlastAge(frame, config, out _) >= 0f;
            // Вогонь у будинку з'являється у повторі лише після влучання (до нього в будинку ще не горить).
            if (_fireVisuals != null) _fireVisuals.Hidden = inReplay && !replayBlasted;
            // Поки шахед у повторі летить до вікна — прибираємо частинки й дим справжнього вибуху.
            if (inReplay && !replayBlasted)
            {
                if (!_replayCleared)
                {
                    _replayCleared = true;
                    if (_blast != null) _blast.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    if (_smokeOn) StopSmoke();
                }
                return;
            }
            if (replayBlasted && !_replayPlayed)
            {
                _replayPlayed = true;
                PlayBlast(config.ReplaySpeed);
            }
            if (!inReplay && _replayPlayed && _blastSystems.Length > 0 && _blastSystems[0].main.simulationSpeed < 1f)
                SetBlastSpeed(1f);
            if (!_smokeOn && _smoke != null)
            {
                _smokeOn = true;
                _smoke.Play(true);
            }
        }

        void PlayBlast(float speed)
        {
            if (_blast == null) return;
            _blast.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            SetBlastSpeed(speed);
            _blast.Play(true);
        }

        void SetBlastSpeed(float speed)
        {
            foreach (var ps in _blastSystems)
            {
                var main = ps.main;
                main.simulationSpeed = speed;
            }
        }

        void StopSmoke()
        {
            _smokeOn = false;
            if (_smoke != null) _smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        static void SetEnabled(Renderer[] renderers, bool value)
        {
            foreach (var r in renderers)
            {
                if (r.enabled != value) r.enabled = value;
            }
        }
    }
}

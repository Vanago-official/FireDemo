using FireDemo.Avatar;
using FireDemo.Core;
using FireDemo.Scenario;
using UnityEngine;
using HumanPose = FireDemo.Avatar.HumanPose;

namespace FireDemo.Intro
{
    /// <summary>
    /// Натовп вступу (лише локальний візуал і звук): люди гуляють тротуарами й гомонять; за
    /// <see cref="ScenarioConfig.CrowdAlertLead"/> с до влучання всі завмирають і дивляться в небо, лунає
    /// «О-о-о Боже! Ракета!» і крики, і натовп розбігається геть від будинку. Після вибуху, коли дим розвіюється,
    /// з будинку вибігають люди. Позиції — <see cref="CrowdRules"/> за серверним часом вступу, однаково на всіх машинах;
    /// мережевих об'єктів немає. У лобі люди просто гуляють (за локальним часом), поза сесією й після вступу — сховані.
    /// </summary>
    [DefaultExecutionOrder(110)]
    public sealed class IntroCrowd : MonoBehaviour
    {
        [SerializeField] ScenarioDirector _director;
        [SerializeField] GameContext _context;
        [Tooltip("Люди, що гуляють тротуарами (моделі з HumanRig).")]
        [SerializeField] HumanRig[] _walkers = new HumanRig[0];
        [Tooltip("Люди, що вибігають з будинку після вибуху.")]
        [SerializeField] HumanRig[] _runners = new HumanRig[0];
        [Tooltip("Зона прогулянки: кути (x — обидва тротуари на краях, z — уздовж вулиці).")]
        [SerializeField] Transform _areaMin, _areaMax;
        [Tooltip("Звідки вибігають з будинку (forward — назовні, на вулицю).")]
        [SerializeField] Transform _buildingExit;
        [Tooltip("Ширина тротуару, м (смуги людей — у її межах від краю зони).")]
        [SerializeField, Min(0.5f)] float _sidewalkWidth = 3.4f;
        [Tooltip("Висота дороги відносно тротуару, м (люди, що вибігли на дорогу, опускаються).")]
        [SerializeField] float _roadY = -0.15f;
        [Tooltip("Половина ширини дороги, м (|x| менше — дорога).")]
        [SerializeField] float _roadHalf = 7f;
        [SerializeField] int _seed = 4242;

        CrowdWalker[] _walkerData;
        CrowdRunner[] _runnerData;
        ISoundLoop _murmur;
        float _lastTime = float.NegativeInfinity;
        bool _built;

        void OnDisable()
        {
            _murmur?.Release();
            _murmur = null;
        }

        void Build(ScenarioConfig config)
        {
            _built = true;
            var random = new System.Random(_seed);
            float R(float a, float b) => a + (b - a) * (float)random.NextDouble();
            var min = _areaMin != null ? _areaMin.position : new Vector3(-11f, 0f, -30f);
            var max = _areaMax != null ? _areaMax.position : new Vector3(11f, 0f, 30f);
            _walkerData = new CrowdWalker[_walkers.Length];
            for (int i = 0; i < _walkers.Length; i++)
            {
                // Половина — західний тротуар, половина — східний.
                bool west = i % 2 == 0;
                float lane = west ? R(min.x + 0.5f, min.x + _sidewalkWidth - 0.4f) : R(max.x - _sidewalkWidth + 0.4f, max.x - 0.5f);
                float length = max.z - min.z;
                _walkerData[i] = new CrowdWalker
                {
                    LaneX = lane,
                    MinZ = min.z + R(0f, 0.25f) * length,
                    MaxZ = max.z - R(0f, 0.25f) * length,
                    WalkSpeed = R(config.CrowdWalkSpeed.x, config.CrowdWalkSpeed.y),
                    RunSpeed = R(config.CrowdRunSpeed.x, config.CrowdRunSpeed.y),
                    Phase = R(0f, 200f),
                    Freeze = R(config.CrowdFreeze.x, config.CrowdFreeze.y),
                };
            }

            _runnerData = new CrowdRunner[_runners.Length];
            var exit = _buildingExit != null ? _buildingExit : (_director != null ? _director.ExplosionPoint : null);
            var start = exit != null ? exit.position : new Vector3(11f, 0f, 0f);
            start.y = 0f;
            var outward = exit != null ? exit.forward : Vector3.left;
            outward.y = 0f;
            outward = outward.sqrMagnitude > 1e-4f ? outward.normalized : Vector3.left;
            var side = Vector3.Cross(Vector3.up, outward);
            float firstRun = _director != null ? _director.Timeline.ExplosionTime + config.RunOutDelay : 20f;
            for (int i = 0; i < _runners.Length; i++)
            {
                var from = start + side * R(-1.5f, 1.5f);
                var waypoint = start + outward * (config.RunOutDistance * R(0.7f, 1.15f)) + side * ((i % 2 == 0 ? 1f : -1f) * R(1f, 4f));
                _runnerData[i] = new CrowdRunner
                {
                    Start = from,
                    Waypoint = waypoint,
                    StartTime = firstRun + i * config.RunOutInterval + R(0f, 0.2f),
                    RunSpeed = R(config.CrowdRunSpeed.x, config.CrowdRunSpeed.y),
                };
            }
        }

        void Update()
        {
            if (_director == null || _director.Config == null) return;
            var config = _director.Config;
            if (!_built) Build(config);
            var frame = _director.Frame;
            bool live = _director.IsSpawned && frame.Phase != ScenarioPhase.Idle;
            bool lobby = _director.IsSpawned && frame.Phase == ScenarioPhase.Idle;
            var timeline = _director.Timeline;

            // У лобі — прогулянка без тривоги; поза сесією (меню) — нікого.
            float time = live ? frame.SinceExplosion + timeline.ExplosionTime : Time.time;
            float alert = live ? timeline.ExplosionTime - config.CrowdAlertLead : float.PositiveInfinity;
            bool showWalkers = live || lobby;
            var impact = _director.ExplosionPoint != null ? _director.ExplosionPoint.position : new Vector3(11f, 1.8f, 0f);
            var danger = DangerPoint(config, impact);

            for (int i = 0; i < _walkers.Length; i++)
            {
                var rig = _walkers[i];
                if (rig == null) continue;
                if (!showWalkers)
                {
                    SetShown(rig, false);
                    continue;
                }
                var pose = CrowdRules.Walker(_walkerData[i], time, alert, impact.z, config.CrowdFleeDistance);
                Apply(rig, pose, danger);
            }
            for (int i = 0; i < _runners.Length; i++)
            {
                var rig = _runners[i];
                if (rig == null) continue;
                if (!live)
                {
                    SetShown(rig, false);
                    continue;
                }
                var pose = CrowdRules.Runner(_runnerData[i], time, config.CrowdFleeDistance);
                // Перший крик — у мить, коли людина вибігає (наживо, не після пропуску).
                if (pose.State == CrowdState.Run && i % 2 == 0 && _lastTime < _runnerData[i].StartTime && time - _runnerData[i].StartTime < 1f)
                    _context?.Sounds?.Play(SoundId.VoiceCrowdScream, pose.Position + Vector3.up * 1.6f, 0.8f, 0.9f + 0.1f * (i % 3));
                Apply(rig, pose, danger);
            }

            if (live) UpdateVoices(time, alert, config);
            UpdateMurmur(showWalkers && time < alert + 0.6f, time, alert, config);
            _lastTime = live ? time : float.NegativeInfinity;
        }

        /// <summary>Куди дивиться натовп: у небо, звідки падає ракета.</summary>
        static Vector3 DangerPoint(ScenarioConfig config, Vector3 impact) =>
            impact + new Vector3(0f, Mathf.Min(config.MissileStart.y, 120f), 0f);

        void Apply(HumanRig rig, CrowdPose pose, Vector3 danger)
        {
            bool shown = pose.State != CrowdState.Gone && pose.State != CrowdState.Waiting;
            SetShown(rig, shown);
            if (!shown) return;
            var position = pose.Position;
            position.y = Mathf.Abs(position.x) < _roadHalf ? _roadY : 0f;
            var look = pose.State == CrowdState.Freeze ? danger - position : pose.Velocity;
            look.y = 0f;
            var rotation = look.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(look, Vector3.up) : rig.transform.rotation;
            // Розворот до небезпеки — швидкий, але не миттєвий.
            if (pose.State == CrowdState.Freeze) rotation = Quaternion.Slerp(rig.transform.rotation, rotation, 1f - Mathf.Exp(-10f * Time.deltaTime));
            rig.transform.SetPositionAndRotation(position, rotation);
            rig.SetMotion(pose.Velocity);
            switch (pose.State)
            {
                case CrowdState.Walk:
                    rig.SetPose(HumanPose.Walk);
                    rig.LookAt(null);
                    break;
                case CrowdState.Freeze:
                    rig.SetPose(HumanPose.Cower);
                    rig.LookAt(danger);
                    break;
                default:
                    rig.SetPose(HumanPose.Panic);
                    rig.LookAt(null);
                    break;
            }
        }

        static void SetShown(HumanRig rig, bool shown)
        {
            if (rig.gameObject.activeSelf != shown) rig.gameObject.SetActive(shown);
        }

        // Репліки — у мить, коли час перетинає позначку (лише наживо; після пропуску час одразу далеко).
        void UpdateVoices(float time, float alert, ScenarioConfig config)
        {
            var sounds = _context != null ? _context.Sounds : null;
            bool Crossed(float at) => _lastTime < at && time >= at && time - at < 1f;
            if (Crossed(alert + 0.25f))
            {
                var near = NearestWalker(time, alert, config, 0);
                sounds?.Play(SoundId.VoiceCrowdOmg, near + Vector3.up * 1.6f);
                _context?.Subtitles?.Show("Натовп", "О-о-о Боже! Ракета!", 2.5f);
            }
            for (int k = 0; k < 3; k++)
            {
                if (!Crossed(alert + 1.1f + 0.35f * k)) continue;
                var near = NearestWalker(time, alert, config, k + 1);
                sounds?.Play(SoundId.VoiceCrowdScream, near + Vector3.up * 1.6f, 1f, 0.9f + 0.12f * k);
            }
        }

        // Позиція людини, (rank)-ї за близькістю до камери (щоб крик було чути поруч).
        Vector3 NearestWalker(float time, float alert, ScenarioConfig config, int rank)
        {
            var camera = _context != null && _context.MainCamera != null ? _context.MainCamera.transform.position : Vector3.zero;
            int n = _walkerData.Length;
            if (n == 0) return camera;
            var positions = new Vector3[n];
            var distances = new float[n];
            for (int i = 0; i < n; i++)
            {
                positions[i] = CrowdRules.Walker(_walkerData[i], time, alert, 0f, config.CrowdFleeDistance).Position;
                distances[i] = (positions[i] - camera).sqrMagnitude;
            }
            System.Array.Sort(distances, positions);
            return positions[Mathf.Clamp(rank, 0, n - 1)];
        }

        // Гомін: гучний, поки всі гуляють; глухне, щойно натовп помітив ракету.
        void UpdateMurmur(bool active, float time, float alert, ScenarioConfig config)
        {
            var sounds = _context != null ? _context.Sounds : null;
            if (!active || sounds == null)
            {
                _murmur?.Release();
                _murmur = null;
                return;
            }
            _murmur ??= sounds.StartLoopOrNull(SoundId.CrowdMurmurLoop, null);
            if (_murmur == null) return;
            float fade = time < alert ? 1f : Mathf.Clamp01(1f - (time - alert) / 0.6f);
            _murmur.Volume = config.CrowdMurmurVolume * fade;
            // Звук — на осі вулиці навпроти камери: чути рівно з обох тротуарів.
            var camera = _context.MainCamera != null ? _context.MainCamera.transform.position : Vector3.zero;
            _murmur.Position = new Vector3(0f, 1.5f, camera.z);
        }
    }
}

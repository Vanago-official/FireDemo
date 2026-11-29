using System.Collections.Generic;
using FireDemo.Axe;
using FireDemo.Core;
using FireDemo.Health;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Building
{
    /// <summary>
    /// Обвал стелі в коридорі: щойно гравець уперше заходить у тригер (прибуття на поверх) — катсцена,
    /// дошки й балки падають зі стелі й перекривають коридор. Кожна дошка завалу — окремий <see cref="Breakable"/>
    /// (рубати сокирою по одній); поки ціла хоч одна — прохід закритий колайдером-заглушкою.
    /// Кооп: над завалом просіла <see cref="SaggingBeam"/> — дошки рубаються, лише поки хтось її тримає.
    /// Стан — час обвалу (серверний); падіння уламків кожна машина анімує сама (<see cref="RubbleBoard"/>).
    /// Заглушка стискається до цілих дошок, щоб до кожної можна було підійти впритул. Хто став на дошки в стелі
    /// згори (з ями поверхом вище) — теж обвалює стелю: інакше по них ходили б через яму.
    /// </summary>
    public sealed class CeilingCollapse : NetworkBehaviour, ICheckpointState
    {
        [SerializeField] BuildingConfig _config;
        [SerializeField, Min(1)] int _floor = 3;
        [Tooltip("Катсцена обвалу (CutsceneDef id). Вимкнено (BuildingConfig.CollapseCutscene) — гравець бачить обвал сам.")]
        [SerializeField] string _cutsceneId = "collapse_f3";
        [Tooltip("Кути тригера (де гравець викликає обвал).")]
        [SerializeField] Transform _triggerMin, _triggerMax;
        [Tooltip("Кути зони завалу (гравців звідти відкидає).")]
        [SerializeField] Transform _rubbleMin, _rubbleMax;
        [SerializeField] Breakable[] _boards = new Breakable[0];
        [Tooltip("Заглушка проходу: увімкнена, поки після обвалу ціла хоч одна дошка.")]
        [SerializeField] Collider _blocker;
        [Tooltip("Кооп: балку треба тримати, щоб рубати завал.")]
        [SerializeField] SaggingBeam _beam;
        [Tooltip("Пил від обвалу (Box shape, World space) — сплеск на початку й коли уламки лягають.")]
        [SerializeField] ParticleSystem _dust;
        [Tooltip("Марево — повільний серпанок, що довго висить у коридорі.")]
        [SerializeField] ParticleSystem _haze;
        [SerializeField, Min(1)] int _dustBurst = 45;
        [SerializeField, Min(1)] int _hazeBurst = 18;

        readonly NetworkVariable<double> _collapsedAt = new(-1.0);
        readonly List<PlayerHealth> _players = new();
        bool _knocked;
        bool _landed;
        float _nextDeniedHint;
        // Заглушка: початкові розміри й скільки цілих дошок було при останньому припасуванні.
        BoxCollider _blockerBox;
        Vector3 _blockerCenter, _blockerSize;
        int _blockerFitFor = -1;
        readonly List<float> _intactSpan = new();
        RubbleBoard[] _rubble = new RubbleBoard[0];

        void Awake()
        {
            _blockerBox = _blocker as BoxCollider;
            if (_blockerBox != null)
            {
                _blockerCenter = _blockerBox.center;
                _blockerSize = _blockerBox.size;
            }
            var rubble = new List<RubbleBoard>();
            foreach (var b in _boards)
                if (b != null && b.TryGetComponent<RubbleBoard>(out var r)) rubble.Add(r);
            _rubble = rubble.ToArray();
        }

        public bool Collapsed => _collapsedAt.Value >= 0.0;
        public float FallSeconds => _config != null ? _config.CollapseFallSeconds : 1.1f;

        /// <summary>Секунд від обвалу (на будь-якій машині); від'ємне — ще не обвалилось.</summary>
        public float SinceCollapse =>
            !Collapsed || NetworkManager == null ? -1f : (float)(NetworkManager.ServerTime.Time - _collapsedAt.Value);

        public override void OnNetworkSpawn()
        {
            _collapsedAt.OnValueChanged += HandleCollapsedChanged;
            WakeRubble();
            if (!IsServer) return;
            _collapsedAt.Value = -1.0;
            GameEvents.RoundReset += HandleRoundReset;
        }

        public override void OnNetworkDespawn()
        {
            _collapsedAt.OnValueChanged -= HandleCollapsedChanged;
            if (IsServer) GameEvents.RoundReset -= HandleRoundReset;
        }

        void HandleRoundReset()
        {
            _collapsedAt.Value = -1.0;
            _knocked = false;
        }

        // ---------- Чекпойнт (сервер) ----------

        public object CaptureCheckpoint() => (_collapsedAt.Value, _knocked);

        public void RestoreCheckpoint(object state, CheckpointContext context)
        {
            var (collapsedAt, knocked) = ((double, bool))state;
            _collapsedAt.Value = context.ShiftTime(collapsedAt);
            _knocked = knocked;
        }

        /// <summary>[Server] Гравець стоїть на дошках у стелі (згори, з ями поверхом вище).</summary>
        bool StandsOnCeiling(Vector3 feet)
        {
            float height = _config != null ? _config.CeilingStandHeight : 2f;
            foreach (var r in _rubble)
            {
                if (r == null) continue;
                var b = r.CeilingBounds;
                if (feet.x < b.min.x || feet.x > b.max.x || feet.z < b.min.z || feet.z > b.max.z) continue;
                if (feet.y >= b.min.y - 0.1f && feet.y <= b.max.y + height) return true;
            }
            return false;
        }

        // Дошки анімують себе самі, але тікають лише після обвалу чи скидання.
        void WakeRubble()
        {
            var ticker = this.Ticker();
            foreach (var r in _rubble)
                if (r != null) r.Wake(ticker);
        }

        void HandleCollapsedChanged(double previous, double current)
        {
            WakeRubble();
            _landed = false;
            if (current < 0.0 || previous >= 0.0) return;
            // Тріск балок і перший пил зі стелі — одразу; удар об підлогу — коли уламки ляжуть (LocalLanding).
            this.PlaySound(SoundId.BeamCreak, Center + Vector3.up * 2f);
            this.PlaySound(SoundId.CeilingCollapse, Center);
            Emit(_dust, Center + Vector3.up * 2.2f, _dustBurst / 2);
        }

        // [Усі машини] Уламки лягли: гуркіт, пил по підлозі й марево, що лишається висіти.
        void LocalLanding()
        {
            if (_landed || !Collapsed || SinceCollapse < FallSeconds) return;
            _landed = true;
            // Підключився пізніше — обвал давно відгримів.
            if (SinceCollapse > FallSeconds + 2f) return;
            this.PlaySound(SoundId.RubbleImpact, Center);
            this.PlaySound(SoundId.WoodBreak, Center + Vector3.up * 0.5f);
            Emit(_dust, Center + Vector3.up * 0.6f, _dustBurst);
            Emit(_haze, Center + Vector3.up * 1.2f, _hazeBurst);
        }

        void Emit(ParticleSystem ps, Vector3 position, int count)
        {
            if (ps == null) return;
            ps.transform.position = position;
            ps.Emit(count);
        }

        Vector3 Center => _rubbleMin != null && _rubbleMax != null
            ? (_rubbleMin.position + _rubbleMax.position) * 0.5f
            : transform.position;

        void Update()
        {
            if (!IsSpawned) return;
            UpdateBlocker();
            LocalLanding();
            if (!IsServer) return;
            if (!Collapsed) WatchTrigger();
            else if (!_knocked && SinceCollapse >= FallSeconds * 0.6f) KnockPlayersUnder();
        }

        void UpdateBlocker()
        {
            if (_blocker == null) return;
            int intact = IntactCount();
            bool block = Collapsed && SinceCollapse >= FallSeconds * 0.8f && intact > 0;
            if (block && intact != _blockerFitFor) FitBlocker(intact);
            if (_blocker.enabled != block) _blocker.enabled = block;
        }

        int IntactCount()
        {
            int count = 0;
            foreach (var b in _boards)
                if (b != null && !b.IsBroken) count++;
            return count;
        }

        /// <summary>
        /// Заглушка — лише вздовж цілих дошок (локальна z заглушки — вісь коридору): зрубав ближні — можна підійти
        /// до наступних. Раніше вона займала всю купу до кінця, і дальні дошки були поза досяжністю сокири.
        /// </summary>
        void FitBlocker(int intact)
        {
            _blockerFitFor = intact;
            if (_blockerBox == null) return;
            _intactSpan.Clear();
            float halfDepth = 0.14f;
            foreach (var r in _rubble)
            {
                if (r == null || !r.TryGetComponent<Breakable>(out var b) || b.IsBroken) continue;
                _intactSpan.Add(_blockerBox.transform.InverseTransformPoint(r.RestPosition).z);
                halfDepth = r.HalfDepth;
            }
            float limitMin = _blockerCenter.z - _blockerSize.z * 0.5f, limitMax = _blockerCenter.z + _blockerSize.z * 0.5f;
            float padding = _config != null ? _config.BlockerPadding : 0.05f;
            if (!BuildingRules.FitSpan(_intactSpan, halfDepth, padding, limitMin, limitMax, out float min, out float max))
            {
                _blockerBox.center = _blockerCenter;
                _blockerBox.size = _blockerSize;
                return;
            }
            _blockerBox.center = new Vector3(_blockerCenter.x, _blockerCenter.y, (min + max) * 0.5f);
            _blockerBox.size = new Vector3(_blockerSize.x, _blockerSize.y, Mathf.Max(0.05f, max - min));
        }

        // [Server]
        void WatchTrigger()
        {
            if (_triggerMin == null || _triggerMax == null) return;
            BuildingNet.Players(NetworkManager, _players);
            foreach (var p in _players)
            {
                bool inCorridor = BuildingRules.InBox(_triggerMin.position, _triggerMax.position, p.transform.position + Vector3.up * 0.5f);
                if (!inCorridor && !StandsOnCeiling(p.transform.position)) continue;
                Collapse(p.OwnerClientId);
                return;
            }
        }

        /// <summary>[Server] Обвалити стелю (для тригера, катсцен і налагодження).</summary>
        public void Collapse(ulong byClient = ulong.MaxValue)
        {
            if (!IsServer || Collapsed) return;
            _collapsedAt.Value = NetworkManager.ServerTime.Time;
            _knocked = false;
            Debug.Log($"[Building] Ceiling collapsed on floor {_floor} (player {byClient})");
            MissionEvents.RaiseCeilingCollapsed(_floor);
            var ctx = BuildingNet.Context(this);
            if (_config.CollapseCutscene && ctx != null && ctx.Cutscenes != null && !string.IsNullOrEmpty(_cutsceneId))
                ctx.Cutscenes.PlayServer(_cutsceneId);
        }

        // [Server] Хто стояв під обвалом — відлітає вздовж коридору від центру завалу.
        void KnockPlayersUnder()
        {
            _knocked = true;
            if (_rubbleMin == null || _rubbleMax == null) return;
            var center = Center;
            BuildingNet.Players(NetworkManager, _players);
            foreach (var p in _players)
            {
                var pos = p.transform.position + Vector3.up * 0.5f;
                if (!BuildingRules.InBox(_rubbleMin.position, _rubbleMax.position, pos, 0.4f)) continue;
                var away = Vector3.ProjectOnPlane(pos - center, Vector3.up);
                if (away.sqrMagnitude < 0.01f) away = Vector3.forward;
                p.Knock((away.normalized + Vector3.up * 0.4f).normalized * _config.CollapseKnockImpulse, _config.CollapseKnockSeconds);
            }
        }

        /// <summary>[Server] Чи дошку завалу можна зараз рубати (викликає <see cref="RubbleBoard"/>).</summary>
        public bool AllowRubbleHit(Vector3 point)
        {
            if (!IsServer) return false;
            // Дошки ще в стелі — до них не дістати; щойно впали, рубати можна (без очікування).
            if (!Collapsed) return false;
            bool coop = BuildingNet.IsCoop(this);
            if (BuildingRules.RubbleHittable(coop, _beam != null && _beam.IsHeld)) return true;
            if (Time.time >= _nextDeniedHint)
            {
                _nextDeniedHint = Time.time + 1.5f;
                DeniedRpc(point);
            }
            return false;
        }

        [Rpc(SendTo.ClientsAndHost)]
        void DeniedRpc(Vector3 point)
        {
            this.PlaySound(SoundId.HitBlocked, point);
            BuildingNet.Hint(this, "Балка тисне на завал — хтось має тримати балку! (ЛКМ)");
        }
    }
}

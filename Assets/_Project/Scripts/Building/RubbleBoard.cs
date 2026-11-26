using FireDemo.Axe;
using FireDemo.Core;
using UnityEngine;

namespace FireDemo.Building
{
    /// <summary>
    /// Дошка завалу (разом з <see cref="Breakable"/> на мережевому об'єкті): до обвалу — у стелі, після — падає
    /// на своє місце в коридорі (кожна машина анімує сама за часом обвалу). Удар зараховується, лише коли
    /// <see cref="CeilingCollapse"/> дозволяє (лежить і, в коопі, балку тримають).
    /// Тікає (<see cref="GameTicker"/>), лише поки падає: будить <see cref="CeilingCollapse"/> (спавн, обвал, скидання).
    /// </summary>
    public sealed class RubbleBoard : MonoBehaviour, IHitGuard, ILateTickable
    {
        [SerializeField] CeilingCollapse _owner;
        [Tooltip("Поза в стелі (світова) — до обвалу.")]
        [SerializeField] Vector3 _ceilingPosition;
        [SerializeField] Quaternion _ceilingRotation = Quaternion.identity;
        [Tooltip("Поза на підлозі (світова) — після обвалу.")]
        [SerializeField] Vector3 _restPosition;
        [SerializeField] Quaternion _restRotation = Quaternion.identity;
        [Tooltip("Затримка падіння цієї дошки від обвалу, с (каскад).")]
        [SerializeField, Min(0f)] float _delay;

        float _shown = -1f;
        GameTicker _ticker;
        Bounds _ceilingBounds;

        /// <summary>Поза на підлозі після обвалу (світова).</summary>
        public Vector3 RestPosition => _restPosition;

        /// <summary>Межі дошки в стелі (світові) — з них <see cref="CeilingCollapse"/> бачить, що на дошки стали згори.</summary>
        public Bounds CeilingBounds => _ceilingBounds;

        /// <summary>Половина товщини дошки (уздовж коридору), м.</summary>
        public float HalfDepth { get; private set; } = 0.14f;

        void Awake()
        {
            // У сцені дошка стоїть у стелі (поза до обвалу) — межі беремо звідти.
            var box = GetComponentInChildren<BoxCollider>();
            if (box == null)
            {
                _ceilingBounds = new Bounds(_ceilingPosition, Vector3.one * 0.3f);
                return;
            }
            var t = box.transform;
            var local = new Bounds(box.center, box.size);
            _ceilingBounds = new Bounds(t.TransformPoint(local.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var corner = local.center + Vector3.Scale(local.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                _ceilingBounds.Encapsulate(t.TransformPoint(corner));
            }
            HalfDepth = Mathf.Min(_ceilingBounds.extents.x, _ceilingBounds.extents.z);
        }

        public void Setup(CeilingCollapse owner, Vector3 ceilingPosition, Quaternion ceilingRotation,
            Vector3 restPosition, Quaternion restRotation, float delay)
        {
            _owner = owner;
            _ceilingPosition = ceilingPosition;
            _ceilingRotation = ceilingRotation;
            _restPosition = restPosition;
            _restRotation = restRotation;
            _delay = delay;
        }

        public bool AllowHit(Vector3 push) => _owner != null && _owner.AllowRubbleHit(transform.position);

        /// <summary>Почати анімацію до пози за поточним станом обвалу.</summary>
        public void Wake(GameTicker ticker)
        {
            if (ticker == null) return;
            _ticker = ticker;
            ticker.Add(this);
        }

        void OnDisable() => _ticker?.Remove(this);
        void OnDestroy() => _ticker?.Remove(this);

        public void LateTick(float dt)
        {
            if (_owner == null)
            {
                _ticker.Remove(this);
                return;
            }
            float since = _owner.SinceCollapse;
            float p = since < 0f ? 0f : BuildingRules.FallProgress(since - _delay, _owner.FallSeconds);
            // Спить у стелі (до обвалу) або коли вже лежить; поки чекає своєї черги в каскаді — тікає далі.
            bool settled = since < 0f || since - _delay >= _owner.FallSeconds;
            if (Mathf.Approximately(p, _shown))
            {
                if (settled) _ticker.Remove(this);
                return;
            }
            _shown = p;
            transform.SetPositionAndRotation(Vector3.LerpUnclamped(_ceilingPosition, _restPosition, p),
                Quaternion.SlerpUnclamped(_ceilingRotation, _restRotation, Mathf.Clamp01(p)));
        }
    }
}

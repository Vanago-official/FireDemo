using FireDemo.Fire;
using UnityEngine;

namespace FireDemo.Axe
{
    /// <summary>
    /// Скло, що лопається від жару: <see cref="FireVent"/> перегрівся (сильний вогонь довго біля закритого вікна) —
    /// вікно розбивається, як від удару, назовні. Проріз відкривається, і вогонь іде на поверх вище.
    /// Ремонт — разом з <see cref="Breakable"/> на новий раунд.
    /// </summary>
    [RequireComponent(typeof(Breakable), typeof(FireVent))]
    public sealed class BurstWhenOverheated : MonoBehaviour
    {
        [Tooltip("Куди летять уламки (локально): назовні від будинку.")]
        [SerializeField] Vector3 _outward = Vector3.forward;

        Breakable _breakable;
        FireVent _vent;

        void Awake()
        {
            _breakable = GetComponent<Breakable>();
            _vent = GetComponent<FireVent>();
        }

        void OnEnable() => _vent.Overheated += OnOverheated;
        void OnDisable() => _vent.Overheated -= OnOverheated;

        /// <summary>Налаштування з editor-збирача рівня.</summary>
        public void Setup(Vector3 outwardLocal) => _outward = outwardLocal;

        void OnOverheated(FireVent vent)
        {
            if (!_breakable.IsSpawned || !_breakable.IsServer || _breakable.IsBroken) return;
            var push = transform.TransformDirection(_outward);
            for (int guard = 0; guard < 32 && !_breakable.IsBroken; guard++) _breakable.Hit(push);
        }
    }
}

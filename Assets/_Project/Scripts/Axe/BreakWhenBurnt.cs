using FireDemo.Fire;
using UnityEngine;

namespace FireDemo.Axe
{
    /// <summary>
    /// Ламке, що горить (дерев'яні двері): згоріло — розвалюється, як від сокири. Прохід відкривається,
    /// і вогонь іде далі. Ремонт — разом з <see cref="Breakable"/> на новий раунд.
    /// </summary>
    [RequireComponent(typeof(Breakable), typeof(Flammable))]
    public sealed class BreakWhenBurnt : MonoBehaviour
    {
        Breakable _breakable;
        Flammable _flammable;

        void Awake()
        {
            _breakable = GetComponent<Breakable>();
            _flammable = GetComponent<Flammable>();
        }

        void OnEnable() => _flammable.ViewChanged += OnViewChanged;
        void OnDisable() => _flammable.ViewChanged -= OnViewChanged;

        void OnViewChanged(Flammable flammable)
        {
            if (!_breakable.IsSpawned || !_breakable.IsServer) return;
            if (flammable.View.State != FireNodeState.BurntOut || _breakable.IsBroken) return;
            Debug.Log($"[Fire] {name} burnt through");
            for (int guard = 0; guard < 32 && !_breakable.IsBroken; guard++) _breakable.Hit(Vector3.down);
        }
    }
}

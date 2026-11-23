using FireDemo.Scenario;
using UnityEngine;

namespace FireDemo.Intro
{
    /// <summary>
    /// Кратер від ракети перед будинком: до вибуху схований (і без колайдерів), з'являється в мить вибуху
    /// (у повторі катсцени — разом із вибухом повтору). Лише локально, за кадром вступу.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class IntroCrater : MonoBehaviour
    {
        [SerializeField] ScenarioDirector _director;

        Renderer[] _renderers;
        Collider[] _colliders;
        bool _shown = true;

        void Awake()
        {
            _renderers = GetComponentsInChildren<Renderer>(true);
            _colliders = GetComponentsInChildren<Collider>(true);
            SetShown(false);
        }

        void Update()
        {
            if (_director == null || _director.Config == null) return;
            var frame = _director.Frame;
            bool replay = ScenarioBeats.IsReplay(frame, _director.Config);
            bool shown = replay ? ScenarioBeats.BlastAge(frame, _director.Config, out _) >= 0f : frame.Exploded;
            // Поза сесією (меню) вступ «завершений» — кратер не показуємо.
            if (!_director.IsSpawned) shown = false;
            SetShown(shown);
        }

        void SetShown(bool value)
        {
            if (_shown == value) return;
            _shown = value;
            foreach (var r in _renderers) r.enabled = value;
            foreach (var c in _colliders) c.enabled = value;
        }
    }
}

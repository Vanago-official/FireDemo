using UnityEngine;

namespace FireDemo.Health
{
    /// <summary>
    /// Полум'я на гравці, що горить (<see cref="PlayerHealth.IsBurning"/>). Кожна машина вмикає його сама
    /// зі стану — нічого не синхронізує. Частинки у світових осях: на бігу полум'я тягнеться слідом.
    /// Власник бачить полум'я нижче (біля ніг), щоб воно не закривало огляд.
    /// </summary>
    public sealed class PlayerBurningVfx : MonoBehaviour
    {
        [SerializeField] PlayerHealth _health;
        [Tooltip("Ефект полум'я (той самий, що у вогнищ).")]
        [SerializeField] ParticleSystem _flamePrefab;
        [Tooltip("Де горить, відносно ніг гравця.")]
        [SerializeField] Vector3 _offset = new(0f, 0.9f, 0f);
        [Tooltip("Де горить для самого гравця (від першої особи).")]
        [SerializeField] Vector3 _ownerOffset = new(0f, 0.35f, 0.25f);
        [SerializeField, Min(0.05f)] float _scale = 0.7f;

        ParticleSystem _flame;
        bool _on;

        void LateUpdate()
        {
            bool burning = _health != null && _health.IsSpawned && _health.IsBurning;
            if (burning == _on) return;
            _on = burning;

            if (!burning)
            {
                if (_flame != null) _flame.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                return;
            }

            if (_flame == null)
            {
                if (_flamePrefab == null) return;
                _flame = Instantiate(_flamePrefab, transform);
                _flame.transform.localScale = Vector3.one * _scale;
                foreach (var system in _flame.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var main = system.main;
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                }
            }
            _flame.transform.localPosition = _health.IsOwner ? _ownerOffset : _offset;
            _flame.Play(true);
        }
    }
}

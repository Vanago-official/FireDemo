using System.Collections.Generic;
using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>
    /// Локальний вигляд предметів, що горять (кожна машина сама, зі стану): колір темнішає з обвугленням,
    /// поки горить — жевріє й мерехтить, згорілий ще якийсь час тліє. Розсипаний каркас — хмарка попелу.
    /// </summary>
    public sealed class FireCharring : MonoBehaviour
    {
        [SerializeField] FireSystem _fire;
        [Tooltip("Колір повністю обвугленого предмета.")]
        [SerializeField] Color _charColor = new(0.05f, 0.042f, 0.038f);
        [Tooltip("Колір жару (HDR).")]
        [SerializeField, ColorUsage(false, true)] Color _glowColor = new(2.4f, 0.75f, 0.15f);
        [Tooltip("Скільки секунд тліє згорілий предмет.")]
        [SerializeField, Min(0f)] float _emberTime = 15f;
        [Tooltip("Наскільки швидко видиме обвуглення доганяє стан (за секунду).")]
        [SerializeField, Min(0.1f)] float _charFollow = 0.5f;
        [Tooltip("Хмарка попелу, коли каркас розсипається (ParticleSystem, програється одним спалахом).")]
        [SerializeField] ParticleSystem _ashPrefab;

        sealed class Look
        {
            public float Char;
            public float BurntTime = -1f;
            public float Seed;
        }

        readonly Dictionary<Flammable, Look> _looks = new();
        readonly List<Flammable> _stale = new();
        readonly List<ParticleSystem> _ash = new();
        int _nextAsh;

        void OnEnable() => FlammableBody.Crumbled += OnCrumbled;
        void OnDisable() => FlammableBody.Crumbled -= OnCrumbled;

        void Update()
        {
            if (_fire == null || !_fire.IsSpawned) return;
            float dt = Time.deltaTime;
            foreach (var obj in _fire.StaticObjects) if (obj != null) UpdateLook(obj, dt);
            foreach (var body in _fire.Bodies) UpdateLook(body.Flammable, dt);

            // Знищені предмети (розсипались, перестворені) — прибрати.
            _stale.Clear();
            foreach (var key in _looks.Keys) if (key == null) _stale.Add(key);
            foreach (var key in _stale) _looks.Remove(key);
        }

        void UpdateLook(Flammable obj, float dt)
        {
            var view = obj.View;
            if (!_looks.TryGetValue(obj, out var look))
            {
                if (view.State == FireNodeState.Intact && view.Char <= 0f) return;
                look = new Look { Seed = Random.value * 100f };
                _looks[obj] = look;
            }

            // Новий раунд: стан повернувся до цілого без обвуглення.
            if (view.State == FireNodeState.Intact && view.Char <= 0f && view.Heat <= 0f)
            {
                obj.ResetLook();
                _looks.Remove(obj);
                return;
            }

            look.Char = Mathf.MoveTowards(look.Char, view.Char, _charFollow * dt);
            float glow = 0f;
            float t = Time.time;
            switch (view.State)
            {
                case FireNodeState.Burning:
                    look.BurntTime = -1f;
                    float flicker = Mathf.PerlinNoise(t * 3.1f, look.Seed);
                    glow = Mathf.Lerp(0.35f, 1f, view.Intensity) * Mathf.Lerp(0.55f, 1.1f, flicker) * Mathf.Clamp01(look.Char * 4f + 0.25f);
                    break;
                case FireNodeState.BurntOut:
                    if (look.BurntTime < 0f) look.BurntTime = t;
                    float left = _emberTime > 0f ? 1f - (t - look.BurntTime) / _emberTime : 0f;
                    glow = Mathf.Max(0f, left) * 0.45f * Mathf.Lerp(0.5f, 1f, Mathf.PerlinNoise(t * 0.8f, look.Seed));
                    break;
                default:
                    // Тліє (нагрітий, ще не горить) — ледь помітний жар.
                    glow = view.Heat > 0.5f ? (view.Heat - 0.5f) * 0.3f : 0f;
                    break;
            }
            obj.ApplyLook(look.Char, glow, _charColor, _glowColor);
        }

        void OnCrumbled(Vector3 center, Vector3 size)
        {
            if (_ashPrefab == null) return;
            ParticleSystem ash;
            if (_ash.Count < 4)
            {
                ash = Instantiate(_ashPrefab, transform);
                _ash.Add(ash);
            }
            else ash = _ash[_nextAsh++ % _ash.Count];
            ash.transform.position = center;
            var shape = ash.shape;
            shape.scale = size;
            ash.Play(true);
        }
    }
}

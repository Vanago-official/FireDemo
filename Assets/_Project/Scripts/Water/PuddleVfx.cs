using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>
    /// Локальний вигляд калюж (нічого не синхронізує): плоскі диски з пулу; наелектризовані
    /// блимають і мають іскри (пул ефектів, лише для перших кількох).
    /// </summary>
    public sealed class PuddleVfx : MonoBehaviour
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] PuddleSystem _puddles;
        [Tooltip("Диск калюжі (без колайдера): циліндр 1×1, масштаб ставиться з радіуса.")]
        [SerializeField] GameObject _discPrefab;
        [Tooltip("Іскри над наелектризованою калюжею.")]
        [SerializeField] ParticleSystem _sparksPrefab;
        [SerializeField] Color _waterColor = new(0.3f, 0.55f, 0.95f, 0.55f);
        [SerializeField] Color _electricColor = new(0.75f, 0.9f, 1f, 0.85f);
        [SerializeField, Range(0, 8)] int _maxSparks = 4;

        Transform[] _discs = new Transform[0];
        Renderer[] _renderers = new Renderer[0];
        ParticleSystem[] _sparks;
        MaterialPropertyBlock _block;

        void Start()
        {
            _block = new MaterialPropertyBlock();
            int max = _puddles.Config.MaxPuddles;
            _discs = new Transform[max];
            _renderers = new Renderer[max];
            for (int i = 0; i < max; i++)
            {
                var disc = Instantiate(_discPrefab, transform);
                disc.SetActive(false);
                _discs[i] = disc.transform;
                _renderers[i] = disc.GetComponentInChildren<Renderer>();
            }
            _sparks = new ParticleSystem[_maxSparks];
            for (int i = 0; i < _maxSparks; i++)
            {
                _sparks[i] = Instantiate(_sparksPrefab, transform);
                _sparks[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        void Update()
        {
            int count = _puddles.IsSpawned ? Mathf.Min(_puddles.Count, _discs.Length) : 0;
            int sparksUsed = 0;
            float flicker = Mathf.PerlinNoise(Time.time * 12f, 0.5f);

            for (int i = 0; i < _discs.Length; i++)
            {
                bool active = i < count;
                if (_discs[i].gameObject.activeSelf != active) _discs[i].gameObject.SetActive(active);
                if (!active) continue;

                var state = _puddles.Get(i);
                // Плавно доганяємо мережевий радіус (крок 5 см).
                float current = _discs[i].localScale.x * 0.5f;
                float radius = Mathf.MoveTowards(current, state.Radius, 0.5f * Time.deltaTime);
                if (current <= 0.001f) radius = state.Radius;
                _discs[i].position = state.Position + Vector3.up * 0.012f;
                _discs[i].localScale = new Vector3(radius * 2f, 0.002f, radius * 2f);

                var color = state.Electrified ? Color.Lerp(_waterColor, _electricColor, flicker) : _waterColor;
                _block.SetColor(BaseColorId, color);
                _renderers[i].SetPropertyBlock(_block);

                if (state.Electrified && sparksUsed < _sparks.Length)
                {
                    var sparks = _sparks[sparksUsed++];
                    sparks.transform.position = state.Position + Vector3.up * 0.05f;
                    var shape = sparks.shape;
                    shape.radius = Mathf.Max(0.1f, radius * 0.8f);
                    if (!sparks.isPlaying) sparks.Play(true);
                }
            }

            for (int i = sparksUsed; i < _sparks.Length; i++)
            {
                if (_sparks[i].isPlaying) _sparks[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }
}

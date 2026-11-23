using FireDemo.Core;
using UnityEngine;

namespace FireDemo.Mission
{
    /// <summary>
    /// Локальний вигляд удару шахеда під час спуску: модель летить з вулиці у фасад, гуде, далі — мальована
    /// куля вибуху з пухирів (жовтий → помаранчевий → сірий дим) і спалах світла. Нічого не синхронізує:
    /// точку й час удару дає <see cref="MissionDirector.TryGetStrike"/> з мережевого стану.
    /// </summary>
    [DefaultExecutionOrder(230)]
    public sealed class StrikeVisual : MonoBehaviour
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] MissionDirector _director;
        [SerializeField] GameContext _context;
        [Tooltip("Модель шахеда (forward — ніс).")]
        [SerializeField] Transform _drone;
        [Tooltip("Пухирі вибуху (сфери з unlit-матеріалом).")]
        [SerializeField] MeshRenderer[] _puffs = new MeshRenderer[0];
        [SerializeField] Light _flash;
        [SerializeField] Gradient _puffColor = DefaultGradient();
        [SerializeField, Min(0f)] float _flashIntensity = 60f;

        MaterialPropertyBlock _block;
        ISoundLoop _buzz;
        Vector3[] _directions;
        bool _shown = true;

        void Awake()
        {
            _block = new MaterialPropertyBlock();
            _directions = new Vector3[_puffs.Length];
            var random = new System.Random(77);
            for (int i = 0; i < _directions.Length; i++)
            {
                // Пухирі — півкулею назовні (−x, до вулиці) і вгору.
                var d = new Vector3((float)random.NextDouble() * -1f - 0.2f, (float)random.NextDouble() * 1.2f - 0.2f,
                    (float)random.NextDouble() * 2f - 1f);
                _directions[i] = d.normalized * (0.4f + 0.6f * (float)random.NextDouble());
            }
            Show(false);
        }

        void OnDisable()
        {
            _buzz?.Release();
            _buzz = null;
        }

        void LateUpdate()
        {
            var config = _director != null ? _director.Config : null;
            if (config == null || !_director.IsSpawned || !_director.TryGetStrike(out var target, out var from, out double impact))
            {
                Show(false);
                StopBuzz();
                return;
            }
            double now = _director.NetworkManager.ServerTime.Time;
            float untilImpact = (float)(impact - now);
            Show(true);

            // ---- Політ ----
            bool flying = untilImpact > 0f;
            if (_drone != null)
            {
                _drone.gameObject.SetActive(flying);
                if (flying)
                {
                    float k = 1f - Mathf.Clamp01(untilImpact / config.StrikeFlight);
                    // Пікірування: дуга, що прискорюється.
                    float eased = k * k;
                    var lift = Vector3.up * Mathf.Sin(eased * Mathf.PI) * 4f;
                    var position = Vector3.Lerp(from, target, eased) + lift;
                    var ahead = Vector3.Lerp(from, target, Mathf.Min(1f, eased + 0.02f)) + Vector3.up * Mathf.Sin(Mathf.Min(1f, eased + 0.02f) * Mathf.PI) * 4f;
                    var direction = ahead - position;
                    _drone.SetPositionAndRotation(position, direction.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(direction, Vector3.up) : _drone.rotation);
                }
            }
            if (flying) UpdateBuzz(1f - Mathf.Clamp01(untilImpact / config.StrikeFlight));
            else StopBuzz();

            // ---- Вибух ----
            float age = -untilImpact;
            float life = config.StrikeBlastDuration;
            for (int i = 0; i < _puffs.Length; i++)
            {
                var puff = _puffs[i];
                if (puff == null) continue;
                float delay = (i % 4) * 0.06f;
                float a = age - delay;
                bool visible = a >= 0f && a < life;
                if (puff.enabled != visible) puff.enabled = visible;
                if (!visible) continue;
                float k = a / life;
                float grow = 1f - Mathf.Pow(1f - Mathf.Clamp01(k * 3f), 3f);
                float shrink = k > 0.6f ? 1f - (k - 0.6f) / 0.4f * 0.6f : 1f;
                float size = config.StrikeBlastSize * (0.45f + 0.35f * _directions[i].magnitude) * grow * shrink;
                var offset = _directions[i] * config.StrikeBlastSize * (0.4f + 0.8f * grow) + Vector3.up * k * config.StrikeBlastSize * 0.8f;
                puff.transform.SetPositionAndRotation(target + offset, Quaternion.Euler(k * 40f + i * 23f, i * 47f, 0f));
                puff.transform.localScale = Vector3.one * Mathf.Max(0.01f, size);
                _block.SetColor(BaseColorId, _puffColor.Evaluate(Mathf.Clamp01(k * 1.15f + (i % 3) * 0.04f)));
                puff.SetPropertyBlock(_block);
            }
            if (_flash != null)
            {
                bool lit = age >= 0f && age < 1.2f;
                _flash.enabled = lit;
                if (lit)
                {
                    _flash.transform.position = target + Vector3.left * 2f;
                    _flash.intensity = _flashIntensity * Mathf.Exp(-age * 4f);
                }
            }
        }

        void UpdateBuzz(float k)
        {
            var sounds = _context != null ? _context.Sounds : null;
            if (_buzz == null && sounds != null && _drone != null) _buzz = sounds.StartLoop(SoundId.DroneBuzzLoop, _drone);
            if (_buzz == null) return;
            _buzz.Volume = Mathf.Lerp(0.25f, 1f, k);
            _buzz.Pitch = Mathf.Lerp(0.95f, 1.15f, k);
        }

        void StopBuzz()
        {
            _buzz?.Release();
            _buzz = null;
        }

        void Show(bool shown)
        {
            if (_shown == shown) return;
            _shown = shown;
            if (_drone != null) _drone.gameObject.SetActive(shown);
            foreach (var p in _puffs)
                if (p != null) p.enabled = false;
            if (_flash != null) _flash.enabled = false;
        }

        static Gradient DefaultGradient()
        {
            var g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.95f, 0.55f), 0f),
                    new GradientColorKey(new Color(1f, 0.55f, 0.1f), 0.2f),
                    new GradientColorKey(new Color(0.75f, 0.2f, 0.05f), 0.45f),
                    new GradientColorKey(new Color(0.22f, 0.2f, 0.2f), 0.7f),
                    new GradientColorKey(new Color(0.35f, 0.34f, 0.34f), 1f),
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return g;
        }
    }
}

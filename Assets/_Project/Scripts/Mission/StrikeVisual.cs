using FireDemo.Core;
using UnityEngine;

namespace FireDemo.Mission
{
    /// <summary>
    /// Локальний вигляд удару ракети під час спуску: спершу свист (<see cref="MissionConfig.StrikeDelay"/> до влучання),
    /// останні <see cref="MissionConfig.StrikeFlight"/> с ракета зі слідом диму майже прямо врізається у фасад, далі —
    /// мальована куля вибуху з пухирів (жовтий → помаранчевий → сірий дим) і спалах світла. Нічого не синхронізує:
    /// точку й час удару дає <see cref="MissionDirector.TryGetStrike"/> з мережевого стану.
    /// </summary>
    [DefaultExecutionOrder(230)]
    public sealed class StrikeVisual : MonoBehaviour
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] MissionDirector _director;
        [SerializeField] GameContext _context;
        [Tooltip("Модель ракети (forward — ніс), зі слідами-частинками.")]
        [SerializeField] Transform _missile;
        [Tooltip("Пухирі вибуху (сфери з unlit-матеріалом).")]
        [SerializeField] MeshRenderer[] _puffs = new MeshRenderer[0];
        [SerializeField] Light _flash;
        [SerializeField] Gradient _puffColor = DefaultGradient();
        [SerializeField, Min(0f)] float _flashIntensity = 60f;
        [Tooltip("Мультяшний вибух як у шахеда (зовнішній режим). Є — пухирі не потрібні.")]
        [SerializeField] FireDemo.Scenario.BlastAnimator _blast;

        MaterialPropertyBlock _block;
        ParticleSystem[] _trails = new ParticleSystem[0];
        MeshRenderer[] _body = new MeshRenderer[0];
        Vector3[] _directions;
        bool _shown = true;
        bool _flying;
        double _whistledFor = -1;

        void Awake()
        {
            _block = new MaterialPropertyBlock();
            if (_missile != null)
            {
                _trails = _missile.GetComponentsInChildren<ParticleSystem>(true);
                _body = _missile.GetComponentsInChildren<MeshRenderer>(true);
            }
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

        void LateUpdate()
        {
            var config = _director != null ? _director.Config : null;
            if (config == null || !_director.IsSpawned || !_director.TryGetStrike(out var target, out var from, out double impact))
            {
                Show(false);
                return;
            }
            double now = _director.NetworkManager.ServerTime.Time;
            float untilImpact = (float)(impact - now);
            Show(true);

            // ---- Свист: один раз на удар, з моменту, коли про удар стало відомо ----
            if (untilImpact > 0.15f && _whistledFor != impact)
            {
                _whistledFor = impact;
                _context?.Sounds?.Play2D(SoundId.MissileWhistle);
            }

            // ---- Політ: лише останні StrikeFlight с, майже прямо й дуже швидко ----
            bool flying = untilImpact > 0f && untilImpact <= config.StrikeFlight;
            if (_missile != null)
            {
                if (flying)
                {
                    float k = 1f - untilImpact / config.StrikeFlight;
                    var position = Vector3.Lerp(from, target, k);
                    _missile.SetPositionAndRotation(position, Quaternion.LookRotation(target - from, Vector3.up));
                }
                SetFlying(flying);
            }

            // ---- Вибух ----
            float age = -untilImpact;
            if (_blast != null)
            {
                // Рамка вибуху: z — назовні від стіни (назустріч ракеті), y — вгору.
                var outward = from - target;
                outward.y = 0f;
                if (outward.sqrMagnitude < 1e-4f) outward = Vector3.left;
                _blast.Drive(target, Quaternion.LookRotation(outward.normalized, Vector3.up), age);
            }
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

        /// <summary>
        /// Ракету видно лише в польоті; сліди стартують уже на місці (без шлейфу через півміста) і після влучання
        /// догасають самі — тому ховаємо лише меші, а не весь об'єкт.
        /// </summary>
        void SetFlying(bool flying)
        {
            if (_flying == flying) return;
            _flying = flying;
            foreach (var r in _body)
                if (r != null) r.enabled = flying;
            foreach (var trail in _trails)
            {
                if (trail == null) continue;
                if (flying) trail.Play(false);
                else trail.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        void Show(bool shown)
        {
            if (_shown == shown) return;
            _shown = shown;
            if (!shown && _missile != null)
            {
                _flying = true;
                SetFlying(false);
            }
            foreach (var p in _puffs)
                if (p != null) p.enabled = false;
            if (_flash != null) _flash.enabled = false;
            if (!shown && _blast != null) _blast.Drive(Vector3.zero, Quaternion.identity, -1f);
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

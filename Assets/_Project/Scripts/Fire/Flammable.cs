using System;
using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>
    /// Предмет, що може горіти: матеріал + розмір (множник палива з габаритів). Статичний предмет (меблі без
    /// фізики, двері) — вузол <see cref="FireSystem"/> (список у сцені); фізичний — ще й <see cref="FlammableBody"/>.
    /// Стан (<see cref="View"/>) приходить з мережі; вигляд (обвуглення, жар) малює <see cref="FireCharring"/> локально.
    /// </summary>
    public sealed class Flammable : MonoBehaviour
    {
        // Множник палива рахується від габаритів: максимум з об'єму / RefVolume і площі / RefArea.
        const float RefVolume = 0.5f;
        const float RefArea = 2f;
        const float MinScale = 0.25f;
        const float MaxScale = 4f;

        [SerializeField] FireMaterial _material;
        [Tooltip("Множник палива. 0 — з габаритів.")]
        [SerializeField, Min(0f)] float _fuelScale;
        [Tooltip("Рендерери, що обвуглюються. Порожньо — усі дочірні.")]
        [SerializeField] Renderer[] _renderers = new Renderer[0];

        Bounds _staticBounds;
        bool _hasStaticBounds;
        float _autoScale = -1f;

        // Вигляд
        Material[] _looks;
        Color[] _baseColors;
        float[] _baseSmoothness;
        float _shownChar = -1f;
        float _shownGlow = -1f;

        public FireMaterial Material => _material;
        public FireNodeView View { get; private set; }
        public Renderer[] Renderers => _renderers;

        /// <summary>Стан змінився (усі машини).</summary>
        public event Action<Flammable> ViewChanged;

        public float FuelScale
        {
            get
            {
                if (_fuelScale > 0f) return _fuelScale;
                if (_autoScale < 0f)
                {
                    var size = WorldBounds().size;
                    float byVolume = size.x * size.y * size.z / RefVolume;
                    float byArea = size.x * size.z / RefArea;
                    _autoScale = Mathf.Clamp(Mathf.Max(byVolume, byArea), MinScale, MaxScale);
                }
                return _autoScale;
            }
        }

        public void Setup(FireMaterial material, float fuelScale = 0f)
        {
            _material = material;
            _fuelScale = fuelScale;
        }

        void Awake()
        {
            if (_renderers == null || _renderers.Length == 0) _renderers = GetComponentsInChildren<Renderer>(true);
        }

        /// <summary>Габарити у світі: за рендерерами (сталий вузол — зафіксовані, див. <see cref="FreezeBounds"/>).</summary>
        public Bounds WorldBounds()
        {
            if (_hasStaticBounds) return _staticBounds;
            var bounds = new Bounds(transform.position, Vector3.zero);
            bool any = false;
            if (_renderers == null || _renderers.Length == 0) _renderers = GetComponentsInChildren<Renderer>(true);
            foreach (var r in _renderers)
            {
                if (r == null || r is ParticleSystemRenderer) continue;
                if (!any) bounds = r.bounds;
                else bounds.Encapsulate(r.bounds);
                any = true;
            }
            return bounds;
        }

        /// <summary>Зафіксувати габарити (сталий вузол: двері рахуються в зачиненому положенні).</summary>
        public void FreezeBounds()
        {
            _hasStaticBounds = false;
            _staticBounds = WorldBounds();
            _hasStaticBounds = true;
        }

        internal void SetView(FireNodeView view)
        {
            var previous = View;
            View = view;
            if (previous.State != view.State || !Mathf.Approximately(previous.Intensity, view.Intensity)
                || !Mathf.Approximately(previous.Char, view.Char) || previous.Electrical != view.Electrical)
                ViewChanged?.Invoke(this);
        }

        // ---------- Вигляд (локально) ----------

        /// <summary>
        /// Обвуглення (0..1: колір темнішає, глянець зникає) і жар (емісія). Матеріали копіюються лише при
        /// першій зміні — цілі предмети лишаються на спільних матеріалах.
        /// </summary>
        public void ApplyLook(float char01, float glow, Color charColor, Color glowColor)
        {
            if (Mathf.Abs(char01 - _shownChar) < 0.01f && Mathf.Abs(glow - _shownGlow) < 0.01f) return;
            if (_looks == null)
            {
                if (char01 <= 0f && glow <= 0f) return;
                InstanceMaterials();
            }
            _shownChar = char01;
            _shownGlow = glow;
            float k = Mathf.Pow(Mathf.Clamp01(char01), 0.6f);
            for (int m = 0; m < _looks.Length; m++)
            {
                var material = _looks[m];
                if (material == null) continue;
                if (material.HasProperty(BaseColorId)) material.SetColor(BaseColorId, Color.Lerp(_baseColors[m], charColor, k));
                if (material.HasProperty(SmoothnessId)) material.SetFloat(SmoothnessId, Mathf.Lerp(_baseSmoothness[m], 0.05f, k));
                if (material.HasProperty(EmissionId))
                {
                    if (glow > 0f) material.EnableKeyword("_EMISSION");
                    material.SetColor(EmissionId, glowColor * glow);
                }
            }
        }

        /// <summary>Повернути спільні матеріали (новий раунд).</summary>
        public void ResetLook()
        {
            if (_looks == null) return;
            int index = 0;
            foreach (var r in _renderers)
            {
                if (r == null || r is ParticleSystemRenderer) continue;
                var shared = r.sharedMaterials;
                for (int s = 0; s < shared.Length; s++, index++)
                {
                    if (_originals != null && index < _originals.Length) shared[s] = _originals[index];
                }
                r.sharedMaterials = shared;
            }
            foreach (var m in _looks) if (m != null) Destroy(m);
            _looks = null;
            _shownChar = _shownGlow = -1f;
        }

        Material[] _originals;

        void InstanceMaterials()
        {
            int count = 0;
            foreach (var r in _renderers) if (r != null && !(r is ParticleSystemRenderer)) count += r.sharedMaterials.Length;
            _looks = new Material[count];
            _originals = new Material[count];
            _baseColors = new Color[count];
            _baseSmoothness = new float[count];
            int index = 0;
            foreach (var r in _renderers)
            {
                if (r == null || r is ParticleSystemRenderer) continue;
                var shared = r.sharedMaterials;
                for (int s = 0; s < shared.Length; s++, index++)
                {
                    _originals[index] = shared[s];
                    if (shared[s] == null) continue;
                    var copy = new Material(shared[s]) { name = shared[s].name + " (burnt)" };
                    _looks[index] = copy;
                    _baseColors[index] = copy.HasProperty(BaseColorId) ? copy.GetColor(BaseColorId) : Color.white;
                    _baseSmoothness[index] = copy.HasProperty(SmoothnessId) ? copy.GetFloat(SmoothnessId) : 0.5f;
                    shared[s] = copy;
                }
                r.sharedMaterials = shared;
            }
        }

        void OnDestroy()
        {
            if (_looks == null) return;
            foreach (var m in _looks) if (m != null) Destroy(m);
        }

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    }
}

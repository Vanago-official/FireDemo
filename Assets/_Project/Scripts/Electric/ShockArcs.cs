using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.Electric
{
    /// <summary>
    /// Дуги струму по тілу гравця після удару: ламані блискавки між точками моделі, що перестрибують
    /// кожні кілька кадрів, плюс блакитний спалах світла. Запускає <see cref="ElectricSystem"/> через RPC
    /// на кожній машині — локально, нічого не синхронізує. Від першої особи дуги б'ють між рукавицями
    /// й навколо них (решту моделі власник не бачить).
    /// </summary>
    public sealed class ShockArcs : MonoBehaviour
    {
        [Tooltip("Адитивний матеріал дуг (HDR-колір — для bloom).")]
        [SerializeField] Material _material;
        [Tooltip("Точки тіла, між якими б'ють дуги. Порожньо — центри всіх рендерерів моделі.")]
        [SerializeField] Transform[] _anchors = new Transform[0];
        [Tooltip("Точки для першої особи (рукавиці).")]
        [SerializeField] Transform[] _firstPersonAnchors = new Transform[0];
        [SerializeField, Range(1, 12)] int _arcCount = 6;
        [Tooltip("Як часто дуги перестрибують, с.")]
        [SerializeField, Min(0.01f)] float _refresh = 0.05f;
        [Tooltip("Товщина ядра й ореолу дуги, м.")]
        [SerializeField, Min(0.001f)] float _coreWidth = 0.02f;
        [SerializeField, Min(0.001f)] float _glowWidth = 0.09f;
        [SerializeField] Color _glowColor = new(0.4f, 0.65f, 1f, 0.35f);
        [Tooltip("Наскільки дуга відхиляється від прямої (частка довжини).")]
        [SerializeField, Range(0f, 1f)] float _jitter = 0.35f;
        [Tooltip("Дуга «в повітря» від точки тіла, м.")]
        [SerializeField, Min(0f)] float _strayRadius = 0.45f;
        [SerializeField] Color _lightColor = new(0.55f, 0.75f, 1f);
        [SerializeField, Min(0f)] float _lightIntensity = 3f;
        [SerializeField, Min(0.1f)] float _lightRange = 4f;

        const int Levels = 3;

        LineRenderer[] _cores, _glows;
        Light _light;
        Transform[] _active;
        readonly List<Vector3> _points = new();
        readonly System.Random _random = new();
        float _until = float.NegativeInfinity, _next;
        bool _on;

        /// <summary>Скільки ще триватимуть дуги, с (0 — немає).</summary>
        public float Remaining => Mathf.Max(0f, _until - Time.time);

        /// <summary>Запустити дуги на <paramref name="seconds"/> с. <paramref name="firstPerson"/> — це власний гравець.</summary>
        public void Play(float seconds, bool firstPerson)
        {
            EnsureCreated();
            _active = firstPerson && _firstPersonAnchors.Length > 0 ? _firstPersonAnchors : _anchors;
            _until = Mathf.Max(_until, Time.time + seconds);
            _next = 0f;
            _on = true;
        }

        void EnsureCreated()
        {
            if (_cores != null) return;
            if (_anchors.Length == 0) _anchors = CollectAnchors();
            _cores = new LineRenderer[_arcCount];
            _glows = new LineRenderer[_arcCount];
            for (int i = 0; i < _arcCount; i++)
            {
                _glows[i] = CreateLine($"ArcGlow{i}", _glowWidth, _glowColor);
                _cores[i] = CreateLine($"ArcCore{i}", _coreWidth, Color.white);
            }
            var lightGo = new GameObject("ShockLight");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = Vector3.up;
            _light = lightGo.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.color = _lightColor;
            _light.range = _lightRange;
            _light.shadows = LightShadows.None;
            _light.enabled = false;
        }

        Transform[] CollectAnchors()
        {
            var list = new List<Transform>();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (r is MeshRenderer || r is SkinnedMeshRenderer) list.Add(r.transform);
            if (list.Count == 0) list.Add(transform);
            return list.ToArray();
        }

        LineRenderer CreateLine(string name, float width, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.sharedMaterial = _material;
            line.widthMultiplier = width;
            line.startColor = line.endColor = color;
            line.numCapVertices = 1;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.lightProbeUsage = LightProbeUsage.Off;
            line.reflectionProbeUsage = ReflectionProbeUsage.Off;
            line.enabled = false;
            return line;
        }

        void LateUpdate()
        {
            if (!_on) return;
            if (Time.time >= _until)
            {
                SetVisible(false);
                _on = false;
                return;
            }
            if (Time.time < _next) return;
            _next = Time.time + _refresh;

            for (int i = 0; i < _cores.Length; i++)
            {
                // Частина дуг мерехтить — не всі видно щоразу.
                bool visible = _random.NextDouble() < 0.75;
                _cores[i].enabled = _glows[i].enabled = visible;
                if (!visible) continue;
                Arc(out var from, out var to);
                LightningPath.Build(_points, from, to, Levels, _jitter, _random);
                Apply(_cores[i]);
                Apply(_glows[i]);
            }
            _light.enabled = true;
            _light.intensity = _lightIntensity * (0.4f + (float)_random.NextDouble() * 0.6f);
        }

        void Arc(out Vector3 from, out Vector3 to)
        {
            var a = Pick();
            from = a.position;
            // Половина дуг — між двома точками тіла, решта — «у повітря» від точки.
            if (_active.Length > 1 && _random.NextDouble() < 0.5)
            {
                var b = Pick();
                if (b == a) b = _active[(System.Array.IndexOf(_active, a) + 1) % _active.Length];
                to = b.position;
            }
            else
            {
                var dir = new Vector3(Signed(), Signed(), Signed());
                if (dir.sqrMagnitude < 0.01f) dir = Vector3.up;
                to = from + dir.normalized * (_strayRadius * (0.5f + (float)_random.NextDouble() * 0.5f));
            }
        }

        Transform Pick() => _active[_random.Next(_active.Length)];

        float Signed() => (float)_random.NextDouble() * 2f - 1f;

        void Apply(LineRenderer line)
        {
            line.positionCount = _points.Count;
            for (int p = 0; p < _points.Count; p++) line.SetPosition(p, _points[p]);
        }

        void SetVisible(bool visible)
        {
            if (_cores == null) return;
            for (int i = 0; i < _cores.Length; i++) _cores[i].enabled = _glows[i].enabled = visible;
            _light.enabled = visible;
        }

        void OnDisable()
        {
            SetVisible(false);
            _on = false;
        }
    }
}

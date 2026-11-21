using System.Collections.Generic;
using FireDemo.Core;
using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>
    /// Локальний візуал вогню на кожній машині (нічого не синхронізує): пул ефектів полум'я
    /// для найближчих до камери вузлів, що горять; кілька точкових світел без тіней;
    /// пляма кіптяви на вигорілих вузлах.
    /// </summary>
    public sealed class FireVfx : MonoBehaviour
    {
        const float RefreshInterval = 0.2f;

        [SerializeField] FireSystem _fire;
        [SerializeField] GameContext _context;
        [Tooltip("Ефект полум'я (ParticleSystem; дочірні системи — дим).")]
        [SerializeField] ParticleSystem _flamePrefab;
        [Tooltip("Пляма кіптяви на вигорілому вузлі (без колайдера).")]
        [SerializeField] GameObject _scorchPrefab;
        [SerializeField] Color _lightColor = new(1f, 0.55f, 0.2f);
        [Tooltip("Колір полум'я електричного вогню (замість звичайного).")]
        [SerializeField] Color _electricalFlameA = new(0.75f, 0.9f, 1f);
        [SerializeField] Color _electricalFlameB = new(0.3f, 0.5f, 1f);
        [SerializeField, Min(0f)] float _lightIntensity = 3f;
        [SerializeField, Min(0.5f)] float _lightRange = 6f;

        sealed class Flame
        {
            public ParticleSystem System;
            public float BaseRate;
            public ParticleSystem.MinMaxGradient BaseColor;
            public bool Electrical;
            public int Node = -1;
        }

        Flame[] _flames;
        Light[] _lights;
        GameObject[] _scorches;
        readonly List<int> _burning = new();
        readonly Dictionary<int, Flame> _byNode = new();
        float _refreshTimer;
        Vector3 _viewPoint;

        void Start()
        {
            var config = _fire.Config;
            _flames = new Flame[config.MaxFlameVfx];
            for (int i = 0; i < _flames.Length; i++)
            {
                var system = Instantiate(_flamePrefab, transform);
                system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                _flames[i] = new Flame { System = system, BaseRate = system.emission.rateOverTimeMultiplier, BaseColor = system.main.startColor };
            }

            _lights = new Light[config.MaxFireLights];
            for (int i = 0; i < _lights.Length; i++)
            {
                var go = new GameObject($"FireLight{i}");
                go.transform.SetParent(transform, false);
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = _lightColor;
                light.range = _lightRange;
                light.shadows = LightShadows.None;
                light.enabled = false;
                _lights[i] = light;
            }

            _scorches = new GameObject[_fire.CellCount];
        }

        void Update()
        {
            bool online = _fire.IsSpawned;
            var camera = _context != null ? _context.MainCamera : null;
            _viewPoint = camera != null ? camera.transform.position : Vector3.zero;

            _refreshTimer -= Time.deltaTime;
            if (_refreshTimer <= 0f)
            {
                _refreshTimer = RefreshInterval;
                if (online) Refresh();
                else ClearAll();
            }
            FlickerLights();
        }

        void Refresh()
        {
            _burning.Clear();
            for (int i = 0; i < _fire.NodeCount; i++)
            {
                var state = _fire.GetNodeState(i, out _);
                if (state == FireNodeState.Burning) _burning.Add(i);
                if (i < _fire.CellCount) SetScorch(i, state == FireNodeState.BurntOut);
            }

            // Найближчі до камери отримують ефекти.
            _burning.Sort((a, b) =>
                (_fire.NodePosition(a) - _viewPoint).sqrMagnitude.CompareTo((_fire.NodePosition(b) - _viewPoint).sqrMagnitude));
            if (_burning.Count > _flames.Length) _burning.RemoveRange(_flames.Length, _burning.Count - _flames.Length);

            // Звільнити ефекти вузлів, що випали з набору.
            foreach (var flame in _flames)
            {
                if (flame.Node >= 0 && !_burning.Contains(flame.Node)) Release(flame);
            }

            // Призначити нові й оновити силу полум'я.
            foreach (int node in _burning)
            {
                if (!_byNode.TryGetValue(node, out var flame))
                {
                    flame = FindFree();
                    if (flame == null) break;
                    flame.Node = node;
                    _byNode[node] = flame;
                    flame.System.Play(true);
                }
                // Предмети рухаються — полум'я за ними.
                flame.System.transform.position = _fire.NodePosition(node);
                _fire.GetNodeState(node, out float intensity, out bool electrical);
                if (flame.Electrical != electrical)
                {
                    flame.Electrical = electrical;
                    var main = flame.System.main;
                    main.startColor = electrical ? new ParticleSystem.MinMaxGradient(_electricalFlameA, _electricalFlameB) : flame.BaseColor;
                }
                var emission = flame.System.emission;
                emission.rateOverTimeMultiplier = flame.BaseRate * Mathf.Lerp(0.3f, 1f, intensity);
                flame.System.transform.localScale = Vector3.one * Mathf.Lerp(0.6f, 1.2f, intensity);
            }

            // Світло — на найближчих вогнях.
            for (int i = 0; i < _lights.Length; i++)
            {
                bool on = i < _burning.Count;
                _lights[i].enabled = on;
                if (on) _lights[i].transform.position = _fire.NodePosition(_burning[i]) + Vector3.up * 0.8f;
            }
        }

        void FlickerLights()
        {
            float t = Time.time;
            for (int i = 0; i < _lights.Length; i++)
            {
                if (!_lights[i].enabled) continue;
                float noise = Mathf.PerlinNoise(t * 6f, i * 3.7f);
                _lights[i].intensity = _lightIntensity * Mathf.Lerp(0.7f, 1.15f, noise);
            }
        }

        Flame FindFree()
        {
            foreach (var flame in _flames)
            {
                if (flame.Node < 0) return flame;
            }
            return null;
        }

        void Release(Flame flame)
        {
            _byNode.Remove(flame.Node);
            flame.Node = -1;
            // Частинки догорають самі, нові не з'являються.
            flame.System.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        void SetScorch(int node, bool visible)
        {
            var scorch = _scorches[node];
            if (scorch == null)
            {
                if (!visible || _scorchPrefab == null) return;
                // Пляма — на поверхні під вузлом (підлога, дно шафки).
                var position = _fire.NodePosition(node);
                if (Physics.Raycast(position + Vector3.up * 0.1f, Vector3.down, out var hit, 1f, ~0, QueryTriggerInteraction.Ignore))
                    position = hit.point + Vector3.up * 0.01f;
                scorch = Instantiate(_scorchPrefab, position, Quaternion.Euler(90f, Random.Range(0f, 360f), 0f), transform);
                _scorches[node] = scorch;
            }
            if (scorch.activeSelf != visible) scorch.SetActive(visible);
        }

        void ClearAll()
        {
            foreach (var flame in _flames)
            {
                if (flame.Node >= 0) Release(flame);
            }
            foreach (var light in _lights) light.enabled = false;
            for (int i = 0; i < _scorches.Length; i++)
            {
                if (_scorches[i] != null) _scorches[i].SetActive(false);
            }
        }
    }
}

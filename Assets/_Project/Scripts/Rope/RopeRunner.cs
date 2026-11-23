using System;
using System.Collections.Generic;
using UnityEngine;

namespace FireDemo.Rope
{
    /// <summary>
    /// Адаптер мотузки для компонентів (шланг, дріт, розетка): <see cref="RopeSimulation"/> + колізії через
    /// <c>Physics</c> + малювання трубою (<see cref="RopeTube"/>; <see cref="LineRenderer"/> — лише налаштування). Кожна машина симулює сама з кінців, які знає
    /// (нічого не синхронізується). Колізії — з усім, крім гравців, тригерів і об'єктів-кінців.
    /// Створювати в OnNetworkSpawn / Awake, викликати <see cref="Dispose"/> при знищенні.
    /// </summary>
    public sealed class RopeRunner : IRopeCollision, IDisposable
    {
        /// <summary>Колайдери, менші за це (півгабарит, м), мотузка не помічає.</summary>
        const float SmallColliderExtent = 0.15f;

        // Проба для Physics.ComputePenetration: увімкнений тригер далеко за межами рівня
        // (вимкнений колайдер ComputePenetration не рахує). Не рухається — статичний тригер нічого не коштує.
        static readonly Vector3 ProbeParking = new(0f, -10000f, 0f);

        readonly RopeConfig _config;
        readonly RopeSimulation _simulation = new();
        readonly Collider[] _buffer = new Collider[16];
        readonly RaycastHit[] _hits = new RaycastHit[8];
        readonly float _radius;
        readonly float _stiffness;
        readonly Dictionary<Collider, bool> _ignoredCache = new();
        Transform[] _ignoreRoots = Array.Empty<Transform>();
        GameObject _probeObject;
        RopeTube _tube;
        Vector3[] _drawPoints = new Vector3[0];
        SphereCollider _probe;

        /// <param name="radius">Товщина мотузки / 2, м (зазвичай — половина ширини лінії).</param>
        /// <param name="stiffness">Жорсткість на згин 0..1 (див. <see cref="RopeSettings.Stiffness"/>).</param>
        public RopeRunner(RopeConfig config, float radius, float stiffness)
        {
            _config = config;
            _radius = Mathf.Max(0.005f, radius);
            _stiffness = Mathf.Clamp01(stiffness);
            _probeObject = new GameObject("RopeProbe") { hideFlags = HideFlags.HideAndDontSave };
            _probeObject.transform.position = ProbeParking;
            _probe = _probeObject.AddComponent<SphereCollider>();
            _probe.isTrigger = true;
        }

        public RopeSimulation Simulation => _simulation;

        /// <summary>
        /// Колайдери, менші за це (найбільша піврозмірність, м), мотузка не бачить. За замовчуванням — лише дрібнота;
        /// рукаву більше: лавки, урни, бордюри не тримають його.
        /// </summary>
        public float IgnoreExtentBelow
        {
            get => _ignoreExtentBelow;
            set
            {
                if (Mathf.Approximately(_ignoreExtentBelow, value)) return;
                _ignoreExtentBelow = value;
                _ignoredCache.Clear();
            }
        }
        float _ignoreExtentBelow = SmallColliderExtent;

        /// <summary>Перекриває <see cref="RopeConfig.SelfCollision"/> (null — як у конфігу).</summary>
        public bool? SelfCollisionOverride { get; set; }

        /// <summary>Якщо задано — гравець може тримати мотузку в будь-якій точці (<see cref="RopeHandle"/>).</summary>
        public RopeHandle Handle { get; set; }

        /// <summary>Колайдери цих об'єктів (і їхніх дітей) мотузка не бачить — кінці, з яких вона виходить.</summary>
        public void SetIgnore(params Transform[] roots)
        {
            if (SameRoots(roots)) return;
            _ignoreRoots = roots ?? Array.Empty<Transform>();
            _ignoredCache.Clear();
        }

        /// <summary>Крок (у FixedUpdate). Кінці — a (закріплений) і b.</summary>
        public void Step(Vector3 a, Vector3 b, float length, float dt)
        {
            if (_config == null) return;
            int count = RopeSimulation.PointCount(length, _config.SegmentLength, _config.MinPoints, _config.MaxPoints);
            var settings = _config.ToSettings();
            settings.Radius = _radius;
            settings.Stiffness = _stiffness;
            if (SelfCollisionOverride.HasValue) settings.SelfCollision = SelfCollisionOverride.Value;
            if (Handle != null && Handle.TryGetPin(out int pin, out var hand)) _simulation.SetPin(pin, hand);
            else _simulation.ClearPin();
            _simulation.Step(a, b, length, count, dt, settings, this);
        }

        /// <summary>Мотузка більше не потрібна (від'єднали) — наступний крок перекладе її заново.</summary>
        public void Clear() => _simulation.Clear();

        /// <summary>
        /// Повідець від останнього зачепу. Без зачепів (або мотузка ще не зробила першого кроку) —
        /// pivot = <paramref name="anchor"/>, remaining = length. true — є зачеп.
        /// </summary>
        public bool GetLeash(Vector3 anchor, float length, out Vector3 pivot, out float remaining)
        {
            if (_simulation.GetLeash(length, out pivot, out remaining)) return true;
            pivot = anchor;
            remaining = length;
            return false;
        }

        /// <summary>Малює мотузку; кінці — точно в a і b цього кадру (симуляція йде у FixedUpdate).</summary>
        public bool Draw(LineRenderer line, Vector3 a, Vector3 b)
        {
            if (line == null || !_simulation.IsInitialized) return false;
            int n = _simulation.Count;
            if (_drawPoints.Length < n) _drawPoints = new Vector3[n];
            for (int i = 0; i < n; i++) _drawPoints[i] = i == 0 ? a : i == n - 1 ? b : _simulation[i];
            DrawPoints(line, _drawPoints, n);
            return true;
        }

        /// <summary>Малює трубою довільні точки (напр. короткий хвіст невідключеного шланга).</summary>
        public void DrawPoints(LineRenderer line, Vector3[] points, int count)
        {
            if (_tube == null) _tube = RopeTube.Create("RopeTube");
            _tube.Draw(line, points, count);
        }

        public void Dispose()
        {
            if (_tube != null) UnityEngine.Object.Destroy(_tube.gameObject);
            _tube = null;
            if (_probeObject != null) UnityEngine.Object.Destroy(_probeObject);
            _probeObject = null;
            _probe = null;
        }

        // ---------- IRopeCollision ----------

        public bool Resolve(ref Vector3 point, float radius, out Vector3 normal)
        {
            normal = Vector3.zero;
            if (_probe == null) return false;
            if (!Mathf.Approximately(_probe.radius, radius)) _probe.radius = radius;

            int count = Physics.OverlapSphereNonAlloc(point, radius, _buffer, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            bool hit = false;
            for (int i = 0; i < count; i++)
            {
                var c = _buffer[i];
                if (c == null || IsIgnored(c)) continue;
                var t = c.transform;
                if (!Physics.ComputePenetration(_probe, point, Quaternion.identity, c, t.position, t.rotation,
                        out var direction, out float distance)) continue;
                point += direction * distance;
                normal += direction;
                hit = true;
            }
            if (hit) normal = normal.sqrMagnitude > 1e-8f ? normal.normalized : Vector3.up;
            return hit;
        }

        public bool Sweep(Vector3 from, ref Vector3 to, float radius, out Vector3 normal)
        {
            normal = Vector3.zero;
            var delta = to - from;
            float distance = delta.magnitude;
            if (distance < 1e-5f) return false;
            var direction = delta / distance;
            // Точка, що лежить на підлозі, на старті вже торкається її — SphereCast такий дотик дає з distance 0.
            // Тому стартуємо на радіус позаду (проти руху): поверхню під собою каст тоді бачить.
            float back = radius;
            var start = from - direction * back;
            int count = Physics.SphereCastNonAlloc(start, radius, direction, _hits, distance + back, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var h = _hits[i];
                // distance == 0 — сфера вже всередині на старті; це вирішує Resolve.
                if (h.collider == null || h.distance <= 0f || h.distance >= best || IsIgnored(h.collider)) continue;
                best = h.distance;
                normal = h.normal;
            }
            if (best == float.MaxValue) return false;
            // Зупинка не позаду старту: інакше точка «відскакує» назад.
            to = from + direction * Mathf.Max(0f, best - back - 0.002f);
            return true;
        }

        bool IsIgnored(Collider c)
        {
            if (_ignoredCache.TryGetValue(c, out bool ignored)) return ignored;
            ignored = c is CharacterController || c.GetComponentInParent<Player.PlayerPhysicsBody>() != null;
            // Вільні фізичні предмети (стільці, уламки, пляшки) і дрібнота мотузку не тримають — інакше рукав
            // чіпляється за все підряд. Тримають лише стіни, кути, меблі, стовпи (статичне й кінематичне).
            if (!ignored)
            {
                var body = c.attachedRigidbody;
                var extents = c.bounds.extents;
                ignored = (body != null && !body.isKinematic) ||
                          Mathf.Max(extents.x, Mathf.Max(extents.y, extents.z)) < _ignoreExtentBelow;
            }
            if (!ignored)
            {
                foreach (var root in _ignoreRoots)
                {
                    if (root != null && c.transform.IsChildOf(root)) { ignored = true; break; }
                }
            }
            if (_ignoredCache.Count > 512) _ignoredCache.Clear();
            _ignoredCache[c] = ignored;
            return ignored;
        }

        bool SameRoots(Transform[] roots)
        {
            roots ??= Array.Empty<Transform>();
            if (roots.Length != _ignoreRoots.Length) return false;
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] != _ignoreRoots[i]) return false;
            }
            return true;
        }
    }
}

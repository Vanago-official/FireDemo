using System.Collections.Generic;
using FireDemo.Player;
using UnityEngine;

namespace FireDemo.Mission
{
    /// <summary>
    /// Локальний вигляд спуску під ракетами: після влучання знесено будинок від <see cref="MissionDirector.RemovedFrom"/>
    /// до даху — ховає все статичне й фізичне в обрисі будинку вище підлоги цього поверху (рендерери, колайдери,
    /// світло; вільні тіла — кінематичні) і пускає хмару пилу та марево. Новий раунд — усе вертає як було.
    /// Поки щось знесено, головна камера без occlusion culling: запечені дані досі вважають сховані стіни
    /// перешкодою, і крізь руїну зникали б будинки позаду (а з камерою «всередині» — майже все).
    /// Нічого не синхронізує: поверх і час дає мережевий стан місії; на кожній машині — однаково.
    /// </summary>
    [DefaultExecutionOrder(240)]
    public sealed class FloorRemoval : MonoBehaviour
    {
        [SerializeField] MissionDirector _director;
        [Tooltip("Пил від знесених поверхів (Box shape, World space): вибух — сплеск.")]
        [SerializeField] ParticleSystem _dust;
        [Tooltip("Марево — повільний серпанок, що довго висить над руїною.")]
        [SerializeField] ParticleSystem _haze;
        [Tooltip("Що не чіпати: візуал удару, власні частинки.")]
        [SerializeField] Transform[] _keep = new Transform[0];
        [Tooltip("Запас обрису будинку назовні (балкони, карнизи, кабель-канали), м.")]
        [SerializeField, Min(0f)] float _padding = 2f;
        [Tooltip("Що нижче за підлогу знесеного поверху на стільки (плита перекриття), теж знести, м.")]
        [SerializeField, Min(0f)] float _slabDepth = 0.25f;
        [SerializeField, Min(1)] int _dustBurst = 90;
        [SerializeField, Min(1)] int _hazeBurst = 40;

        readonly List<(Renderer renderer, bool enabled)> _renderers = new();
        readonly List<(Collider collider, bool enabled)> _colliders = new();
        readonly List<(Light light, bool enabled)> _lights = new();
        readonly List<(Rigidbody body, bool kinematic)> _bodies = new();
        int _removedFrom = -1;
        // Камера, якій ми вимкнули occlusion culling (null — не вимикали).
        Camera _occlusionCamera;

        void LateUpdate()
        {
            if (_director == null || !_director.IsSpawned) return;
            int from = _director.RemovedFrom;
            if (from != _removedFrom) Apply(from);
            SyncOcclusion();
        }

        void Apply(int from)
        {
            bool lower = from >= 0 && (_removedFrom < 0 || from < _removedFrom);
            Restore();
            _removedFrom = from;
            if (from < 0) return;
            Remove(from, out var region);
            if (lower) Burst(region);
        }

        void OnDisable()
        {
            Restore();
            RestoreOcclusion();
        }

        /// <summary>Знесено — камера без occlusion culling; ні — як була. Камера може змінитися (новий гравець).</summary>
        void SyncOcclusion()
        {
            if (_removedFrom < 0)
            {
                RestoreOcclusion();
                return;
            }
            var camera = _director.Context != null ? _director.Context.MainCamera : null;
            if (camera == null || camera == _occlusionCamera) return;
            RestoreOcclusion();
            if (!camera.useOcclusionCulling) return;
            camera.useOcclusionCulling = false;
            _occlusionCamera = camera;
        }

        void RestoreOcclusion()
        {
            if (_occlusionCamera != null) _occlusionCamera.useOcclusionCulling = true;
            _occlusionCamera = null;
        }

        void Remove(int from, out Bounds region)
        {
            var config = _director.Config;
            float h = config != null ? config.FloorHeight : 3.6f;
            float baseY = (Mathf.Max(1, from) - 1) * h - _slabDepth;
            var footprint = _director.Footprint;
            var min = new Vector2(footprint.xMin - _padding, footprint.yMin - _padding);
            var max = new Vector2(footprint.xMax + _padding, footprint.yMax + _padding);
            float top = (_director.RoofFloor + 0.5f) * h;
            region = new Bounds();
            region.SetMinMax(new Vector3(footprint.xMin, baseY, footprint.yMin), new Vector3(footprint.xMax, top, footprint.yMax));

            bool Inside(Bounds b) =>
                b.center.y >= baseY && b.min.x >= min.x && b.max.x <= max.x && b.min.z >= min.y && b.max.z <= max.y;

            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r is ParticleSystemRenderer || !Inside(r.bounds) || Kept(r.transform)) continue;
                _renderers.Add((r, r.enabled));
                r.enabled = false;
            }
            foreach (var c in FindObjectsByType<Collider>(FindObjectsSortMode.None))
            {
                if (!c.enabled || !Inside(c.bounds) || Kept(c.transform)) continue;
                _colliders.Add((c, true));
                c.enabled = false;
            }
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (!l.enabled || l.type == LightType.Directional || Kept(l.transform)) continue;
                if (!Inside(new Bounds(l.transform.position, Vector3.zero))) continue;
                _lights.Add((l, true));
                l.enabled = false;
            }
            foreach (var b in FindObjectsByType<Rigidbody>(FindObjectsSortMode.None))
            {
                if (b.isKinematic || Kept(b.transform) || !Inside(new Bounds(b.worldCenterOfMass, Vector3.zero))) continue;
                _bodies.Add((b, false));
                b.isKinematic = true;
            }
            Debug.Log($"[Mission] Floors {from}+ removed: {_renderers.Count} renderers, {_colliders.Count} colliders");
        }

        void Restore()
        {
            foreach (var (r, enabled) in _renderers)
                if (r != null) r.enabled = enabled;
            foreach (var (c, enabled) in _colliders)
                if (c != null) c.enabled = enabled;
            foreach (var (l, enabled) in _lights)
                if (l != null) l.enabled = enabled;
            foreach (var (b, kinematic) in _bodies)
                if (b != null) b.isKinematic = kinematic;
            _renderers.Clear();
            _colliders.Clear();
            _lights.Clear();
            _bodies.Clear();
            _removedFrom = -1;
        }

        /// <summary>Гравці (і те, що в руках), кіт, візуал удару й частинки — не чіпаємо.</summary>
        bool Kept(Transform t)
        {
            if (t.GetComponentInParent<PlayerPhysicsBody>() != null || t.GetComponentInParent<CharacterController>() != null) return true;
            if (t.GetComponentInParent<MissionCat>() != null) return true;
            foreach (var keep in _keep)
                if (keep != null && t.IsChildOf(keep)) return true;
            return false;
        }

        void Burst(Bounds region)
        {
            // Пил — щільною хмарою по всьому знесеному об'єму; марево — тонким шаром над руїною, довго.
            Emit(_dust, region.center, region.size, _dustBurst);
            var low = new Vector3(region.center.x, region.min.y + 2f, region.center.z);
            Emit(_haze, low, new Vector3(region.size.x + 6f, 3f, region.size.z + 6f), _hazeBurst);
            var sounds = _director.Context != null ? _director.Context.Sounds : null;
            sounds?.Play(Core.SoundId.CeilingCollapse, region.center);
            sounds?.Play(Core.SoundId.RubbleImpact, new Vector3(region.center.x, region.min.y, region.center.z));
        }

        static void Emit(ParticleSystem ps, Vector3 center, Vector3 size, int count)
        {
            if (ps == null) return;
            ps.transform.position = center;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = size;
            ps.Emit(count);
        }
    }
}

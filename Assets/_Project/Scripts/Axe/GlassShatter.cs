using System.Collections.Generic;
using FireDemo.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.Axe
{
    /// <summary>
    /// Локальні уламки скла: коли <see cref="Breakable"/>-скло розбивається (<see cref="Breakable.Shattered"/>, на кожній
    /// машині), кожна шибка розколюється від точки удару (<see cref="FractureMath.Radial"/>) на справжні фізичні
    /// шматки скла — летять у бік удару, б'ються об підлогу, дзенькають, потім тануть. Нічого не синхронізує (це VFX).
    /// Пул з лімітом: коли бракує, зникають найстаріші. Шар — Ignore Raycast (не заважає взаємодії й вогню).
    /// Лежить на <c>[Game]</c>.
    /// </summary>
    public sealed class GlassShatter : MonoBehaviour
    {
        const int IgnoreRaycastLayer = 2;

        [SerializeField] GlassShatterConfig _config;
        [SerializeField] GameContext _context;

        sealed class Shard
        {
            public GameObject GameObject;
            public Transform Transform;
            public Mesh Mesh;
            public Rigidbody Body;
            public BoxCollider Collider;
            public MeshRenderer Renderer;
            public GlassShard Component;
            public float SpawnTime, Lifetime;
            public Vector3 Scale = Vector3.one;
        }

        readonly List<Shard> _pool = new();
        readonly List<Shard> _active = new();
        readonly List<Vector2[]> _polygons = new();
        readonly List<Vector2[]> _cells = new();
        readonly List<Vector3> _vertices = new();
        readonly List<Vector3> _normals = new();
        readonly List<int> _triangles = new();
        System.Random _random;

        void Awake() => _random = new System.Random(GetInstanceID());

        void OnEnable() => Breakable.Shattered += HandleShattered;

        void OnDisable() => Breakable.Shattered -= HandleShattered;

        void OnDestroy()
        {
            foreach (var shard in _pool)
            {
                if (shard.Mesh != null) Destroy(shard.Mesh);
            }
        }

        void HandleShattered(Breakable breakable, Vector3 push)
        {
            if (_config == null || breakable == null || breakable.Renderers == null) return;
            foreach (var pane in breakable.Renderers)
            {
                if (pane != null) ShatterPane(pane, push);
            }
        }

        void ShatterPane(Renderer pane, Vector3 push)
        {
            // Шибка — куб з масштабом = розмір; найтонша вісь — нормаль.
            var t = pane.transform;
            var scale = t.lossyScale;
            scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            Vector3 axisX = t.right, axisY = t.up, normal = t.forward;
            float w = scale.x, h = scale.y;
            if (scale.x <= scale.y && scale.x <= scale.z)
            {
                axisX = t.forward; axisY = t.up; normal = t.right;
                w = scale.z; h = scale.y;
            }
            else if (scale.y <= scale.x && scale.y <= scale.z)
            {
                axisX = t.right; axisY = t.forward; normal = t.up;
                w = scale.x; h = scale.z;
            }
            if (w < 0.05f || h < 0.05f) return;

            float area = w * h;
            int rays = Mathf.Clamp(Mathf.RoundToInt(_config.BaseRays + area * _config.RaysPerSquareMeter), 4, Mathf.Max(4, _config.MaxRays));
            int rings = area >= _config.ThreeRingsArea ? 3 : 2;
            var impact = new Vector2((Next() - 0.5f) * w * 0.4f, (Next() - 0.5f) * h * 0.4f);
            _polygons.Clear();
            if (_config.Triangulate)
            {
                _cells.Clear();
                FractureMath.Radial(new Vector2(w, h), impact, rays, rings, _random, _cells);
                FractureMath.Triangulate(_cells, _random, _polygons);
            }
            else
            {
                FractureMath.Radial(new Vector2(w, h), impact, rays, rings, _random, _polygons);
            }

            var center = t.position;
            // Локальні осі уламка: z — нормаль шибки, x/y — площина (x — як у повороту, щоб меш не віддзеркалився).
            var rotation = Quaternion.LookRotation(normal, axisY);
            axisX = rotation * Vector3.right;
            var pushDir = push.sqrMagnitude > 1e-6f ? push.normalized : normal * (Next() < 0.5f ? 1f : -1f);
            float diag = Mathf.Sqrt(area) + 0.01f;

            foreach (var polygon in _polygons)
            {
                var shard = Take();
                var offset = FractureMath.Extrude(polygon, _config.Thickness, _vertices, _normals, _triangles);
                var mesh = shard.Mesh;
                mesh.Clear();
                mesh.SetVertices(_vertices);
                mesh.SetNormals(_normals);
                mesh.SetTriangles(_triangles, 0);
                mesh.RecalculateBounds();

                var position = center + axisX * offset.x + axisY * offset.y;
                shard.Transform.SetPositionAndRotation(position, rotation);
                shard.Transform.localScale = Vector3.one;
                shard.Renderer.sharedMaterial = pane.sharedMaterial;
                var size = mesh.bounds.size;
                shard.Collider.center = mesh.bounds.center;
                shard.Collider.size = new Vector3(Mathf.Max(0.02f, size.x), Mathf.Max(0.02f, size.y), Mathf.Max(0.012f, size.z));

                // Біля точки удару — швидше; розліт від неї в площині шибки.
                var fromImpact = offset - impact;
                float closeness = 1f - Mathf.Clamp01(fromImpact.magnitude / diag);
                var radial = (axisX * fromImpact.x + axisY * fromImpact.y).normalized;
                var velocity = pushDir * Mathf.Lerp(_config.PushSpeed.x, _config.PushSpeed.y, closeness * (0.6f + 0.4f * Next()))
                    + radial * _config.RadialSpeed * (0.3f + closeness)
                    + Random3() * _config.RandomSpeed;

                float polyArea = Mathf.Abs(FractureMath.Area(polygon));
                shard.Body.mass = Mathf.Clamp(polyArea * _config.Thickness * _config.Density, _config.MinMass, _config.MaxMass);
                shard.Body.position = position;
                shard.Body.rotation = rotation;
                shard.GameObject.SetActive(true);
                shard.Body.linearVelocity = velocity;
                shard.Body.angularVelocity = Random3() * _config.Spin;
                shard.SpawnTime = Time.time;
                shard.Lifetime = Mathf.Lerp(_config.Lifetime.x, _config.Lifetime.y, Next());
                shard.Component.Tinkles = 0;
                _active.Add(shard);
            }
        }

        void Update()
        {
            if (_config == null) return;
            float now = Time.time;
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var shard = _active[i];
                float age = now - shard.SpawnTime;
                if (age >= shard.Lifetime + _config.FadeTime)
                {
                    Release(shard, i);
                    continue;
                }
                // Тане — зменшується до нуля.
                if (age > shard.Lifetime)
                {
                    float k = 1f - (age - shard.Lifetime) / _config.FadeTime;
                    shard.Transform.localScale = Vector3.one * Mathf.Max(0.01f, k);
                }
            }
        }

        internal void HandleShardImpact(GlassShard component, float speed)
        {
            if (_config == null || speed < _config.TinkleSpeed || component.Tinkles >= _config.MaxTinkles) return;
            component.Tinkles++;
            var sounds = _context != null ? _context.Sounds : null;
            if (sounds == null) return;
            float volume = Mathf.Clamp01(speed / (_config.TinkleSpeed * 4f));
            sounds.Play(SoundId.GlassTinkle, component.transform.position, Mathf.Lerp(0.3f, 1f, volume), Random.Range(0.85f, 1.3f));
        }

        Shard Take()
        {
            foreach (var shard in _pool)
            {
                if (!shard.GameObject.activeSelf) return shard;
            }
            if (_pool.Count < _config.MaxShards) return Create();
            // Бракує — забираємо найстаріший.
            var oldest = _active[0];
            Release(oldest, 0);
            return oldest;
        }

        void Release(Shard shard, int index)
        {
            shard.GameObject.SetActive(false);
            _active.RemoveAt(index);
        }

        Shard Create()
        {
            var go = new GameObject("GlassShard") { layer = IgnoreRaycastLayer };
            go.transform.SetParent(transform, false);
            go.SetActive(false);
            var shard = new Shard
            {
                GameObject = go,
                Transform = go.transform,
                Mesh = new Mesh { name = "GlassShard" },
            };
            shard.Mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = shard.Mesh;
            shard.Renderer = go.AddComponent<MeshRenderer>();
            shard.Renderer.shadowCastingMode = ShadowCastingMode.Off;
            shard.Renderer.receiveShadows = false;
            shard.Collider = go.AddComponent<BoxCollider>();
            shard.Body = go.AddComponent<Rigidbody>();
            shard.Body.interpolation = RigidbodyInterpolation.Interpolate;
            shard.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            shard.Body.angularDamping = 0.3f;
            shard.Component = go.AddComponent<GlassShard>();
            shard.Component.Owner = this;
            _pool.Add(shard);
            return shard;
        }

        float Next() => (float)_random.NextDouble();

        Vector3 Random3() => new(Next() * 2f - 1f, Next() * 2f - 1f, Next() * 2f - 1f);
    }
}

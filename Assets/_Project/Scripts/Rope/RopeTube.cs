using System.Collections.Generic;
using UnityEngine;

namespace FireDemo.Rope
{
    /// <summary>
    /// Low-poly труба вздовж точок (рукав, дріт, шнур) — замість плоскої стрічки <see cref="LineRenderer"/>.
    /// <see cref="LineRenderer"/> лишається «носієм» налаштувань: товщина (widthMultiplier), матеріал і видимість
    /// (enabled); сам він не малюється. Точки згладжуються (Catmull-Rom), кільця орієнтуються паралельним
    /// перенесенням — труба не перекручується. Окремий об'єкт у світових координатах; не намалювали за кадр — ховається.
    /// </summary>
    public sealed class RopeTube : MonoBehaviour
    {
        const int Sides = 8;
        const int Subdivisions = 3;

        Mesh _mesh;
        MeshRenderer _renderer;
        readonly List<Vector3> _vertices = new();
        readonly List<Vector3> _normals = new();
        readonly List<int> _triangles = new();
        Vector3[] _smooth = new Vector3[0];
        int _ringCount = -1;
        int _lastDrawFrame = -10;

        /// <summary>Створює трубу (окремий об'єкт сцени, не зберігається). Знищувати — <see cref="Object.Destroy"/> її gameObject.</summary>
        public static RopeTube Create(string name)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = true;
            return go.AddComponent<RopeTube>();
        }

        void Awake()
        {
            _mesh = new Mesh { name = "RopeTube" };
            _mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = GetComponent<MeshRenderer>();
            _renderer.enabled = false;
        }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
        }

        void LateUpdate()
        {
            // Власник перестав малювати (від'єднали, сховали) — ховаємося. Кадр запасу: порядок LateUpdate довільний.
            if (_renderer.enabled && Time.frameCount - _lastDrawFrame > 1) _renderer.enabled = false;
        }

        /// <summary>
        /// Малює трубу по <paramref name="count"/> точках. Товщина, матеріал і видимість — з <paramref name="line"/>
        /// (сама лінія більше не малюється).
        /// </summary>
        public void Draw(LineRenderer line, Vector3[] points, int count)
        {
            if (line == null) return;
            if (!line.forceRenderingOff) line.forceRenderingOff = true;
            if (!line.enabled || count < 2)
            {
                _renderer.enabled = false;
                return;
            }
            if (_renderer.sharedMaterial != line.sharedMaterial) _renderer.sharedMaterial = line.sharedMaterial;
            Build(points, count, line.widthMultiplier * 0.5f);
            _renderer.enabled = true;
            _lastDrawFrame = Time.frameCount;
        }

        void Build(Vector3[] points, int count, float radius)
        {
            int rings = (count - 1) * Subdivisions + 1;
            if (_smooth.Length < rings) _smooth = new Vector3[rings];

            // Catmull-Rom через усі точки (кінці — дублюються).
            for (int i = 0; i < count - 1; i++)
            {
                var p0 = points[Mathf.Max(0, i - 1)];
                var p1 = points[i];
                var p2 = points[i + 1];
                var p3 = points[Mathf.Min(count - 1, i + 2)];
                for (int s = 0; s < Subdivisions; s++)
                    _smooth[i * Subdivisions + s] = CatmullRom(p0, p1, p2, p3, s / (float)Subdivisions);
            }
            _smooth[rings - 1] = points[count - 1];

            _vertices.Clear();
            _normals.Clear();
            Vector3 normal = Vector3.zero;
            for (int i = 0; i < rings; i++)
            {
                var tangent = _smooth[Mathf.Min(rings - 1, i + 1)] - _smooth[Mathf.Max(0, i - 1)];
                tangent = tangent.sqrMagnitude > 1e-10f ? tangent.normalized : Vector3.forward;

                // Паралельне перенесення: нормаль кільця — попередня, спроєктована на площину дотичної.
                if (i == 0)
                {
                    normal = Vector3.Cross(tangent, Mathf.Abs(tangent.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                }
                else
                {
                    normal -= tangent * Vector3.Dot(normal, tangent);
                    normal = normal.sqrMagnitude > 1e-10f
                        ? normal.normalized
                        : Vector3.Cross(tangent, Mathf.Abs(tangent.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                }
                var binormal = Vector3.Cross(tangent, normal);

                for (int s = 0; s < Sides; s++)
                {
                    float angle = s * Mathf.PI * 2f / Sides;
                    var dir = normal * Mathf.Cos(angle) + binormal * Mathf.Sin(angle);
                    _vertices.Add(_smooth[i] + dir * radius);
                    _normals.Add(dir);
                }
            }

            if (_ringCount != rings)
            {
                _ringCount = rings;
                _triangles.Clear();
                for (int i = 0; i < rings - 1; i++)
                {
                    int a = i * Sides, b = (i + 1) * Sides;
                    for (int s = 0; s < Sides; s++)
                    {
                        int s1 = (s + 1) % Sides;
                        // Порядок — назовні (cross(B-A, C-A) дивиться від осі труби).
                        _triangles.Add(a + s); _triangles.Add(a + s1); _triangles.Add(b + s);
                        _triangles.Add(a + s1); _triangles.Add(b + s1); _triangles.Add(b + s);
                    }
                }
                _mesh.Clear();
                _mesh.SetVertices(_vertices);
                _mesh.SetNormals(_normals);
                _mesh.SetTriangles(_triangles, 0);
            }
            else
            {
                _mesh.SetVertices(_vertices);
                _mesh.SetNormals(_normals);
            }
            _mesh.RecalculateBounds();
        }

        static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
        }
    }
}

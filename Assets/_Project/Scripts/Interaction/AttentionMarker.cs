using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.Interaction
{
    /// <summary>
    /// Явне виділення важливого об'єкта (важіль Ansul, відро з піском): світіння, коло на підлозі, стрілка, що гойдається.
    /// Лише локальний візуал. Вмикається/вимикається <see cref="SetShown"/>.
    /// Світіння — пульсуючий контур кольору маркера навколо мешів об'єкта (<see cref="OutlineDrawer"/>) і слабка точкова лампа;
    /// коло — адитивне кільце на підлозі під об'єктом; стрілка — над об'єктом, гойдається й крутиться.
    /// Частини створюються в грі (не зберігаються в сцені).
    /// </summary>
    public sealed class AttentionMarker : MonoBehaviour
    {
        [SerializeField] Color _color = new(1f, 0.8f, 0.1f);
        [Tooltip("Радіус кола на підлозі, м.")]
        [SerializeField, Min(0.1f)] float _ringRadius = 1f;
        [Tooltip("Показано з самого початку.")]
        [SerializeField] bool _shownOnStart = true;
        [Tooltip("Яскравість лампи підсвітки (0 — без лампи).")]
        [SerializeField, Min(0f)] float _lightIntensity = 1.5f;

        public Color Color { get => _color; set { _color = value; ApplyColor(); } }
        public float RingRadius { get => _ringRadius; set { _ringRadius = value; RebuildRing(); } }

        const float RingWidth = 0.14f;
        const int RingSegments = 48;

        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int DstBlendId = Shader.PropertyToID("_DstBlend");
        static Material _baseMarker;
        static bool _markerMissing;

        readonly List<MeshFilter> _filters = new();
        Transform _parts, _ring, _arrow;
        Light _light;
        Material _ringMaterial, _arrowMaterial;
        Mesh _ringMesh, _arrowMesh;
        bool _shown, _built;
        float _arrowBaseY, _phase;

        void Awake()
        {
            _shown = _shownOnStart;
            _phase = Random.value * 10f;
        }

        void OnEnable()
        {
            if (!Application.isPlaying) return;
            Build();
            if (_parts != null) _parts.gameObject.SetActive(_shown);
        }

        void OnDisable()
        {
            if (_parts != null) _parts.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (_parts != null) Destroy(_parts.gameObject);
            if (_ringMaterial != null) Destroy(_ringMaterial);
            if (_arrowMaterial != null) Destroy(_arrowMaterial);
            if (_ringMesh != null) Destroy(_ringMesh);
            if (_arrowMesh != null) Destroy(_arrowMesh);
        }

        public void SetShown(bool shown)
        {
            _shown = shown;
            if (!Application.isPlaying) return;
            if (shown) Build();
            if (_parts != null) _parts.gameObject.SetActive(shown && isActiveAndEnabled);
        }

        void LateUpdate()
        {
            if (!_shown || !_built) return;
            float t = Time.time + _phase;
            float pulse = 0.5f + 0.5f * Mathf.Sin(t * 4f);

            // Світіння: контур кольору маркера, що «дихає».
            var glow = _color;
            glow.a = Mathf.Lerp(0.45f, 1f, pulse);
            OutlineDrawer.Draw(_filters, glow, Mathf.Lerp(3f, 7f, pulse));
            if (_light != null) _light.intensity = _lightIntensity * Mathf.Lerp(0.5f, 1f, pulse);

            // Коло: повільно крутиться і пульсує.
            if (_ring != null)
            {
                _ring.Rotate(Vector3.up, 30f * Time.deltaTime, Space.World);
                float s = Mathf.Lerp(0.92f, 1.08f, pulse);
                _ring.localScale = new Vector3(s, 1f, s);
            }

            // Стрілка: гойдається вгору-вниз і крутиться.
            if (_arrow != null)
            {
                var p = _arrow.position;
                p.y = _arrowBaseY + Mathf.Sin(t * 3f) * 0.18f;
                _arrow.position = p;
                _arrow.Rotate(Vector3.up, 90f * Time.deltaTime, Space.World);
            }
        }

        // ---------- Побудова ----------

        static Material BaseMarker
        {
            get
            {
                if (_baseMarker != null || _markerMissing) return _baseMarker;
                _baseMarker = Resources.Load<Material>(OutlineDrawer.MarkerMaterialResource);
                if (_baseMarker == null)
                {
                    var shader = Shader.Find("FireDemo/MarkerUnlit");
                    if (shader != null) _baseMarker = new Material(shader) { name = "MarkerRuntime" };
                }
                if (_baseMarker == null)
                {
                    _markerMissing = true;
                    Debug.LogWarning("[Interaction] Marker material not found (Resources/" + OutlineDrawer.MarkerMaterialResource + ")");
                }
                return _baseMarker;
            }
        }

        void Build()
        {
            if (_built) return;
            _built = true;

            // Меші самого об'єкта (для світіння й габаритів) — до того, як додамо свої частини.
            OutlineDrawer.Collect(gameObject, _filters);
            var bounds = ObjectBounds();

            _parts = new GameObject("AttentionMarker_Parts").transform;
            _parts.gameObject.hideFlags = HideFlags.DontSave;
            // Не дитина об'єкта: щоб важіль, що рухається, не крутив коло; і щоб контур не обводив коло й стрілку.
            _parts.position = Vector3.zero;

            var baseMat = BaseMarker;
            if (baseMat != null)
            {
                _ringMaterial = new Material(baseMat) { name = "AttentionRing" };
                _ringMaterial.SetFloat(DstBlendId, (float)BlendMode.One);
                _arrowMaterial = new Material(baseMat) { name = "AttentionArrow" };
                _arrowMaterial.SetFloat(DstBlendId, (float)BlendMode.OneMinusSrcAlpha);

                _ring = Part("Ring", _ringMaterial, out var ringFilter);
                _ring.position = FloorBelow(bounds) + Vector3.up * 0.03f;
                _ringMesh = new Mesh { name = "AttentionRing" };
                ringFilter.sharedMesh = _ringMesh;
                RebuildRing();

                _arrow = Part("Arrow", _arrowMaterial, out var arrowFilter);
                _arrowMesh = BuildArrowMesh();
                arrowFilter.sharedMesh = _arrowMesh;
                _arrowBaseY = bounds.max.y + 0.55f;
                _arrow.position = new Vector3(bounds.center.x, _arrowBaseY, bounds.center.z);
            }

            if (_lightIntensity > 0f)
            {
                var lightGo = new GameObject("Light");
                lightGo.transform.SetParent(_parts, false);
                lightGo.transform.position = bounds.center + Vector3.up * 0.3f;
                _light = lightGo.AddComponent<Light>();
                _light.type = LightType.Point;
                _light.range = Mathf.Max(2f, _ringRadius * 2.5f);
                _light.shadows = LightShadows.None;
                _light.renderMode = LightRenderMode.ForcePixel;
            }
            ApplyColor();
        }

        Transform Part(string partName, Material material, out MeshFilter filter)
        {
            var go = new GameObject(partName);
            go.transform.SetParent(_parts, false);
            go.layer = 2; // Ignore Raycast
            filter = go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go.transform;
        }

        void ApplyColor()
        {
            if (_ringMaterial != null) _ringMaterial.SetColor(ColorId, _color * 1.6f);
            if (_arrowMaterial != null) _arrowMaterial.SetColor(ColorId, _color);
            if (_light != null) _light.color = _color;
        }

        Bounds ObjectBounds()
        {
            bool any = false;
            var bounds = new Bounds(transform.position, Vector3.one * 0.2f);
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (!any)
                {
                    bounds = r.bounds;
                    any = true;
                }
                else bounds.Encapsulate(r.bounds);
            }
            return bounds;
        }

        // Підлога під об'єктом: перший колайдер нижче (не сам об'єкт); немає — низ габаритів.
        Vector3 FloorBelow(Bounds bounds)
        {
            var origin = new Vector3(bounds.center.x, bounds.min.y + 0.05f, bounds.center.z);
            var hits = Physics.RaycastAll(origin, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            var point = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            foreach (var h in hits)
            {
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (h.distance < best)
                {
                    best = h.distance;
                    point = h.point;
                }
            }
            return point;
        }

        void RebuildRing()
        {
            if (_ringMesh == null) return;
            // Кільце: зовнішній і внутрішній край прозорі, середина — яскрава (м'який обідок), плюс слабка заливка всередині.
            float r = _ringRadius;
            float[] radii = { r - RingWidth, r - RingWidth * 0.35f, r + RingWidth * 0.35f, r + RingWidth };
            float[] alpha = { 0f, 1f, 1f, 0f };
            int rings = radii.Length;
            var vertices = new List<Vector3>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            // Заливка: центр + край внутрішнього радіуса.
            vertices.Add(Vector3.zero);
            colors.Add(new Color(1f, 1f, 1f, 0.12f));
            for (int s = 0; s <= RingSegments; s++)
            {
                float a = s * Mathf.PI * 2f / RingSegments;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                for (int k = 0; k < rings; k++)
                {
                    vertices.Add(dir * Mathf.Max(0f, radii[k]));
                    colors.Add(new Color(1f, 1f, 1f, k == 0 ? 0.12f : alpha[k]));
                }
            }
            for (int s = 0; s < RingSegments; s++)
            {
                int a0 = 1 + s * rings, b0 = 1 + (s + 1) * rings;
                triangles.Add(0);
                triangles.Add(b0);
                triangles.Add(a0);
                for (int k = 0; k < rings - 1; k++)
                {
                    triangles.Add(a0 + k);
                    triangles.Add(b0 + k);
                    triangles.Add(a0 + k + 1);
                    triangles.Add(a0 + k + 1);
                    triangles.Add(b0 + k);
                    triangles.Add(b0 + k + 1);
                }
            }
            _ringMesh.Clear();
            _ringMesh.SetVertices(vertices);
            _ringMesh.SetColors(colors);
            _ringMesh.SetTriangles(triangles, 0);
            _ringMesh.RecalculateBounds();
        }

        // Low-poly стрілка вістрям униз: призма-ніжка + піраміда-вістря (4 грані).
        static Mesh BuildArrowMesh()
        {
            const float shaftHalf = 0.06f, shaftTop = 0.55f, shaftBottom = 0.2f, headHalf = 0.17f;
            var v = new List<Vector3>();
            var t = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                t.Add(i); t.Add(i + 1); t.Add(i + 2);
                t.Add(i); t.Add(i + 2); t.Add(i + 3);
            }
            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                t.Add(i); t.Add(i + 1); t.Add(i + 2);
            }
            var corners = new[]
            {
                new Vector3(-1f, 0f, -1f), new Vector3(1f, 0f, -1f), new Vector3(1f, 0f, 1f), new Vector3(-1f, 0f, 1f),
            };
            for (int k = 0; k < 4; k++)
            {
                var a = corners[k] * shaftHalf;
                var b = corners[(k + 1) % 4] * shaftHalf;
                Quad(a + Vector3.up * shaftBottom, a + Vector3.up * shaftTop, b + Vector3.up * shaftTop, b + Vector3.up * shaftBottom);
                var ha = corners[k] * headHalf + Vector3.up * shaftBottom;
                var hb = corners[(k + 1) % 4] * headHalf + Vector3.up * shaftBottom;
                Tri(ha, hb, Vector3.zero);
            }
            Quad(corners[0] * headHalf + Vector3.up * shaftBottom, corners[1] * headHalf + Vector3.up * shaftBottom,
                corners[2] * headHalf + Vector3.up * shaftBottom, corners[3] * headHalf + Vector3.up * shaftBottom);
            Quad(corners[0] * shaftHalf + Vector3.up * shaftTop, corners[3] * shaftHalf + Vector3.up * shaftTop,
                corners[2] * shaftHalf + Vector3.up * shaftTop, corners[1] * shaftHalf + Vector3.up * shaftTop);
            var colors = new Color[v.Count];
            for (int i = 0; i < colors.Length; i++) colors[i] = Color.white;
            var mesh = new Mesh { name = "AttentionArrow" };
            mesh.SetVertices(v);
            mesh.SetColors(colors);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}

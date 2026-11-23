using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.Interaction
{
    /// <summary>
    /// Малює контур навколо мешів об'єкта (шейдер <c>FireDemo/Outline</c>, inverted hull) через <see cref="Graphics.RenderMesh"/> —
    /// без зміни матеріалів самого об'єкта. Лише локальний візуал. Викликати щокадру (у LateUpdate), поки контур потрібен.
    /// Нормалі мешів згладжуються один раз (копія меша з усередненими по позиції нормалями) — щоб контур не рвався на кутах.
    /// </summary>
    public static class OutlineDrawer
    {
        /// <summary>Матеріал з Resources (створює editor-крок Fire/UX).</summary>
        public const string OutlineMaterialResource = "FireDemoOutline";
        public const string MarkerMaterialResource = "FireDemoMarker";
        /// <summary>Меш більший за це по горизонталі (м) не обводиться.</summary>
        public const float MaxOutlinedSize = 6f;
        /// <summary>Меші, далі за стільки метрів від кореня об'єкта, не обводимо (ефекти, що тягнуться від нього).</summary>
        const float MaxOutlinedReach = 4f;

        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int WidthId = Shader.PropertyToID("_Width");
        static readonly Dictionary<Mesh, Mesh> Smoothed = new();
        static readonly List<MeshFilter> Filters = new();
        static Material _material;
        static bool _materialMissing;
        static MaterialPropertyBlock _block;

        /// <summary>Матеріал контуру (null — шейдер не знайдено, контурів не буде).</summary>
        public static Material Material
        {
            get
            {
                if (_material != null || _materialMissing) return _material;
                _material = Resources.Load<Material>(OutlineMaterialResource);
                if (_material == null)
                {
                    var shader = Shader.Find("FireDemo/Outline");
                    if (shader != null) _material = new Material(shader) { name = "OutlineRuntime" };
                }
                if (_material == null)
                {
                    _materialMissing = true;
                    Debug.LogWarning("[Interaction] Outline material not found (Resources/" + OutlineMaterialResource + ")");
                }
                return _material;
            }
        }

        /// <summary>
        /// Зібрати меші об'єкта для контуру: усі <see cref="MeshFilter"/> з увімкненим <see cref="MeshRenderer"/> у дітях
        /// (крім <paramref name="skip"/> і його дітей). Результат — у <paramref name="into"/> (очищається).
        /// </summary>
        public static void Collect(GameObject root, List<MeshFilter> into, Transform skip = null)
        {
            into.Clear();
            if (root == null) return;
            root.GetComponentsInChildren(false, Filters);
            foreach (var f in Filters)
            {
                if (f.sharedMesh == null) continue;
                if (skip != null && f.transform.IsChildOf(skip)) continue;
                if (!f.TryGetComponent<MeshRenderer>(out var r) || !r.enabled) continue;
                // Меші розміром із підлогу чи землю (злиті статичні, калюжі, поверхні) не обводимо:
                // контур через задні грані заливає ними пів екрана.
                var bounds = r.bounds;
                var size = bounds.size;
                if (Mathf.Max(size.x, size.z) > MaxOutlinedSize) continue;
                // Прозоре (струмені води, піна, скло) не обводимо: це ефекти, а не сам предмет.
                var material = r.sharedMaterial;
                if (material != null && material.renderQueue > (int)RenderQueue.GeometryLast) continue;
                // Що далеко від самого об'єкта (струмінь із патрубка через пів вулиці) — теж ні.
                if (bounds.SqrDistance(root.transform.position) > MaxOutlinedReach * MaxOutlinedReach) continue;
                into.Add(f);
            }
        }

        /// <summary>Намалювати контур (цього кадру) навколо мешів <paramref name="filters"/>.</summary>
        public static void Draw(List<MeshFilter> filters, Color color, float widthPixels)
        {
            var material = Material;
            if (material == null || filters == null) return;
            _block ??= new MaterialPropertyBlock();
            _block.SetColor(ColorId, color);
            _block.SetFloat(WidthId, widthPixels);
            var rp = new RenderParams(material)
            {
                matProps = _block,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                layer = 0,
            };
            foreach (var f in filters)
            {
                if (f == null || f.sharedMesh == null) continue;
                // Статично злитий (static batching): sharedMesh — спільний меш усієї статики сцени у світових координатах.
                // Малюємо лише власні submesh-і цього рендерера, інакше контур ляже на весь рівень.
                if (f.TryGetComponent<MeshRenderer>(out var r) && r.isPartOfStaticBatch)
                {
                    var batch = f.sharedMesh;
                    int start = r.subMeshStartIndex;
                    int count = Mathf.Max(1, r.sharedMaterials.Length);
                    for (int s = start; s < start + count && s < batch.subMeshCount; s++)
                        Graphics.RenderMesh(rp, batch, s, Matrix4x4.identity);
                    continue;
                }
                var mesh = SmoothedMesh(f.sharedMesh);
                var matrix = f.transform.localToWorldMatrix;
                for (int s = 0; s < mesh.subMeshCount; s++) Graphics.RenderMesh(rp, mesh, s, matrix);
            }
        }

        /// <summary>Копія меша з нормалями, усередненими по однакових позиціях (кеш). Нечитабельний меш — як є.</summary>
        static Mesh SmoothedMesh(Mesh source)
        {
            if (Smoothed.TryGetValue(source, out var cached) && cached != null) return cached;
            var result = source;
            if (source.isReadable)
            {
                var vertices = source.vertices;
                var normals = source.normals;
                if (normals != null && normals.Length == vertices.Length && vertices.Length > 0)
                {
                    var sum = new Dictionary<Vector3Int, Vector3>(vertices.Length);
                    var keys = new Vector3Int[vertices.Length];
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        var v = vertices[i];
                        var key = new Vector3Int(Mathf.RoundToInt(v.x * 1000f), Mathf.RoundToInt(v.y * 1000f), Mathf.RoundToInt(v.z * 1000f));
                        keys[i] = key;
                        sum.TryGetValue(key, out var n);
                        sum[key] = n + normals[i];
                    }
                    var smooth = new Vector3[vertices.Length];
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        var n = sum[keys[i]];
                        smooth[i] = n.sqrMagnitude > 1e-8f ? n.normalized : normals[i];
                    }
                    result = Object.Instantiate(source);
                    result.name = source.name + "_Outline";
                    result.hideFlags = HideFlags.DontSave;
                    result.normals = smooth;
                }
            }
            Smoothed[source] = result;
            return result;
        }
    }
}

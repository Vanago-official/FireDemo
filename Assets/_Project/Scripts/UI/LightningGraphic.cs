using System.Collections.Generic;
using FireDemo.Electric;
using UnityEngine;
using UnityEngine.UI;

namespace FireDemo.UI
{
    /// <summary>
    /// Блискавки на весь екран (UI): кілька ламаних від країв до середини з відгалуженнями,
    /// кожна — ореол і яскраве ядро. Нову форму малює <see cref="Regenerate"/>.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LightningGraphic : MaskableGraphic
    {
        [Tooltip("Товщина ядра й ореолу, px (на референсну роздільність канви).")]
        [SerializeField, Min(0.5f)] float _coreWidth = 5f;
        [SerializeField, Min(0.5f)] float _glowWidth = 28f;
        [SerializeField] Color _coreColor = new(0.92f, 0.96f, 1f, 1f);
        [SerializeField] Color _glowColor = new(0.35f, 0.6f, 1f, 0.5f);
        [Tooltip("Наскільки глибоко блискавка заходить від краю (частка меншої сторони екрана).")]
        [SerializeField, Range(0.1f, 1f)] float _reach = 0.6f;
        [SerializeField, Range(0f, 1f)] float _jitter = 0.3f;

        const int Levels = 5;

        readonly List<Vector3> _points = new();
        readonly List<Vector3> _branch = new();
        int _seed, _bolts;

        /// <summary>Нова форма блискавок.</summary>
        public void Regenerate(int seed, int bolts)
        {
            _seed = seed;
            _bolts = Mathf.Max(0, bolts);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_bolts == 0) return;
            var rect = GetPixelAdjustedRect();
            var random = new System.Random(_seed);
            float reach = Mathf.Min(rect.width, rect.height) * _reach;

            for (int b = 0; b < _bolts; b++)
            {
                var start = EdgePoint(rect, random);
                var inward = ((Vector3)rect.center - start).normalized;
                float length = reach * (0.6f + (float)random.NextDouble() * 0.4f);
                var end = start + Rotate(inward, Signed(random) * 25f) * length;
                LightningPath.Build(_points, start, end, Levels, _jitter, random, Vector3.forward);
                Strip(vh, _points, _glowWidth, _glowColor);
                Strip(vh, _points, _coreWidth, _coreColor);

                // Одне відгалуження з середини.
                int from = _points.Count / 3 + random.Next(_points.Count / 3);
                var branchStart = _points[from];
                var dir = Rotate((_points[Mathf.Min(from + 1, _points.Count - 1)] - branchStart).normalized, Signed(random) * 50f);
                LightningPath.Build(_branch, branchStart, branchStart + dir * length * 0.4f, Levels - 2, _jitter, random, Vector3.forward);
                Strip(vh, _branch, _glowWidth * 0.6f, _glowColor);
                Strip(vh, _branch, _coreWidth * 0.6f, _coreColor);
            }
        }

        static Vector3 EdgePoint(Rect rect, System.Random random)
        {
            float t = (float)random.NextDouble();
            return random.Next(4) switch
            {
                0 => new Vector3(Mathf.Lerp(rect.xMin, rect.xMax, t), rect.yMin),
                1 => new Vector3(Mathf.Lerp(rect.xMin, rect.xMax, t), rect.yMax),
                2 => new Vector3(rect.xMin, Mathf.Lerp(rect.yMin, rect.yMax, t)),
                _ => new Vector3(rect.xMax, Mathf.Lerp(rect.yMin, rect.yMax, t)),
            };
        }

        static Vector3 Rotate(Vector3 v, float degrees) => Quaternion.Euler(0f, 0f, degrees) * v;

        static float Signed(System.Random random) => (float)random.NextDouble() * 2f - 1f;

        /// <summary>Ламана як смуга квадів; товщина звужується до кінця.</summary>
        void Strip(VertexHelper vh, List<Vector3> points, float width, Color c)
        {
            var tint = (Color32)(c * color);
            for (int i = 0; i + 1 < points.Count; i++)
            {
                var a = points[i];
                var b = points[i + 1];
                var dir = b - a;
                if (dir.sqrMagnitude < 0.01f) continue;
                var side = new Vector3(-dir.y, dir.x, 0f).normalized;
                float taperA = 1f - i / (float)points.Count;
                float taperB = 1f - (i + 1) / (float)points.Count;
                int index = vh.currentVertCount;
                vh.AddVert(a - side * (width * 0.5f * taperA), tint, Vector4.zero);
                vh.AddVert(a + side * (width * 0.5f * taperA), tint, Vector4.zero);
                vh.AddVert(b + side * (width * 0.5f * taperB), tint, Vector4.zero);
                vh.AddVert(b - side * (width * 0.5f * taperB), tint, Vector4.zero);
                vh.AddTriangle(index, index + 1, index + 2);
                vh.AddTriangle(index, index + 2, index + 3);
            }
        }
    }
}

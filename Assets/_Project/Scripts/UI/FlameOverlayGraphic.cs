using UnityEngine;
using UnityEngine.UI;

namespace FireDemo.UI
{
    /// <summary>
    /// Мальоване полум'я по краях екрана, поки гравець горить: язики знизу (вищі) і з боків (нижчі),
    /// у стилі піктограми вогню — темно-червоний контур, помаранчеве тіло, жовте ядро. Язики гойдаються
    /// й «дихають» з часом; висоту множить сила горіння (<see cref="SetState"/>). Лише візуал, без логіки гри.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class FlameOverlayGraphic : MaskableGraphic
    {
        [Tooltip("Язиків уздовж нижнього краю; з боків — половина.")]
        [SerializeField, Range(4, 32)] int _bottomTongues = 14;
        [SerializeField] Color _outline = new(0.45f, 0.05f, 0.02f, 0.9f);
        [SerializeField] Color _body = new(1f, 0.45f, 0.08f, 0.85f);
        [SerializeField] Color _core = new(1f, 0.85f, 0.3f, 0.9f);
        [Tooltip("Наскільки контур ширший за тіло.")]
        [SerializeField, Range(1f, 1.4f)] float _outlineScale = 1.12f;
        [Tooltip("Розмір ядра відносно тіла.")]
        [SerializeField, Range(0.2f, 0.9f)] float _coreScale = 0.55f;

        const int Segments = 8;

        float _time, _strength, _height = 0.24f;

        /// <summary>Час анімації, сила 0..1 і висота язиків (частка висоти екрана).</summary>
        public void SetState(float time, float strength, float height)
        {
            _time = time;
            _strength = Mathf.Clamp01(strength);
            _height = height;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_strength <= 0.001f) return;
            var rect = GetPixelAdjustedRect();
            float tall = rect.height * _height * _strength;

            // Шари від заднього до переднього: контур, тіло, ядро.
            Layer(vh, rect, tall, _outlineScale, _outline);
            Layer(vh, rect, tall, 1f, _body);
            Layer(vh, rect, tall * 0.8f, _coreScale, _core);
        }

        void Layer(VertexHelper vh, Rect rect, float tall, float scale, Color c)
        {
            var tint = (Color32)(c * color);
            // Низ: язики вгору.
            Edge(vh, new Vector2(rect.xMin, rect.yMin), new Vector2(rect.xMax, rect.yMin), Vector2.up,
                _bottomTongues, tall, scale, tint, 0);
            // Боки: нижчі язики всередину екрана.
            int side = Mathf.Max(2, _bottomTongues / 2);
            Edge(vh, new Vector2(rect.xMin, rect.yMin), new Vector2(rect.xMin, rect.yMax), Vector2.right,
                side, tall * 0.55f, scale, tint, 100);
            Edge(vh, new Vector2(rect.xMax, rect.yMax), new Vector2(rect.xMax, rect.yMin), Vector2.left,
                side, tall * 0.55f, scale, tint, 200);
        }

        /// <summary>Ряд язиків уздовж краю від <paramref name="a"/> до <paramref name="b"/>, напрям росту — <paramref name="up"/>.</summary>
        void Edge(VertexHelper vh, Vector2 a, Vector2 b, Vector2 up, int count, float tall, float scale, Color32 tint, int seed)
        {
            var along = b - a;
            float step = along.magnitude / count;
            var dir = along.normalized;
            for (int i = 0; i < count; i++)
            {
                float r = Hash(i + seed);
                // Висота «дихає»: два синуси з різними частотами на кожен язик.
                float breathe = 0.75f + 0.25f * Mathf.Sin(_time * (5f + r * 3f) + r * 20f)
                                      + 0.1f * Mathf.Sin(_time * 11f + i * 1.7f);
                // Біля кутів язики нижчі, у середині низу — вищі.
                float t = (i + 0.5f) / count;
                float shape = Mathf.Lerp(0.55f, 1f, Mathf.Sin(t * Mathf.PI));
                float height = tall * breathe * shape * (0.7f + r * 0.5f) * scale;
                float halfWidth = step * (0.7f + r * 0.3f) * scale;
                var baseCenter = a + dir * (step * (i + 0.5f));
                Tongue(vh, baseCenter, dir, up, halfWidth, height, r, tint);
            }
        }

        /// <summary>Язик: смуга від основи до вістря, що звужується й гойдається вбік (сильніше біля вістря).</summary>
        void Tongue(VertexHelper vh, Vector2 baseCenter, Vector2 side, Vector2 up, float halfWidth, float height, float r, Color32 tint)
        {
            if (height < 1f) return;
            int start = vh.currentVertCount;
            for (int s = 0; s <= Segments; s++)
            {
                float k = s / (float)Segments;
                // Ширина: опукла біля основи, гостре вістря.
                float width = halfWidth * Mathf.Pow(1f - k, 0.8f) * (1f + 0.35f * Mathf.Sin(k * Mathf.PI));
                float sway = Mathf.Sin(_time * (3f + r * 2f) + r * 10f + k * 2.5f) * halfWidth * 0.6f * k * k;
                var center = baseCenter + up * (height * k) + side * sway;
                var tip = new Color32(tint.r, tint.g, tint.b, (byte)(tint.a * Mathf.Lerp(1f, 0.85f, k)));
                vh.AddVert(center - side * width, tip, Vector4.zero);
                vh.AddVert(center + side * width, tip, Vector4.zero);
                if (s == 0) continue;
                int i = start + s * 2;
                vh.AddTriangle(i - 2, i - 1, i + 1);
                vh.AddTriangle(i - 2, i + 1, i);
            }
        }

        static float Hash(int i)
        {
            unchecked
            {
                uint h = (uint)i * 2654435761u;
                h ^= h >> 15;
                h *= 2246822519u;
                return (h & 0xFFFF) / 65535f;
            }
        }
    }
}

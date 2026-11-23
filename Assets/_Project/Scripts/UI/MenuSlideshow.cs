using UnityEngine;
using UnityEngine.UI;

namespace FireDemo.UI
{
    /// <summary>
    /// Фото механік у головному меню: плавно змінюють одне одного (кросфейд) з легким «наїздом» камери (Ken Burns)
    /// і підписом. Слайди — спрайти з <c>Art/Menu/</c> (знімає editor-скрипт <c>Capture Menu Photos</c>).
    /// Лише візуал меню.
    /// </summary>
    public sealed class MenuSlideshow : MonoBehaviour
    {
        [System.Serializable]
        public struct Slide
        {
            public Sprite Sprite;
            public string Caption;
        }

        [SerializeField] Slide[] _slides = new Slide[0];
        [Tooltip("Нижнє (поточне) і верхнє (наступне) зображення.")]
        [SerializeField] Image _back, _front;
        [SerializeField] Text _caption;
        [SerializeField] CanvasGroup _group;
        [SerializeField, Min(0.5f)] float _hold = 4.5f;
        [SerializeField, Min(0f)] float _fade = 1.4f;
        [Tooltip("Наскільки збільшується фото за час показу.")]
        [SerializeField, Range(0f, 0.3f)] float _zoom = 0.1f;
        [Tooltip("Зсув фото за час показу (частка розміру).")]
        [SerializeField, Range(0f, 0.1f)] float _pan = 0.03f;

        float _start;

        public int Count => _slides != null ? _slides.Length : 0;

        void OnEnable() => _start = Time.unscaledTime;

        void Update()
        {
            int count = Count;
            if (_group != null) _group.alpha = count > 0 ? 1f : 0f;
            if (count == 0) return;
            var f = SlideshowRules.Evaluate(Time.unscaledTime - _start, count, _hold, _fade);
            Apply(_back, f.Current, f.CurrentMotion, 1f);
            Apply(_front, f.Next, f.NextMotion, f.Blend);
            if (_caption != null)
            {
                // Підпис перемикається в середині переходу.
                int shown = f.Blend > 0.5f ? f.Next : f.Current;
                _caption.text = _slides[shown].Caption;
                float a = Mathf.Abs(f.Blend - 0.5f) * 2f;
                var c = _caption.color;
                c.a = f.Blend <= 0f ? 1f : a;
                _caption.color = c;
            }
        }

        void Apply(Image image, int index, float motion, float alpha)
        {
            if (image == null) return;
            image.sprite = _slides[index].Sprite;
            var c = image.color;
            c.a = alpha;
            image.color = c;
            // Напрям руху — свій для кожного слайда (детерміновано за індексом).
            float angle = index * 2.39996f;
            var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            var rt = image.rectTransform;
            float scale = 1f + _zoom * (index % 2 == 0 ? motion : 1f - motion);
            rt.localScale = new Vector3(scale, scale, 1f);
            rt.anchoredPosition = dir * (_pan * (motion - 0.5f)) * rt.rect.size;
        }
    }
}

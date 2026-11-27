using UnityEngine;

namespace FireDemo.Core
{
    /// <summary>
    /// «Об'єктив» кадру катсцени: на точці <c>Shot{i}_From</c>. Наїзд/відкат зумом (FOV), нахил горизонту
    /// (голландський кут), тремтіння ручної камери, згладжування руху. Немає компонента — кадр як раніше.
    /// </summary>
    public sealed class ShotLens : MonoBehaviour
    {
        [Tooltip("FOV на початку і в кінці кадру, градуси (0 — як у гравця).")]
        [Range(0f, 120f)] public float FovFrom;
        [Range(0f, 120f)] public float FovTo;
        [Tooltip("Нахил горизонту на початку і в кінці кадру, градуси.")]
        [Range(-45f, 45f)] public float RollFrom;
        [Range(-45f, 45f)] public float RollTo;
        [Tooltip("Тремтіння ручної камери, градуси (0 — штатив).")]
        [Range(0f, 5f)] public float Handheld;
        [Tooltip("Як прогрес кадру переходить у рух.")]
        public CinematicEase Ease = CinematicEase.InOut;
        [Tooltip("Окреме згладжування повороту погляду LookAt → LookAtTo (панорама).")]
        public CinematicEase LookEase = CinematicEase.InOut;
    }
}

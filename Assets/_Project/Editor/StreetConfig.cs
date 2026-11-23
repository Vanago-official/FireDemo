using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Розміри міської локації (вулиця, 5-поверховий будинок з дахом, провулок). Метри.
    /// Використовується лише в редакторі білдером <see cref="StreetLevelBuilder"/>.
    /// </summary>
    [CreateAssetMenu(fileName = "StreetConfig", menuName = "FireDemo/Street Config")]
    public sealed class StreetConfig : ScriptableObject
    {
        [Header("Будинок")]
        [Tooltip("Висота поверху від підлоги до підлоги, м.")]
        [Min(2.5f)] public float FloorHeight = 3.6f;
        [Tooltip("Кількість поверхів (план — під 5: клітки N/S чергуються, дах — поверх FloorCount + 1).")]
        [Range(2, 12)] public int FloorCount = 5;
        [Min(0.05f)] public float SlabThickness = 0.2f;
        [Min(0.05f)] public float ExteriorWallThickness = 0.3f;
        [Min(0.05f)] public float InteriorWallThickness = 0.15f;

        [Header("Двері й вікна")]
        [Min(0.5f)] public float DoorWidth = 1.3f;
        [Min(1f)] public float DoorHeight = 2.3f;
        [Min(0.3f)] public float WindowWidth = 1.6f;
        [Tooltip("Низ вікна від підлоги, м. Низько — щоб на підвіконня можна було заскочити.")]
        [Min(0f)] public float WindowSill = 0.5f;
        [Tooltip("Висота вікна, м. Розбите — пролом на весь зріст.")]
        [Min(0.3f)] public float WindowHeight = 2.2f;

        [Header("Вогонь")]
        [Tooltip("Поверх, у який влучає ракета (з 1): точка вибуху й вікно, що вибиває вибух.")]
        [Min(1)] public int ExplosionFloor = 1;
        [Tooltip("Поверхи з вузлами вогню, меблями й механіками (з 1). Решта — порожні.")]
        public int[] FireFloors = { 1, 2, 3, 4, 5 };
        [Tooltip("Відступ зон вогню від зовнішніх стін, м.")]
        [Min(0f)] public float FireAreaInset = 0.3f;

        [Header("Фон")]
        [Tooltip("Як далеко вздовж вулиці тягнуться декоративні будинки, м.")]
        [Min(50f)] public float BackdropLength = 220f;
        [Tooltip("Зерно випадкових висот фонових будинків.")]
        public int BackdropSeed = 7;
    }
}

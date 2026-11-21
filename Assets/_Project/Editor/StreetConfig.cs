using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Розміри міської локації (вулиця, 9-поверховий будинок, провулок). Метри.
    /// Використовується лише в редакторі білдером <see cref="StreetLevelBuilder"/>.
    /// </summary>
    [CreateAssetMenu(fileName = "StreetConfig", menuName = "FireDemo/Street Config")]
    public sealed class StreetConfig : ScriptableObject
    {
        [Header("Будинок")]
        [Tooltip("Висота поверху від підлоги до підлоги, м.")]
        [Min(2.5f)] public float FloorHeight = 3.6f;
        [Range(2, 12)] public int FloorCount = 9;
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

        [Header("Атріум")]
        [Tooltip("Поверх — дно атріуму (суцільна підлога, сад).")]
        [Min(1)] public int AtriumBottomFloor = 2;
        [Tooltip("Останній поверх з отвором атріуму; над ним — скляний ліхтар.")]
        [Min(1)] public int AtriumTopFloor = 6;

        [Header("Вогонь")]
        [Tooltip("Поверх, де стається вибух (з 1).")]
        [Min(1)] public int ExplosionFloor = 5;
        [Tooltip("Поверхи з вузлами вогню, меблями й механіками (з 1). Решта — порожні.")]
        public int[] FireFloors = { 2, 3, 4, 5, 6 };
        [Tooltip("Крок сітки вузлів вогню, м.")]
        [Min(0.5f)] public float FireNodeSpacing = 1.8f;
        [Tooltip("Відступ вузлів від стін, м.")]
        [Min(0f)] public float FireNodeInset = 0.6f;

        [Header("Фон")]
        [Tooltip("Як далеко вздовж вулиці тягнуться декоративні будинки, м.")]
        [Min(50f)] public float BackdropLength = 220f;
        [Tooltip("Зерно випадкових висот фонових будинків.")]
        public int BackdropSeed = 7;
    }
}

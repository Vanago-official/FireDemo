using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Розміри для сірої (greybox) локації. Метри. Використовується лише в редакторі
    /// білдером <see cref="GreyboxLevelBuilder"/>.
    /// </summary>
    [CreateAssetMenu(fileName = "GreyboxConfig", menuName = "FireDemo/Greybox Config")]
    public sealed class GreyboxConfig : ScriptableObject
    {
        [Header("Стіни")]
        [Min(1f)] public float WallHeight = 2.8f;
        [Min(0.05f)] public float WallThickness = 0.2f;
        [Min(0.05f)] public float RoofThickness = 0.2f;

        [Header("Двері")]
        [Min(0.5f)] public float DoorWidth = 1f;
        [Min(1f)] public float DoorHeight = 2.1f;

        [Header("Вікна")]
        [Min(0.3f)] public float WindowWidth = 1.2f;
        [Min(0f)] public float WindowSill = 0.9f;
        [Min(0.3f)] public float WindowHeight = 1.2f;

        [Header("Двір")]
        [Min(10f)] public float YardSize = 30f;
        [Min(0.3f)] public float FenceHeight = 1.2f;
        [Min(0.05f)] public float FenceThickness = 0.1f;
        [Min(1f)] public float GateWidth = 3f;

        [Header("Вогонь")]
        [Tooltip("Крок сітки вузлів вогню на підлозі кімнат, м.")]
        [Min(0.5f)] public float FireNodeSpacing = 1.5f;
        [Tooltip("Відступ вузлів від стін, м.")]
        [Min(0f)] public float FireNodeInset = 0.6f;
    }
}

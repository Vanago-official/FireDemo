using UnityEngine;

namespace FireDemo.Player
{
    /// <summary>
    /// Числа руху й огляду гравця. Усі одиниці — метри, секунди, градуси.
    /// </summary>
    [CreateAssetMenu(fileName = "PlayerMovementConfig", menuName = "FireDemo/Player Movement Config")]
    public sealed class PlayerMovementConfig : ScriptableObject
    {
        [Header("Швидкість, м/с")]
        [Min(0f)] public float WalkSpeed = 4f;
        [Min(0f)] public float SprintSpeed = 7f;
        [Min(0f)] public float CrouchSpeed = 2f;

        [Header("Стрибок і гравітація")]
        [Tooltip("Висота стрибка, м.")]
        [Min(0f)] public float JumpHeight = 1.1f;
        [Tooltip("Прискорення вільного падіння, м/с² (додатне число).")]
        [Min(0.01f)] public float Gravity = 20f;
        [Tooltip("Невелика швидкість донизу на землі, щоб CharacterController не «відривався» на схилах.")]
        [Min(0f)] public float GroundStickSpeed = 2f;

        [Header("Зріст")]
        [Min(0.5f)] public float StandingHeight = 1.8f;
        [Min(0.5f)] public float CrouchHeight = 1.1f;
        [Tooltip("Швидкість зміни зросту при присіданні, м/с.")]
        [Min(0.01f)] public float CrouchTransitionSpeed = 6f;
        [Tooltip("На скільки очі нижче верхівки капсули, м.")]
        [Min(0f)] public float EyeOffsetFromTop = 0.15f;

        [Header("Огляд")]
        [Tooltip("Градусів на одиницю дельти миші.")]
        [Min(0f)] public float MouseSensitivity = 0.1f;
        [Range(0f, 90f)] public float MaxPitch = 85f;
    }
}

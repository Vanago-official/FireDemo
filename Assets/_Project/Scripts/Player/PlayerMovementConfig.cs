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

        [Header("Інерція, м/с²")]
        [Tooltip("Розгін на землі до цільової швидкості.")]
        [Min(0.01f)] public float GroundAcceleration = 30f;
        [Tooltip("Гальмування на землі, коли ввід відпущено.")]
        [Min(0.01f)] public float GroundDeceleration = 22f;
        [Tooltip("Керування в повітрі, коли ввід натиснуто.")]
        [Min(0f)] public float AirAcceleration = 8f;
        [Tooltip("Гальмування в повітрі без вводу (опір повітря).")]
        [Min(0f)] public float AirDeceleration = 1f;

        [Header("Занос")]
        [Tooltip("З якого кута між поточною і бажаною швидкістю починається занос, градуси.")]
        [Range(0f, 179f)] public float SkidStartAngle = 45f;
        [Tooltip("Нижче цієї швидкості не заносить, м/с.")]
        [Min(0f)] public float SkidMinSpeed = 3f;
        [Tooltip("Частка розгону при повному заносі (0 — несе без керування, 1 — без заносу).")]
        [Range(0.05f, 1f)] public float SkidGrip = 0.3f;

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

        [Header("Пружинна камера")]
        [Tooltip("Жорсткість пружини камери, 1/с².")]
        [Min(1f)] public float CameraSpringStiffness = 120f;
        [Tooltip("Загасання пружини камери (1 — критичне).")]
        [Range(0.05f, 2f)] public float CameraSpringDamping = 0.55f;
        [Tooltip("Жорсткість нахилу відносно пружини камери (менше — плавніше).")]
        [Range(0.05f, 1f)] public float CameraTiltStiffnessScale = 0.3f;
        [Tooltip("Нахил (roll) на 1 м/с бокової швидкості, градуси.")]
        [Min(0f)] public float CameraTiltPerSpeed = 0.6f;
        [Tooltip("Додатковий нахил при повному заносі, градуси.")]
        [Min(0f)] public float CameraSkidTilt = 6f;
        [Tooltip("Максимальний нахил, градуси.")]
        [Min(0f)] public float CameraMaxTilt = 8f;
        [Tooltip("Поштовх камери вниз при приземленні на 1 м/с швидкості падіння, м/с.")]
        [Min(0f)] public float CameraLandingKick = 0.25f;
        [Tooltip("Найглибше присідання камери, м.")]
        [Min(0f)] public float CameraMaxDip = 0.35f;
        [Tooltip("Амплітуда похитування при ходьбі, м (на швидкості спринту).")]
        [Min(0f)] public float CameraBobAmplitude = 0.035f;
        [Tooltip("Кроків похитування на метр шляху.")]
        [Min(0f)] public float CameraBobPerMeter = 0.55f;
    }
}

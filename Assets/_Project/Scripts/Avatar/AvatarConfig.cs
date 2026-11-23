using UnityEngine;

namespace FireDemo.Avatar
{
    /// <summary>Параметри процедурної анімації желейного пожежника.</summary>
    [CreateAssetMenu(fileName = "AvatarConfig", menuName = "FireDemo/Avatar Config")]
    public sealed class AvatarConfig : ScriptableObject
    {
        [Header("Кроки")]
        [Tooltip("Довжина повного циклу (два кроки), м.")]
        [Min(0.1f)] public float Stride = 1.5f;

        [Tooltip("Швидкість, на якій розмах кроків повний, м/с.")]
        [Min(0.1f)] public float FullSwingSpeed = 6f;

        [Tooltip("Розмах чобота вперед-назад від спокою, м.")]
        [Min(0f)] public float FootStride = 0.3f;

        [Tooltip("Наскільки чобіт піднімається в кроці, м.")]
        [Min(0f)] public float FootLift = 0.16f;

        [Tooltip("Розмах рукавиці вперед-назад, м.")]
        [Min(0f)] public float HandSwing = 0.22f;

        [Tooltip("Підстрибування тіла на кожен крок, м.")]
        [Min(0f)] public float BodyBob = 0.06f;

        [Header("Нахил")]
        [Tooltip("Нахил тіла на кожен м/с швидкості, °.")]
        [Min(0f)] public float LeanPerSpeed = 2.2f;

        [Tooltip("Найбільший нахил, °.")]
        [Range(0f, 45f)] public float MaxLean = 14f;

        [Tooltip("Згладжування оцінки швидкості, с.")]
        [Min(0f)] public float VelocitySmoothing = 0.08f;

        [Header("Погляд")]
        [Tooltip("Яку частку нахилу погляду повторює тулуб (від пояса).")]
        [Range(0f, 1f)] public float TorsoPitchShare = 0.3f;

        [Tooltip("Яку частку нахилу погляду додає голова поверх тулуба.")]
        [Range(0f, 1f)] public float HeadPitchShare = 0.5f;

        [Header("Повітря й присід")]
        [Tooltip("Вертикальна швидкість, з якої гравець «у повітрі», м/с.")]
        [Min(0f)] public float AirborneSpeed = 1.5f;

        [Tooltip("Частота махання руками й ногами в падінні, рад/с.")]
        [Min(0f)] public float FlailFrequency = 14f;

        [Tooltip("Розмах махання в падінні, м.")]
        [Min(0f)] public float FlailAmount = 0.12f;

        [Tooltip("Наскільки опускається тіло в присіді, м.")]
        [Min(0f)] public float CrouchDrop = 0.5f;

        [Tooltip("Швидкість переходу в присід і назад, 1/с.")]
        [Min(0.1f)] public float CrouchSpeed = 10f;

        [Header("Пружини кінцівок")]
        [Tooltip("Жорсткість пружини рукавиць, 1/с².")]
        [Min(1f)] public float HandStiffness = 320f;
        [Min(0f)] public float HandDamping = 22f;

        [Tooltip("Жорсткість пружини чобіт, 1/с².")]
        [Min(1f)] public float FootStiffness = 600f;
        [Min(0f)] public float FootDamping = 40f;

        [Tooltip("Жорсткість кінцівок у нокдауні — бовтаються.")]
        [Min(1f)] public float LimpStiffness = 60f;
        [Min(0f)] public float LimpDamping = 5f;

        [Tooltip("Гравітація для кінцівок у нокдауні, м/с².")]
        [Min(0f)] public float LimpGravity = 6f;

        [Tooltip("Найдальше від цілі кінцівка може відстати, м (далі — підтягується).")]
        [Min(0.1f)] public float MaxLimbLag = 0.6f;

        [Header("Поза в тілі")]
        public Vector3 HandRest = new(0.44f, 0.85f, 0.06f);
        public Vector3 FootRest = new(0.15f, 0.08f, 0.02f);

        [Tooltip("Рукавиці, коли несе товариша на плечі (відносно спокою).")]
        public Vector3 CarryRaise = new(-0.12f, 0.6f, 0.05f);

        [Tooltip("Рукавиця, коли тягне тіло, стулку чи мотузку (права, відносно очей).")]
        public Vector3 GrabReach = new(0.18f, -0.2f, 0.6f);

        [Tooltip("Половина відстані між рукавицями на предметі, м.")]
        [Min(0f)] public float GripHalfWidth = 0.14f;

        [Header("Рука до цілі (E)")]
        [Tooltip("Тривалість руху руки до цілі й назад, с.")]
        [Min(0.05f)] public float ReachSeconds = 0.25f;

        [Tooltip("Найдальше рука тягнеться від плеча, м.")]
        [Min(0.1f)] public float ReachMaxDistance = 0.85f;

        [Header("Від першої особи")]
        [Tooltip("Рукавиця в спокої відносно очей (права; ліва — дзеркально).")]
        public Vector3 ViewHandRest = new(0.3f, -0.25f, 0.45f);

        [Tooltip("Похитування рукавиць у кадрі на бігу, м.")]
        [Min(0f)] public float ViewBob = 0.025f;

        [Tooltip("Звідки починається удар кулаком у кадрі (відносно очей).")]
        public Vector3 ViewPunchStart = new(0.2f, -0.22f, 0.35f);

        [Header("NPC (HumanRig)")]
        [Tooltip("Швидкість, з якої NPC вважається таким, що біжить (а не йде), м/с.")]
        [Min(0.1f)] public float NpcRunSpeed = 3f;
        [Tooltip("Нижче цієї швидкості NPC стоїть, м/с.")]
        [Min(0f)] public float NpcIdleSpeed = 0.25f;
        [Tooltip("Як високо над головою махають руки в паніці, м.")]
        [Min(0f)] public float PanicWave = 0.14f;
        [Tooltip("Частота махання руками (паніка, привітання), рад/с.")]
        [Min(0f)] public float WaveFrequency = 11f;
        [Tooltip("Тривалість удару кулаком NPC, с.")]
        [Min(0.05f)] public float NpcPunchSeconds = 0.35f;
        [Tooltip("Як далеко вперед виходить кулак при ударі NPC, м.")]
        [Min(0f)] public float NpcPunchReach = 0.35f;
        [Tooltip("Наскільки голова повертається за поглядом (найбільший кут), °.")]
        [Range(0f, 120f)] public float LookMaxYaw = 75f;
        [Tooltip("Швидкість повороту голови за поглядом, 1/с.")]
        [Min(0.1f)] public float LookSpeed = 6f;
        [Tooltip("Далі цієї відстані від камери NPC анімується не щокадру, м.")]
        [Min(1f)] public float NpcLodDistance = 22f;
        [Tooltip("Далекий NPC оновлюється раз на стільки кадрів.")]
        [Range(1, 8)] public int NpcLodFrames = 3;
        [Tooltip("Далі цієї відстані від камери кінцівки NPC не рахуються взагалі, м.")]
        [Min(1f)] public float NpcCullDistance = 70f;
    }
}

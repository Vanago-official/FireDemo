using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>
    /// Налаштування системи вогню. Одиниці: секунди, метри, «тепло» (поріг займання — у <see cref="FireMaterial"/>).
    /// Як горить конкретна поверхня — у пресетах <see cref="FireMaterial"/>.
    /// </summary>
    [CreateAssetMenu(fileName = "FireConfig", menuName = "FireDemo/Fire Config")]
    public sealed class FireConfig : ScriptableObject
    {
        [Header("Симуляція (сервер)")]
        [Tooltip("Скільки разів на секунду сервер рахує вогонь.")]
        [Range(1f, 20f)] public float TickRate = 5f;

        [Tooltip("Інтенсивність одразу після займання (0..1).")]
        [Range(0.05f, 1f)] public float StartIntensity = 0.25f;

        [Tooltip("Частка палива, з якої вогонь починає згасати (догорає, а не обривається).")]
        [Range(0.01f, 1f)] public float BurnoutFraction = 0.25f;

        [Header("Територія")]
        [Tooltip("Розмір клітинки території, м.")]
        [Range(0.5f, 2f)] public float CellSize = 0.9f;

        [Tooltip("Висота над клітинками, на якій перевіряється, чи не заважає стіна чи двері, м.")]
        [Min(0f)] public float BlockCheckHeight = 1f;

        [Header("Поширення")]
        [Tooltip("Чи поширюється вогонь (тепло сусідам, займання від нагріву, через вікна поверхом вище). " +
                 "Вимкнено — вогонь горить лише там, де його запалили (групи вогню), гасіння й вологість працюють.")]
        public bool SpreadEnabled = false;

        [Header("Групи вогню (FireGroup)")]
        [Tooltip("Через скільки секунд після останнього погашеного вузла недогашена група відновлюється, с.")]
        [Min(0.5f)] public float GroupRegrowDelay = 10f;

        [Tooltip("Групи цього й нижчих поверхів не відновлюються (недогашене лишається недогашеним). 0 — відновлюються всі.")]
        [Min(0)] public int GroupNoRegrowMaxFloor = 2;

        [Tooltip("Інтенсивність вузла групи одразу після (від)новлення займання (0..1). Далі росте до повної.")]
        [Range(0.05f, 1f)] public float GroupStartIntensity = 0.85f;

        [Tooltip("Яка частка вузлів групи горить (діапазон; щораунду й для кожної групи — випадково). Електричні — усі.")]
        public Vector2 GroupCoverage = new(0.75f, 1f);

        [Tooltip("Масштаб шуму плям вогню, 1/м: більше — дрібніші плями.")]
        [Min(0.05f)] public float GroupPatchScale = 0.45f;

        [Tooltip("Множник інтенсивності вузла (діапазон) — одні плями ледь тліють, інші палають.")]
        public Vector2 GroupIntensitySpread = new(0.6f, 1.3f);

        [Tooltip("Якщо вибуху вступу так і не було (вступу немає в сцені), групи запалюються через стільки секунд після старту раунду, с.")]
        [Min(1f)] public float GroupFallbackIgniteDelay = 30f;

        [Tooltip("Вузли групи горять, не вигоряючи (паливо не витрачається).")]
        public bool GroupEternalFuel = true;

        [Header("Поширення тепла")]
        [Tooltip("Тепло за секунду, яке сусід отримує від вогню інтенсивності 1 (матеріал з HeatOutput 1).")]
        [Min(0f)] public float SpreadHeat = 0.15f;

        [Tooltip("Вага сусіда по діагоналі (впритул — 1).")]
        [Range(0f, 1f)] public float DiagonalWeight = 0.6f;

        [Tooltip("Вага клітинки точно над (наступний поверх, якщо між ними немає плити).")]
        [Range(0f, 2f)] public float VerticalWeight = 1.2f;

        [Tooltip("Найбільший підйом між клітинками, які ще вважаються сусідами по вертикалі, м.")]
        [Min(0.5f)] public float MaxRise = 4f;

        [Tooltip("Тепло вгору — у стільки разів сильніше (гаряче повітря піднімається).")]
        [Min(1f)] public float UpwardMultiplier = 1.8f;

        [Tooltip("Наскільки за секунду холоне ціла клітинка.")]
        [Min(0f)] public float HeatDecay = 0.05f;

        [Tooltip("Частка порогу займання, яка лишається в погашеній клітинці (жар — може спалахнути знову).")]
        [Range(0f, 1f)] public float ReigniteHeat = 0.5f;

        [Header("Вологість")]
        [Tooltip("Вологість за одиницю охолодження водою. Мокра клітинка не займається, доки не висохне.")]
        [Min(0f)] public float WetPerCoolingWater = 0.6f;

        [Tooltip("Те саме для порошку (пригнічує, але менше).")]
        [Min(0f)] public float WetPerCoolingPowder = 0.35f;

        [Tooltip("Те саме для піску (засипає).")]
        [Min(0f)] public float WetPerCoolingSand = 0.5f;

        [Tooltip("Те саме для піни (накриває — найдовше не дає зайнятись знову).")]
        [Min(0f)] public float WetPerCoolingFoam = 0.9f;

        [Tooltip("Найбільша вологість (у секундах висихання за DryRate 1).")]
        [Min(0.1f)] public float MaxWetness = 1f;

        [Tooltip("Наскільки за секунду висихає клітинка сама.")]
        [Min(0f)] public float DryRate = 0.02f;

        [Tooltip("Скільки вологості випаровує одиниця тепла, що надходить (вогонь поруч сушить).")]
        [Min(0f)] public float Evaporation = 0.5f;

        [Header("Предмети")]
        [Tooltip("Скільки фізичних предметів одночасно може брати участь у вогні (слоти сітки).")]
        [Range(16, 1024)] public int MaxBodies = 384;

        [Tooltip("Наскільки за межами габаритів по горизонталі предмет ще торкається клітинок підлоги, м.")]
        [Min(0f)] public float CellReach = 0.25f;

        [Tooltip("Клітинка нижче низу предмета не більше ніж на стільки — під ним (предмет на столі теж), м.")]
        [Min(0f)] public float CellBelow = 1f;

        [Tooltip("Вага зв'язку предмета з клітинкою під ним.")]
        [Min(0f)] public float CellWeight = 0.5f;

        [Tooltip("Найбільший проміжок між двома предметами, що ще гріють одне одного, м.")]
        [Min(0f)] public float ObjectReach = 0.4f;

        [Tooltip("Вага зв'язку двох предметів впритул.")]
        [Min(0f)] public float ObjectWeight = 0.8f;

        [Tooltip("Маса згорілого каркаса — частка початкової.")]
        [Range(0.05f, 1f)] public float BurntMassFactor = 0.35f;

        [Tooltip("Імпульс удару, від якого згорілий каркас розсипається, Н·с.")]
        [Min(0f)] public float CrumbleImpulse = 6f;

        public FireCouplingSettings Coupling => new()
        {
            CellReach = CellReach,
            CellBelow = CellBelow,
            CellWeight = CellWeight,
            ObjectReach = ObjectReach,
            ObjectWeight = ObjectWeight,
        };

        [Header("Прорізи: вікна й атріум")]
        [Tooltip("Радіус пошуку клітинок біля прорізу (по горизонталі), м.")]
        [Min(0.3f)] public float VentSearchRadius = 1.4f;
        [Tooltip("На скільки вище має бути клітинка-ціль (поверх вище): від, м.")]
        [Min(0.5f)] public float VentRiseMin = 2.5f;
        [Tooltip("…до, м.")]
        [Min(0.5f)] public float VentRiseMax = 4.8f;
        [Tooltip("Вага зв'язку крізь відкрите вікно (полум'я лиже фасад до вікна вище).")]
        [Min(0f)] public float WindowVentWeight = 0.8f;
        [Tooltip("Вага зв'язку через атріум (жар іде вгору відкритим простором).")]
        [Min(0f)] public float AtriumVentWeight = 0.5f;
        [Tooltip("Скільки секунд повного вогню біля закритого вікна, щоб скло лопнуло (0 — не лопається).")]
        [Min(0f)] public float WindowBurstSeconds = 12f;

        [Header("Раунд")]
        [Tooltip("Скільки клітинок сервер підпалює на старті раунду (крім вступу).")]
        [Min(0)] public int SeedCount = 0;

        [Header("Візуал (локально)")]
        [Tooltip("Максимум одночасних ефектів полум'я — найближчі до камери клітинки.")]
        [Range(1, 64)] public int MaxFlameVfx = 24;

        [Tooltip("Максимум точкових джерел світла від вогню (без тіней).")]
        [Range(0, 4)] public int MaxFireLights = 2;

        public float WetPerCooling(CoolingAgent agent) => agent switch
        {
            CoolingAgent.Powder => WetPerCoolingPowder,
            CoolingAgent.Sand => WetPerCoolingSand,
            CoolingAgent.Foam => WetPerCoolingFoam,
            _ => WetPerCoolingWater,
        };
    }
}

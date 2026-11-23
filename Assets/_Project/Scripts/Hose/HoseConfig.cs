using UnityEngine;

namespace FireDemo.Hose
{
    /// <summary>Параметри пожежного шланга: рукав, струмінь, напір, допомога товариша, «політ».</summary>
    [CreateAssetMenu(fileName = "HoseConfig", menuName = "FireDemo/Hose Config")]
    public sealed class HoseConfig : ScriptableObject
    {
        [Header("Рукав")]
        [Tooltip("Довжина рукава від гідранта / машини, м (по горизонталі).")]
        [Min(1f)] public float HoseLength = 15f;
        [Tooltip("Жорсткість рукава на згин (0 — як шнурок, 1 — майже не гнеться).")]
        [Range(0f, 1f)] public float HoseStiffness = 0.5f;
        [Tooltip("Рукав «коротшає», зачепившись за кут (повідець від зачепу). Вимкнено — довжина завжди по прямій від машини / гідранта.")]
        public bool LeashWrapsCorners;
        [Tooltip("Рукав не бачить предметів, менших за це (найбільша піврозмірність, м): лавки, урни, бордюри не тримають його.")]
        [Min(0f)] public float IgnoreObstaclesBelow = 0.6f;
        [Tooltip("Петлі рукава лягають одна на одну (дорожче і частіше заплутується).")]
        public bool SelfCollision;

        [Header("Струмінь")]
        [Tooltip("Дальність струменя, м.")]
        [Min(0.5f)] public float Range = 10f;

        [Tooltip("Як часто сервер рахує струмінь, с.")]
        [Min(0.02f)] public float TickInterval = 0.1f;

        [Tooltip("Радіус охолодження навколо точки, куди дістав струмінь, м.")]
        [Min(0.1f)] public float CoolingRadius = 1.4f;

        [Tooltip("Охолодження за секунду (інтенсивність вогню 0..1).")]
        [Min(0f)] public float CoolingPerSecond = 1.1f;

        [Tooltip("Скільки води (умовні літри) за секунду падає в калюжу.")]
        [Min(0f)] public float WaterPerSecond = 2f;

        [Tooltip("Швидкість крапель біля наконечника, м/с (як у частинок струменя HoseJet).")]
        [Min(0.5f)] public float StreamSpeed = 17f;

        [Tooltip("Розкид крапель поперек струменя, м/с.")]
        [Min(0f)] public float StreamSpread = 0.5f;

        [Tooltip("Вода проводить струм: гасіння електричного вогню чи води під струмом може вдарити.")]
        public bool ConductsElectricity = true;

        [Header("Напір")]
        [Tooltip("За скільки секунд безперервного струменя смуга напору заповнюється.")]
        [Min(0.1f)] public float PressureFillSeconds = 5f;

        [Tooltip("За скільки секунд повна смуга спадає до нуля (наконечник закритий або допомагають).")]
        [Min(0.1f)] public float PressureDecaySeconds = 2.5f;

        [Tooltip("Після повної смуги контроль повертається, коли напір спаде до цього рівня.")]
        [Range(0f, 0.99f)] public float ControlRegainLevel = 0.6f;

        [Header("Шланг переміг")]
        [Tooltip("Як часто сервер подовжує нокдаун (і підкидає), поки смуга повна, с.")]
        [Min(0.1f)] public float FlingInterval = 0.7f;

        [Tooltip("Підкидання вгору при кожному подовженні, м/с. Волочить тіло власник (сили — нижче).")]
        [Min(0f)] public float FlingImpulse = 1.5f;

        [Tooltip("Скільки секунд гравець лежить після кидка (продовжується наступним кидком).")]
        [Min(0.1f)] public float FlingKnockSeconds = 1.2f;

        [Header("Допомога товариша")]
        [Tooltip("Помічник має стояти не далі, м.")]
        [Min(0.5f)] public float HelpRange = 2.5f;

        [Header("Відпущений шланг")]
        [Tooltip("Реактивна сила струменя на відпущений шланг, Н.")]
        [Min(0f)] public float LooseThrust = 150f;

        [Tooltip("Випадкове смикання відпущеного шланга, Н.")]
        [Min(0f)] public float LooseJitter = 60f;

        [Tooltip("Крутний момент, що хльоще наконечником з боку в бік, Н·м (при повному напорі).")]
        [Min(0f)] public float LooseWhipTorque = 80f;

        [Tooltip("Як швидко змінюється напрям хльостання, разів за секунду.")]
        [Min(0.05f)] public float LooseWhipFrequency = 0.8f;

        [Tooltip("Підкидання наконечника при повному напорі, Н (шланг злітає й гупає об землю).")]
        [Min(0f)] public float LooseLift = 70f;

        [Tooltip("Найбільша кутова швидкість відпущеного шланга, рад/с.")]
        [Min(1f)] public float LooseMaxAngularVelocity = 22f;

        [Header("Ривки відпущеного шланга")]
        [Tooltip("Різкий ривок наконечника, Н·м (при повному напорі).")]
        [Min(0f)] public float LooseYankTorque = 220f;

        [Tooltip("Поріг шуму для ривка 0..1: вище — рідше.")]
        [Range(0f, 0.99f)] public float LooseYankThreshold = 0.68f;

        [Tooltip("Як часто «пробує» смикнути, разів за секунду.")]
        [Min(0.05f)] public float LooseYankFrequency = 1.6f;

        [Tooltip("Обертання шланга навколо власної осі, Н·м.")]
        [Min(0f)] public float LooseRollTorque = 12f;

        [Header("Напір у руках: наконечник (кути — градуси)")]
        [Tooltip("Реакція струменя: прискорення гравця проти наконечника при повному напорі, м/с².")]
        [Min(0f)] public float ReactionAcceleration = 9f;

        [Tooltip("Частка реакції при нульовому напорі (вода вже йде).")]
        [Range(0f, 1f)] public float RecoilBase = 0.25f;

        [Tooltip("Плавне розгойдування наконечника при повному напорі, °/с².")]
        [Min(0f)] public float NozzleWobbleTorque = 900f;

        [Tooltip("Як швидко змінюється напрям розгойдування, разів за секунду.")]
        [Min(0.05f)] public float NozzleWobbleFrequency = 0.9f;

        [Tooltip("Різкий ривок наконечника при повному напорі, °/с².")]
        [Min(0f)] public float NozzleYankTorque = 5000f;

        [Tooltip("Поріг шуму для ривка 0..1: вище — рідше.")]
        [Range(0f, 0.99f)] public float NozzleYankThreshold = 0.7f;

        [Tooltip("Як часто «пробує» смикнути, разів за секунду.")]
        [Min(0.05f)] public float NozzleYankFrequency = 1.3f;

        [Tooltip("Наконечник задирає вгору при повному напорі, °/с².")]
        [Min(0f)] public float NozzleRiseTorque = 250f;

        [Tooltip("Як міцно руки тримають наконечник при нульовому напорі, 1/с².")]
        [Min(1f)] public float NozzleHoldStiffness = 70f;

        [Tooltip("Частка хватки при повному напорі (менше — більше мотає).")]
        [Range(0.05f, 1f)] public float NozzleMinGrip = 0.25f;

        [Tooltip("Загасання хватки (1 — без коливань, менше — пружинить).")]
        [Range(0.05f, 2f)] public float NozzleDamping = 0.45f;

        [Tooltip("Найбільше відхилення наконечника від прицілу.")]
        [Range(1f, 90f)] public float NozzleMaxAngle = 50f;

        [Tooltip("Наскільки камеру тягне за наконечником (0 — не тягне, 1 — повністю).")]
        [Range(0f, 1f)] public float LookCoupling = 0.7f;

        [Tooltip("Тремтіння камери, поки ллєш: при нульовому і повному напорі (0..1).")]
        public Vector2 HoldShake = new(0.08f, 0.3f);

        [Tooltip("Додатковий трус від ривка наконечника (0..1).")]
        [Range(0f, 1f)] public float YankShake = 0.5f;

        [Header("Шланг переміг: волочить гравця")]
        [Tooltip("Прискорення тіла від наконечника, що хльоще, м/с².")]
        [Min(0f)] public float OverpowerAcceleration = 22f;

        [Tooltip("Підкидання тіла, м/с² (на піку шуму).")]
        [Min(0f)] public float OverpowerLift = 10f;

        [Tooltip("Як швидко хльоще з боку в бік, разів за секунду.")]
        [Min(0.05f)] public float OverpowerWhipFrequency = 0.6f;

        [Tooltip("Рукав тягне назад, коли тіло далі за довжину, м/с² на метр.")]
        [Min(0f)] public float LeashSpring = 30f;
        [Tooltip("Запас рукава, коли він зачепився за кут, м: зачеп не смикає гравця одразу.")]
        [Min(0f)] public float LeashSlack = 1.5f;

        [Header("Розрив гідранта")]
        [Tooltip("Шанс розриву за секунду, поки вентиль гідранта відкритий (0.005 = 0.5%/с).")]
        [Range(0f, 1f)] public float BurstChancePerSecond = 0.005f;

        [Tooltip("Вибух відкидає гравців у цьому радіусі, м.")]
        [Min(0f)] public float BlastRadius = 3f;

        [Tooltip("Сила вибуху (зміна швидкості), м/с.")]
        [Min(0f)] public float BlastImpulse = 9f;

        [Min(0.1f)] public float BlastKnockSeconds = 2f;

        [Header("Гейзер")]
        [Tooltip("Над гідрантом у цьому радіусі гравця підкидає, м.")]
        [Min(0.1f)] public float GeyserRadius = 0.8f;

        [Tooltip("Висота стовпа, м (до неї гравця ще підкидає).")]
        [Min(0.5f)] public float GeyserHeight = 6f;

        [Tooltip("Сила підкидання вгору, м/с.")]
        [Min(0f)] public float GeyserLiftImpulse = 11f;

        [Min(0.1f)] public float GeyserKnockSeconds = 1.5f;

        [Tooltip("Бризки гасять вогонь у цьому радіусі, м.")]
        [Min(0f)] public float GeyserCoolingRadius = 2.5f;

        [Min(0f)] public float GeyserCoolingPerSecond = 0.6f;

        [Tooltip("Вода в калюжу довкола, л/с.")]
        [Min(0f)] public float GeyserWaterPerSecond = 3f;

        [Tooltip("Наскільки далеко від гідранта падає вода, м.")]
        [Min(0f)] public float GeyserSplashRadius = 2.5f;

        [Tooltip("Швидкість крапель гейзера вгору, м/с (як у частинок HydrantGeyser).")]
        [Min(0.5f)] public float GeyserLaunchSpeed = 12f;

        [Header("Відкритий патрубок (шланг від'єднали, вентиль відкритий)")]
        [Min(0.5f)] public float OutletRange = 6f;

        [Min(0.1f)] public float OutletCoolingRadius = 1f;

        [Min(0f)] public float OutletCoolingPerSecond = 0.7f;

        [Min(0f)] public float OutletWaterPerSecond = 2f;

        [Tooltip("Швидкість крапель з патрубка, м/с (частинки — той самий HoseJet).")]
        [Min(0.5f)] public float OutletStreamSpeed = 17f;

        [Tooltip("Гравця в струмені ближче за це збиває, м.")]
        [Min(0f)] public float OutletKnockRange = 2f;

        [Min(0f)] public float OutletKnockImpulse = 6f;

        [Min(0.1f)] public float OutletKnockSeconds = 1.2f;

        [Header("Гідрант / патрубок — спільне")]
        [Tooltip("Як часто сервер рахує патрубок і гейзер, с.")]
        [Min(0.02f)] public float ConnectorTickInterval = 0.1f;

        [Tooltip("Як часто одного гравця може збити гейзер чи струмінь патрубка, с.")]
        [Min(0.1f)] public float WaterKnockCooldown = 1.5f;
    }
}

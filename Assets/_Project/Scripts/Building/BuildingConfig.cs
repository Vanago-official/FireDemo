using UnityEngine;

namespace FireDemo.Building
{
    /// <summary>Налаштування механік поверхів (Ansul, обвал, дошки, балки, аптечки, кооп-гідранти).</summary>
    [CreateAssetMenu(fileName = "BuildingConfig", menuName = "FireDemo/Building Config")]
    public sealed class BuildingConfig : ScriptableObject
    {
        [Header("Ansul / спринклери")]
        [Tooltip("Катсцена на натиск важеля (вимкнено — гравець бачить усе сам).")]
        public bool AnsulCutscene;
        [Tooltip("Від натиску важеля до старту спринклерів, с (час на катсцену).")]
        [Min(0f)] public float SprinklerDelay = 2f;
        [Tooltip("Скільки ллють спринклери, с.")]
        [Min(0.5f)] public float SprinklerDuration = 9f;
        [Tooltip("Рідини з однієї головки за секунду (струмінь шланга — 4).")]
        [Min(0f)] public float SprinklerWaterPerSecond = 1.1f;
        [Tooltip("Швидкість крапель униз, м/с.")]
        [Min(0f)] public float SprinklerDropSpeed = 3f;
        [Tooltip("Охолодження за секунду в точках сітки поверху.")]
        [Min(0f)] public float SprinklerCoolingPerSecond = 2.5f;
        [Tooltip("Крок сітки охолодження поверху, м.")]
        [Min(0.5f)] public float SprinklerCoolingStep = 2f;
        [Tooltip("Як часто сервер ллє воду й охолоджує, с.")]
        [Min(0.05f)] public float SprinklerTick = 0.25f;

        [Header("Калюжі Ansul у вузьких місцях")]
        [Tooltip("За скільки секунд калюжа розтікається до повного розміру.")]
        [Min(0.1f)] public float PoolSpreadSeconds = 3.5f;
        [Tooltip("Крок точок води всередині плями, м (менше — рівніша, дорожче).")]
        [Min(0.1f)] public float PoolSplatStep = 0.3f;
        [Tooltip("Об'єм води в кожній точці (товщина калюжі в шейдері).")]
        [Min(0.001f)] public float PoolSplatVolume = 0.25f;
        [Tooltip("Ноги не вище підлоги + цього — гравець у калюжі, м.")]
        [Min(0f)] public float PoolShockHeight = 0.35f;
        [Tooltip("Запас за краєм плями, у частках радіуса (б'є трохи раніше за край).")]
        [Min(0f)] public float PoolShockMargin = 0.05f;

        [Header("Обвал стелі")]
        [Tooltip("Катсцена обвалу (вимкнено — гравець бачить обвал сам).")]
        public bool CollapseCutscene;
        [Tooltip("Скільки падають уламки зі стелі, с.")]
        [Min(0.1f)] public float CollapseFallSeconds = 0.55f;
        [Tooltip("Ударів сокирою на одну дошку завалу.")]
        [Min(1)] public int RubbleHits = 1;
        [Tooltip("Поштовх гравців, що стояли під обвалом, Н·с.")]
        [Min(0f)] public float CollapseKnockImpulse = 6f;
        [Min(0f)] public float CollapseKnockSeconds = 1.2f;
        [Tooltip("Як далеко від балки може стояти той, хто її тримає, м.")]
        [Min(1f)] public float BeamHoldReach = 3.2f;
        [Tooltip("На скільки балка піднімається, коли її тримають, м.")]
        [Min(0f)] public float BeamLift = 0.25f;
        [Tooltip("Запас заглушки завалу за крайніми цілими дошками вздовж коридору, м (заглушка стискається до них).")]
        [Min(0f)] public float BlockerPadding = 0.05f;
        [Tooltip("Обвал і тоді, коли гравець став на дошки в стелі згори (з поверху вище): по них не пройти, м над дошками.")]
        [Min(0.5f)] public float CeilingStandHeight = 2f;

        [Header("Яма під дошки")]
        [Tooltip("Ноги нижче верху слота на стільки (м) — гравець «стоїть у ямі» (на балці, уламках), а не на підлозі.")]
        [Min(0.05f)] public float HoleFloorTolerance = 0.2f;
        [Tooltip("Глибина зони ями під верхом слота, м: нижче — вже падіння на поверх нижче.")]
        [Min(0.3f)] public float HoleDepth = 1.2f;
        [Tooltip("Скільки можна «стояти в ямі», перш ніж зірватися вниз, с (падіння крізь неї коротше).")]
        [Min(0.05f)] public float HoleLingerSeconds = 0.4f;
        [Tooltip("Поштовх униз і вбік, коли гравець зривається в яму, Н·с.")]
        [Min(0f)] public float HoleFallImpulse = 4f;
        [Min(0f)] public float HoleFallSeconds = 1.2f;

        [Header("Дошки")]
        [Tooltip("Ударів сокирою на замкнені двері.")]
        [Min(1)] public int DoorHits = 4;
        [Tooltip("Поштовх із балансувальної балки, якщо щось у руках, Н·с.")]
        [Min(0f)] public float BeamFallImpulse = 5f;
        [Min(0f)] public float BeamFallSeconds = 1.5f;
        [Tooltip("Через скільки секунд після старту раунду прибрати «соло»-дошки в коопі.")]
        [Min(0f)] public float CoopPlankPruneDelay = 1.5f;

        [Header("Аптечка")]
        [Min(0f)] public float MedkitHeal = 60f;

        [Header("Кооп: гідранти")]
        [Tooltip("Через скільки секунд після підключення рукава гідрант вибухає в коопі.")]
        [Min(0f)] public float CoopHydrantBurstDelay = 1.5f;

        [Header("Рація")]
        [Tooltip("Затримка репліки після вимкнення струму, с.")]
        [Min(0f)] public float PowerCutRadioDelay = 0.8f;
    }
}

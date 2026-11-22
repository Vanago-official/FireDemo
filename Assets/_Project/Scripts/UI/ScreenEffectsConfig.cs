using UnityEngine;

namespace FireDemo.UI
{
    /// <summary>Екранні ефекти стану гравця: віньєтка жару, пульс при малому здоров'ї, удар струмом.</summary>
    [CreateAssetMenu(fileName = "ScreenEffectsConfig", menuName = "FireDemo/Screen Effects Config")]
    public sealed class ScreenEffectsConfig : ScriptableObject
    {
        [Header("Базова віньєтка")]
        [Tooltip("Віньєтка без ефектів (як у профілі вигляду).")]
        [Range(0f, 1f)] public float BaseVignette = 0.2f;

        [Header("Жар від вогню")]
        [Tooltip("Віньєтка, коли гравець у вогні (жар = 1).")]
        [Range(0f, 1f)] public float HeatVignette = 0.5f;
        [Tooltip("Жар нижче цього — ефекту ще немає.")]
        [Range(0f, 1f)] public float HeatThreshold = 0.1f;
        [Tooltip("Колір віньєтки жару (темно-помаранчевий).")]
        public Color HeatColor = new(0.35f, 0.1f, 0f);
        [Tooltip("Як швидко віньєтка жару наздоганяє стан, 1/с.")]
        [Min(0.1f)] public float HeatResponse = 3f;

        [Header("Мало здоров'я")]
        [Tooltip("Нижче цієї частки здоров'я з'являється червона віньєтка з пульсом.")]
        [Range(0f, 1f)] public float LowHealthThreshold = 0.4f;
        [Tooltip("Віньєтка на порозі (ледь) і при здоров'ї 0.")]
        [Range(0f, 1f)] public float LowHealthVignetteMin = 0.3f;
        [Range(0f, 1f)] public float LowHealthVignetteMax = 0.45f;
        [Tooltip("Наскільки пульс «вдихає» віньєтку.")]
        [Range(0f, 0.5f)] public float PulseDepth = 0.12f;
        [Tooltip("Пульс на порозі і при здоров'ї 0, ударів/хв.")]
        [Min(10f)] public float PulseBpmMin = 70f;
        [Min(10f)] public float PulseBpmMax = 140f;
        public Color LowHealthColor = new(0.55f, 0f, 0f);

        [Header("Гравець горить")]
        [Tooltip("Віньєтка, поки гравець горить (плюс мерехтіння).")]
        [Range(0f, 1f)] public float BurnVignette = 0.5f;
        [Tooltip("Наскільки мерехтить віньєтка від полум'я.")]
        [Range(0f, 0.3f)] public float BurnFlicker = 0.08f;
        public Color BurnColor = new(0.65f, 0.18f, 0f);
        [Tooltip("Теплий відтінок кадру.")]
        public Color BurnTint = new(1f, 0.88f, 0.74f);
        [Tooltip("Висота язиків полум'я знизу екрана (частка висоти екрана).")]
        [Range(0.05f, 0.6f)] public float FlameHeight = 0.24f;
        [Tooltip("Як швидко полум'я на екрані з'являється й гасне, 1/с.")]
        [Min(0.1f)] public float BurnFade = 4f;

        [Header("Удар струмом")]
        [Tooltip("Спалах експозиції в момент удару (EV).")]
        [Min(0f)] public float ShockFlashExposure = 1.5f;
        [Tooltip("Як швидко гасне спалах, 1/с.")]
        [Min(0.1f)] public float ShockFlashDecay = 6f;
        [Tooltip("Відтінок кадру під час удару.")]
        public Color ShockTint = new(0.75f, 0.85f, 1f);
        public Color ShockVignetteColor = new(0.05f, 0.1f, 0.35f);
        [Range(0f, 1f)] public float ShockVignette = 0.45f;
        [Tooltip("Як часто перемальовуються блискавки на екрані, с.")]
        [Min(0.01f)] public float LightningRefresh = 0.06f;
        [Tooltip("Скільки блискавок одночасно.")]
        [Range(1, 8)] public int LightningBolts = 5;
        [Tooltip("Ймовірність, що в цьому «кадрі» блискавок видно (мерехтіння).")]
        [Range(0f, 1f)] public float LightningFlicker = 0.75f;
    }
}

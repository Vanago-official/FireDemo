using UnityEngine;

namespace FireDemo.UI
{
    /// <summary>Числа анімації пожежника в головному меню (цикл «затяжка — видих — озирнутися»).</summary>
    [CreateAssetMenu(fileName = "MenuFirefighterConfig", menuName = "FireDemo/Menu Firefighter Config")]
    public sealed class MenuFirefighterConfig : ScriptableObject
    {
        [Header("Цикл, с")]
        [Tooltip("Довжина одного циклу.")]
        [Min(1f)] public float CyclePeriod = 7f;
        [Tooltip("Коли рука починає підніматися до рота.")]
        [Min(0f)] public float RaiseStart = 0.8f;
        [Min(0.05f)] public float RaiseDuration = 0.7f;
        [Tooltip("Скільки триває затяжка (рука біля рота, вогник розгорається).")]
        [Min(0.05f)] public float DragDuration = 1.1f;
        [Min(0.05f)] public float LowerDuration = 0.7f;
        [Tooltip("Скільки триває видих диму.")]
        [Min(0.05f)] public float ExhaleDuration = 1.4f;

        [Header("Озирнутися й постукати чоботом")]
        [Tooltip("Початок паузи після видиху: озирається або постукує чоботом.")]
        [Min(0f)] public float IdleStart = 4.6f;
        [Min(0.1f)] public float IdleDuration = 2f;
        [Tooltip("Кут, на який голова повертається вбік, градуси.")]
        [Range(0f, 60f)] public float LookAngle = 30f;
        [Tooltip("Частота постукування, Гц.")]
        [Min(0.1f)] public float TapFrequency = 3f;
        [Tooltip("Висота підйому носка, м.")]
        [Min(0f)] public float TapLift = 0.06f;

        [Header("Поза")]
        [Tooltip("Період дихання, с.")]
        [Min(0.5f)] public float BreathPeriod = 3.4f;
        [Tooltip("Амплітуда дихання (підйом тулуба), м.")]
        [Min(0f)] public float BreathAmount = 0.012f;
        [Tooltip("Нахил голови вгору під час видиху, градуси.")]
        [Range(0f, 40f)] public float ExhaleHeadTilt = 16f;

        [Header("Дим і вогник")]
        [Tooltip("Частинок диму за секунду на піку видиху.")]
        [Min(0f)] public float ExhaleRate = 36f;
        public Color TipIdle = new(0.55f, 0.12f, 0.05f);
        public Color TipHot = new(1f, 0.62f, 0.15f);
    }
}

namespace FireDemo.Tools
{
    /// <summary>
    /// Інструмент зі смугою під прицілом (напір шланга тощо). Реалізується разом з <see cref="ITool"/>;
    /// читається на будь-якій машині (зі стану NetworkVariable).
    /// </summary>
    public interface IToolGauge
    {
        /// <summary>true — показати смугу зі значенням <paramref name="value"/> (0..1).</summary>
        bool TryGetGauge(out float value);
    }

    /// <summary>
    /// Інструмент, якому потрібен свіжий приціл і без затиснутої кнопки (наконечник шланга
    /// відкривається кліком і лишається відкритим). Читається власником.
    /// </summary>
    public interface IContinuousAimTool
    {
        bool WantsAim { get; }
    }
}

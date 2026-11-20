namespace FireDemo.Interaction
{
    /// <summary>
    /// Компонент гравця, який займає руки не предметом (наприклад, несе товариша).
    /// Поки <see cref="HandsBlocked"/>, <see cref="PlayerInteractor"/> не дає нічого підібрати чи нести.
    /// </summary>
    public interface IHandsBlocker
    {
        bool HandsBlocked { get; }
    }
}

namespace FireDemo.Core
{
    /// <summary>
    /// Екранні ефекти локального гравця, які запускають події інших систем (удар струмом тощо).
    /// Постійні ефекти (жар, мало здоров'я) реалізація читає сама з <see cref="ILocalPlayerStatus"/>.
    /// Реєструється в <see cref="GameContext.ScreenEffects"/>; викликати лише на машині цього гравця.
    /// </summary>
    public interface IScreenEffects
    {
        /// <summary>Локального гравця вдарило струмом: блискавки по екрану й спалах на <paramref name="seconds"/> с.</summary>
        void Shock(float seconds);

        /// <summary>Ефект зараз видно (віньєтка, відтінок): камері потрібна пост-обробка, навіть якщо її вимкнено в графіці.</summary>
        bool NeedsPostProcessing { get; }
    }
}

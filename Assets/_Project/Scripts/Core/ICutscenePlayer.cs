namespace FireDemo.Core
{
    /// <summary>
    /// Програвач коротких катсцен посеред гри (обвал стелі, спрацювання Ansul, влучання шахеда, фінал).
    /// Катсцени описані в бібліотеці за рядковим id; кожна машина грає її сама за серверним часом.
    /// Реалізує модуль Mission і кладе себе в <see cref="GameContext.Cutscenes"/>.
    /// </summary>
    public interface ICutscenePlayer
    {
        /// <summary>[Server] Запустити катсцену за id для всіх. Невідомий id — помилка в Console, нічого не грає.</summary>
        void PlayServer(string cutsceneId);
        /// <summary>Чи грає зараз якась катсцена (на цій машині).</summary>
        bool IsPlaying { get; }
        /// <summary>Id катсцени, що грає зараз (null — жодна).</summary>
        string CurrentId { get; }
    }
}

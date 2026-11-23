namespace FireDemo.Core
{
    public enum GameState : byte
    {
        Lobby,
        Playing,
        Results,
    }

    /// <summary>Чим закінчився раунд. Перемогу/поразку задають фічі через EndRound.</summary>
    public enum RoundOutcome : byte
    {
        None,
        Victory,
        Defeat,
        TimeUp,
    }

    /// <summary>
    /// Ігровий цикл Lobby → Playing → Results → Lobby. Чиста логіка: час передається
    /// ззовні (на сервері — серверний час NGO).
    /// </summary>
    public sealed class GameStateMachine
    {
        readonly double _roundDuration;
        readonly double _resultsDuration;

        public GameState State { get; private set; } = GameState.Lobby;
        public RoundOutcome Outcome { get; private set; } = RoundOutcome.None;

        /// <summary>Коли закінчиться поточний стан. Для лобі — нескінченність.</summary>
        public double StateEndTime { get; private set; } = double.PositiveInfinity;

        public GameStateMachine(double roundDuration, double resultsDuration)
        {
            _roundDuration = roundDuration > 0 ? roundDuration : 1;
            _resultsDuration = resultsDuration > 0 ? resultsDuration : 1;
        }

        /// <summary>Лобі → гра. Інакше нічого не робить.</summary>
        public bool TryStartRound(double now)
        {
            if (State != GameState.Lobby) return false;
            State = GameState.Playing;
            Outcome = RoundOutcome.None;
            StateEndTime = now + _roundDuration;
            return true;
        }

        /// <summary>Гра → результати з вказаним підсумком.</summary>
        public bool TryEndRound(RoundOutcome outcome, double now)
        {
            if (State != GameState.Playing || outcome == RoundOutcome.None) return false;
            State = GameState.Results;
            Outcome = outcome;
            StateEndTime = now + _resultsDuration;
            return true;
        }

        /// <summary>
        /// Почати раунд заново з будь-якого стану (поразка в місії): стан — гра, підсумку немає, час — новий.
        /// </summary>
        public void Restart(double now)
        {
            State = GameState.Playing;
            Outcome = RoundOutcome.None;
            StateEndTime = now + _roundDuration;
        }

        /// <summary>
        /// Посунути кінець раунду на <paramref name="seconds"/> (від'ємне — раніше). Лише під час гри.
        /// Напр., вступна катсцена не з'їдає час раунду.
        /// </summary>
        public bool TryExtendRound(double seconds)
        {
            if (State != GameState.Playing) return false;
            StateEndTime += seconds;
            return true;
        }

        /// <summary>
        /// Перевіряє таймери. Повертає <c>true</c>, якщо стан змінився.
        /// </summary>
        public bool Tick(double now)
        {
            if (now < StateEndTime) return false;

            switch (State)
            {
                case GameState.Playing:
                    return TryEndRound(RoundOutcome.TimeUp, now);
                case GameState.Results:
                    State = GameState.Lobby;
                    Outcome = RoundOutcome.None;
                    StateEndTime = double.PositiveInfinity;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Скільки секунд лишилось у поточному стані (0, якщо час минув; ∞ у лобі).</summary>
        public double Remaining(double now) => RemainingUntil(StateEndTime, now);

        public static double RemainingUntil(double endTime, double now) =>
            endTime > now ? endTime - now : 0;
    }
}

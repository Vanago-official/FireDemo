namespace FireDemo.Core
{
    /// <summary>
    /// Активні чити гравця (компонент на префабі гравця). Читає сервер: здоров'я — безсмертя,
    /// ламке — злам з одного удару. Так модулі Health і Axe не залежать від модуля Cheats.
    /// </summary>
    public interface IPlayerCheats
    {
        /// <summary>Гравця не ранить, не збиває з ніг і не підпалює.</summary>
        bool Immortal { get; }

        /// <summary>Двері, вікна й інше ламке ламаються з одного удару цього гравця.</summary>
        bool OneHitBreak { get; }
    }
}

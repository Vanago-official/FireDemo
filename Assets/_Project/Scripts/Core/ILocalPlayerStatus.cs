namespace FireDemo.Core
{
    /// <summary>
    /// Стан локального гравця для HUD: здоров'я, захист костюма, повідомлення.
    /// Реалізує компонент здоров'я на власнику і реєструє себе в <see cref="GameContext.LocalStatus"/>.
    /// </summary>
    public interface ILocalPlayerStatus
    {
        /// <summary>Здоров'я 0..1.</summary>
        float Health01 { get; }

        /// <summary>Захист костюма від вогню 0..1.</summary>
        float Protection01 { get; }

        /// <summary>Повідомлення по центру екрана ("You're down…"), або порожньо.</summary>
        string Message { get; }
    }
}

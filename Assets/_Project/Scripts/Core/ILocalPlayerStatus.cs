namespace FireDemo.Core
{
    /// <summary>
    /// Стан локального гравця для HUD: здоров'я, захист костюма, жар, повідомлення.
    /// Реалізує компонент здоров'я на власнику і реєструє себе в <see cref="GameContext.LocalStatus"/>.
    /// </summary>
    public interface ILocalPlayerStatus
    {
        /// <summary>Здоров'я 0..1.</summary>
        float Health01 { get; }

        /// <summary>Захист костюма від вогню 0..1.</summary>
        float Protection01 { get; }

        /// <summary>Жар від вогню поруч 0..1 (1 — у вогні або сам горить).</summary>
        float Heat01 { get; }

        /// <summary>Гравець горить (полум'я на ньому самому).</summary>
        bool Burning { get; }

        /// <summary>Повідомлення по центру екрана ("You're down…"), або порожньо.</summary>
        string Message { get; }

        /// <summary>Скільки разів гравець падав без сил за раунд (лічильник смертей).</summary>
        int Deaths { get; }
    }
}

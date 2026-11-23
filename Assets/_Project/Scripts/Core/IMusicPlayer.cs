namespace FireDemo.Core
{
    /// <summary>Музичний трек.</summary>
    public enum MusicTrack : byte
    {
        None,
        /// <summary>Спокійний ambient головного меню.</summary>
        MenuAmbient,
        /// <summary>Енергійний трек гри (після вступу).</summary>
        Action,
        /// <summary>Напружений трек спуску під шахедами.</summary>
        Tension,
        /// <summary>Фінал: відбій тривоги.</summary>
        Victory,
    }

    /// <summary>Музика цієї машини (2D, з плавним переходом). Реалізує модуль Audio; <see cref="GameContext.Music"/>.</summary>
    public interface IMusicPlayer
    {
        /// <summary>Перейти на трек за <paramref name="fadeSeconds"/> с (None — тиша).</summary>
        void Play(MusicTrack track, float fadeSeconds = 1.5f);
        MusicTrack Current { get; }
    }

    /// <summary>Субтитри реплік (локально на машині). Реалізує модуль UI; <see cref="GameContext.Subtitles"/>.</summary>
    public interface ISubtitles
    {
        /// <summary>Показати репліку: «<paramref name="speaker"/>: <paramref name="text"/>» на <paramref name="seconds"/> с.</summary>
        void Show(string speaker, string text, float seconds);
    }
}

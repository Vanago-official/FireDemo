namespace FireDemo.Core
{
    /// <summary>Етап місії (сюжет будинку).</summary>
    public enum MissionStage : byte
    {
        /// <summary>Лобі або раунд ще не почався.</summary>
        None,
        /// <summary>Вступ: натовп, ракета, вибух.</summary>
        Intro,
        /// <summary>Гравці проходять поверхи 1–5 і дах.</summary>
        Floors,
        /// <summary>Кіт у руках: спуск під шахедами з таймером.</summary>
        Escape,
        /// <summary>Поразка: шахед влучив у поверх з гравцем, далі перемотка.</summary>
        GameOver,
        /// <summary>Перемога: кіт у швидкій, фінальна катсцена.</summary>
        Ending,
    }

    /// <summary>
    /// Стан місії для фіч і UI. Реалізує модуль Mission (мережевий стан), кожна машина читає локально.
    /// </summary>
    public interface IMissionState
    {
        /// <summary>Кооп-варіант поверхів (зафіксовано на старті раунду: гравців більше одного).</summary>
        bool IsCoop { get; }
        MissionStage Stage { get; }

        /// <summary>
        /// [Server] Усі гравці лежать. Місія показує поразку сама (GAME OVER, далі перемотка до чекпойнта
        /// або рестарт раунду) — true. false — місія не активна, поразку оформлює ігровий цикл.
        /// </summary>
        bool HandleTeamDown();
    }
}

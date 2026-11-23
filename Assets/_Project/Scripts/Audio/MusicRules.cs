using FireDemo.Core;
using UnityEngine;

namespace FireDemo.Audio
{
    /// <summary>
    /// Чиста логіка музики: який трек вмикати автоматично (меню / вхід у гру / повернення в лобі)
    /// і крок кросфейду між двома джерелами.
    /// </summary>
    public static class MusicRules
    {
        /// <summary>
        /// Автоматичний трек за зміною стану сесії. null — нічого не міняти (трек керує сценарій).
        /// Без сесії — ambient меню; щойно сесія почалась або раунд повернувся в лобі — тиша
        /// (вступ раунду сам увімкне енергійний трек, коли віддасть керування).
        /// </summary>
        public static MusicTrack? AutoTrack(bool wasRunning, bool running, GameState? previousState, GameState? state)
        {
            if (!running) return wasRunning ? MusicTrack.MenuAmbient : (MusicTrack?)null;
            if (!wasRunning) return MusicTrack.None;
            if (state == GameState.Lobby && previousState != null && previousState != GameState.Lobby) return MusicTrack.None;
            return null;
        }

        /// <summary>
        /// Крок кросфейду: гучність нового джерела росте до 1, старого — падає до 0 за <paramref name="fadeSeconds"/> с.
        /// </summary>
        public static (float incoming, float outgoing) Crossfade(float incoming, float outgoing, float dt, float fadeSeconds)
        {
            float step = fadeSeconds <= 0.0001f ? 1f : dt / fadeSeconds;
            return (Mathf.Clamp01(incoming + step), Mathf.Clamp01(outgoing - step));
        }
    }
}

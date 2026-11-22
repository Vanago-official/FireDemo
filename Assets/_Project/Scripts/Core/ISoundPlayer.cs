using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Core
{
    /// <summary>
    /// Програвач звуків машини. Лише локально: кожна машина грає звук сама зі стану чи RPC, як і VFX.
    /// Береться з <see cref="GameContext.Sounds"/>; там може бути null (звуку немає в сцені) — тоді мовчимо.
    /// </summary>
    public interface ISoundPlayer
    {
        /// <summary>Разовий звук у точці світу. volume і pitch множать значення з бібліотеки.</summary>
        void Play(SoundId id, Vector3 position, float volume = 1f, float pitch = 1f);

        /// <summary>Разовий звук без позиції (UI, звук «у голові» гравця).</summary>
        void Play2D(SoundId id, float volume = 1f);

        /// <summary>
        /// Зациклений звук, що їде за target (null — стоїть у точці виклику, рухай його через <see cref="ISoundLoop.Position"/>).
        /// Починає з гучністю 0 — задай <see cref="ISoundLoop.Volume"/>. Обов'язково <see cref="ISoundLoop.Release"/>.
        /// </summary>
        ISoundLoop StartLoop(SoundId id, Transform target);
    }

    /// <summary>Зациклений звук. Гучність і висота плавно наздоганяють задані значення.</summary>
    public interface ISoundLoop
    {
        /// <summary>Цільова гучність 0..1 (множник до бібліотеки). 0 — тиша.</summary>
        float Volume { get; set; }

        /// <summary>Цільовий множник висоти тону.</summary>
        float Pitch { get; set; }

        /// <summary>Позиція у світі, якщо петля не прив'язана до Transform.</summary>
        Vector3 Position { get; set; }

        /// <summary>Повернути джерело в пул (звук плавно згасає).</summary>
        void Release();
    }

    /// <summary>Зручності для фіч: безпечні виклики, коли програвача немає.</summary>
    public static class SoundPlayerExtensions
    {
        public static ISoundLoop StartLoopOrNull(this ISoundPlayer player, SoundId id, Transform target) =>
            player != null ? player.StartLoop(id, target) : null;

        /// <summary>Програвач цієї машини для мережевого об'єкта (через GameContext на NetworkManager) або null.</summary>
        public static ISoundPlayer Sounds(this NetworkBehaviour behaviour)
        {
            var manager = behaviour.NetworkManager;
            if (manager == null) return null;
            var context = manager.GetComponent<GameContext>();
            return context != null ? context.Sounds : null;
        }

        /// <summary>Разовий звук через програвач мережевого об'єкта (мовчить, якщо програвача немає).</summary>
        public static void PlaySound(this NetworkBehaviour behaviour, SoundId id, Vector3 position, float volume = 1f, float pitch = 1f) =>
            behaviour.Sounds()?.Play(id, position, volume, pitch);
    }
}

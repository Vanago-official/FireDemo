using System;
using System.Collections.Generic;
using FireDemo.Core;
using UnityEngine;

namespace FireDemo.Audio
{
    /// <summary>Параметри одного звуку бібліотеки.</summary>
    [Serializable]
    public sealed class SoundEntry
    {
        public SoundId Id;
        [Tooltip("Варіанти кліпу. Грається випадковий, без повтору попереднього.")]
        public AudioClip[] Clips = new AudioClip[0];
        [Range(0f, 1f)] public float Volume = 1f;
        [Tooltip("Випадковий множник висоти тону (min, max).")]
        public Vector2 Pitch = new(0.95f, 1.05f);
        [Tooltip("0 — 2D (UI, «у голові»), 1 — повністю 3D.")]
        [Range(0f, 1f)] public float Spatial = 1f;
        [Tooltip("Далі цієї відстані звук не чути і не грається, м.")]
        public float MaxDistance = 30f;
        [Tooltip("Цей самий звук не частіше, ніж раз на стільки секунд (захист від «кулемета» при пачці подій).")]
        public float Cooldown = 0.04f;
        [Tooltip("0 — найважливіший. Важливіший звук може забрати голос у менш важливого.")]
        [Range(0, 255)] public int Priority = 128;
    }

    /// <summary>
    /// Бібліотека звуків: <see cref="SoundId"/> → кліпи й параметри, плюс налаштування пулу голосів.
    /// Збирає <c>AudioBuilder</c> із кліпів <c>Audio/</c> (меню FireDemo/Setup/Build Audio).
    /// </summary>
    [CreateAssetMenu(menuName = "FireDemo/Sound Library", fileName = "SoundLibrary")]
    public sealed class SoundLibrary : ScriptableObject
    {
        [Tooltip("Одночасних разових звуків (голосів) на машину.")]
        [Min(4)] public int OneShotVoices = 24;
        [Tooltip("Джерел для петель (горіння, струмені, гудіння) — створюються наперед, за потреби пул росте до x2.")]
        [Min(2)] public int LoopVoices = 16;
        [Tooltip("Швидкість, з якою гучність петлі наздоганяє ціль, 1/с.")]
        public float LoopVolumeRate = 4f;
        [Tooltip("Швидкість, з якою висота тону петлі наздоганяє ціль, 1/с.")]
        public float LoopPitchRate = 3f;
        [Tooltip("Загальна гучність ефектів (множник до кожного звуку).")]
        [Range(0f, 1f)] public float MasterVolume = 1f;

        public List<SoundEntry> Entries = new();

        Dictionary<SoundId, SoundEntry> _lookup;

        public SoundEntry Get(SoundId id)
        {
            if (_lookup == null || _lookup.Count != Entries.Count)
            {
                _lookup = new Dictionary<SoundId, SoundEntry>(Entries.Count);
                foreach (var e in Entries)
                {
                    if (e != null) _lookup[e.Id] = e;
                }
            }
            return _lookup.TryGetValue(id, out var entry) ? entry : null;
        }

        void OnValidate() => _lookup = null;
    }
}

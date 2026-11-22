using FireDemo.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FireDemo.Audio
{
    /// <summary>
    /// Звуки інтерфейсу: клік кнопок і перемикачів, тихий «тік» при наведенні. На старті сам знаходить
    /// усі <see cref="Selectable"/> під своїм об'єктом (Canvas), тож нові кнопки меню звучать без налаштування.
    /// </summary>
    public sealed class UiAudio : MonoBehaviour
    {
        [SerializeField] GameContext _context;

        void Start()
        {
            foreach (var selectable in GetComponentsInChildren<Selectable>(true))
            {
                if (selectable.GetComponent<UiAudioHover>() == null)
                    selectable.gameObject.AddComponent<UiAudioHover>().Init(this);
                switch (selectable)
                {
                    case Button button:
                        button.onClick.AddListener(Click);
                        break;
                    case Toggle toggle:
                        toggle.onValueChanged.AddListener(_ => Click());
                        break;
                }
            }
        }

        void Click() => Play(SoundId.UiClick);

        internal void Play(SoundId id)
        {
            var sounds = _context != null ? _context.Sounds : null;
            sounds?.Play2D(id);
        }
    }
}

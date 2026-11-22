using FireDemo.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FireDemo.Audio
{
    /// <summary>Наведення на елемент інтерфейсу — тихий звук (додає <see cref="UiAudio"/>).</summary>
    public sealed class UiAudioHover : MonoBehaviour, IPointerEnterHandler
    {
        UiAudio _owner;
        Selectable _selectable;

        internal void Init(UiAudio owner)
        {
            _owner = owner;
            _selectable = GetComponent<Selectable>();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_owner != null && _selectable != null && _selectable.IsInteractable()) _owner.Play(SoundId.UiHover);
        }
    }
}

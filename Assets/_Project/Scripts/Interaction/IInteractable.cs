using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>Хто і звідки взаємодіє (сервер знає позицію очей гравця).</summary>
    public struct InteractionContext
    {
        public ulong ClientId;
        public Vector3 EyePosition;
    }

    /// <summary>
    /// Об'єкт світу, з яким взаємодіють на E: двері, вікна, шафки, вимикачі.
    /// Реалізується NetworkBehaviour-ом; <see cref="Interact"/> викликається лише на сервері.
    /// </summary>
    public interface IInteractable
    {
        /// <summary>Текст дії для HUD без клавіші, напр. "Open door".</summary>
        string Prompt { get; }

        bool CanInteract { get; }

        /// <summary>[Server] Виконати взаємодію від імені гравця.</summary>
        void Interact(InteractionContext context);
    }
}

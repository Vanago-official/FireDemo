namespace FireDemo.Interaction
{
    /// <summary>
    /// Позначка компонента, чий об'єкт обводиться контуром під прицілом, навіть якщо він не <see cref="IInteractable"/>,
    /// <see cref="PickupItem"/> чи <see cref="IGrabbable"/> (дошки, що рубаються сокирою, NPC тощо).
    /// </summary>
    public interface IOutlineTarget
    {
        /// <summary>Чи обводити зараз (напр. зламана дошка — ні).</summary>
        bool OutlineEnabled { get; }
    }
}

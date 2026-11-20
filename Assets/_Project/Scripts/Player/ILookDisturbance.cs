namespace FireDemo.Player
{
    /// <summary>
    /// Компонент гравця, що збиває приціл (наконечник шланга під напором тягне руки).
    /// <see cref="PlayerController"/> власника додає зсув до погляду кожен кадр.
    /// </summary>
    public interface ILookDisturbance
    {
        /// <summary>Зсув погляду за кадр: x — yaw, y — pitch (вгору — від'ємний, як у LookMath), градуси.</summary>
        UnityEngine.Vector2 LookDelta(float deltaTime);
    }
}

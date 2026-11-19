using UnityEngine;

namespace FireDemo.Player
{
    /// <summary>
    /// Обчислення кутів огляду від першої особи. Чиста логіка.
    /// </summary>
    public static class LookMath
    {
        /// <summary>
        /// Новий yaw (поворот тіла) і pitch (нахил камери) після руху миші.
        /// </summary>
        /// <param name="yaw">Поточний yaw, градуси.</param>
        /// <param name="pitch">Поточний pitch, градуси (вниз — додатний, як у Unity).</param>
        /// <param name="delta">Дельта миші.</param>
        /// <param name="sensitivity">Градусів на одиницю дельти.</param>
        /// <param name="maxPitch">Межа нахилу вгору/вниз, градуси.</param>
        public static (float yaw, float pitch) Apply(float yaw, float pitch, Vector2 delta, float sensitivity, float maxPitch)
        {
            float newYaw = Mathf.Repeat(yaw + delta.x * sensitivity, 360f);
            float newPitch = Mathf.Clamp(pitch - delta.y * sensitivity, -maxPitch, maxPitch);
            return (newYaw, newPitch);
        }
    }
}

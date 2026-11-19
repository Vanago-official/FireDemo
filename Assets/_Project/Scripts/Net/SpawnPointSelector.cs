namespace FireDemo.Net
{
    /// <summary>
    /// Вибір індексу точки спавну. Чиста логіка: гравці розподіляються по точках по колу.
    /// </summary>
    public static class SpawnPointSelector
    {
        /// <summary>
        /// Індекс точки для гравця, який підключається.
        /// </summary>
        /// <param name="connectedCount">Скільки гравців уже на сервері.</param>
        /// <param name="pointCount">Скільки точок спавну в сцені.</param>
        /// <returns>Індекс точки або -1, якщо точок немає.</returns>
        public static int Select(int connectedCount, int pointCount)
        {
            if (pointCount <= 0) return -1;
            if (connectedCount < 0) connectedCount = 0;
            return connectedCount % pointCount;
        }
    }
}

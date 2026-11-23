using System;

namespace FireDemo.Core
{
    /// <summary>
    /// Статичні події для слабкого зв'язку між системами.
    /// Підписуйся в OnNetworkSpawn/OnEnable і обов'язково відписуйся.
    /// </summary>
    public static class GameEvents
    {
        /// <summary>
        /// [Server] Світ треба повернути в початковий стан (нове лобі після раунду):
        /// двері зачинити, предмети перестворити, гравців повернути на спавн.
        /// </summary>
        public static event Action RoundReset;

        /// <summary>[Server] Раунд почався (Lobby → Playing): фічі ставлять стартові умови (вогонь тощо).</summary>
        public static event Action RoundStarted;

        /// <summary>[Server] Пожежна й швидка доїхали у вступі (або вступ пропущено): спорядження біля них з'являється.</summary>
        public static event Action VehiclesArrived;

        public static void RaiseRoundReset() => RoundReset?.Invoke();
        public static void RaiseVehiclesArrived() => VehiclesArrived?.Invoke();
        public static void RaiseRoundStarted() => RoundStarted?.Invoke();
    }
}

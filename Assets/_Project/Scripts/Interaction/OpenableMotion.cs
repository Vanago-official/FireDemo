using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>Анімація відчинення на шарнірі. Чиста логіка.</summary>
    public static class OpenableMotion
    {
        public static float TargetAngle(bool isOpen, float openAngle) => isOpen ? openAngle : 0f;

        /// <summary>Крок кута до цілі з обмеженою швидкістю (градуси, градуси/с, с).</summary>
        public static float Step(float current, float target, float speed, float deltaTime) =>
            Mathf.MoveTowards(current, target, Mathf.Max(0f, speed) * deltaTime);

        /// <summary>
        /// Напрямок відчинення «від гравця». Стулка лежить уздовж локальної +X від шарніра;
        /// додатний кут навколо +Y повертає її в бік локальної −Z.
        /// </summary>
        /// <param name="userLocalZ">Позиція гравця по локальній Z шарніра.</param>
        /// <returns>+1 або −1 — множник для модуля кута.</returns>
        public static int PushAwayDirection(float userLocalZ) => userLocalZ >= 0f ? 1 : -1;
    }
}

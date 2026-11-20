using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>
    /// Чиста логіка поштовху тілом гравця.
    /// </summary>
    public static class ShoveRules
    {
        /// <summary>
        /// Швидкість зближення гравця з ціллю вздовж <paramref name="direction"/> (одиничний, від гравця до цілі), м/с.
        /// Береться більше з фактичної швидкості й наміру: уперся в ящик — швидкість мала, але ноги ще штовхають.
        /// </summary>
        public static float ClosingSpeed(Vector3 momentum, Vector3 intent, Vector3 targetVelocity, Vector3 direction)
        {
            float push = Mathf.Max(Vector3.Dot(momentum, direction), Vector3.Dot(intent, direction));
            return push - Vector3.Dot(targetVelocity, direction);
        }

        /// <summary>
        /// Імпульс поштовху (Н·с): ціль набирає швидкість зближення, але не більше за силу гравця.
        /// 0 — якщо гравець не наздоганяє ціль або йде повільніше за <paramref name="minSpeed"/>.
        /// </summary>
        public static Vector3 Impulse(float targetMass, float closingSpeed, Vector3 direction, float maxImpulse, float minSpeed)
        {
            if (closingSpeed < minSpeed || targetMass <= 0f) return Vector3.zero;
            return direction * Mathf.Min(targetMass * closingSpeed, maxImpulse);
        }
    }
}

using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>Рух стулки на шарнірі: пружина до цілі з відскоком від упорів. Чиста логіка.</summary>
    public static class OpenableMotion
    {
        public static float TargetAngle(bool isOpen, float openAngle) => isOpen ? openAngle : 0f;

        /// <summary>
        /// Крок пружини (градуси, градуси/с): кут тягнеться до <paramref name="target"/>, перелітає й гойдається;
        /// на упорах [<paramref name="min"/>, <paramref name="max"/>] відскакує з <paramref name="bounce"/> (0..1).
        /// </summary>
        public static void StepSpring(ref float angle, ref float velocity, float target, float stiffness, float damping,
            float min, float max, float bounce, float maxSpeed, float dt)
        {
            velocity += ((target - angle) * stiffness - velocity * damping) * dt;
            velocity = Mathf.Clamp(velocity, -maxSpeed, maxSpeed);
            angle += velocity * dt;
            if (angle < min)
            {
                angle = min;
                if (velocity < 0f) velocity = -velocity * bounce;
            }
            else if (angle > max)
            {
                angle = max;
                if (velocity > 0f) velocity = -velocity * bounce;
            }
        }

        /// <summary>
        /// Кут, на який треба повернути стулку, щоб вона показувала на точку <paramref name="localPoint"/>
        /// (у системі зачиненого шарніра: стулка вздовж +X, додатний кут повертає її до −Z), градуси.
        /// </summary>
        public static float AngleTowards(Vector3 localPoint) => Mathf.Atan2(-localPoint.z, localPoint.x) * Mathf.Rad2Deg;

        /// <summary>Межі кута: двері, що відчиняються в обидва боки, — ±|open|; інші — від 0 до open.</summary>
        public static void Limits(float openAngle, bool bothWays, out float min, out float max)
        {
            float open = Mathf.Abs(openAngle);
            if (bothWays) { min = -open; max = open; return; }
            min = Mathf.Min(0f, openAngle);
            max = Mathf.Max(0f, openAngle);
        }

        /// <summary>
        /// Напрямок відчинення «від гравця». Стулка лежить уздовж локальної +X від шарніра;
        /// додатний кут навколо +Y повертає її в бік локальної −Z.
        /// </summary>
        /// <param name="userLocalZ">Позиція гравця по локальній Z шарніра.</param>
        /// <returns>+1 або −1 — множник для модуля кута.</returns>
        public static int PushAwayDirection(float userLocalZ) => userLocalZ >= 0f ? 1 : -1;
    }
}

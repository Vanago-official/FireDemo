using UnityEngine;

namespace FireDemo.Extinguish
{
    /// <summary>
    /// Чиста логіка анімації відра: вихлюп, зачерпування, хлюпання повного відра.
    /// Кути — градуси (x — нахил, плюс — горлом уперед, від себе; z — крен), зсув — м, у локальних осях відра.
    /// </summary>
    public static class BucketRules
    {
        /// <summary>Частка анімації вихлюпу, коли вода вилітає (сервер рахує вихлюп саме тоді).</summary>
        public const float SplashMoment = 0.4f;
        const float WindUpEnd = 0.3f, FlingEnd = 0.48f, HoldEnd = 0.6f;

        static readonly Vector3 WindUpEuler = new(-38f, 0f, -8f);
        static readonly Vector3 WindUpOffset = new(0f, -0.06f, -0.14f);
        static readonly Vector3 FlingEuler = new(125f, 0f, 6f);
        static readonly Vector3 FlingOffset = new(0f, 0.16f, 0.32f);

        /// <summary>Поза відра.</summary>
        public struct Pose
        {
            public Vector3 Euler;
            public Vector3 Offset;
        }

        /// <summary>
        /// Вихлюп за нормованим часом 0..1: відвести відро назад до себе (замах), різко перекинути вперед і вгору
        /// горлом від себе, мить потримати, повернути. На 0 і 1 — нульова поза; безперервна.
        /// </summary>
        public static Pose SplashPose(float t)
        {
            if (t <= 0f || t >= 1f) return default;
            if (t < WindUpEnd)
            {
                float k = EaseOut(t / WindUpEnd);
                return new Pose { Euler = WindUpEuler * k, Offset = WindUpOffset * k };
            }
            if (t < FlingEnd)
            {
                float k = EaseIn((t - WindUpEnd) / (FlingEnd - WindUpEnd));
                return new Pose { Euler = Vector3.Lerp(WindUpEuler, FlingEuler, k), Offset = Vector3.Lerp(WindUpOffset, FlingOffset, k) };
            }
            if (t < HoldEnd)
            {
                // Інерція: відро ще трохи «доїжджає» вперед.
                float k = (t - FlingEnd) / (HoldEnd - FlingEnd);
                float extra = Mathf.Sin(k * Mathf.PI) * 0.08f;
                return new Pose { Euler = FlingEuler * (1f + extra), Offset = FlingOffset * (1f + extra) };
            }
            float r = 1f - SmoothStep((t - HoldEnd) / (1f - HoldEnd));
            return new Pose { Euler = FlingEuler * r, Offset = FlingOffset * r };
        }

        /// <summary>
        /// Зачерпування за нормованим часом 0..1: нахил горлом униз і вперед, занурити, підняти важке відро
        /// з невеликим відскоком. На 0 і 1 — нульова поза.
        /// </summary>
        public static Pose ScoopPose(float t)
        {
            if (t <= 0f || t >= 1f) return default;
            var dipEuler = new Vector3(55f, 0f, 10f);
            var dipOffset = new Vector3(0f, -0.28f, 0.12f);
            if (t < 0.35f)
            {
                float k = EaseOut(t / 0.35f);
                return new Pose { Euler = dipEuler * k, Offset = dipOffset * k };
            }
            // Піднімає повне: повільніше, з пружинкою вгору.
            float u = (t - 0.35f) / 0.65f;
            float r = 1f - SmoothStep(u);
            float bounce = Mathf.Sin(u * Mathf.PI) * (1f - u);
            return new Pose
            {
                Euler = dipEuler * r + new Vector3(-12f, 0f, 0f) * bounce,
                Offset = dipOffset * r + new Vector3(0f, 0.05f, 0f) * bounce,
            };
        }

        /// <summary>
        /// Крок хлюпання повного відра (пружина з загасанням): нахил тягне проти прискорення того, хто несе.
        /// <paramref name="tilt"/> (x — нахил, y — крен, градуси) і <paramref name="velocity"/> оновлюються.
        /// </summary>
        public static void StepSlosh(ref Vector2 tilt, ref Vector2 velocity, Vector2 acceleration, float dt,
            float stiffness, float damping, float response, float maxAngle)
        {
            if (dt <= 0f) return;
            var target = -acceleration * response;
            var force = (target - tilt) * stiffness - velocity * damping;
            velocity += force * dt;
            tilt += velocity * dt;
            if (tilt.sqrMagnitude > maxAngle * maxAngle) tilt = tilt.normalized * maxAngle;
        }

        static float EaseOut(float k) => 1f - (1f - k) * (1f - k);
        static float EaseIn(float k) => k * k * k;
        static float SmoothStep(float k)
        {
            k = Mathf.Clamp01(k);
            return k * k * (3f - 2f * k);
        }
    }
}

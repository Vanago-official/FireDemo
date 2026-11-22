using UnityEngine;

namespace FireDemo.Scenario
{
    /// <summary>
    /// Шматки фасаду після вибуху: детермінована початкова швидкість кожного шматка (сервер кидає ними справжні
    /// фізичні тіла) і аналітичний політ із відскоками — для локальних копій у сповільненому повторі. Чиста логіка.
    /// </summary>
    public static class ChunkBallistics
    {
        public const float Gravity = 9.81f;
        const int MaxBounces = 4;

        /// <summary>
        /// Початкова лінійна і кутова швидкість шматка <paramref name="index"/>. <paramref name="fromBlast"/> — від центру
        /// вибуху до шматка (розліт убік), <paramref name="outward"/> — назовні від стіни.
        /// </summary>
        public static void Launch(int index, Vector3 fromBlast, Vector3 outward, ScenarioConfig c,
            out Vector3 velocity, out Vector3 angularVelocity)
        {
            var random = new System.Random(7919 * (index + 1));
            float Range(Vector2 r) => Mathf.Lerp(r.x, r.y, (float)random.NextDouble());
            outward.y = 0f;
            outward = outward.sqrMagnitude > 1e-6f ? outward.normalized : Vector3.forward;
            var lateral = Vector3.ProjectOnPlane(fromBlast, outward);
            lateral = lateral.sqrMagnitude > 1e-6f ? lateral.normalized : Vector3.zero;

            velocity = outward * Range(c.ChunkOutwardSpeed)
                + Vector3.up * Range(c.ChunkUpSpeed)
                + lateral * (c.ChunkSpread * (0.5f + 0.5f * (float)random.NextDouble()));
            angularVelocity = new Vector3(
                (float)random.NextDouble() * 2f - 1f,
                (float)random.NextDouble() * 2f - 1f,
                (float)random.NextDouble() * 2f - 1f) * c.ChunkSpin;
        }

        /// <summary>
        /// Де центр шматка через <paramref name="time"/> с: парабола, відскоки від землі (висота центру
        /// <paramref name="groundY"/>) з втратою швидкості, потім лежить. <paramref name="resting"/> — уже лежить;
        /// <paramref name="flightTime"/> — скільки часу шматок рухався (для обертання).
        /// </summary>
        public static Vector3 Position(Vector3 start, Vector3 velocity, float groundY, float bounce, float time,
            out bool resting, out float flightTime)
        {
            resting = false;
            var p = start;
            var v = velocity;
            float left = Mathf.Max(0f, time);
            flightTime = 0f;
            for (int i = 0; i <= MaxBounces; i++)
            {
                // Коли центр торкнеться землі: p.y + v.y t − g t²/2 = groundY.
                float h = p.y - groundY;
                float disc = v.y * v.y + 2f * Gravity * Mathf.Max(0f, h);
                float hit = (v.y + Mathf.Sqrt(disc)) / Gravity;
                if (left < hit)
                {
                    flightTime += left;
                    return p + v * left + Vector3.down * (0.5f * Gravity * left * left);
                }
                p += v * hit + Vector3.down * (0.5f * Gravity * hit * hit);
                p.y = groundY;
                left -= hit;
                flightTime += hit;
                float impact = -(v.y - Gravity * hit);
                v = new Vector3(v.x * 0.55f, impact * bounce, v.z * 0.55f);
                if (v.y < 0.6f) break;
            }
            // Лежить (трохи доковзує).
            resting = true;
            float slide = Mathf.Min(left, 0.25f);
            return new Vector3(p.x + v.x * slide * 0.5f, groundY, p.z + v.z * slide * 0.5f);
        }
    }
}

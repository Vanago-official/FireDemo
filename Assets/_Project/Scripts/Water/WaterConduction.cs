using System.Collections.Generic;
using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>
    /// Чиста логіка провідності води: водойми (калюжі, ставок, колодязь) — кола на площині XZ.
    /// Водойми, що торкаються краями (і лежать приблизно на одній висоті), утворюють одну
    /// «мережу»: струм в одній — струм у всіх.
    /// </summary>
    public static class WaterConduction
    {
        public struct Body
        {
            /// <summary>Центр поверхні води.</summary>
            public Vector3 Position;
            public float Radius;
            /// <summary>Різниця висот, за якої точка ще «у воді», м.</summary>
            public float HeightTolerance;
        }

        /// <summary>Чи точка у водоймі (з запасом від краю).</summary>
        public static bool Contains(Body body, Vector3 point, float margin)
        {
            if (Mathf.Abs(point.y - body.Position.y) > body.HeightTolerance) return false;
            float dx = point.x - body.Position.x, dz = point.z - body.Position.z;
            float r = body.Radius + margin;
            return dx * dx + dz * dz <= r * r;
        }

        /// <summary>Чи водойми торкаються краями (зазор ≤ margin) і на одній висоті.</summary>
        public static bool Touch(Body a, Body b, float margin)
        {
            if (Mathf.Abs(a.Position.y - b.Position.y) > Mathf.Max(a.HeightTolerance, b.HeightTolerance)) return false;
            float dx = a.Position.x - b.Position.x, dz = a.Position.z - b.Position.z;
            float r = a.Radius + b.Radius + margin;
            return dx * dx + dz * dz <= r * r;
        }

        /// <summary>
        /// Поширити струм: на вході <paramref name="live"/> — водойми з джерелом усередині,
        /// на виході — усі водойми, зв'язані з ними ланцюжком дотиків.
        /// </summary>
        public static void Propagate(IReadOnlyList<Body> bodies, bool[] live, float margin)
        {
            var queue = new Queue<int>();
            for (int i = 0; i < bodies.Count; i++)
            {
                if (live[i]) queue.Enqueue(i);
            }
            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                for (int j = 0; j < bodies.Count; j++)
                {
                    if (live[j] || !Touch(bodies[current], bodies[j], margin)) continue;
                    live[j] = true;
                    queue.Enqueue(j);
                }
            }
        }
    }
}

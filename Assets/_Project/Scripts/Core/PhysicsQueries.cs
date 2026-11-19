using UnityEngine;

namespace FireDemo.Core
{
    /// <summary>
    /// Фізичні запити з очей гравця. Очі всередині власної капсули CharacterController,
    /// і промінь, спрямований униз, інколи влучає в неї — тому колайдери самого гравця пропускаємо.
    /// </summary>
    public static class PhysicsQueries
    {
        static readonly RaycastHit[] Buffer = new RaycastHit[32];

        /// <summary>
        /// Найближче влучання, що не належить <paramref name="ignoreRoot"/> (і його дітям).
        /// </summary>
        public static bool RaycastIgnoring(Transform ignoreRoot, Vector3 origin, Vector3 direction, float distance,
            out RaycastHit closest)
        {
            closest = default;
            int count = Physics.RaycastNonAlloc(origin, direction, Buffer, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            float best = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                var hit = Buffer[i];
                if (ignoreRoot != null && hit.collider.transform.IsChildOf(ignoreRoot)) continue;
                if (hit.distance >= best) continue;
                best = hit.distance;
                closest = hit;
                found = true;
            }
            return found;
        }
    }
}

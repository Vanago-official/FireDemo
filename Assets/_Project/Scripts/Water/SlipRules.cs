using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>Підсковзнутися на калюжі: чиста логіка (випадковість — ззовні).</summary>
    public static class SlipRules
    {
        /// <summary>
        /// Чи підсковзнувся за <paramref name="dt"/> с: лише на бігу (горизонтальна швидкість ≥ мінімуму),
        /// шанс — <paramref name="chancePerSecond"/> × dt. <paramref name="random01"/> — випадкове 0..1.
        /// </summary>
        public static bool ShouldSlip(Vector3 velocity, float minSpeed, float chancePerSecond, float dt, float random01)
        {
            var flat = new Vector3(velocity.x, 0f, velocity.z);
            if (flat.sqrMagnitude < minSpeed * minSpeed) return false;
            return random01 < Mathf.Clamp01(chancePerSecond * dt);
        }

        /// <summary>Поштовх: несе вперед, куди біг (швидше за біг), і трохи вгору — ноги з-під себе.</summary>
        public static Vector3 SlipImpulse(Vector3 velocity, float speedMultiplier, float lift)
        {
            var flat = new Vector3(velocity.x, 0f, velocity.z);
            return flat * speedMultiplier + Vector3.up * lift;
        }
    }
}

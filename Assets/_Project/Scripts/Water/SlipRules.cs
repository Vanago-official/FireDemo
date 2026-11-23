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

        /// <summary>
        /// Підсковзнутися на вході в калюжу / піну: перевірка ОДИН раз — у мить, коли гравець ступив у рідину
        /// (<paramref name="wasInLiquid"/> = false, <paramref name="isInLiquid"/> = true) і рухається не повільніше за
        /// <paramref name="minSpeed"/>; шанс — <paramref name="chance"/>. Далі, поки стоїть у тій самій рідині, — не ковзає.
        /// </summary>
        public static bool ShouldSlipOnEntry(bool wasInLiquid, bool isInLiquid, Vector3 velocity, float minSpeed, float chance,
            float random01)
        {
            if (wasInLiquid || !isInLiquid) return false;
            var flat = new Vector3(velocity.x, 0f, velocity.z);
            if (flat.sqrMagnitude < minSpeed * minSpeed) return false;
            return random01 < Mathf.Clamp01(chance);
        }

        /// <summary>Поштовх: несе вперед, куди біг (швидше за біг), і трохи вгору — ноги з-під себе.</summary>
        public static Vector3 SlipImpulse(Vector3 velocity, float speedMultiplier, float lift)
        {
            var flat = new Vector3(velocity.x, 0f, velocity.z);
            return flat * speedMultiplier + Vector3.up * lift;
        }

        /// <summary>
        /// Ривок при підсковзуванні: горизонтальна швидкість × <paramref name="multiplier"/> + <paramref name="add"/> м/с
        /// у напрямку руху, і <paramref name="lift"/> вгору.
        /// </summary>
        public static Vector3 BoostImpulse(Vector3 velocity, float multiplier, float add, float lift)
        {
            var flat = new Vector3(velocity.x, 0f, velocity.z);
            float speed = flat.magnitude;
            var dir = speed > 1e-4f ? flat / speed : Vector3.zero;
            return dir * (speed * multiplier + add) + Vector3.up * lift;
        }
    }
}

using UnityEngine;

namespace FireDemo.Impact
{
    /// <summary>
    /// Чиста логіка ударів предметами й зіткнень гравців.
    /// </summary>
    public static class ImpactRules
    {
        /// <summary>Чи зіткнення досить швидке, щоб бути ударом.</summary>
        public static bool IsHit(float relativeSpeed, ImpactConfig config) => relativeSpeed >= config.MinImpactSpeed;

        /// <summary>
        /// Швидкість, з якою предмет летить на гравця (м/с): складова його власної швидкості в бік гравця
        /// (по горизонталі; падіння згори рахується повністю). Нерухомий предмет — 0, хоч гравець і вбіг у нього.
        /// </summary>
        public static float ApproachSpeed(Vector3 itemVelocity, Vector3 toPlayer)
        {
            float down = Mathf.Max(0f, -itemVelocity.y);
            var flat = new Vector3(toPlayer.x, 0f, toPlayer.z);
            float horizontal = flat.sqrMagnitude > 1e-4f
                ? Mathf.Max(0f, Vector3.Dot(new Vector3(itemVelocity.x, 0f, itemVelocity.z), flat.normalized))
                : 0f;
            return Mathf.Sqrt(horizontal * horizontal + down * down);
        }

        /// <summary>Шкода гравцеві від удару з імпульсом <paramref name="impulse"/> (Н·с).</summary>
        public static float PlayerDamage(float impulse, ImpactConfig config) =>
            Mathf.Clamp((impulse - config.PlayerDamageThreshold) * config.DamagePerImpulse, 0f, config.MaxDamage);

        /// <summary>Чи удар збиває гравця з ніг.</summary>
        public static bool Knocks(float impulse, ImpactConfig config) => impulse >= config.KnockImpulseThreshold;

        /// <summary>
        /// Скільки ударів сокирою дає удар предметом по цілі з порогом <paramref name="minImpulse"/> (Н·с за удар):
        /// удвічі сильніший — два удари, але не більше <paramref name="maxHits"/>. Поріг 0 — предметами не ламається.
        /// </summary>
        public static int HitCount(float impulse, float minImpulse, int maxHits)
        {
            if (minImpulse <= 0f || impulse < minImpulse) return 0;
            return Mathf.Clamp(Mathf.FloorToInt(impulse / minImpulse), 1, Mathf.Max(1, maxHits));
        }

        /// <summary>
        /// Чи предмет може вдарити гравця <paramref name="playerId"/>: того, хто тримає чи щойно кинув, — ні.
        /// </summary>
        public static bool CanHitPlayer(ulong playerId, ulong holder, bool isHeld, float sinceRelease, float graceSeconds)
        {
            if (playerId != holder) return true;
            return !isHeld && sinceRelease >= graceSeconds;
        }

        /// <summary>Поштовх збитому гравцеві: від удару, трохи вгору, м/с.</summary>
        public static Vector3 KnockVelocity(Vector3 hitDirection, float speed)
        {
            hitDirection.y = 0f;
            hitDirection = hitDirection.sqrMagnitude > 1e-4f ? hitDirection.normalized : Vector3.forward;
            return (hitDirection + Vector3.up * 0.4f).normalized * speed;
        }

        /// <summary>
        /// Напрямок поштовху від удару (кулак, сокира) за напрямком прицілу: удар згори вниз не вдавлює предмет
        /// у підлогу, а штовхає вперед — вертикальна складова не нижча за <paramref name="minUp"/>
        /// (0.2 — трохи підкидає). Дивишся просто вниз — штовхає вниз.
        /// </summary>
        public static Vector3 StrikeDirection(Vector3 aim, float minUp)
        {
            if (aim.sqrMagnitude < 1e-8f) return Vector3.zero;
            aim.Normalize();
            var flat = new Vector3(aim.x, 0f, aim.z);
            if (aim.y >= minUp || flat.sqrMagnitude < 1e-4f) return aim;
            return (flat.normalized * Mathf.Sqrt(Mathf.Max(0f, 1f - minUp * minUp)) + Vector3.up * minUp).normalized;
        }

        /// <summary>Чи гравець, що вбіг зі швидкістю <paramref name="closingSpeed"/> (м/с), збиває товариша.</summary>
        public static bool BumpKnocks(float closingSpeed, float sinceLastBump, ImpactConfig config) =>
            closingSpeed >= config.BumpKnockSpeed && sinceLastBump >= config.BumpCooldown;
    }
}

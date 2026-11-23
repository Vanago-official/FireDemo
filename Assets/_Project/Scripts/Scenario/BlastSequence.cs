using UnityEngine;

namespace FireDemo.Scenario
{
    /// <summary>Стан одного клубу вибуху. Зсув — у рамці вибуху: x — уздовж фасаду, y — угору, z — назовні від стіни.</summary>
    public struct BlastPuff
    {
        public Vector3 Offset;
        /// <summary>Діаметр, м.</summary>
        public float Size;
        /// <summary>Нерівномірне «кипіння»: множники масштабу по осях.</summary>
        public Vector3 Stretch;
        /// <summary>Поворот клубу (кожен свій і повільно крутиться).</summary>
        public Quaternion Rotation;
        /// <summary>0 — щойно спалахнув (білий), 1 — холодний дим.</summary>
        public float Cool;
    }

    /// <summary>Язик полум'я: з центру вибуху в напрямку <see cref="Direction"/>.</summary>
    public struct BlastSpike
    {
        public Vector3 Direction;
        public float Length, Width, Cool;
    }

    /// <summary>
    /// Анімація вибуху за «віком» (секунд від вибуху) у формі маленького мультяшного гриба: сліпуче ядро, «спідниця»
    /// клубів, що розповзається по землі, ніжка з клубів, що росте вгору, і кільце-шапка, що піднімається, розпливається
    /// й котиться; потім темна хмара диму над грибом, яка поволі розвіюється. Плюс гострі язики полум'я з пролому,
    /// палаючі уламки, ударна хвиля по землі, оглушення гравця.
    /// Чиста логіка — однакова на всіх машинах і в сповільненому повторі (вік уже сповільнений).
    /// Рамка — точка влучання: x — уздовж фасаду, y — угору, z — назовні від стіни.
    /// </summary>
    public static class BlastSequence
    {
        /// <summary>Клубів у грибі: ядро + спідниця + ніжка + шапка.</summary>
        public const int PuffCount = 1 + SkirtCount + StemCount + CapRingCount;
        public const int SkirtCount = 5;
        public const int StemCount = 5;
        public const int CapRingCount = 9;
        /// <summary>Клубів у вторинному вибуху (ядро й спідниця).</summary>
        public const int SecondaryPuffCount = 1 + SkirtCount;
        public const int SpikeCount = 9;
        public const int EmberCount = 8;
        /// <summary>Клубів темної хмари над грибом.</summary>
        public const int CapCount = 6;
        /// <summary>Висота точки влучання над землею, м (спідниця стелиться по землі).</summary>
        public const float ImpactHeight = 1.7f;

        const float GoldenAngle = 2.39996323f;

        /// <summary>Частина гриба, до якої належить клуб.</summary>
        public enum Part { Core, Skirt, Stem, CapRing }

        public static Part PartOf(int index) =>
            index <= 0 ? Part.Core
            : index <= SkirtCount ? Part.Skirt
            : index <= SkirtCount + StemCount ? Part.Stem
            : Part.CapRing;

        /// <summary>Підйом гриба 0..1 за час t від вибуху (швидко, з гальмуванням).</summary>
        public static float Rise(float t, ScenarioConfig c) =>
            t <= 0f ? 0f : 1f - Mathf.Exp(-3f * t / Mathf.Max(0.05f, c.MushroomRiseTime));

        // ---------- Клуби гриба ----------

        /// <summary>
        /// Клуб <paramref name="index"/> на віці <paramref name="age"/> (масштаб <paramref name="scale"/> — для вторинних).
        /// false — клуб ще не з'явився або вже лопнув.
        /// </summary>
        public static bool Puff(int index, float age, float scale, ScenarioConfig c, out BlastPuff puff)
        {
            puff = default;
            var part = PartOf(index);
            float hash = Hash(index);
            float delay, lifeK, sizeK, heatK;
            switch (part)
            {
                case Part.Core: delay = 0f; lifeK = 0.55f; sizeK = 1f; heatK = 0.7f; break;
                case Part.Skirt: delay = 0.03f + 0.05f * hash; lifeK = 0.7f + 0.2f * hash; sizeK = 0.55f + 0.15f * hash; heatK = 0.8f; break;
                case Part.Stem: delay = 0.06f * (index - SkirtCount); lifeK = 1.05f + 0.1f * hash; sizeK = 0.5f - 0.03f * (index - SkirtCount - 1); heatK = 1.2f; break;
                default: delay = 0.12f + 0.05f * hash; lifeK = 1.25f + 0.15f * hash; sizeK = 0.62f + 0.18f * hash; heatK = 1.5f; break;
            }
            float lifetime = c.FireballLifetime * lifeK;
            float t = age - delay;
            if (t < 0f || t >= lifetime) return false;
            float life = t / lifetime;
            float burst = 1f - Mathf.Exp(-t * 7f);
            float rise = Rise(t, c);
            float outset = c.MushroomOutset * scale;
            Vector3 offset;
            switch (part)
            {
                case Part.Core:
                    offset = new Vector3(0f, 1.2f * rise * scale, outset * 0.6f * burst);
                    break;
                case Part.Skirt:
                {
                    // Розповзається по землі віялом назовні від стіни.
                    float k = (index - 1) / (float)(SkirtCount - 1);
                    float a = Mathf.Lerp(-1.25f, 1.25f, k) + 0.2f * (hash - 0.5f);
                    float reach = (3.5f + 1.5f * hash) * scale * burst;
                    offset = new Vector3(Mathf.Sin(a) * reach * 1.3f, -ImpactHeight * 0.6f + 0.4f * life * scale,
                        outset * 0.8f + Mathf.Cos(a) * reach);
                    break;
                }
                case Part.Stem:
                {
                    // Ніжка: клуби на різній висоті колони, ледь хитаються.
                    float h = (index - SkirtCount) / (float)(StemCount + 1);
                    offset = new Vector3(Mathf.Sin(t * 2.3f + index) * 0.25f * scale,
                        c.MushroomHeight * h * rise * scale, outset + Mathf.Cos(t * 1.9f + index) * 0.2f * scale);
                    break;
                }
                default:
                {
                    // Шапка: кільце, що піднімається на висоту гриба, розширюється й котиться (клуби обертаються навколо труби кільця).
                    int m = index - 1 - SkirtCount - StemCount;
                    float a = m * Mathf.PI * 2f / CapRingCount + 0.3f * hash;
                    float radius = c.MushroomCapRadius * scale * (0.3f + 0.7f * rise) * (1f + 0.15f * life);
                    float roll = t * 2.2f + m;
                    float tube = 0.6f * scale * rise;
                    var radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a) * 0.85f);
                    offset = radial * (radius + Mathf.Cos(roll) * tube)
                        + Vector3.up * (c.MushroomHeight * rise * scale + Mathf.Sin(roll) * tube + 0.6f * life * scale);
                    offset.z += outset;
                    break;
                }
            }
            offset.x += c.FireballBias.x * burst * scale;

            // Росте з перескоком, наприкінці — лопається (мультяшно, без прозорості); шапка ще й набухає.
            float grow = 1f - Mathf.Exp(-t * 12f);
            float overshoot = 1f + 0.18f * Mathf.Exp(-t * 5f) * Mathf.Sin(t * 18f);
            float pop = 1f - Smooth(Mathf.InverseLerp(0.65f, 1f, life));
            float swell = part == Part.CapRing ? 1f + 0.6f * life : 1f + 0.3f * life;
            puff.Size = c.FireballSize * sizeK * scale * grow * overshoot * pop * swell;
            puff.Offset = offset;
            puff.Cool = Mathf.Clamp01(t / (c.FireballHeatTime * heatK));
            puff.Stretch = part == Part.Skirt
                ? Vector3.Scale(Boil(index, t, c.FireballBoil), new Vector3(1.3f, 0.7f, 1.3f))
                : Boil(index, t, c.FireballBoil * (1f - 0.5f * life));
            puff.Rotation = Spin(index, t, 40f);
            return puff.Size > 0.01f;
        }

        // ---------- Язики полум'я ----------

        /// <summary>Язик <paramref name="index"/>: вистрілює за ~0.08 с, тремтить, рветься й втягується. false — немає.</summary>
        public static bool Spike(int index, float age, ScenarioConfig c, out BlastSpike spike)
        {
            spike = default;
            float hash = Hash(index + 101);
            float delay = 0.01f + 0.06f * hash;
            float t = age - delay;
            float time = c.SpikeTime * (0.7f + 0.6f * Hash(index + 211));
            if (t < 0f || t >= time) return false;
            float k = t / time;

            // Віялом назовні, з перекосом викиду; частина — майже вздовж стіни (рве фасад убік).
            float a = index * GoldenAngle + hash;
            float spread = 0.35f + 0.65f * Hash(index + 307);
            var dir = new Vector3(Mathf.Cos(a) * spread + c.FireballBias.x * 0.5f, Mathf.Sin(a) * spread + c.FireballBias.y * 0.5f,
                0.3f + 0.7f * (1f - spread));
            spike.Direction = dir.normalized;

            // Різкий виліт, «рване» тремтіння довжини, втягування.
            float shoot = 1f - Mathf.Exp(-t * 35f);
            float retract = 1f - Smooth(Mathf.InverseLerp(0.45f, 1f, k));
            float flicker = 1f + 0.18f * Mathf.Sin(t * 47f + index * 2.3f) * (1f - k);
            spike.Length = c.SpikeLength * (0.55f + 0.45f * Hash(index + 401)) * shoot * flicker * Mathf.Lerp(1f, 0.6f, k);
            spike.Width = c.SpikeWidth * (0.6f + 0.4f * Hash(index + 503)) * retract;
            spike.Cool = Mathf.Clamp01(k * 0.7f);
            return spike.Length > 0.05f && spike.Width > 0.01f;
        }

        // ---------- Палаючі уламки ----------

        /// <summary>
        /// Палаючий уламок <paramref name="index"/>: летить дугою назовні й униз, вогонь навколо нього меншає.
        /// Повертає зсув від точки вибуху (у рамці вибуху) і розмір вогню; false — уже згас.
        /// </summary>
        public static bool Ember(int index, float age, ScenarioConfig c, out Vector3 offset, out float size)
        {
            offset = Vector3.zero;
            size = 0f;
            float t = age - 0.03f * Hash(index + 601);
            float lifetime = c.EmberLifetime * (0.7f + 0.3f * Hash(index + 659));
            if (t < 0f || t >= lifetime) return false;
            float a = index * GoldenAngle * 1.3f;
            var dir = new Vector3(Mathf.Cos(a) * 0.8f, 0.25f + Mathf.Abs(Mathf.Sin(a)) * 0.7f, 0.6f).normalized;
            float speed = Mathf.Lerp(c.EmberSpeed.x, c.EmberSpeed.y, Hash(index + 701));
            offset = dir * speed * t + Vector3.down * (0.5f * ChunkBallistics.Gravity * t * t);
            size = c.EmberSize * (1f - Smooth(t / lifetime)) * Mathf.Clamp01(t / 0.05f);
            return size > 0.01f;
        }

        // ---------- Хмара диму ----------

        /// <summary>
        /// Клуб темної хмари диму: з'являється над шапкою гриба, коли вогонь холоне, поволі піднімається, розпливається
        /// й лопається — дим «розвіюється» за <see cref="ScenarioConfig.CapLifetime"/>.
        /// </summary>
        public static bool Cap(int index, float age, ScenarioConfig c, out BlastPuff puff)
        {
            puff = default;
            float t = age - c.CapDelay - 0.15f * index;
            if (t < 0f || t >= c.CapLifetime) return false;
            float life = t / c.CapLifetime;
            float a = index * GoldenAngle;
            float spread = c.MushroomCapRadius * (0.5f + 0.6f * life);
            var ring = new Vector3(Mathf.Cos(a) * spread, 0.5f * Mathf.Sin(a * 1.7f), Mathf.Sin(a) * spread * 0.8f);
            puff.Offset = ring + new Vector3(c.FireballBias.x, c.MushroomHeight * Rise(age, c) + 1.5f + 3f * life, c.MushroomOutset);
            float grow = 1f - Mathf.Exp(-t * 2.5f);
            float pop = 1f - Smooth(Mathf.InverseLerp(0.55f, 1f, life));
            puff.Size = c.CapSize * (0.75f + 0.35f * Hash(index + 801)) * grow * pop * (1f + 0.5f * life);
            puff.Cool = 1f;
            puff.Stretch = Boil(index + 50, t, c.FireballBoil * 0.6f);
            puff.Rotation = Spin(index + 50, t, 12f);
            return puff.Size > 0.01f;
        }

        // ---------- Хвиля, камера, звук ----------

        /// <summary>Ударна хвиля: радіус (м) і товщина кільця 0..1; false — хвилі немає.</summary>
        public static bool Shockwave(float age, ScenarioConfig c, out float radius, out float thickness)
        {
            radius = thickness = 0f;
            if (age < 0f || age >= c.ShockwaveDuration) return false;
            float k = age / c.ShockwaveDuration;
            radius = c.ShockwaveRadius * (1f - Mathf.Exp(-k * 4f)) / (1f - Mathf.Exp(-4f));
            thickness = 1f - k;
            return radius > 0.01f;
        }

        /// <summary>Коли хвиля доходить до вікна на відстані <paramref name="distance"/> м, с після вибуху.</summary>
        public static float WindowBreakDelay(float distance, ScenarioConfig c) => Mathf.Max(0f, distance) / c.WindowBreakWaveSpeed;

        /// <summary>Розширення поля зору від хвилі, градусів (різкий удар і пружне повернення).</summary>
        public static float FovKick(float age, ScenarioConfig c)
        {
            if (age < 0f || age > 2f) return 0f;
            return c.FovKick * Mathf.Exp(-age * 3.5f) * Mathf.Cos(age * 9f) * Mathf.Clamp01(age / 0.04f);
        }

        /// <summary>Частота зрізу оглушення, Гц: мить чисто, різко глухне, тримається, повільно відходить. 22000 — норма.</summary>
        public static float DeafCutoff(float age, ScenarioConfig c)
        {
            const float Clear = 22000f;
            if (age < 0f || age >= c.DeafDuration) return Clear;
            float attack = Mathf.InverseLerp(0.06f, 0.3f, age);
            float release = Mathf.InverseLerp(c.DeafDuration * 0.35f, c.DeafDuration, age);
            float deaf = Smooth(attack) * (1f - Smooth(release));
            return Mathf.Exp(Mathf.Lerp(Mathf.Log(Clear), Mathf.Log(Mathf.Max(100f, c.DeafCutoff)), deaf));
        }

        static Vector3 Boil(int index, float t, float amount)
        {
            float p = index * 1.37f;
            return new Vector3(
                1f + amount * Mathf.Sin(t * 7.1f + p),
                1f + amount * Mathf.Sin(t * 8.3f + p * 2.1f),
                1f + amount * Mathf.Sin(t * 6.2f + p * 3.3f));
        }

        static Quaternion Spin(int index, float t, float speed)
        {
            var axis = new Vector3(Hash(index + 11) - 0.5f, Hash(index + 13) - 0.5f, Hash(index + 17) - 0.5f);
            if (axis.sqrMagnitude < 1e-4f) axis = Vector3.up;
            return Quaternion.AngleAxis(Hash(index + 19) * 360f + speed * t, axis.normalized);
        }

        static float Hash(int i)
        {
            float x = Mathf.Sin(i * 12.9898f) * 43758.5453f;
            return x - Mathf.Floor(x);
        }

        static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }
    }
}

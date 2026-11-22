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
    /// Анімація вибуху за «віком» (секунд від вибуху). Мультяшно, але рвано: асиметричний викид пом'ятих клубів,
    /// що кипять; клапті, що відриваються й летять далі; гострі язики полум'я, що вистрілюють і рвуться; палаючі
    /// уламки по дузі; темна шапка диму, що лишається довше. Плюс ударна хвиля по фасаду, оглушення гравця.
    /// Чиста логіка — однакова на всіх машинах і в сповільненому повторі (вік уже сповільнений).
    /// </summary>
    public static class BlastSequence
    {
        /// <summary>Клубів в основній кулі.</summary>
        public const int PuffCount = 16;
        /// <summary>Клубів у вторинному вибуху (перші з основних).</summary>
        public const int SecondaryPuffCount = 7;
        public const int SpikeCount = 11;
        public const int EmberCount = 8;
        public const int CapCount = 5;

        const float GoldenAngle = 2.39996323f;

        // ---------- Клуби ----------

        /// <summary>Клуб — відірваний клапоть (летить далі, менший).</summary>
        public static bool IsTatter(int index) => index > 0 && index % 4 == 3;

        /// <summary>
        /// Клуб <paramref name="index"/> на віці <paramref name="age"/> (масштаб <paramref name="scale"/> — для вторинних).
        /// false — клуб ще не з'явився або вже лопнув.
        /// </summary>
        public static bool Puff(int index, float age, float scale, ScenarioConfig c, out BlastPuff puff)
        {
            puff = default;
            Layout(index, c, out var dir, out float delay, out float sizeK, out float reach, out float lifeK);
            float lifetime = c.FireballLifetime * lifeK;
            float t = age - delay;
            if (t < 0f || t >= lifetime) return false;
            float life = t / lifetime;

            // Вилітає з гальмуванням (клапті — довше й далі), потім клубочиться вгору.
            float burst = 1f - Mathf.Exp(-t * (IsTatter(index) ? 4f : 7f));
            var offset = dir * (c.FireballSpread * reach * burst * scale);
            offset.y += c.FireballRise * scale * Mathf.Pow(life, 0.85f) * (IsTatter(index) ? 0.5f : 1f);
            offset.x += Mathf.Sin(t * 3.1f + index * 1.7f) * 0.15f * scale * burst;

            // Росте з перескоком, наприкінці — лопається (мультяшно, без прозорості).
            float grow = 1f - Mathf.Exp(-t * 12f);
            float overshoot = 1f + 0.18f * Mathf.Exp(-t * 5f) * Mathf.Sin(t * 18f);
            float pop = 1f - Smooth(Mathf.InverseLerp(0.6f, 1f, life));
            float swell = 1f + 0.45f * life;
            puff.Size = c.FireballSize * sizeK * scale * grow * overshoot * pop * swell;
            puff.Offset = offset;
            puff.Cool = Mathf.Clamp01(t / (c.FireballHeatTime * (0.8f + 0.4f * sizeK)));
            puff.Stretch = Boil(index, t, c.FireballBoil * (1f - 0.5f * life));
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

        // ---------- Шапка диму ----------

        /// <summary>Клуб шапки диму: темний, з'являється після вогню вгорі, повільно піднімається й лопається.</summary>
        public static bool Cap(int index, float age, ScenarioConfig c, out BlastPuff puff)
        {
            puff = default;
            float t = age - c.CapDelay - 0.12f * index;
            if (t < 0f || t >= c.CapLifetime) return false;
            float life = t / c.CapLifetime;
            float a = index * GoldenAngle;
            var spread = new Vector3(Mathf.Cos(a), 0.2f * Mathf.Sin(a * 1.7f), 0.5f + 0.4f * Mathf.Sin(a)) * (c.CapSize * 0.45f);
            var bias = new Vector3(c.FireballBias.x, 0f, 0f) * c.FireballSpread;
            puff.Offset = bias + spread + Vector3.up * (c.FireballRise * 0.8f + c.FireballRise * 1.2f * life);
            float grow = 1f - Mathf.Exp(-t * 3f);
            float pop = 1f - Smooth(Mathf.InverseLerp(0.7f, 1f, life));
            puff.Size = c.CapSize * (0.7f + 0.3f * Hash(index + 801)) * grow * pop * (1f + 0.3f * life);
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

        // ---------- Розкладка ----------

        // 0 — ядро; решта — спіраллю по півсфері назовні з перекосом викиду; клапті — далі, менші, коротші.
        static void Layout(int index, ScenarioConfig c, out Vector3 dir, out float delay, out float size, out float reach,
            out float lifeK)
        {
            if (index <= 0)
            {
                dir = new Vector3(c.FireballBias.x * 0.3f, 0.1f + c.FireballBias.y * 0.3f, 1f);
                delay = 0f;
                size = 1f;
                reach = 0.35f;
                lifeK = 1f;
                return;
            }
            float r = Mathf.Sqrt(index / (float)PuffCount);
            float a = index * GoldenAngle;
            float hash = Hash(index);
            dir = new Vector3(Mathf.Cos(a) * r + c.FireballBias.x, Mathf.Sin(a) * r * 0.75f + 0.15f + c.FireballBias.y,
                0.55f + 0.45f * (1f - r)).normalized;
            delay = 0.015f + 0.11f * r + 0.04f * hash;
            size = Mathf.Lerp(0.95f, 0.5f, r) * (0.75f + 0.5f * hash);
            reach = 0.5f + 0.6f * r;
            lifeK = 0.8f + 0.35f * Hash(index + 31);
            if (IsTatter(index))
            {
                reach *= c.TatterReach;
                size *= 0.5f;
                lifeK *= 0.7f;
            }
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

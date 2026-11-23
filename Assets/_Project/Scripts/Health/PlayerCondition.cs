using UnityEngine;

namespace FireDemo.Health
{
    public enum PlayerCondition : byte
    {
        /// <summary>Звичайний стан.</summary>
        Normal,
        /// <summary>Збитий з ніг: фізичний стан, без керування.</summary>
        Knocked,
        /// <summary>Встав після нокдауну, але ще оглушений: рухається повільно.</summary>
        Stunned,
        /// <summary>Здоров'я 0: лежить, доки товариш не віднесе до швидкої.</summary>
        Downed,
        /// <summary>Збитого несе товариш.</summary>
        Carried,
    }

    /// <summary>
    /// Чиста логіка здоров'я і станів гравця. Сервер володіє екземпляром, клієнти бачать
    /// результат через NetworkVariable.
    /// </summary>
    public sealed class ConditionMachine
    {
        readonly float _maxHealth;
        readonly float _stunDuration;
        float _timer;

        public PlayerCondition Condition { get; private set; } = PlayerCondition.Normal;
        public float Health { get; private set; }
        public float MaxHealth => _maxHealth;

        /// <summary>Лежить (збитий або його несуть).</summary>
        public bool IsDown => IsDownCondition(Condition);

        /// <summary>Може діяти сам: ходити, брати предмети, користуватися інструментами.</summary>
        public bool CanAct => Condition == PlayerCondition.Normal || Condition == PlayerCondition.Stunned;

        public static bool IsDownCondition(PlayerCondition c) =>
            c == PlayerCondition.Downed || c == PlayerCondition.Carried;

        public ConditionMachine(float maxHealth, float stunDuration)
        {
            _maxHealth = Mathf.Max(1f, maxHealth);
            _stunDuration = Mathf.Max(0f, stunDuration);
            Health = _maxHealth;
        }

        /// <summary>Відняти здоров'я. true — гравець щойно впав (здоров'я 0).</summary>
        public bool Damage(float amount)
        {
            if (amount <= 0f || IsDown) return false;
            Health = Mathf.Max(0f, Health - amount);
            if (Health > 0f) return false;
            Condition = PlayerCondition.Downed;
            _timer = 0f;
            return true;
        }

        /// <summary>Додати здоров'я (аптечка). Збитого (Downed) не лікує. true — здоров'я зросло.</summary>
        public bool Heal(float amount)
        {
            if (amount <= 0f || IsDown || Health >= _maxHealth) return false;
            Health = Mathf.Min(_maxHealth, Health + amount);
            return true;
        }

        /// <summary>Збити з ніг на <paramref name="seconds"/>. Збитого (Downed) не чіпає.</summary>
        public bool Knock(float seconds)
        {
            if (IsDown) return false;
            _timer = Condition == PlayerCondition.Knocked ? Mathf.Max(_timer, seconds) : seconds;
            Condition = PlayerCondition.Knocked;
            return true;
        }

        /// <summary>Таймери нокдауну й оглушення. true — стан змінився.</summary>
        public bool Tick(float dt)
        {
            if (Condition != PlayerCondition.Knocked && Condition != PlayerCondition.Stunned) return false;
            _timer -= dt;
            if (_timer > 0f) return false;

            if (Condition == PlayerCondition.Knocked && _stunDuration > 0f)
            {
                Condition = PlayerCondition.Stunned;
                _timer = _stunDuration;
            }
            else
            {
                Condition = PlayerCondition.Normal;
                _timer = 0f;
            }
            return true;
        }

        /// <summary>Товариш підняв збитого.</summary>
        public bool PickUp()
        {
            if (Condition != PlayerCondition.Downed) return false;
            Condition = PlayerCondition.Carried;
            return true;
        }

        /// <summary>Товариш поклав (або впустив) збитого.</summary>
        public bool PutDown()
        {
            if (Condition != PlayerCondition.Carried) return false;
            Condition = PlayerCondition.Downed;
            return true;
        }

        /// <summary>Відновлення (швидка, новий раунд): повне здоров'я, звичайний стан.</summary>
        public void Revive()
        {
            Condition = PlayerCondition.Normal;
            Health = _maxHealth;
            _timer = 0f;
        }
    }

    /// <summary>
    /// Захист костюма від вогню (0..1). Поруч із вогнем шкала тягнеться вниз до «мінімуму»
    /// (чим ближче й сильніше вогонь — тим нижче), нижче мінімуму — пасивно відновлюється.
    /// Коли захисту 0 і гравець у вогні — втрачає здоров'я.
    /// </summary>
    public sealed class SuitHeat
    {
        public float Protection { get; private set; } = 1f;

        /// <summary>
        /// Крок на <paramref name="dt"/> с. <paramref name="exposure"/> — нагрів 0..1 (1 — у вогні).
        /// Повертає шкоду здоров'ю за цей крок.
        /// </summary>
        public float Step(float exposure, float dt, float drainRate, float recoverRate, float damagePerSecond)
        {
            exposure = Mathf.Clamp01(exposure);
            float floor = 1f - exposure;
            Protection = Protection > floor
                ? Mathf.Max(floor, Protection - drainRate * dt)
                : Mathf.Min(floor, Protection + recoverRate * dt);

            bool inFire = exposure >= 1f;
            return inFire && Protection <= 0f ? damagePerSecond * dt : 0f;
        }

        public void Reset() => Protection = 1f;

        /// <summary>
        /// Нагрів від одного вогнища: у радіусі контакту — 1, далі лінійно спадає до 0
        /// на краю радіуса нагріву, з урахуванням сили вогню.
        /// </summary>
        public static float Exposure(float distance, float intensity, float contactRadius, float heatRadius)
        {
            if (distance <= contactRadius) return 1f;
            if (distance >= heatRadius) return 0f;
            float t = 1f - (distance - contactRadius) / Mathf.Max(0.01f, heatRadius - contactRadius);
            return Mathf.Clamp01(intensity) * t;
        }
    }
}

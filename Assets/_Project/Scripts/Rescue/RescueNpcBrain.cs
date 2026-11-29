using UnityEngine;

namespace FireDemo.Rescue
{
    /// <summary>Стан NPC, якого треба врятувати.</summary>
    public enum NpcState : byte
    {
        /// <summary>У шоці: стоїть, відмовляється йти.</summary>
        Cower,
        /// <summary>Б'ється з гравцем.</summary>
        Fight,
        /// <summary>Без тями: мляве тіло, можна нести й викинути.</summary>
        KnockedOut,
        /// <summary>Вилетів з будинку — «врятований» (ховається після приземлення).</summary>
        Rescued,
    }

    /// <summary>Що мозок просить зробити адаптер у цьому тіку.</summary>
    public struct NpcBrainOutput
    {
        /// <summary>Сказати репліку відмови.</summary>
        public bool SayRefuse;
        /// <summary>Почати замах удару по цілі.</summary>
        public bool StartPunch;
        /// <summary>Прокинувся — встати на ноги (і битися).</summary>
        public bool WokeUp;
        /// <summary>Заспокоївся — повернутися на своє місце.</summary>
        public bool CalmedDown;
    }

    /// <summary>
    /// Мозок NPC: шок → вмовляння → бійка → нокаут → (прокинувся / врятований). Чиста логіка без Unity-об'єктів:
    /// відстані й події передає адаптер <see cref="RescueNpc"/> (сервер).
    /// </summary>
    public sealed class RescueNpcBrain
    {
        readonly RescueConfig _config;

        float _endurance;
        int _annoyance;
        float _refuseTimer;
        float _calmTimer;
        float _punchTimer;
        float _knockTimer;

        public NpcState State { get; private set; } = NpcState.Cower;
        /// <summary>Скільки ще витримає ударів (у «кулаках»).</summary>
        public float Endurance => _endurance;
        public int Annoyance => _annoyance;
        /// <summary>Секунд без тями (для прокидання).</summary>
        public float KnockedSeconds => _knockTimer;

        public RescueNpcBrain(RescueConfig config)
        {
            _config = config;
            Reset();
        }

        /// <summary>Початковий стан (новий раунд).</summary>
        public void Reset()
        {
            State = NpcState.Cower;
            _endurance = _config.Endurance;
            _annoyance = 0;
            _refuseTimer = 0f;
            _calmTimer = 0f;
            _punchTimer = 0f;
            _knockTimer = 0f;
        }

        /// <summary>Стан для чекпойнта.</summary>
        public readonly struct Snapshot
        {
            public readonly NpcState State;
            public readonly float Endurance, RefuseTimer, CalmTimer, PunchTimer, KnockTimer;
            public readonly int Annoyance;

            public Snapshot(RescueNpcBrain b)
            {
                State = b.State;
                Endurance = b._endurance;
                Annoyance = b._annoyance;
                RefuseTimer = b._refuseTimer;
                CalmTimer = b._calmTimer;
                PunchTimer = b._punchTimer;
                KnockTimer = b._knockTimer;
            }
        }

        public Snapshot Capture() => new(this);

        public void Restore(in Snapshot s)
        {
            State = s.State;
            _endurance = s.Endurance;
            _annoyance = s.Annoyance;
            _refuseTimer = s.RefuseTimer;
            _calmTimer = s.CalmTimer;
            _punchTimer = s.PunchTimer;
            _knockTimer = s.KnockTimer;
        }

        /// <summary>Гравець вмовляє (E): відмова; набридло — бійка. true — кинувся битися.</summary>
        public bool Persuade()
        {
            if (State != NpcState.Cower) return false;
            _annoyance++;
            if (_annoyance >= _config.AnnoyanceToFight)
            {
                EnterFight();
                return true;
            }
            _refuseTimer = 0f;
            return false;
        }

        /// <summary>Гравець спробував схопити, штовхнув або вдарив — одразу бійка (якщо при тямі).</summary>
        public void Provoke()
        {
            if (State == NpcState.Cower) EnterFight();
            else if (State == NpcState.Fight) _calmTimer = 0f;
        }

        /// <summary>Удар по NPC (кулак 1, сокира більше). true — щойно знепритомнів.</summary>
        public bool Strike(float amount)
        {
            if (State == NpcState.KnockedOut || State == NpcState.Rescued || amount <= 0f) return false;
            _endurance -= amount;
            if (_endurance <= 0f)
            {
                State = NpcState.KnockedOut;
                _knockTimer = 0f;
                return true;
            }
            Provoke();
            return false;
        }

        /// <summary>Вилетів з будинку. true — уперше (подія порятунку).</summary>
        public bool MarkRescued()
        {
            if (State == NpcState.Rescued) return false;
            State = NpcState.Rescued;
            return true;
        }

        /// <param name="dt">Крок, с.</param>
        /// <param name="nearestPlayer">Відстань до найближчого гравця, м (∞ — нікого).</param>
        /// <param name="targetDistance">Відстань до цілі бійки, м (∞ — цілі немає / ціль лежить).</param>
        /// <param name="carried">Тіло зараз хтось несе (не прокидатися в руках).</param>
        public NpcBrainOutput Tick(float dt, float nearestPlayer, float targetDistance, bool carried)
        {
            var output = new NpcBrainOutput();
            switch (State)
            {
                case NpcState.Cower:
                    _refuseTimer -= dt;
                    if (nearestPlayer <= _config.RefuseRadius && _refuseTimer <= 0f)
                    {
                        output.SayRefuse = true;
                        _refuseTimer = _config.RefuseCooldown;
                    }
                    break;

                case NpcState.Fight:
                    _punchTimer -= dt;
                    if (targetDistance <= _config.PunchRange)
                    {
                        _calmTimer = 0f;
                        if (_punchTimer <= 0f)
                        {
                            output.StartPunch = true;
                            _punchTimer = _config.PunchInterval;
                        }
                    }
                    else
                    {
                        _calmTimer += dt;
                        if (_calmTimer >= _config.CalmDownSeconds)
                        {
                            State = NpcState.Cower;
                            _annoyance = 0;
                            _refuseTimer = _config.RefuseCooldown;
                            output.CalmedDown = true;
                        }
                    }
                    break;

                case NpcState.KnockedOut:
                    _knockTimer += dt;
                    if (_knockTimer >= _config.WakeSeconds && !carried)
                    {
                        // Прокинувся злий і з новими силами.
                        _endurance = _config.Endurance;
                        EnterFight();
                        output.WokeUp = true;
                    }
                    break;
            }
            return output;
        }

        void EnterFight()
        {
            State = NpcState.Fight;
            _calmTimer = 0f;
            // Перший удар — після короткої паузи (не миттєво).
            _punchTimer = Mathf.Min(_punchTimer, _config.PunchInterval * 0.5f);
            if (_punchTimer < 0.2f) _punchTimer = 0.2f;
        }
    }

    /// <summary>Правила NPC без стану (геометрія, класифікація ударів).</summary>
    public static class RescueNpcRules
    {
        /// <summary>
        /// Вилетів з будинку: поза корпусом у плані і нижче підлоги свого поверху на <paramref name="drop"/> м.
        /// </summary>
        public static bool IsOutsideBuilding(Vector3 position, Vector2 min, Vector2 max, float floorY, float drop)
        {
            bool inside = position.x > min.x && position.x < max.x && position.z > min.y && position.z < max.y;
            return !inside && position.y < floorY - drop;
        }

        /// <summary>
        /// «Шкода» від поштовху: удар (кулак/сокира) приходить з нульовою швидкістю штовхача
        /// (<c>ImpactPush</c>), поштовх тілом — з ненульовою (<c>PlayerShove</c>) і не ранить.
        /// </summary>
        public static float StrikeDamage(float impulse, Vector3 pusherVelocity, float heavyImpulse, float heavyDamage)
        {
            if (pusherVelocity.sqrMagnitude > 1e-6f) return 0f;
            return impulse >= heavyImpulse ? heavyDamage : 1f;
        }

        /// <summary>Чи N-й удар серії збиває з ніг (<paramref name="every"/> 0 — ніколи).</summary>
        public static bool PunchKnocks(int punchIndex, int every) => every > 0 && punchIndex > 0 && punchIndex % every == 0;

        /// <summary>
        /// Бажана горизонтальна швидкість у бійці: до цілі, поки далі за дальність удару; поза повідцем — назад додому.
        /// </summary>
        public static Vector3 ChaseVelocity(Vector3 position, Vector3 target, Vector3 home, float punchRange, float leash, float speed)
        {
            var toTarget = target - position;
            toTarget.y = 0f;
            var fromHome = target - home;
            fromHome.y = 0f;
            if (fromHome.magnitude > leash)
            {
                var back = home - position;
                back.y = 0f;
                return back.magnitude > 0.3f ? back.normalized * speed : Vector3.zero;
            }
            float distance = toTarget.magnitude;
            if (distance <= punchRange * 0.85f || distance < 1e-4f) return Vector3.zero;
            return toTarget / distance * speed;
        }
    }
}

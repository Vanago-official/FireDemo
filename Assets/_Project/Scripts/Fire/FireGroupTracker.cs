using System;

namespace FireDemo.Fire
{
    /// <summary>Що робити з групою вогню після кроку <see cref="FireGroupTracker.Step"/>.</summary>
    public enum FireGroupAction
    {
        None,
        /// <summary>Недогашена група відновлюється: підпалити всі її погаслі вузли.</summary>
        Regrow,
        /// <summary>Група щойно загашена повністю — більше не відновиться (до нового раунду).</summary>
        Died,
    }

    /// <summary>
    /// Стан однієї групи вогню (чиста логіка, тестується в EditMode). Група — заготовлений набір вузлів, що горять разом.
    /// Вогонь не поширюється; якщо групу загасили не повністю (горить хоч один вузол), то через <c>regrowDelay</c> с
    /// після ОСТАННЬОГО погашеного вузла погаслі вузли спалахують знову — група повертається до початкового розміру, не більше.
    /// Загашена повністю — гасне назавжди. Поки гравці гасять (вузли гаснуть), таймер щоразу починається заново.
    /// </summary>
    public sealed class FireGroupTracker
    {
        readonly int[] _nodes;
        int _lastBurning;
        int _target;
        float _sinceLoss;

        /// <param name="nodes">Вузли групи (індекси в сітці вогню).</param>
        public FireGroupTracker(int[] nodes)
        {
            _nodes = nodes ?? Array.Empty<int>();
            _target = _nodes.Length;
        }

        public int[] Nodes => _nodes;
        public int NodeCount => _nodes.Length;

        /// <summary>Групу вже запалили в цьому раунді.</summary>
        public bool Active { get; private set; }

        /// <summary>Група загашена повністю — більше не горітиме до <see cref="Reset"/>.</summary>
        public bool Dead { get; private set; }

        /// <summary>Скільки вузлів горіло на останньому кроці.</summary>
        public int BurningCount => _lastBurning;

        /// <summary>Скільки секунд минуло від останнього погашеного вузла (поки група недогашена).</summary>
        public float SinceLoss => _sinceLoss;

        /// <summary>
        /// Група запалена (викликати після підпалу): горить <paramref name="target"/> вузлів (−1 — усі). До стількох
        /// група й відновлюється, якщо її недогасили.
        /// </summary>
        public void MarkIgnited(int target = -1)
        {
            if (Dead) return;
            Active = true;
            _target = target < 0 || target > _nodes.Length ? _nodes.Length : target;
            _lastBurning = _target;
            _sinceLoss = 0f;
        }

        /// <summary>Групу щойно гасили: відлік до відновлення — з нуля (поки гасять, не відновлюється).</summary>
        public void Touch() => _sinceLoss = 0f;

        /// <summary>Загасити назавжди (Ansul, пісок на всю групу).</summary>
        public void Kill()
        {
            Dead = true;
            Active = false;
            _lastBurning = 0;
        }

        /// <summary>Новий раунд: група ще не горить.</summary>
        public void Reset()
        {
            Active = false;
            Dead = false;
            _lastBurning = 0;
            _sinceLoss = 0f;
            _target = _nodes.Length;
        }

        /// <summary>Стан для чекпойнта.</summary>
        public readonly struct Snapshot
        {
            public readonly bool Active, Dead;
            public readonly int LastBurning, Target;
            public readonly float SinceLoss;

            public Snapshot(FireGroupTracker t)
            {
                Active = t.Active;
                Dead = t.Dead;
                LastBurning = t._lastBurning;
                Target = t._target;
                SinceLoss = t._sinceLoss;
            }
        }

        public Snapshot Capture() => new(this);

        public void Restore(in Snapshot s)
        {
            Active = s.Active;
            Dead = s.Dead;
            _lastBurning = s.LastBurning;
            _target = s.Target;
            _sinceLoss = s.SinceLoss;
        }

        /// <summary>Крок на <paramref name="dt"/> с. <paramref name="isBurning"/> — чи горить вузол зараз.</summary>
        public FireGroupAction Step(Func<int, bool> isBurning, float dt, float regrowDelay)
        {
            if (!Active || Dead || _nodes.Length == 0) return FireGroupAction.None;

            int burning = 0;
            foreach (int n in _nodes)
                if (isBurning(n)) burning++;

            if (burning == 0)
            {
                Kill();
                return FireGroupAction.Died;
            }

            // Щойно погас ще один вузол — гравці гасять: відлік з нуля.
            if (burning < _lastBurning) _sinceLoss = 0f;
            _lastBurning = burning;

            if (burning >= _target)
            {
                _sinceLoss = 0f;
                return FireGroupAction.None;
            }

            _sinceLoss += dt;
            if (_sinceLoss < regrowDelay) return FireGroupAction.None;
            _sinceLoss = 0f;
            _lastBurning = _target;
            return FireGroupAction.Regrow;
        }

        /// <summary>Номер поверху з назви маркера групи «F{n}_…» (−1 — не поверх, напр. «Alley_Blue»).</summary>
        public static int FloorFromName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length < 2 || (name[0] != 'F' && name[0] != 'f')) return -1;
            int i = 1, floor = 0;
            while (i < name.Length && char.IsDigit(name[i]))
            {
                floor = floor * 10 + (name[i] - '0');
                i++;
            }
            if (i == 1) return -1;
            return i == name.Length || name[i] == '_' ? floor : -1;
        }

        /// <summary>Чи це група електричного (синього) вогню: назва починається з «Alley_Blue».</summary>
        public static bool IsElectricName(string name) =>
            !string.IsNullOrEmpty(name) && name.StartsWith("Alley_Blue", StringComparison.Ordinal);
    }
}

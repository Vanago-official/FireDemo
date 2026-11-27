using System.Text;

namespace FireDemo.Cheats
{
    /// <summary>Чит-код.</summary>
    public enum CheatId : byte
    {
        /// <summary>Повне здоров'я, гасіння, встати, якщо лежить.</summary>
        Hesoyam,
        /// <summary>Безсмертя (вмикається й вимикається).</summary>
        Aezakmi,
        /// <summary>Злам дверей і вікон з одного удару (вмикається й вимикається).</summary>
        Dverigen,
    }

    /// <summary>
    /// Розпізнавання чит-кодів, набраних на клавіатурі під час гри. Чиста логіка: літери складаються в буфер
    /// (регістр не важливий, інші символи пропускаються), код спрацьовує, щойно буфер закінчується ним.
    /// </summary>
    public sealed class CheatCodes
    {
        public static readonly (string Code, CheatId Id)[] All =
        {
            ("HESOYAM", CheatId.Hesoyam),
            ("AEZAKMI", CheatId.Aezakmi),
            ("DVERIGEN", CheatId.Dverigen),
        };

        readonly StringBuilder _buffer = new();
        readonly int _max;

        public CheatCodes()
        {
            foreach (var (code, _) in All)
                if (code.Length > _max) _max = code.Length;
        }

        /// <summary>Додати набраний символ. true — щойно набрано код <paramref name="id"/> (буфер очищується).</summary>
        public bool Push(char c, out CheatId id)
        {
            id = default;
            if (!char.IsLetter(c)) return false;
            _buffer.Append(char.ToUpperInvariant(c));
            if (_buffer.Length > _max) _buffer.Remove(0, _buffer.Length - _max);
            foreach (var (code, cheat) in All)
            {
                if (!EndsWith(code)) continue;
                id = cheat;
                _buffer.Clear();
                return true;
            }
            return false;
        }

        public void Clear() => _buffer.Clear();

        bool EndsWith(string code)
        {
            int offset = _buffer.Length - code.Length;
            if (offset < 0) return false;
            for (int i = 0; i < code.Length; i++)
                if (_buffer[offset + i] != code[i]) return false;
            return true;
        }

        /// <summary>Текст підтвердження для гравця.</summary>
        public static string Describe(CheatId id, bool on) => id switch
        {
            CheatId.Hesoyam => "HESOYAM — здоров'я відновлено",
            CheatId.Aezakmi => on ? "AEZAKMI — безсмертя увімкнено" : "AEZAKMI — безсмертя вимкнено",
            CheatId.Dverigen => on ? "DVERIGEN — двері ламаються з одного удару" : "DVERIGEN — вимкнено",
            _ => id.ToString(),
        };
    }
}

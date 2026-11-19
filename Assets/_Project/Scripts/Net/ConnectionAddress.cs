using System.Net;
using System.Net.Sockets;

namespace FireDemo.Net
{
    /// <summary>
    /// Розбір рядка підключення виду <c>IP</c> або <c>IP:port</c>. Чиста логіка без Unity.
    /// </summary>
    public readonly struct ConnectionAddress
    {
        public readonly string Ip;
        public readonly ushort Port;

        public ConnectionAddress(string ip, ushort port)
        {
            Ip = ip;
            Port = port;
        }

        public override string ToString() => $"{Ip}:{Port}";

        /// <summary>
        /// Пробує розібрати введення користувача. Підтримується лише IPv4
        /// (Unity Transport у нашій конфігурації працює з IPv4).
        /// </summary>
        /// <param name="input">Рядок з поля вводу.</param>
        /// <param name="defaultPort">Порт, якщо в рядку його немає.</param>
        /// <param name="result">Результат розбору.</param>
        /// <returns><c>true</c>, якщо адреса коректна.</returns>
        public static bool TryParse(string input, ushort defaultPort, out ConnectionAddress result)
        {
            result = default;
            if (string.IsNullOrWhiteSpace(input)) return false;

            string text = input.Trim();
            string ipPart = text;
            ushort port = defaultPort;

            int colon = text.IndexOf(':');
            if (colon >= 0)
            {
                // Більше однієї двокрапки — це IPv6 або сміття; не підтримуємо.
                if (text.IndexOf(':', colon + 1) >= 0) return false;
                ipPart = text.Substring(0, colon);
                if (!ushort.TryParse(text.Substring(colon + 1), out port) || port == 0) return false;
            }

            // IPAddress.TryParse приймає скорочення на кшталт "1", тому вимагаємо рівно 4 октети.
            if (ipPart.Split('.').Length != 4) return false;
            if (!IPAddress.TryParse(ipPart, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork) return false;

            result = new ConnectionAddress(ip.ToString(), port);
            return true;
        }
    }
}

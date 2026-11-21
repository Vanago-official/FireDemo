using UnityEngine;

namespace FireDemo.Electric
{
    /// <summary>
    /// Електроприлад (телевізор, мікрохвильовка, пральна машина…): поки стоїть на своєму місці (у розетці)
    /// і щиток поверху під струмом — джерело струму для <see cref="ElectricSystem"/>: електризує калюжу,
    /// в якій стоїть, а вогонь біля нього — електричний. Відтягнеш далі за <see cref="ElectricConfig.DevicePlugRange"/> —
    /// висмикнутий. Стан не синхронізується: рахує лише сервер.
    /// </summary>
    public sealed class PoweredDevice : MonoBehaviour
    {
        /// <summary>Місце, де прилад заспавнили (там розетка).</summary>
        public Vector3 Home { get; private set; }

        void Awake() => Home = transform.position;

        public bool IsPlugged(float range) => PowerRules.IsPlugged(Home, transform.position, range);
    }
}

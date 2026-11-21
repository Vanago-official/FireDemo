using System;
using UnityEngine;

namespace FireDemo.Electric
{
    /// <summary>
    /// Дані електрики будинку (заповнює білдер рівня): щиток кожного поверху й прокладка проводки під стелею.
    /// Щитки поверхів живляться від головного рубильника (<see cref="ElectricPanel"/> з upstream).
    /// Логіку (живлення, вогонь біля проводки) рахує <see cref="ElectricSystem"/> на сервері.
    /// </summary>
    public sealed class BuildingWiring : MonoBehaviour
    {
        [Serializable]
        public struct Run
        {
            public Vector3 From;
            public Vector3 To;
            [Tooltip("Індекс поверху (0 — перший).")]
            public int Floor;
        }

        [Tooltip("Висоти підлог поверхів за зростанням.")]
        [SerializeField] float[] _floorBases = new float[0];
        [Tooltip("Щиток кожного поверху (індекс — як у висотах підлог).")]
        [SerializeField] ElectricPanel[] _floorPanels = new ElectricPanel[0];
        [SerializeField] Run[] _runs = new Run[0];
        [Tooltip("Межі будинку (XZ): поза ними — не будинок.")]
        [SerializeField] Rect _footprint;

        public int RunCount => _runs.Length;
        public Run GetRun(int i) => _runs[i];

        /// <summary>Щиток поверху, на якому точка, або null (поза будинком).</summary>
        public ElectricPanel PanelAt(Vector3 point)
        {
            if (!_footprint.Contains(new Vector2(point.x, point.z))) return null;
            int floor = PowerRules.FloorAt(_floorBases, point.y);
            return floor >= 0 && floor < _floorPanels.Length ? _floorPanels[floor] : null;
        }

        /// <summary>Чи проводка поверху під струмом.</summary>
        public bool IsFloorPowered(int floor) =>
            floor >= 0 && floor < _floorPanels.Length && _floorPanels[floor] != null && _floorPanels[floor].IsPowered;

        /// <summary>Чи точка на тому ж поверсі, що й проводка (між підлогою поверху і наступною).</summary>
        public bool OnFloor(int floor, Vector3 point) => PowerRules.FloorAt(_floorBases, point.y) == floor;
    }
}

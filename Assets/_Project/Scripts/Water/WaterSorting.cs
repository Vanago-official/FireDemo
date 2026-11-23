using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>
    /// Порядок малювання прозорої води: після полум'я й маркерів вогню (sortingOrder 10). Інакше великий меш калюж
    /// (центр меж далеко) малюється раніше за вогонь, і вогонь видно крізь воду перед ним.
    /// </summary>
    public static class WaterSorting
    {
        public const int Order = 11;

        /// <summary>Ставить порядок усім рендерерам об'єкта й дітей.</summary>
        public static void Apply(Component root)
        {
            if (root == null) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true)) r.sortingOrder = Order;
        }
    }
}

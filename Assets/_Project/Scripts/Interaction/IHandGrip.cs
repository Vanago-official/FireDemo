using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>
    /// Предмет сам каже, де тримають рукавиці (на анімованій частині: руків'я сокири, дужка відра), — руки рухаються
    /// разом з анімацією. Без нього рукавиці стоять по боках кореня предмета. Лише локальний візуал.
    /// </summary>
    public interface IHandGrip
    {
        /// <summary>Хват руки <paramref name="side"/> (−1 — ліва, +1 — права): світова позиція й поворот. false — як завжди.</summary>
        bool TryGetGrip(int side, out Vector3 position, out Quaternion rotation);
    }
}

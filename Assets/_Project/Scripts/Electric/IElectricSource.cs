using System.Collections.Generic;
using UnityEngine;

namespace FireDemo.Electric
{
    /// <summary>
    /// Додаткове джерело струму від фічі (обірвані дроти на підлозі тощо). Лежить на NetworkBehaviour
    /// мережевого об'єкта; <see cref="ElectricSystem"/> на сервері щотіку збирає точки живих джерел:
    /// вода, що їх торкається, — під струмом, вогонь поруч — електричний.
    /// </summary>
    public interface IElectricSource
    {
        /// <summary>[Server] Чи джерело зараз під струмом.</summary>
        bool IsLive { get; }

        /// <summary>[Server] Додати точки джерела (кілька — для довгого дроту) у <paramref name="points"/>.</summary>
        void CollectPoints(List<Vector3> points);

        /// <summary>Чи робить джерело вогонь поруч електричним (синім). Інакше — лише вода під струмом.</summary>
        bool ElectrifiesFire => true;
    }
}

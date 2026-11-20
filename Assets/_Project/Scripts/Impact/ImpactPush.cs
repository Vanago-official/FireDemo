using FireDemo.Interaction;
using UnityEngine;

namespace FireDemo.Impact
{
    /// <summary>
    /// [Server] Удар (сокира, кулак) штовхає те, у що влучив: стулку — через <see cref="IShoveable"/>,
    /// динамічне тіло — імпульсом у точці влучання. Гравців тут не штовхаємо — у кожного удару для них свої правила.
    /// </summary>
    public static class ImpactPush
    {
        /// <summary>true — щось штовхнули.</summary>
        public static bool Apply(Collider collider, Vector3 impulse, Vector3 point, ulong byClient)
        {
            if (collider == null || impulse.sqrMagnitude < 1e-6f) return false;

            var shoveable = collider.GetComponentInParent<IShoveable>();
            if (shoveable != null)
            {
                if (shoveable is PlayerBump) return false;
                shoveable.Shove(byClient, impulse, point, Vector3.zero);
                return true;
            }

            var body = collider.attachedRigidbody;
            if (body == null || body.isKinematic) return false;
            body.AddForceAtPosition(impulse, point, ForceMode.Impulse);
            return true;
        }
    }
}

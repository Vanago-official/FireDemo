using UnityEngine;

namespace FireDemo.Axe
{
    /// <summary>Уламок скла з пулу <see cref="GlassShatter"/>: повідомляє власнику про удари (дзенькіт).</summary>
    public sealed class GlassShard : MonoBehaviour
    {
        internal GlassShatter Owner;
        internal int Tinkles;

        void OnCollisionEnter(Collision collision)
        {
            if (Owner != null) Owner.HandleShardImpact(this, collision.relativeVelocity.magnitude);
        }
    }
}

using FireDemo.Core;
using UnityEngine;

namespace FireDemo.Visuals
{
    /// <summary>Числа рівнів графіки: тіні за якістю, туман, bloom. Застосовує <see cref="GraphicsApplier"/>.</summary>
    [CreateAssetMenu(menuName = "FireDemo/Graphics Config", fileName = "GraphicsConfig")]
    public sealed class GraphicsConfig : ScriptableObject
    {
        [System.Serializable]
        public struct ShadowLevel
        {
            [Min(1f)] public float Distance;
            [Tooltip("Роздільність карти тіней сонця: 256…4096.")]
            public int Resolution;
            [Tooltip("М'які краї тіней (дорожче за жорсткі).")]
            public bool Soft;
        }

        [Header("Тіні сонця")]
        public ShadowLevel Low = new() { Distance = 15f, Resolution = 512 };
        public ShadowLevel Medium = new() { Distance = 25f, Resolution = 1024, Soft = true };
        public ShadowLevel High = new() { Distance = 40f, Resolution = 2048, Soft = true };

        [Header("Дальність огляду")]
        [Tooltip("Звідки починається туман, м (не далі за половину дальності огляду).")]
        [Min(0f)] public float FogStart = 45f;
        [Tooltip("Камера бачить трохи далі за кінець туману, м: силуети не обрізаються.")]
        [Min(0f)] public float FarClipMargin = 20f;

        [Header("Bloom (пресет «Красиво»)")]
        [Min(0f)] public float BloomThreshold = 1f;
        [Min(0f)] public float BloomIntensity = 0.6f;
        [Range(0f, 1f)] public float BloomScatter = 0.65f;

        public ShadowLevel Shadow(ShadowSetting quality) => quality switch
        {
            ShadowSetting.Low => Low,
            ShadowSetting.High => High,
            _ => Medium,
        };
    }
}

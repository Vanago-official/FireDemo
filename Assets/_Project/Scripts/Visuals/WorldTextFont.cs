using UnityEngine;

namespace FireDemo.Visuals
{
    /// <summary>
    /// Ставить атлас шрифту <see cref="TextMesh"/> у власний матеріал напису (шейдер FireDemo/WorldText — з
    /// перевіркою глибини). Атлас динамічного шрифту перебудовується, коли з'являються нові символи, —
    /// тоді ставимо його знову. Нічого не синхронізує.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(TextMesh), typeof(MeshRenderer))]
    public sealed class WorldTextFont : MonoBehaviour
    {
        TextMesh _text;
        MeshRenderer _renderer;
        MaterialPropertyBlock _block;

        void OnEnable()
        {
            _text = GetComponent<TextMesh>();
            _renderer = GetComponent<MeshRenderer>();
            _block ??= new MaterialPropertyBlock();
            Font.textureRebuilt += HandleRebuilt;
            Apply();
        }

        void OnDisable() => Font.textureRebuilt -= HandleRebuilt;

        void HandleRebuilt(Font font)
        {
            if (_text != null && font == _text.font) Apply();
        }

        void Apply()
        {
            if (_text == null || _text.font == null || _text.font.material == null) return;
            var atlas = _text.font.material.mainTexture;
            if (atlas == null) return;
            _renderer.GetPropertyBlock(_block);
            _block.SetTexture("_MainTex", atlas);
            _renderer.SetPropertyBlock(_block);
        }
    }
}

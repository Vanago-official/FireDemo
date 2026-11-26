using FireDemo.Core;
using UnityEditor;

namespace FireDemo.EditorTools
{
    /// <summary>Ставить <see cref="GameTicker"/> на <c>[Network]</c> і прив'язує його до <see cref="GameContext"/>.</summary>
    public static class TickerSetup
    {
        [GameSetupStep(100)]
        static void Setup(GameSetupContext ctx)
        {
            if (ctx.Network == null || ctx.Context == null) return;
            var ticker = ctx.Network.GetComponent<GameTicker>();
            if (ticker == null) ticker = ctx.Network.AddComponent<GameTicker>();
            var so = new SerializedObject(ctx.Context);
            so.FindProperty("_ticker").objectReferenceValue = ticker;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}

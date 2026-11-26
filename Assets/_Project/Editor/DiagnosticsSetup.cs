using FireDemo.Diagnostics;
using FireDemo.Fire;
using FireDemo.Net;
using FireDemo.Scenario;
using UnityEditor;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Діагностика в сцені (крок <see cref="GameSetupStepAttribute"/> 900): <see cref="PerfBenchmark"/> на <c>[Network]</c>
    /// з посиланнями на системи. Ідемпотентно.
    /// </summary>
    static class DiagnosticsSetup
    {
        [GameSetupStep(900)]
        static void Setup(GameSetupContext ctx)
        {
            if (ctx.Network == null || ctx.Game == null) return;
            var benchmark = ctx.Network.GetComponent<PerfBenchmark>();
            if (benchmark == null) benchmark = ctx.Network.AddComponent<PerfBenchmark>();
            var so = new SerializedObject(benchmark);
            so.FindProperty("_context").objectReferenceValue = ctx.Context;
            so.FindProperty("_bootstrap").objectReferenceValue = ctx.Network.GetComponent<NetworkBootstrap>();
            so.FindProperty("_director").objectReferenceValue = ctx.Game.GetComponent<ScenarioDirector>();
            so.FindProperty("_fire").objectReferenceValue = ctx.Game.GetComponent<FireSystem>();
            so.FindProperty("_settings").objectReferenceValue = ctx.Network.GetComponent<FireDemo.Core.SettingsService>();
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}

using System.Threading;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;

namespace FireDemo.EditorTools
{
    // One-off batch setup: adds core packages by name (Package Manager picks versions for this editor).
    public static class SetupPackages
    {
        public static void Run()
        {
            var req = Client.AddAndRemove(new[]
            {
                "com.unity.render-pipelines.universal",
                "https://github.com/CoplayDev/unity-mcp.git?path=/MCPForUnity#v10.3.0",
                "com.unity.inputsystem",
                "com.unity.test-framework",
                "com.unity.ugui",
                "com.unity.ide.visualstudio",
                "com.unity.ide.rider",
            }, null);
            while (!req.IsCompleted) Thread.Sleep(200);
            if (req.Status == StatusCode.Success)
            {
                foreach (var p in req.Result) Debug.Log($"[SetupPackages] {p.name} {p.version}");
                EditorApplication.Exit(0);
            }
            else
            {
                Debug.LogError($"[SetupPackages] {req.Error?.message}");
                EditorApplication.Exit(1);
            }
        }
    }
}

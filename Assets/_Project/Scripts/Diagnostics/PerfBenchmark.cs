using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FireDemo.Core;
using FireDemo.Fire;
using FireDemo.Net;
using FireDemo.Player;
using FireDemo.Scenario;
using Unity.Netcode;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace FireDemo.Diagnostics
{
    /// <summary>
    /// Автоматичний замір продуктивності: запуск білду з аргументом <c>-benchmark</c>. Сам стартує демо (хост лише
    /// для себе), пропускає вступ, ставить гравця в точки <see cref="_points"/>, за потреби підпалює поверх і пише
    /// середній кадр, 99-й перцентиль, найгірший кадр і лічильники рендеру в лог (<c>[Perf]</c>) і у файл
    /// <c>benchmark.txt</c> у <see cref="Application.persistentDataPath"/>. Потім закриває гру.
    /// З <c>-presets</c> кожну точку міряє тричі — у пресетах графіки «Продуктивність / Баланс / Красиво»
    /// (без збереження в налаштування гравця). Без аргументу компонент нічого не робить.
    /// Лічильники рендеру є лише в development-білді й редакторі.
    /// </summary>
    public sealed class PerfBenchmark : MonoBehaviour
    {
        [System.Serializable]
        public struct Point
        {
            public string Name;
            public Vector3 Position;
            public float Yaw;
            [Tooltip("Перед заміром підпалити вогонь поблизу (на сервері) і дати йому розгорітися.")]
            public bool Ignite;
        }

        [SerializeField] GameContext _context;
        [SerializeField] NetworkBootstrap _bootstrap;
        [SerializeField] ScenarioDirector _director;
        [SerializeField] FireSystem _fire;
        [SerializeField] SettingsService _settings;
        [Tooltip("Секунди на прогрів у точці перед заміром.")]
        [SerializeField, Min(0f)] float _warmup = 2f;
        [Tooltip("Секунди заміру в кожній точці.")]
        [SerializeField, Min(1f)] float _measure = 6f;
        [Tooltip("Скільки секунд вогонь розгоряється після підпалу.")]
        [SerializeField, Min(0f)] float _fireGrowth = 15f;
        [SerializeField] Point[] _points =
        {
            new() { Name = "street", Position = new Vector3(-9f, 0.05f, 0f), Yaw = 90f },
            new() { Name = "floor1", Position = new Vector3(21f, 0.3f, 4f), Yaw = 180f },
            new() { Name = "floor3", Position = new Vector3(21f, 7.5f, 4f), Yaw = 180f },
            new() { Name = "floor3_fire", Position = new Vector3(21f, 7.5f, 4f), Yaw = 180f, Ignite = true },
            new() { Name = "floor5", Position = new Vector3(21f, 14.7f, 4f), Yaw = 180f },
            new() { Name = "street_fire", Position = new Vector3(-9f, 0.05f, 0f), Yaw = 90f },
        };

        readonly List<float> _frames = new(1024);

        void Start()
        {
            if (!HasArgument("-benchmark")) return;
            StartCoroutine(Run());
        }

        static bool HasArgument(string name)
        {
            foreach (var arg in System.Environment.GetCommandLineArgs())
                if (arg == name) return true;
            return false;
        }

        IEnumerator Run()
        {
            Debug.Log("[Perf] Benchmark started");
            yield return new WaitForSeconds(1f);
            _bootstrap.StartHost(localOnly: true);
            var state = _context.GameState;
            while (state == null || !state.IsSpawned) yield return null;
            state.StartRound();
            while (!_director.IsSpawned) yield return null;
            yield return new WaitForSeconds(1f);
            _director.RequestSkipRpc();
            yield return new WaitForSeconds(3f);

            var report = new StringBuilder();
            report.AppendLine($"FireDemo benchmark {System.DateTime.Now:yyyy-MM-dd HH:mm}  {Screen.width}x{Screen.height}  " +
                              $"{SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType})  quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}");
            foreach (var point in _points)
            {
                var player = LocalPlayer();
                if (player != null) player.TeleportLocal(point.Position, point.Yaw);
                if (point.Ignite) Ignite(point.Position);
                // Телепорт відкладається, поки тіло в ragdoll: чекаємо до 5 с, щоб заміряти саме цю точку.
                float waited = 0f;
                for (; player != null && waited < 5f && (player.transform.position - point.Position).sqrMagnitude > 4f; waited += Time.unscaledDeltaTime)
                    yield return null;
                if (waited >= 5f) Debug.LogWarning($"[Perf] Teleport to {point.Name} not done: player at {player.transform.position}");
                yield return new WaitForSeconds(_warmup + (point.Ignite ? _fireGrowth : 0f));
                if (HasArgument("-presets") && _settings != null) yield return MeasurePresets(point.Name, report);
                else yield return Measure(point.Name, report);
                if (HasArgument("-ab") && !point.Ignite) yield return MeasureVariants(point.Name, report);
            }

            string path = Path.Combine(Application.persistentDataPath, "benchmark.txt");
            File.WriteAllText(path, report.ToString());
            Debug.Log($"[Perf] Benchmark done → {path}\n{report}");
            Application.Quit();
        }

        // A/B (аргумент -ab): пара замірів «як є → без однієї рендер-фічі», щоб дрейф світу (вогонь, фізика) не плутав.
        // Лише діагностика: тут дозволено пошук об'єктів сцени, у грі — ні.
        IEnumerator MeasureVariants(string pointName, StringBuilder report)
        {
            var pipeline = (UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            var cameraData = _context.MainCamera.GetUniversalAdditionalCameraData();
            var sun = RenderSettings.sun;
            float shadowDistance = pipeline.shadowDistance;
            var variants = new (string name, System.Action off, System.Action on)[]
            {
                ("noShadows", () => sun.shadows = LightShadows.None, () => sun.shadows = LightShadows.Hard),
                ("shadow12m", () => pipeline.shadowDistance = 12f, () => pipeline.shadowDistance = shadowDistance),
                ("noPost", () => cameraData.renderPostProcessing = false, () => cameraData.renderPostProcessing = true),
                ("noPointLights", () => SetPointLights(false), () => SetPointLights(true)),
                ("noParticles", () => SetParticles(false), () => SetParticles(true)),
                ("noOpaqueTex", () => cameraData.requiresColorOption = CameraOverrideOption.Off, () => cameraData.requiresColorOption = CameraOverrideOption.UsePipelineSettings),
                ("scale0.8", () => pipeline.renderScale = 0.8f, () => pipeline.renderScale = 1f),
            };
            float measure = _measure;
            _measure = 2.5f;
            foreach (var v in variants)
            {
                yield return Measure($"{pointName} base", report);
                v.off();
                yield return new WaitForSeconds(0.3f);
                yield return Measure($"{pointName} {v.name}", report);
                v.on();
            }
            _measure = measure;
        }

        // Пресети графіки по черзі, без збереження (бенчмарк закриває гру, збережені налаштування гравця не змінюються).
        IEnumerator MeasurePresets(string pointName, StringBuilder report)
        {
            var graphics = _settings.Settings.Graphics;
            foreach (var preset in new[] { GraphicsPreset.Performance, GraphicsPreset.Balanced, GraphicsPreset.Beautiful })
            {
                graphics.ApplyPreset(preset);
                _settings.Apply();
                yield return new WaitForSeconds(0.5f);
                yield return Measure($"{pointName} {preset}", report);
            }
        }

        readonly List<Light> _hiddenLights = new();
        readonly List<Renderer> _hiddenRenderers = new();

        void SetPointLights(bool on)
        {
            if (on) { foreach (var l in _hiddenLights) if (l) l.enabled = true; return; }
            _hiddenLights.Clear();
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Point && l.enabled) { l.enabled = false; _hiddenLights.Add(l); }
        }

        void SetParticles(bool on)
        {
            if (on) { foreach (var r in _hiddenRenderers) if (r) r.enabled = true; return; }
            _hiddenRenderers.Clear();
            foreach (var r in FindObjectsByType<ParticleSystemRenderer>(FindObjectsSortMode.None))
                if (r.enabled) { r.enabled = false; _hiddenRenderers.Add(r); }
        }

        IEnumerator Measure(string name, StringBuilder report)
        {
            using var batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            using var setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            using var triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            using var shadows = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count");
            var markers = new ProfilerRecorder[Markers.Length];
            var markerSums = new long[Markers.Length];
            for (int m = 0; m < Markers.Length; m++) markers[m] = new ProfilerRecorder(Markers[m].marker);
            foreach (var r in markers) r.Start();
            long batchSum = 0, setPassSum = 0, triSum = 0, shadowSum = 0;
            _frames.Clear();
            float end = Time.unscaledTime + _measure;
            while (Time.unscaledTime < end)
            {
                yield return null;
                _frames.Add(Time.unscaledDeltaTime * 1000f);
                batchSum += batches.LastValue;
                setPassSum += setPass.LastValue;
                triSum += triangles.LastValue;
                shadowSum += shadows.LastValue;
                for (int m = 0; m < markers.Length; m++) markerSums[m] += markers[m].LastValue;
            }
            foreach (var r in markers) r.Dispose();
            int n = Mathf.Max(1, _frames.Count);
            float total = 0f;
            foreach (float f in _frames) total += f;
            _frames.Sort();
            float avg = total / n;
            float p99 = _frames[Mathf.Min(_frames.Count - 1, (int)(_frames.Count * 0.99f))];
            float worst = _frames[^1];
            var camera = _context.MainCamera != null ? _context.MainCamera.transform.position : Vector3.zero;
            string line = $"{name,-12} fps {1000f / avg,5:0.0}  avg {avg,5:0.0} ms  p99 {p99,5:0.0} ms  worst {worst,5:0.0} ms  " +
                          $"batches {batchSum / n,5}  setpass {setPassSum / n,4}  tris {triSum / n,7}  shadowCasters {shadowSum / n,4}  cam {camera}";
            var cpu = new StringBuilder("             cpu ms:");
            for (int m = 0; m < Markers.Length; m++) cpu.Append($" {Markers[m].label} {markerSums[m] / n / 1e6f:0.0}");
            report.AppendLine(line).AppendLine(cpu.ToString());
            Debug.Log($"[Perf] {line}\n{cpu}");
        }

        // Маркери CPU головного потоку (є в development-білді). wait — очікування GPU/present: велике — впираємось у GPU.
        static readonly (string label, string marker)[] Markers =
        {
            ("loop", "PlayerLoop"),
            ("scripts", "Update.ScriptRunBehaviourUpdate"),
            ("late", "PreLateUpdate.ScriptRunBehaviourLateUpdate"),
            ("fixedScripts", "FixedUpdate.ScriptRunBehaviourFixedUpdate"),
            ("physics", "FixedUpdate.PhysicsFixedUpdate"),
            ("particles", "ParticleSystem.Update"),
            ("anim", "PreLateUpdate.DirectorUpdateAnimationEnd"),
            ("render", "PostLateUpdate.FinishFrameRendering"),
            ("wait", "Gfx.WaitForPresentOnGfxThread"),
            ("waitGfx", "Gfx.WaitForGfxCommandsFromMainThread"),
        };

        static PlayerController LocalPlayer()
        {
            var manager = NetworkManager.Singleton;
            var playerObject = manager != null ? manager.LocalClient?.PlayerObject : null;
            return playerObject != null ? playerObject.GetComponent<PlayerController>() : null;
        }

        // [Server] Хост підпалює поверх за ~12 м від точки (у полі зору, але не на гравцеві — інакше нокдаун зриває телепорт).
        void Ignite(Vector3 position)
        {
            if (_fire == null || !_fire.IsServer) return;
            for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
                _fire.IgniteAt(position + new Vector3(x * 4f, -0.3f, z * 4f - 12f), 3f);
        }
    }
}

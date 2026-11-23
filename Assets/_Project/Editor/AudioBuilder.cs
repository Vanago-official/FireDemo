using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using FireDemo.Audio;
using FireDemo.Axe;
using FireDemo.Core;
using FireDemo.Electric;
using FireDemo.Extinguish;
using FireDemo.Fire;
using FireDemo.Health;
using FireDemo.Hose;
using FireDemo.Interaction;
using FireDemo.Player;
using FireDemo.Scenario;
using FireDemo.Water;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Звук: налаштування імпорту кліпів <c>Audio/</c> (їх генерує <c>tools/audio/synth_sounds.py</c>), бібліотека
    /// <see cref="SoundLibrary"/>, компоненти в сцені (<see cref="SoundPool"/> на <c>[Network]</c>, <see cref="FireAudio"/> і
    /// <see cref="WorldAudio"/> на <c>[Game]</c>, <see cref="UiAudio"/> на полотнах з кнопками, скло вікон), на префабах
    /// (<see cref="PlayerAudio"/>, <see cref="ImpactAudio"/>) і кліпи шахеда й вибуху. Ідемпотентно — можна запускати
    /// скільки завгодно; <c>M1SceneBuilder</c> викликає його в кінці побудови сцени й перебудови рівня.
    /// Мережевих компонентів не додає — хеші префабів не змінюються.
    /// </summary>
    public static class AudioBuilder
    {
        const string Root = "Assets/_Project";
        const string AudioFolder = Root + "/Audio";
        const string LibraryPath = Root + "/Settings/Audio/SoundLibrary.asset";
        const string ScenePath = Root + "/Scenes/Main.unity";
        const string PlayerPrefabPath = Root + "/Prefabs/Player.prefab";
        const string PropsFolder = Root + "/Prefabs/Props";

        /// <summary>Параметри звуку: файл (без _N і .ogg), гучність, розкид тону, 3D, дальність, кулдаун, пріоритет.</summary>
        readonly struct Spec
        {
            public readonly string File;
            public readonly float Volume, PitchMin, PitchMax, Spatial, MaxDistance, Cooldown;
            public readonly int Priority;

            public Spec(string file, float volume = 1f, float pitchSpread = 0.06f, float spatial = 1f, float maxDistance = 30f,
                float cooldown = 0.04f, int priority = 128)
            {
                File = file;
                Volume = volume;
                PitchMin = 1f - pitchSpread;
                PitchMax = 1f + pitchSpread;
                Spatial = spatial;
                MaxDistance = maxDistance;
                Cooldown = cooldown;
                Priority = priority;
            }
        }

        static readonly Dictionary<SoundId, Spec> Specs = new()
        {
            [SoundId.FireLoop] = new Spec("fire_loop", 0.7f, 0f, maxDistance: 28f, priority: 60),
            [SoundId.FireIgnite] = new Spec("fire_ignite", 0.8f, 0.1f, maxDistance: 30f, cooldown: 0.3f, priority: 90),
            [SoundId.FireSizzle] = new Spec("fire_sizzle", 0.7f, 0.12f, maxDistance: 22f, cooldown: 0.15f, priority: 100),
            [SoundId.FireCrumble] = new Spec("fire_crumble", 0.8f, 0.1f, maxDistance: 25f, priority: 110),
            [SoundId.PlayerBurningLoop] = new Spec("player_burning_loop", 0.8f, 0f, maxDistance: 20f, priority: 40),

            [SoundId.GlassBreak] = new Spec("glass_break", 1f, 0.08f, maxDistance: 45f, priority: 50),
            [SoundId.WoodBreak] = new Spec("wood_break", 1f, 0.08f, maxDistance: 40f, priority: 60),
            [SoundId.AxeHit] = new Spec("axe_hit", 0.9f, 0.08f, maxDistance: 30f, priority: 70),
            [SoundId.AxeSwing] = new Spec("axe_swing", 0.6f, 0.1f, maxDistance: 15f, priority: 120),
            [SoundId.PunchSwing] = new Spec("punch_swing", 0.45f, 0.12f, maxDistance: 12f, priority: 140),
            [SoundId.PunchHit] = new Spec("punch_hit", 0.9f, 0.1f, maxDistance: 25f, priority: 70),
            [SoundId.BodyThud] = new Spec("body_thud", 0.9f, 0.1f, maxDistance: 20f, cooldown: 0.12f, priority: 90),
            [SoundId.PropImpact] = new Spec("prop_impact", 0.7f, 0.12f, maxDistance: 25f, cooldown: 0.05f, priority: 150),
            [SoundId.PropImpactMetal] = new Spec("prop_impact_metal", 0.6f, 0.1f, maxDistance: 25f, cooldown: 0.06f, priority: 150),
            [SoundId.GlassTinkle] = new Spec("glass_tinkle", 0.45f, 0.15f, maxDistance: 18f, cooldown: 0.025f, priority: 190),
            [SoundId.RubbleImpact] = new Spec("rubble_impact", 1f, 0.12f, maxDistance: 60f, cooldown: 0.06f, priority: 60),
            [SoundId.CrowdMurmurLoop] = new Spec("crowd_murmur_loop", 0.7f, 0f, spatial: 0.3f, maxDistance: 60f, priority: 70),

            [SoundId.Footstep] = new Spec("footstep", 0.45f, 0.1f, maxDistance: 18f, cooldown: 0f, priority: 170),
            [SoundId.FootstepWet] = new Spec("footstep_wet", 0.55f, 0.1f, maxDistance: 18f, cooldown: 0f, priority: 170),
            [SoundId.ItemPickup] = new Spec("item_pickup", 0.5f, 0.1f, maxDistance: 10f, priority: 160),
            [SoundId.Knockdown] = new Spec("knockdown", 0.9f, 0.08f, maxDistance: 30f, cooldown: 0.2f, priority: 40),
            [SoundId.HeartbeatLoop] = new Spec("heartbeat_loop", 0.9f, 0f, spatial: 0f, priority: 20),

            [SoundId.DoorCreak] = new Spec("door_creak", 0.5f, 0.12f, maxDistance: 18f, cooldown: 0.1f, priority: 160),
            [SoundId.DoorSlam] = new Spec("door_slam", 0.9f, 0.08f, maxDistance: 35f, cooldown: 0.1f, priority: 90),
            [SoundId.SwitchClick] = new Spec("switch_click", 0.6f, 0.05f, maxDistance: 12f, priority: 150),

            [SoundId.WaterSprayLoop] = new Spec("water_spray_loop", 0.6f, 0f, maxDistance: 22f, priority: 50),
            [SoundId.PowderSprayLoop] = new Spec("powder_spray_loop", 0.6f, 0f, maxDistance: 22f, priority: 50),
            [SoundId.HoseLoop] = new Spec("hose_loop", 0.75f, 0f, maxDistance: 30f, priority: 45),
            [SoundId.GeyserLoop] = new Spec("geyser_loop", 0.8f, 0f, maxDistance: 40f, priority: 55),
            [SoundId.CanisterBurst] = new Spec("canister_burst", 1f, 0.08f, maxDistance: 45f, priority: 40),
            [SoundId.BucketSplash] = new Spec("bucket_splash", 0.9f, 0.08f, maxDistance: 25f, priority: 70),
            [SoundId.SandSplash] = new Spec("sand_splash", 0.8f, 0.08f, maxDistance: 20f, priority: 80),
            [SoundId.WaterDrip] = new Spec("water_drip", 0.35f, 0.2f, maxDistance: 14f, cooldown: 0.05f, priority: 200),
            [SoundId.Slip] = new Spec("slip", 0.8f, 0.05f, maxDistance: 30f, cooldown: 0.2f, priority: 40),

            [SoundId.Zap] = new Spec("zap", 0.9f, 0.1f, maxDistance: 30f, cooldown: 0.12f, priority: 40),
            [SoundId.ElectricHumLoop] = new Spec("electric_hum_loop", 0.5f, 0f, maxDistance: 14f, priority: 100),

            [SoundId.UiClick] = new Spec("ui_click", 0.6f, 0.03f, spatial: 0f, cooldown: 0.03f, priority: 10),
            [SoundId.UiHover] = new Spec("ui_hover", 0.35f, 0.04f, spatial: 0f, cooldown: 0.03f, priority: 30),
            [SoundId.RoundStart] = new Spec("round_start", 0.7f, 0f, spatial: 0f, cooldown: 1f, priority: 5),
            [SoundId.RoundEnd] = new Spec("round_end", 0.7f, 0f, spatial: 0f, cooldown: 1f, priority: 5),
            [SoundId.AmbientCityLoop] = new Spec("ambient_city_loop", 0.5f, 0f, spatial: 0f, priority: 200),

            // Механіки поверхів (tools/audio/synth_building.py).
            [SoundId.LeverPull] = new Spec("lever_pull", 0.9f, 0.04f, maxDistance: 25f, cooldown: 0.3f, priority: 40),
            [SoundId.SprinklerLoop] = new Spec("sprinkler_loop", 0.7f, 0f, maxDistance: 30f, priority: 45),
            [SoundId.CeilingCollapse] = new Spec("ceiling_collapse", 1f, 0.05f, maxDistance: 60f, cooldown: 1f, priority: 10),
            [SoundId.PlankPlace] = new Spec("plank_place", 0.9f, 0.08f, maxDistance: 25f, cooldown: 0.1f, priority: 70),
            [SoundId.MedkitUse] = new Spec("medkit_use", 0.8f, 0.05f, maxDistance: 15f, cooldown: 0.3f, priority: 60),
            [SoundId.BeamCreak] = new Spec("beam_creak", 0.8f, 0.1f, maxDistance: 25f, cooldown: 0.8f, priority: 80),
            [SoundId.HitBlocked] = new Spec("hit_blocked", 0.8f, 0.08f, maxDistance: 20f, cooldown: 0.15f, priority: 70),

            // Місія.
            [SoundId.AllClearSiren] = new Spec("all_clear_siren", 0.8f, 0f, spatial: 0f, cooldown: 2f, priority: 5),
            [SoundId.TapeRewind] = new Spec("tape_rewind", 0.8f, 0f, spatial: 0f, cooldown: 1f, priority: 5),
            [SoundId.TimerTick] = new Spec("timer_tick", 0.5f, 0.02f, spatial: 0f, cooldown: 0.3f, priority: 20),
            [SoundId.GameOverStinger] = new Spec("game_over_stinger", 0.9f, 0f, spatial: 0f, cooldown: 1f, priority: 5),
            [SoundId.CatMeow] = new Spec("cat_meow", 0.8f, 0.1f, maxDistance: 25f, cooldown: 1.5f, priority: 60),
            // Вибух ракети спуску: гучно й далеко (вступний вибух шахеда — окреме джерело ExplosionFlash).
            [SoundId.Explosion] = new Spec("explosion", 1f, 0.08f, spatial: 0.35f, maxDistance: 400f, cooldown: 0.3f, priority: 2),
            [SoundId.MissileWhistle] = new Spec("missile_whistle", 1f, 0.04f, spatial: 0f, cooldown: 0.5f, priority: 3),

            // Голоси (tools/audio/voices.py, Piper). Рація — 2D, без розкиду тону.
            [SoundId.VoiceCrowdOmg] = new Spec("voice_crowd_omg", 1f, 0.06f, maxDistance: 70f, cooldown: 0.2f, priority: 15),
            [SoundId.VoiceCrowdScream] = new Spec("voice_crowd_scream", 0.9f, 0.1f, maxDistance: 70f, cooldown: 0.1f, priority: 25),
            [SoundId.VoiceNpcRefuse] = new Spec("voice_npc_refuse", 1f, 0.05f, maxDistance: 25f, cooldown: 1.5f, priority: 20),
            [SoundId.VoiceNpcHurt] = new Spec("voice_npc_hurt", 1f, 0.08f, maxDistance: 22f, cooldown: 0.3f, priority: 30),
            [SoundId.VoiceNpcFight] = new Spec("voice_npc_fight", 1f, 0.06f, maxDistance: 22f, cooldown: 0.8f, priority: 30),
            [SoundId.VoiceRadioIntro] = new Spec("voice_radio_intro", 1f, 0f, spatial: 0f, cooldown: 1f, priority: 1),
            [SoundId.VoiceRadioFloor2] = new Spec("voice_radio_floor2", 1f, 0f, spatial: 0f, cooldown: 1f, priority: 1),
            [SoundId.VoiceRadioPowerCut] = new Spec("voice_radio_power_cut", 1f, 0f, spatial: 0f, cooldown: 1f, priority: 1),
            [SoundId.VoiceRadioShaheds] = new Spec("voice_radio_shaheds", 1f, 0f, spatial: 0f, cooldown: 1f, priority: 1),
            [SoundId.VoiceRadioHurry] = new Spec("voice_radio_hurry", 1f, 0f, spatial: 0f, cooldown: 1f, priority: 1),
            [SoundId.VoiceRadioAllClear] = new Spec("voice_radio_all_clear", 1f, 0f, spatial: 0f, cooldown: 1f, priority: 1),
            [SoundId.VoiceRadioGameOver] = new Spec("voice_radio_game_over", 1f, 0f, spatial: 0f, cooldown: 1f, priority: 1),
            [SoundId.VoiceRadioCatFound] = new Spec("voice_radio_cat_found", 1f, 0f, spatial: 0f, cooldown: 1f, priority: 1),
        };

        [MenuItem("FireDemo/Setup/Build Audio")]
        public static void BuildFromMenu()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                Debug.LogError($"[Audio] Open {ScenePath} first");
                return;
            }
            Apply();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Усе разом для відкритої сцени Main (без збереження сцени — це робить викликач).</summary>
        public static void Apply()
        {
            ConfigureImport();
            var library = BuildLibrary();
            SetupPrefabs();
            SetupScene(library);
            Debug.Log("[Audio] Audio set up");
        }

        // ---------- Кліпи ----------

        static void ConfigureImport()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { AudioFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is not AudioImporter importer) continue;
                bool music = path.Contains("/Music/");
                bool longClip = music || Path.GetFileNameWithoutExtension(path).StartsWith("ambient") ||
                                Path.GetFileNameWithoutExtension(path) == "explosion";
                var settings = importer.defaultSampleSettings;
                // Музика — стерео й потоком з диска (довгі треки не тримаємо в RAM).
                settings.loadType = music ? AudioClipLoadType.Streaming
                    : longClip ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = music ? 0.5f : 0.6f;
                settings.preloadAudioData = !music;
                bool mono = !music;
                bool changed = importer.forceToMono != mono || !Same(importer.defaultSampleSettings, settings) ||
                               importer.loadInBackground;
                if (!changed) continue;
                importer.forceToMono = mono;
                importer.loadInBackground = false;
                importer.defaultSampleSettings = settings;
                importer.SaveAndReimport();
            }
        }

        static bool Same(AudioImporterSampleSettings a, AudioImporterSampleSettings b) =>
            a.loadType == b.loadType && a.compressionFormat == b.compressionFormat &&
            Mathf.Approximately(a.quality, b.quality) && a.preloadAudioData == b.preloadAudioData;

        static SoundLibrary BuildLibrary()
        {
            if (!AssetDatabase.IsValidFolder(Root + "/Settings/Audio")) AssetDatabase.CreateFolder(Root + "/Settings", "Audio");
            var library = AssetDatabase.LoadAssetAtPath<SoundLibrary>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<SoundLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }

            var clips = new List<AudioClip>();
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { AudioFolder }))
                clips.Add(AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(guid)));

            // Налаштування, які вже правили руками в ассеті, не перетираємо — лише кліпи.
            var existing = new Dictionary<SoundId, SoundEntry>();
            foreach (var e in library.Entries)
            {
                if (e != null) existing[e.Id] = e;
            }
            var entries = new List<SoundEntry>();
            foreach (var (id, spec) in Specs)
            {
                if (!existing.TryGetValue(id, out var entry))
                {
                    entry = new SoundEntry
                    {
                        Id = id,
                        Volume = spec.Volume,
                        Pitch = new Vector2(spec.PitchMin, spec.PitchMax),
                        Spatial = spec.Spatial,
                        MaxDistance = spec.MaxDistance,
                        Cooldown = spec.Cooldown,
                        Priority = spec.Priority,
                    };
                }
                var pattern = new Regex("^" + Regex.Escape(spec.File) + @"(_\d+)?$");
                var matched = clips.FindAll(c => c != null && pattern.IsMatch(c.name));
                matched.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
                if (matched.Count == 0) Debug.LogWarning($"[Audio] No clips for {id} ({spec.File}) — run tools/audio/synth_sounds.py");
                entry.Clips = matched.ToArray();
                entries.Add(entry);
            }
            library.Entries = entries;
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            return library;
        }

        static AudioClip Clip(string file) =>
            AssetDatabase.FindAssets(file + " t:AudioClip", new[] { AudioFolder }) is { Length: > 0 } guids
                ? FindExact(guids, file)
                : null;

        static AudioClip FindExact(string[] guids, string file)
        {
            foreach (var guid in guids)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(guid));
                if (clip != null && clip.name == file) return clip;
            }
            return null;
        }

        // ---------- Префаби ----------

        static void SetupPrefabs()
        {
            EditPrefab(PlayerPrefabPath, root =>
            {
                var audio = Ensure<PlayerAudio>(root);
                Set(audio, so =>
                {
                    so.FindProperty("_health").objectReferenceValue = root.GetComponent<PlayerHealth>();
                    so.FindProperty("_physicsBody").objectReferenceValue = root.GetComponent<PlayerPhysicsBody>();
                });
            });

            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { PropsFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset == null || !NeedsImpactAudio(asset)) continue;
                EditPrefab(path, root => SetupImpact(root));
            }
        }

        static bool NeedsImpactAudio(GameObject go) =>
            go.TryGetComponent<Rigidbody>(out _) && (go.TryGetComponent<PickupItem>(out _) || go.TryGetComponent<CarryableBody>(out _));

        static void SetupImpact(GameObject root)
        {
            bool metal = root.GetComponent<SprayTool>() != null || root.GetComponent<AxeTool>() != null ||
                         root.GetComponent<HoseTool>() != null || root.GetComponent<HairDryer>() != null;
            var impact = Ensure<ImpactAudio>(root);
            Set(impact, so => so.FindProperty("_metal").boolValue = metal);
        }

        static void EditPrefab(string path, System.Action<GameObject> edit)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            if (root == null) return;
            try
            {
                edit(root);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // ---------- Сцена ----------

        static void SetupScene(SoundLibrary library)
        {
            var network = GameObject.Find("[Network]");
            var game = GameObject.Find("[Game]");
            var context = network != null ? network.GetComponent<GameContext>() : null;
            if (context == null || game == null)
            {
                Debug.LogError("[Audio] [Network] with GameContext or [Game] not found — run Build Main Scene once");
                return;
            }

            var pool = Ensure<SoundPool>(network);
            Set(pool, so =>
            {
                so.FindProperty("_context").objectReferenceValue = context;
                so.FindProperty("_library").objectReferenceValue = library;
            });

            var fire = Ensure<FireAudio>(game);
            Set(fire, so =>
            {
                so.FindProperty("_context").objectReferenceValue = context;
                so.FindProperty("_fire").objectReferenceValue = game.GetComponent<FireSystem>();
            });

            var world = Ensure<WorldAudio>(game);
            Set(world, so =>
            {
                so.FindProperty("_context").objectReferenceValue = context;
                var fluids = game.GetComponents<PuddleSystem>();
                var list = so.FindProperty("_fluids");
                list.arraySize = fluids.Length;
                for (int i = 0; i < fluids.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = fluids[i];
            });

            // Полотна з кнопками (меню, налаштування).
            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!canvas.isRootCanvas || canvas.GetComponentInChildren<UnityEngine.UI.Selectable>(true) == null) continue;
                var ui = Ensure<UiAudio>(canvas.gameObject);
                Set(ui, so => so.FindProperty("_context").objectReferenceValue = context);
            }

            // Скло вікон дзенькає.
            foreach (var breakable in Object.FindObjectsByType<Breakable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Set(breakable, so =>
                {
                    bool glass = so.FindProperty("_displayName").stringValue == "window";
                    so.FindProperty("_glass").boolValue = glass;
                });
            }

            // Фізичні предмети, поставлені в сцену (не з префабів Props).
            foreach (var body in Object.FindObjectsByType<Rigidbody>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var go = body.gameObject;
                if (!NeedsImpactAudio(go) || PrefabUtility.IsPartOfPrefabInstance(go)) continue;
                SetupImpact(go);
            }

            // Шахед і вибух вступу.
            foreach (var drone in Object.FindObjectsByType<ShahedDrone>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                AssignClip(drone, "_buzz", Clip("drone_buzz_loop"));
            foreach (var drone in Object.FindObjectsByType<ShahedDrone>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                AssignClip(drone, "_dive", Clip("drone_dive"));
            foreach (var flash in Object.FindObjectsByType<ExplosionFlash>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                AssignClip(flash, "_boom", Clip("explosion"));
            foreach (var aftermath in Object.FindObjectsByType<BlastAftermath>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                AssignClip(aftermath, "_earRing", Clip("ear_ring"));

            // Сирени: пожежна — виття, швидка — часте «йо-йо».
            foreach (var vehicle in Object.FindObjectsByType<EmergencyVehicle>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                AssignClip(vehicle, "_siren", Clip(vehicle.name.Contains("Ambulance") ? "siren_yelp_loop" : "siren_wail_loop"));

            // Шматки фасаду гуркочуть бетоном.
            foreach (var breach in Object.FindObjectsByType<FacadeBreach>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var chunks = new SerializedObject(breach).FindProperty("_chunks");
                for (int i = 0; i < chunks.arraySize; i++)
                {
                    if (chunks.GetArrayElementAtIndex(i).objectReferenceValue is not Rigidbody body) continue;
                    var impact = Ensure<ImpactAudio>(body.gameObject);
                    Set(impact, so =>
                    {
                        so.FindProperty("_sound").intValue = (int)SoundId.RubbleImpact;
                        so.FindProperty("_minImpactSpeed").floatValue = 2.5f;
                        so.FindProperty("_loudImpactSpeed").floatValue = 12f;
                    });
                }
            }
        }

        static void AssignClip(Object owner, string field, AudioClip clip)
        {
            var so = new SerializedObject(owner);
            var source = so.FindProperty(field).objectReferenceValue as AudioSource;
            if (source == null || clip == null) return;
            source.clip = clip;
            EditorUtility.SetDirty(source);
        }

        // ---------- Утиліти ----------

        static T Ensure<T>(GameObject go) where T : Component =>
            go.TryGetComponent<T>(out var existing) ? existing : go.AddComponent<T>();

        static void Set(Object target, System.Action<SerializedObject> edit)
        {
            var so = new SerializedObject(target);
            edit(so);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}

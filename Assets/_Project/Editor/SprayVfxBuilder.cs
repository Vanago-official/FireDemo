using UnityEditor;
using UnityEngine;
using FireDemo.Water;
using UnityEngine.Rendering;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Префаби частинок спреїв: дрібна мряка (пульверизатор), струмінь води, струмінь піни;
    /// бризки води й піску з відра. Водяні — на краплях <see cref="WaterVfxBuilder.Droplet"/> з колізією.
    /// Ліміт частинок малий — для Intel HD 5500. М'яку текстуру бере у <see cref="FireVfxBuilder"/>.
    /// </summary>
    public static class SprayVfxBuilder
    {
        const string VfxRoot = "Assets/_Project/VFX";

        public static ParticleSystem Mist { get; private set; }
        public static ParticleSystem Water { get; private set; }
        public static ParticleSystem Foam { get; private set; }
        public static ParticleSystem HoseJet { get; private set; }
        public static ParticleSystem HydrantGeyser { get; private set; }
        public static ParticleSystem WoodChips { get; private set; }
        public static ParticleSystem GlassShards { get; private set; }
        public static ParticleSystem SplashWater { get; private set; }
        public static ParticleSystem SplashSand { get; private set; }

        public static void BuildAll()
        {
            var texture = FireVfxBuilder.LoadOrCreateSoftCircle();
            var material = FireVfxBuilder.ParticleMaterial("Spray", texture, Color.white, additive: false);
            var droplet = WaterVfxBuilder.Droplet;

            // Вода — краплі-лінзи (FireDemo/WaterDroplet), що б'ються об світ і лишають бризки й мокрі плями;
            // у струменів довкола ще й легка мряка.
            // Розміри — мультяшні: краплі більші, ніж були б справжні.
            Mist = Build("SprayMist", droplet, new Spec
            {
                Speed = new Vector2(4f, 5.5f), Lifetime = new Vector2(0.35f, 0.55f), Size = new Vector2(0.09f, 0.16f),
                Color = new Color(0.92f, 0.97f, 1f, 0.9f), Gravity = 0.3f, Rate = 60f, Angle = 12f, Max = 60,
                Water = true, MistRate = 12f, MistMaterial = material,
            });
            // Гравітація струменів — повна (1): краплі рідини з сопла летять тією самою дугою (SprayConfig.StreamSpeed).
            Water = Build("SprayWater", droplet, new Spec
            {
                Speed = new Vector2(11f, 13f), Lifetime = new Vector2(0.6f, 0.8f), Size = new Vector2(0.18f, 0.32f),
                Color = new Color(0.92f, 0.97f, 1f, 1f), Gravity = 1f, Rate = 110f, Angle = 2.5f, Max = 120, Stretch = true,
                Water = true, MistRate = 18f, MistMaterial = material,
            });
            // Піна — білі пухкі кульки, що б'ються об світ (без мокрих плям — це не вода).
            Foam = Build("SprayFoam", WaterVfxBuilder.FoamDroplet, new Spec
            {
                Speed = new Vector2(9f, 11f), Lifetime = new Vector2(0.7f, 0.9f), Size = new Vector2(0.22f, 0.4f),
                Color = Color.white, Gravity = 1f, Rate = 70f, Angle = 4f, Max = 90, Collide = true,
            });
            // Струмінь шланга — довший і щільніший за вогнегасник.
            HoseJet = Build("HoseJet", droplet, new Spec
            {
                Speed = new Vector2(16f, 18f), Lifetime = new Vector2(0.8f, 1f), Size = new Vector2(0.26f, 0.45f),
                Color = new Color(0.92f, 0.97f, 1f, 1f), Gravity = 1f, Rate = 150f, Angle = 2.5f, Max = 160, Stretch = true,
                Water = true, MistRate = 25f, MistMaterial = material,
            });
            // Гейзер з розірваного гідранта: стовп угору, що падає бризками.
            HydrantGeyser = Build("HydrantGeyser", droplet, new Spec
            {
                Speed = new Vector2(11f, 13f), Lifetime = new Vector2(1.6f, 2f), Size = new Vector2(0.36f, 0.6f),
                Color = new Color(0.92f, 0.97f, 1f, 1f), Gravity = 1f, Rate = 130f, Angle = 7f, Max = 260, Stretch = true,
                Water = true, MistRate = 30f, MistMaterial = material,
            });
            // Уламки від сокири: емісії немає — пачку випускає Breakable.
            WoodChips = Build("WoodChips", material, new Spec
            {
                Speed = new Vector2(2f, 4.5f), Lifetime = new Vector2(0.6f, 1f), Size = new Vector2(0.05f, 0.11f),
                Color = new Color(0.55f, 0.38f, 0.22f, 1f), Gravity = 1f, Rate = 0f, Angle = 70f, Max = 40,
            });
            GlassShards = Build("GlassShards", material, new Spec
            {
                Speed = new Vector2(2f, 4f), Lifetime = new Vector2(0.5f, 0.8f), Size = new Vector2(0.03f, 0.07f),
                Color = new Color(0.75f, 0.88f, 1f, 0.85f), Gravity = 1f, Rate = 0f, Angle = 70f, Max = 40,
            });
            // Бризки з відра: емісії немає — частинки випускає BucketTool з потрібною швидкістю.
            SplashWater = Build("SplashWater", droplet, new Spec
            {
                Speed = Vector2.zero, Lifetime = new Vector2(1.2f, 1.6f), Size = new Vector2(0.26f, 0.42f),
                Color = new Color(0.92f, 0.97f, 1f, 1f), Gravity = 1f, Rate = 0f, Angle = 0f, Max = 80, Stretch = true,
                Water = true,
            });
            SplashSand = Build("SplashSand", material, new Spec
            {
                Speed = Vector2.zero, Lifetime = new Vector2(0.8f, 1.1f), Size = new Vector2(0.06f, 0.12f),
                Color = new Color(0.86f, 0.74f, 0.45f, 0.9f), Gravity = 1f, Rate = 0f, Angle = 0f, Max = 80,
            });
        }

        struct Spec
        {
            public Vector2 Speed, Lifetime, Size;
            public Color Color;
            public float Gravity, Rate, Angle;
            public int Max;
            public bool Stretch, Grow;
            /// <summary>Вода: краплі б'ються об світ і шлють влучання (<see cref="WaterStreamVfx"/>).</summary>
            public bool Water;
            /// <summary>Б'ється об світ і гасне, але влучань не шле (піна).</summary>
            public bool Collide;
            /// <summary>Дочірня мряка довкола струменя, частинок/с (0 — без неї).</summary>
            public float MistRate;
            public Material MistMaterial;
        }

        // Префаб змінюється на місці (якщо є) — посилання на нього у префабах інструментів і сцені лишаються.
        static ParticleSystem Build(string name, Material material, Spec spec)
        {
            var prefab = WaterVfxBuilder.EditPrefab($"{VfxRoot}/{name}.prefab", root =>
            {
                var ps = root.GetComponent<ParticleSystem>();
                if (ps == null) ps = root.AddComponent<ParticleSystem>();
                Configure(ps, material, spec);

                var stream = root.GetComponent<WaterStreamVfx>();
                if (spec.Water)
                {
                    WaterVfxBuilder.ConfigureCollision(ps, sendMessages: true, ParticleSystemCollisionQuality.High);
                    if (stream == null) root.AddComponent<WaterStreamVfx>();
                }
                else
                {
                    if (spec.Collide) WaterVfxBuilder.ConfigureCollision(ps, sendMessages: false, ParticleSystemCollisionQuality.Medium);
                    else
                    {
                        var collision = ps.collision;
                        collision.enabled = false;
                    }
                    if (stream != null) Object.DestroyImmediate(stream, true);
                }

                var mist = root.transform.Find("Mist");
                if (spec.MistRate > 0f)
                {
                    if (mist == null)
                    {
                        mist = new GameObject("Mist").transform;
                        mist.SetParent(root.transform, false);
                    }
                    var mistPs = mist.GetComponent<ParticleSystem>();
                    if (mistPs == null) mistPs = mist.gameObject.AddComponent<ParticleSystem>();
                    Configure(mistPs, spec.MistMaterial, new Spec
                    {
                        Speed = spec.Speed * 0.45f, Lifetime = new Vector2(0.5f, 0.8f), Size = new Vector2(0.15f, 0.35f),
                        Color = new Color(0.9f, 0.95f, 1f, 0.12f), Gravity = 0.05f, Rate = spec.MistRate,
                        Angle = spec.Angle * 3f + 4f, Max = Mathf.CeilToInt(spec.MistRate * 1.2f), Grow = true,
                    });
                }
                else if (mist != null)
                {
                    Object.DestroyImmediate(mist.gameObject, true);
                }
            });
            return prefab.GetComponent<ParticleSystem>();
        }

        static void Configure(ParticleSystem ps, Material material, Spec spec)
        {
            // Компонент додається з запущеною системою — зупиняємо, щоб змінити тривалість.
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(spec.Lifetime.x, spec.Lifetime.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(spec.Speed.x, spec.Speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(spec.Size.x, spec.Size.y);
            main.startColor = spec.Color;
            main.gravityModifier = spec.Gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = spec.Max;

            var emission = ps.emission;
            emission.rateOverTime = spec.Rate;

            // Конус уздовж +z (вперед від сопла).
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = spec.Angle;
            shape.radius = 0.01f;

            var size = ps.sizeOverLifetime;
            size.enabled = spec.Grow;
            if (spec.Grow) size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 2.5f));

            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            // Вода не тане в повітрі — краплі зникають, коли влучили; у кінці життя лише трохи.
            float endAlpha = spec.Water ? 0.6f : 0f;
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(spec.Water ? 1f : 0.8f, 0.6f), new GradientAlphaKey(endAlpha, 1f) });
            fade.color = gradient;

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (spec.Stretch)
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = 0.03f;
                renderer.lengthScale = 1f;
            }
            else
            {
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
            }
        }
    }
}

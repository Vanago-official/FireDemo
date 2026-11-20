using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Префаби частинок спреїв: дрібна мряка (пульверизатор), струмінь води, хмара порошку;
    /// бризки води й піску з відра.
    /// Ліміт частинок малий — для Intel HD 5500. М'яку текстуру бере у <see cref="FireVfxBuilder"/>.
    /// </summary>
    public static class SprayVfxBuilder
    {
        const string VfxRoot = "Assets/_Project/VFX";

        public static ParticleSystem Mist { get; private set; }
        public static ParticleSystem Water { get; private set; }
        public static ParticleSystem Powder { get; private set; }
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

            Mist = Build("SprayMist", material, new Spec
            {
                Speed = new Vector2(4f, 5.5f), Lifetime = new Vector2(0.35f, 0.55f), Size = new Vector2(0.03f, 0.07f),
                Color = new Color(0.8f, 0.92f, 1f, 0.6f), Gravity = 0.3f, Rate = 40f, Angle = 12f, Max = 40,
            });
            Water = Build("SprayWater", material, new Spec
            {
                Speed = new Vector2(11f, 13f), Lifetime = new Vector2(0.45f, 0.6f), Size = new Vector2(0.05f, 0.11f),
                Color = new Color(0.55f, 0.75f, 1f, 0.75f), Gravity = 0.5f, Rate = 80f, Angle = 3f, Max = 80, Stretch = true,
            });
            Powder = Build("SprayPowder", material, new Spec
            {
                Speed = new Vector2(7f, 9f), Lifetime = new Vector2(0.6f, 0.85f), Size = new Vector2(0.15f, 0.3f),
                Color = new Color(1f, 1f, 0.97f, 0.55f), Gravity = 0f, Rate = 50f, Angle = 8f, Max = 60, Grow = true,
            });
            // Струмінь шланга — довший і щільніший за вогнегасник.
            HoseJet = Build("HoseJet", material, new Spec
            {
                Speed = new Vector2(16f, 18f), Lifetime = new Vector2(0.55f, 0.7f), Size = new Vector2(0.07f, 0.14f),
                Color = new Color(0.55f, 0.75f, 1f, 0.8f), Gravity = 0.6f, Rate = 100f, Angle = 3f, Max = 110, Stretch = true,
            });
            // Гейзер з розірваного гідранта: стовп угору, що падає бризками.
            HydrantGeyser = Build("HydrantGeyser", material, new Spec
            {
                Speed = new Vector2(11f, 13f), Lifetime = new Vector2(1.1f, 1.5f), Size = new Vector2(0.15f, 0.3f),
                Color = new Color(0.6f, 0.8f, 1f, 0.75f), Gravity = 1f, Rate = 110f, Angle = 7f, Max = 160, Stretch = true,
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
            SplashWater = Build("SplashWater", material, new Spec
            {
                Speed = Vector2.zero, Lifetime = new Vector2(0.8f, 1.1f), Size = new Vector2(0.08f, 0.16f),
                Color = new Color(0.55f, 0.75f, 1f, 0.8f), Gravity = 1f, Rate = 0f, Angle = 0f, Max = 80, Stretch = true,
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
        }

        static ParticleSystem Build(string name, Material material, Spec spec)
        {
            var root = new GameObject(name);
            try
            {
                var ps = root.AddComponent<ParticleSystem>();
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
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = spec.Angle;
                shape.radius = 0.01f;

                if (spec.Grow)
                {
                    var size = ps.sizeOverLifetime;
                    size.enabled = true;
                    size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 2.5f));
                }

                var fade = ps.colorOverLifetime;
                fade.enabled = true;
                var gradient = new Gradient();
                gradient.SetKeys(
                    new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
                fade.color = gradient;

                var renderer = root.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                if (spec.Stretch)
                {
                    renderer.renderMode = ParticleSystemRenderMode.Stretch;
                    renderer.velocityScale = 0.03f;
                    renderer.lengthScale = 1f;
                }

                return PrefabUtility.SaveAsPrefabAsset(root, $"{VfxRoot}/{name}.prefab").GetComponent<ParticleSystem>();
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}

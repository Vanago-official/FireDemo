using System.Collections.Generic;
using FireDemo.Avatar;
using UnityEditor;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Будує low-poly людину з частин: таз, тулуб, голова, плечі/передпліччя, стегна/гомілки (сегменти, які з'єднує
    /// <see cref="LimbChain"/>), кисті, стопи. Пожежник — зі спорядженням (шолом з козирком і щитком, балон, смуги);
    /// цивільний — одяг, зачіска й статура за варіантом, без спорядження. Також кіт для даху.
    /// Ріст ~1.7 м, ступні на y = 0 від батька, обличчям у +z. Частини одного сегмента злиті в один меш
    /// (підмеш на матеріал) — мало draw calls; меші зберігаються в <c>Art/Humans</c>.
    /// </summary>
    public static class HumanModelBuilder
    {
        const string Root = "Assets/_Project";
        const string HumanMeshFolder = Root + "/Art/Humans";
        const string PlayerMeshFolder = Root + "/Art/Player";
        const string AvatarConfigPath = Root + "/Settings/AvatarConfig.asset";

        // Пропорції (як у желейного пожежника: під них налаштований AvatarConfig).
        public const float Waist = 0.65f;
        public const float ShoulderY = 0.47f, ShoulderX = 0.27f;
        public const float HeadPivotY = 0.65f;
        public const float HipY = 0.58f, HipX = 0.12f;
        public const float UpperArm = 0.2f, Forearm = 0.2f, Thigh = 0.215f, Shin = 0.215f;
        /// <summary>Зап'ясток відносно центру кисті (кисть дивиться в +z).</summary>
        public static readonly Vector3 WristOffset = new(0f, 0f, -0.09f);
        /// <summary>Щиколотка відносно центру стопи.</summary>
        public static readonly Vector3 AnkleOffset = new(0f, 0.1f, -0.03f);

        /// <summary>Різновид моделі.</summary>
        public enum Kind
        {
            /// <summary>Пожежник гравця: куртка/шолом/рукави — окремі рендерери під колір гравця.</summary>
            Player,
            /// <summary>Пожежник для третьої особи (NPC-пожежник, катсцени).</summary>
            Firefighter,
            Civilian,
        }

        /// <summary>Вузли зібраної людини.</summary>
        public sealed class Body
        {
            public Transform Root, Model, Upper, HeadPivot, Limbs;
            public Transform HandLeft, HandRight, FootLeft, FootRight;
            public Transform ShoulderLeft, ShoulderRight, HipLeft, HipRight;
            public Transform WristLeft, WristRight, AnkleLeft, AnkleRight;
            public Transform UpperArmLeft, UpperArmRight, ForearmLeft, ForearmRight;
            public Transform ThighLeft, ThighRight, ShinLeft, ShinRight;
            /// <summary>Рендерери під колір гравця (куртка, шолом, рукави).</summary>
            public readonly List<Renderer> Colored = new();
            /// <summary>Рендерери тіла (власник бачить лише тінь).</summary>
            public readonly List<Renderer> BodyRenderers = new();
            /// <summary>Рендерери кистей (власник бачить у кадрі).</summary>
            public readonly List<Renderer> HandRenderers = new();
        }

        /// <summary>Матеріали людини.</summary>
        public sealed class Outfit
        {
            public Material Top, Sleeve, Pants, Skin, Nose, Hair, Shoes, Sole, Hands, Belt, EyeWhite, Dark;
            // Пожежник
            public Material Stripe, Tank, Badge, Visor, Mustache, Helmet;
            public int HairStyle;
            public bool ShortSleeves, OpenJacket;
            public Material Jacket;
            public float Width = 1f;
        }

        // ---------- Публічне API ----------

        /// <summary>Цивільний (NPC). <paramref name="variant"/> — колір одягу/волосся/статура (детерміновано).</summary>
        public static HumanRig BuildCivilian(Transform parent, int variant)
        {
            var outfit = CivilianOutfit(variant, out float height);
            var body = BuildBody(parent, $"Civilian_{variant}", Kind.Civilian, outfit, $"Civ{variant}");
            body.Root.localScale = Vector3.one * height;
            return AttachRig(body);
        }

        /// <summary>Пожежник (третя особа; модель гравця будує <see cref="FireDemo.Editor.PlayerModelBuilder"/>).</summary>
        public static HumanRig BuildFirefighter(Transform parent)
        {
            var body = BuildBody(parent, "Firefighter", Kind.Firefighter, FirefighterOutfit(), "FF");
            return AttachRig(body);
        }

        /// <summary>Поранений руденький кіт (~0.5 м завдовжки) з бинтами, <see cref="CatIdle"/>. Обличчям у +z.</summary>
        public static GameObject BuildCat(Transform parent)
        {
            var fur = Lit("Cat_Fur", new Color(0.93f, 0.55f, 0.2f));
            var furDark = Lit("Cat_FurDark", new Color(0.75f, 0.38f, 0.12f));
            var belly = Lit("Cat_Belly", new Color(0.98f, 0.88f, 0.72f));
            var bandage = Lit("Cat_Bandage", new Color(0.96f, 0.95f, 0.92f));
            var blood = Lit("Cat_Blood", new Color(0.7f, 0.08f, 0.06f));
            var pink = Lit("Cat_Nose", new Color(0.95f, 0.5f, 0.55f));
            var eye = Lit("Cat_Eye", new Color(0.55f, 0.85f, 0.25f));
            var dark = Lit("Player_Dark", new Color(0.08f, 0.08f, 0.1f));
            var s = Sphere;
            var c = Cylinder;

            var root = new GameObject("Cat");
            root.transform.SetParent(parent, false);

            var bodyNode = Node("Body", root.transform, new Vector3(0f, 0.15f, 0f));
            Segment(bodyNode, "BodyMesh", "Cat_Body", Vector3.zero,
                P(s, Vector3.zero, new Vector3(0.22f, 0.2f, 0.4f), fur),
                P(s, new Vector3(0f, -0.04f, 0.02f), new Vector3(0.18f, 0.14f, 0.32f), belly),
                P(s, new Vector3(0f, 0.07f, -0.06f), new Vector3(0.2f, 0.05f, 0.08f), furDark),
                P(s, new Vector3(0f, 0.08f, 0.06f), new Vector3(0.19f, 0.05f, 0.07f), furDark),
                // Бинт навколо тулуба з плямою.
                P(c, new Vector3(0f, 0f, 0.02f), new Vector3(0.235f, 0.1f, 0.215f), bandage, new Vector3(90f, 0f, 0f)),
                P(s, new Vector3(0.1f, 0.04f, 0.02f), new Vector3(0.04f, 0.05f, 0.05f), blood));
            // Лапи (кіт лежить: лапи підібгані вперед і вбік).
            Segment(root.transform, "Legs", "Cat_Legs", Vector3.zero,
                P(c, new Vector3(-0.07f, 0.04f, 0.14f), new Vector3(0.06f, 0.08f, 0.06f), fur, new Vector3(70f, 0f, 0f)),
                P(c, new Vector3(0.07f, 0.04f, 0.14f), new Vector3(0.06f, 0.08f, 0.06f), fur, new Vector3(70f, 0f, 0f)),
                P(s, new Vector3(-0.07f, 0.03f, 0.19f), new Vector3(0.07f, 0.05f, 0.07f), belly),
                P(s, new Vector3(0.07f, 0.03f, 0.19f), new Vector3(0.07f, 0.05f, 0.07f), bandage),
                P(s, new Vector3(-0.1f, 0.05f, -0.12f), new Vector3(0.09f, 0.08f, 0.13f), fur),
                P(s, new Vector3(0.1f, 0.05f, -0.12f), new Vector3(0.09f, 0.08f, 0.13f), fur));

            var head = Node("Head", root.transform, new Vector3(0f, 0.27f, 0.2f));
            var earL = Node("EarL", head, new Vector3(-0.055f, 0.07f, -0.01f));
            var earR = Node("EarR", head, new Vector3(0.055f, 0.07f, -0.01f));
            Segment(head, "HeadMesh", "Cat_Head", Vector3.zero,
                P(s, Vector3.zero, new Vector3(0.17f, 0.15f, 0.15f), fur),
                P(s, new Vector3(0f, -0.03f, 0.06f), new Vector3(0.1f, 0.07f, 0.06f), belly),
                P(s, new Vector3(0f, -0.01f, 0.085f), new Vector3(0.03f, 0.022f, 0.02f), pink),
                // Одне око примружене (поранений), друге — зелене.
                P(s, new Vector3(-0.04f, 0.02f, 0.065f), new Vector3(0.04f, 0.035f, 0.02f), eye),
                P(s, new Vector3(-0.04f, 0.02f, 0.074f), new Vector3(0.012f, 0.03f, 0.01f), dark),
                P(s, new Vector3(0.04f, 0.018f, 0.07f), new Vector3(0.04f, 0.008f, 0.015f), dark),
                // Бинт через лоб.
                P(c, new Vector3(0f, 0.045f, 0f), new Vector3(0.175f, 0.035f, 0.155f), bandage, new Vector3(-12f, 0f, 0f)));
            Segment(earL, "Ear", "Cat_EarL", Vector3.zero,
                P(s, new Vector3(0f, 0.025f, 0f), new Vector3(0.05f, 0.07f, 0.025f), fur, new Vector3(0f, 0f, 15f)),
                P(s, new Vector3(0f, 0.022f, 0.008f), new Vector3(0.028f, 0.045f, 0.012f), pink, new Vector3(0f, 0f, 15f)));
            Segment(earR, "Ear", "Cat_EarR", Vector3.zero,
                P(s, new Vector3(0f, 0.025f, 0f), new Vector3(0.05f, 0.07f, 0.025f), fur, new Vector3(0f, 0f, -15f)),
                P(s, new Vector3(0f, 0.022f, 0.008f), new Vector3(0.028f, 0.045f, 0.012f), pink, new Vector3(0f, 0f, -15f)));

            var tail = Node("Tail", root.transform, new Vector3(0f, 0.17f, -0.19f));
            Segment(tail, "TailMesh", "Cat_Tail", Vector3.zero,
                P(c, new Vector3(0f, 0.02f, -0.08f), new Vector3(0.05f, 0.09f, 0.05f), fur, new Vector3(-70f, 0f, 0f)),
                P(c, new Vector3(0f, 0.08f, -0.17f), new Vector3(0.045f, 0.08f, 0.045f), furDark, new Vector3(-35f, 0f, 0f)),
                P(s, new Vector3(0f, 0.13f, -0.2f), new Vector3(0.05f, 0.07f, 0.05f), fur));

            root.AddComponent<CatIdle>().Configure(bodyNode, head, tail, earL, earR);
            return root;
        }

        // ---------- Збирання тіла ----------

        /// <summary>Тіло людини без компонентів анімації (їх додають <see cref="AttachRig"/> або білдер гравця).</summary>
        public static Body BuildBody(Transform parent, string name, Kind kind, Outfit o, string meshPrefix)
        {
            var s = Sphere;
            var c = Cylinder;
            bool ff = kind != Kind.Civilian;
            bool player = kind == Kind.Player;
            float w = o.Width;
            var b = new Body();

            b.Root = Node(name, parent, Vector3.zero);
            b.Model = Node("Model", b.Root, Vector3.zero);
            b.Upper = Node("Upper", b.Model, new Vector3(0f, Waist, 0f));
            b.HeadPivot = Node("HeadPivot", b.Upper, new Vector3(0f, HeadPivotY, 0f));
            b.Limbs = Node("Limbs", b.Root, Vector3.zero);

            // Таз і пояс.
            b.BodyRenderers.Add(Segment(b.Model, "Hips", meshPrefix + "_Hips", Vector3.zero,
                P(s, new Vector3(0f, 0.56f, 0f), new Vector3(0.46f * w, 0.32f, 0.36f), o.Pants),
                P(c, new Vector3(0f, 0.665f, 0f), new Vector3(0.47f * w, 0.07f, 0.37f), o.Belt),
                P(s, new Vector3(0f, 0.665f, 0.185f), new Vector3(0.08f, 0.06f, 0.03f), ff ? o.Badge : o.Belt)));

            // Тулуб: куртка / сорочка (у гравця — окремо, під колір).
            var torso = new List<PartSpec>
            {
                P(s, new Vector3(0f, 0.27f, 0f), new Vector3(0.6f * w, 0.66f, 0.46f), o.Top),
                P(s, new Vector3(-0.25f * w, 0.42f, 0f), new Vector3(0.24f, 0.2f, 0.25f), o.Top),
                P(s, new Vector3(0.25f * w, 0.42f, 0f), new Vector3(0.24f, 0.2f, 0.25f), o.Top),
                P(c, new Vector3(0f, 0.57f, 0f), new Vector3(0.27f, 0.09f, 0.25f), o.Top),
            };
            if (!ff && o.OpenJacket && o.Jacket != null)
            {
                // Розстебнута куртка поверх футболки: дві поли й плечі.
                torso.Add(P(s, new Vector3(-0.17f * w, 0.26f, 0.06f), new Vector3(0.3f * w, 0.66f, 0.38f), o.Jacket));
                torso.Add(P(s, new Vector3(0.17f * w, 0.26f, 0.06f), new Vector3(0.3f * w, 0.66f, 0.38f), o.Jacket));
                torso.Add(P(s, new Vector3(0f, 0.3f, -0.04f), new Vector3(0.58f * w, 0.62f, 0.42f), o.Jacket));
            }
            var torsoRenderer = Segment(b.Upper, "Torso", meshPrefix + "_Torso", Vector3.zero, torso.ToArray());
            b.BodyRenderers.Add(torsoRenderer);
            if (player) b.Colored.Add(torsoRenderer);

            if (ff)
            {
                // Спорядження: світловідбивні смуги, балон, лямки, рація, жетон.
                b.BodyRenderers.Add(Segment(b.Upper, "Gear", meshPrefix + "_Gear", Vector3.zero,
                    P(s, new Vector3(0f, 0.12f, 0f), new Vector3(0.625f * w, 0.065f, 0.485f), o.Stripe),
                    P(s, new Vector3(0f, 0.36f, 0f), new Vector3(0.6f * w, 0.065f, 0.47f), o.Stripe),
                    P(c, new Vector3(0f, 0.33f, -0.29f), new Vector3(0.2f, 0.5f, 0.2f), o.Tank),
                    P(s, new Vector3(0f, 0.59f, -0.29f), new Vector3(0.13f, 0.1f, 0.13f), o.Dark),
                    P(c, new Vector3(0f, 0.08f, -0.29f), new Vector3(0.12f, 0.04f, 0.12f), o.Dark),
                    P(s, new Vector3(-0.15f * w, 0.32f, 0.2f), new Vector3(0.07f, 0.5f, 0.06f), o.Dark, new Vector3(0f, 0f, -6f)),
                    P(s, new Vector3(0.15f * w, 0.32f, 0.2f), new Vector3(0.07f, 0.5f, 0.06f), o.Dark, new Vector3(0f, 0f, 6f)),
                    P(s, new Vector3(0.16f * w, 0.45f, 0.215f), new Vector3(0.08f, 0.13f, 0.06f), o.Dark),
                    P(s, new Vector3(-0.13f * w, 0.42f, 0.225f), new Vector3(0.08f, 0.08f, 0.03f), o.Badge)));
            }

            // Голова: шия, обличчя, вуха, очі, ніс, рот, брови.
            var head = new List<PartSpec>
            {
                P(c, new Vector3(0f, 0f, 0f), new Vector3(0.14f, 0.12f, 0.14f), o.Skin),
                P(s, new Vector3(0f, 0.18f, 0.01f), new Vector3(0.34f, 0.36f, 0.32f), o.Skin),
                P(s, new Vector3(-0.17f, 0.18f, 0f), new Vector3(0.06f, 0.1f, 0.06f), o.Skin),
                P(s, new Vector3(0.17f, 0.18f, 0f), new Vector3(0.06f, 0.1f, 0.06f), o.Skin),
                P(s, new Vector3(0f, 0.15f, 0.18f), new Vector3(0.075f, 0.075f, 0.085f), o.Nose),
                P(s, new Vector3(-0.075f, 0.22f, 0.15f), new Vector3(0.085f, 0.095f, 0.05f), o.EyeWhite),
                P(s, new Vector3(0.075f, 0.22f, 0.15f), new Vector3(0.085f, 0.095f, 0.05f), o.EyeWhite),
                P(s, new Vector3(-0.072f, 0.215f, 0.172f), new Vector3(0.045f, 0.052f, 0.03f), o.Dark),
                P(s, new Vector3(0.072f, 0.215f, 0.172f), new Vector3(0.045f, 0.052f, 0.03f), o.Dark),
                P(s, new Vector3(-0.08f, 0.285f, 0.155f), new Vector3(0.085f, 0.022f, 0.03f), ff ? o.Mustache : o.Hair, new Vector3(0f, 0f, -8f)),
                P(s, new Vector3(0.08f, 0.285f, 0.155f), new Vector3(0.085f, 0.022f, 0.03f), ff ? o.Mustache : o.Hair, new Vector3(0f, 0f, 8f)),
                P(s, new Vector3(0f, 0.085f, 0.15f), new Vector3(0.09f, 0.022f, 0.03f), o.Dark),
            };
            if (ff)
            {
                head.Add(P(s, new Vector3(0f, 0.115f, 0.165f), new Vector3(0.17f, 0.045f, 0.05f), o.Mustache));
                if (!player)
                {
                    head.AddRange(HelmetParts(o));
                    head.AddRange(HelmetGearParts(o));
                }
            }
            else
            {
                head.AddRange(HairParts(o));
            }
            b.BodyRenderers.Add(Segment(b.HeadPivot, "Head", meshPrefix + "_Head", Vector3.zero, head.ToArray()));
            if (player)
            {
                // Шолом і криси — окремо під колір гравця (імена Helmet/Brim читає й меню).
                var helmet = Segment(b.HeadPivot, "Helmet", meshPrefix + "_Helmet", Vector3.zero,
                    P(s, new Vector3(0f, 0.32f, 0f), new Vector3(0.42f, 0.3f, 0.44f), o.Helmet),
                    P(s, new Vector3(0f, 0.43f, -0.02f), new Vector3(0.07f, 0.12f, 0.4f), o.Helmet));
                var brim = Segment(b.HeadPivot, "Brim", meshPrefix + "_Brim", Vector3.zero,
                    P(c, new Vector3(0f, 0.27f, -0.04f), new Vector3(0.56f, 0.03f, 0.62f), o.Helmet));
                var gear = Segment(b.HeadPivot, "HelmetGear", meshPrefix + "_HelmetGear", Vector3.zero, HelmetGearParts(o));
                b.Colored.Add(helmet);
                b.Colored.Add(brim);
                b.BodyRenderers.Add(helmet);
                b.BodyRenderers.Add(brim);
                b.BodyRenderers.Add(gear);
            }

            // Суглоби.
            b.ShoulderLeft = Node("ShoulderL", b.Upper, new Vector3(-ShoulderX * w, ShoulderY, 0f));
            b.ShoulderRight = Node("ShoulderR", b.Upper, new Vector3(ShoulderX * w, ShoulderY, 0f));
            b.HipLeft = Node("HipL", b.Model, new Vector3(-HipX * w, HipY, 0f));
            b.HipRight = Node("HipR", b.Model, new Vector3(HipX * w, HipY, 0f));

            // Кисті й стопи — діти кореня (їх рухає аватар / HumanRig).
            b.HandLeft = Hand(b, "HandL", -1, kind, o, meshPrefix);
            b.HandRight = Hand(b, "HandR", 1, kind, o, meshPrefix);
            b.FootLeft = Foot(b, "FootL", -1, ff, o, meshPrefix);
            b.FootRight = Foot(b, "FootR", 1, ff, o, meshPrefix);
            b.WristLeft = Node("Wrist", b.HandLeft, WristOffset);
            b.WristRight = Node("Wrist", b.HandRight, WristOffset);
            b.AnkleLeft = Node("Ankle", b.FootLeft, AnkleOffset);
            b.AnkleRight = Node("Ankle", b.FootRight, AnkleOffset);

            // Сегменти рук і ніг (меш уздовж +Z від суглоба).
            b.UpperArmLeft = Limb(b, "UpperArmL", meshPrefix + "_UpperArm", UpperArm, 0.165f * Mathf.Sqrt(w), o.Sleeve ?? o.Top, player, null, null);
            b.UpperArmRight = Limb(b, "UpperArmR", meshPrefix + "_UpperArm", UpperArm, 0.165f * Mathf.Sqrt(w), o.Sleeve ?? o.Top, player, null, null);
            var forearmMat = o.ShortSleeves ? o.Skin : o.Sleeve ?? o.Top;
            // Цивільним кисть злита з передпліччям (менше рендерерів); у пожежника — окремі рукавиці.
            var civHand = kind == Kind.Civilian ? o.Skin : null;
            b.ForearmLeft = Limb(b, "ForearmL", meshPrefix + "_Forearm", Forearm, 0.145f, forearmMat, player, ff ? o.Stripe : null, civHand);
            b.ForearmRight = Limb(b, "ForearmR", meshPrefix + "_Forearm", Forearm, 0.145f, forearmMat, player, ff ? o.Stripe : null, civHand);
            b.ThighLeft = Limb(b, "ThighL", meshPrefix + "_Thigh", Thigh, 0.19f * Mathf.Sqrt(w), o.Pants, false, null, null);
            b.ThighRight = Limb(b, "ThighR", meshPrefix + "_Thigh", Thigh, 0.19f * Mathf.Sqrt(w), o.Pants, false, null, null);
            b.ShinLeft = Limb(b, "ShinL", meshPrefix + "_Shin", Shin, 0.165f, o.Pants, false, ff ? o.Stripe : null, null);
            b.ShinRight = Limb(b, "ShinR", meshPrefix + "_Shin", Shin, 0.165f, o.Pants, false, ff ? o.Stripe : null, null);
            return b;
        }

        /// <summary>Ланцюги IK тіла (руки: лікоть назад і вбік; ноги: коліно вперед).</summary>
        public static LimbChain.Chain[] Chains(Body b) => new[]
        {
            Chain(b.ShoulderLeft, b.WristLeft, b.UpperArmLeft, b.ForearmLeft, b.Root, new Vector3(-0.35f, -0.3f, -1f), UpperArm, Forearm),
            Chain(b.ShoulderRight, b.WristRight, b.UpperArmRight, b.ForearmRight, b.Root, new Vector3(0.35f, -0.3f, -1f), UpperArm, Forearm),
            Chain(b.HipLeft, b.AnkleLeft, b.ThighLeft, b.ShinLeft, b.Root, new Vector3(-0.1f, 0f, 1f), Thigh, Shin),
            Chain(b.HipRight, b.AnkleRight, b.ThighRight, b.ShinRight, b.Root, new Vector3(0.1f, 0f, 1f), Thigh, Shin),
        };

        public static LimbChain.Chain Chain(Transform root, Transform target, Transform upper, Transform lower,
            Transform poleFrame, Vector3 pole, float upperLength, float lowerLength) => new()
        {
            Root = root, Target = target, Upper = upper, Lower = lower, PoleFrame = poleFrame, PoleLocal = pole,
            UpperLength = upperLength, LowerLength = lowerLength,
        };

        /// <summary>Поставити сегменти рук і ніг у позу спокою (щоб у редакторі й у копіях модель була цілою).</summary>
        public static void PoseAtRest(Body b, AvatarConfig config)
        {
            var hand = config != null ? config.HandRest : new Vector3(0.44f, 0.85f, 0.06f);
            var foot = config != null ? config.FootRest : new Vector3(0.15f, 0.08f, 0.02f);
            b.HandLeft.localPosition = new Vector3(-hand.x, hand.y, hand.z);
            b.HandRight.localPosition = hand;
            b.FootLeft.localPosition = new Vector3(-foot.x, foot.y, foot.z);
            b.FootRight.localPosition = foot;
            var chain = b.Root.GetComponent<LimbChain>();
            if (chain != null) chain.Solve();
        }

        static HumanRig AttachRig(Body b)
        {
            var config = AssetDatabase.LoadAssetAtPath<AvatarConfig>(AvatarConfigPath);
            var chain = b.Root.gameObject.AddComponent<LimbChain>();
            chain.Configure(Chains(b), 1f, true);
            var rig = b.Root.gameObject.AddComponent<HumanRig>();
            var so = new SerializedObject(rig);
            so.FindProperty("_config").objectReferenceValue = config;
            so.FindProperty("_model").objectReferenceValue = b.Model;
            so.FindProperty("_upperBody").objectReferenceValue = b.Upper;
            so.FindProperty("_headPivot").objectReferenceValue = b.HeadPivot;
            so.FindProperty("_handLeft").objectReferenceValue = b.HandLeft;
            so.FindProperty("_handRight").objectReferenceValue = b.HandRight;
            so.FindProperty("_footLeft").objectReferenceValue = b.FootLeft;
            so.FindProperty("_footRight").objectReferenceValue = b.FootRight;
            so.FindProperty("_limbs").objectReferenceValue = chain;
            so.ApplyModifiedPropertiesWithoutUndo();
            PoseAtRest(b, config);
            return rig;
        }

        static Transform Hand(Body b, string name, int side, Kind kind, Outfit o, string meshPrefix)
        {
            var hand = Node(name, b.Root, Vector3.zero);
            if (kind == Kind.Civilian) return hand; // кисть — на передпліччі
            var r = Segment(hand, "Glove", $"{meshPrefix}_Glove{(side < 0 ? "L" : "R")}", Vector3.zero,
                P(Sphere, Vector3.zero, new Vector3(0.2f, 0.17f, 0.22f), o.Hands),
                P(Sphere, new Vector3(-side * 0.09f, 0.04f, 0.04f), new Vector3(0.09f, 0.09f, 0.11f), o.Hands),
                P(Cylinder, new Vector3(0f, 0f, -0.09f), new Vector3(0.17f, 0.07f, 0.17f), o.Hands, new Vector3(90f, 0f, 0f)),
                P(Cylinder, new Vector3(0f, 0f, -0.115f), new Vector3(0.175f, 0.025f, 0.175f), o.Stripe ?? o.Hands, new Vector3(90f, 0f, 0f)));
            b.HandRenderers.Add(r);
            return hand;
        }

        static Transform Foot(Body b, string name, int side, bool firefighter, Outfit o, string meshPrefix)
        {
            var foot = Node(name, b.Root, Vector3.zero);
            PartSpec[] parts = firefighter
                ? new[]
                {
                    P(Sphere, new Vector3(0f, 0.01f, 0.04f), new Vector3(0.21f, 0.16f, 0.34f), o.Shoes),
                    P(Cylinder, new Vector3(0f, 0.11f, -0.02f), new Vector3(0.18f, 0.16f, 0.18f), o.Shoes),
                    P(Cylinder, new Vector3(0f, 0.14f, -0.02f), new Vector3(0.185f, 0.03f, 0.185f), o.Stripe),
                    P(Sphere, new Vector3(0f, -0.045f, 0.04f), new Vector3(0.22f, 0.05f, 0.35f), o.Sole),
                }
                : new[]
                {
                    P(Sphere, new Vector3(0f, 0f, 0.04f), new Vector3(0.17f, 0.12f, 0.3f), o.Shoes),
                    P(Sphere, new Vector3(0f, -0.035f, 0.04f), new Vector3(0.18f, 0.04f, 0.31f), o.Sole),
                    P(Cylinder, new Vector3(0f, 0.07f, -0.03f), new Vector3(0.13f, 0.08f, 0.13f), o.Skin),
                };
            b.BodyRenderers.Add(Segment(foot, "Boot", $"{meshPrefix}_Foot", Vector3.zero, parts));
            return foot;
        }

        /// <summary>Сегмент кінцівки: вузол біля суглоба (його ставить LimbChain), меш уздовж +Z на довжину.</summary>
        static Transform Limb(Body b, string name, string meshKey, float length, float thickness, Material material,
            bool colored, Material stripe, Material handAtEnd)
        {
            var node = Node(name, b.Limbs, Vector3.zero);
            var parts = new List<PartSpec>
            {
                P(Sphere, new Vector3(0f, 0f, length * 0.5f), new Vector3(thickness, thickness, length + thickness * 0.55f), material),
            };
            if (handAtEnd != null)
            {
                parts.Add(P(Sphere, new Vector3(0f, -0.01f, length + 0.06f), new Vector3(0.1f, 0.085f, 0.13f), handAtEnd));
                parts.Add(P(Sphere, new Vector3(0f, 0.03f, length + 0.04f), new Vector3(0.05f, 0.05f, 0.06f), handAtEnd));
            }
            bool separateStripe = colored && stripe != null;
            if (stripe != null && !separateStripe)
                parts.Add(P(Cylinder, new Vector3(0f, 0f, length * 0.62f), new Vector3(thickness * 1.06f, 0.045f, thickness * 1.06f), stripe, new Vector3(90f, 0f, 0f)));
            var r = Segment(node, "Mesh", meshKey + (handAtEnd != null ? "Hand" : ""), Vector3.zero, parts.ToArray());
            b.BodyRenderers.Add(r);
            if (colored) b.Colored.Add(r);
            if (separateStripe)
            {
                // Смуга під кольором гравця не фарбується — окремий рендерер.
                b.BodyRenderers.Add(Segment(node, "Stripe", meshKey + "_Stripe", Vector3.zero,
                    P(Cylinder, new Vector3(0f, 0f, length * 0.62f), new Vector3(thickness * 1.06f, 0.045f, thickness * 1.06f), stripe, new Vector3(90f, 0f, 0f))));
            }
            return node;
        }

        static PartSpec[] HelmetParts(Outfit o) => new[]
        {
            P(Sphere, new Vector3(0f, 0.32f, 0f), new Vector3(0.42f, 0.3f, 0.44f), o.Helmet),
            P(Sphere, new Vector3(0f, 0.43f, -0.02f), new Vector3(0.07f, 0.12f, 0.4f), o.Helmet),
            P(Cylinder, new Vector3(0f, 0.27f, -0.04f), new Vector3(0.56f, 0.03f, 0.62f), o.Helmet),
        };

        // Щиток-емблема спереду, піднятий забрало-козирок, світловідбивна смуга навколо.
        static PartSpec[] HelmetGearParts(Outfit o) => new[]
        {
            P(Sphere, new Vector3(0f, 0.38f, 0.2f), new Vector3(0.17f, 0.15f, 0.045f), o.Badge, new Vector3(-18f, 0f, 0f)),
            P(Sphere, new Vector3(0f, 0.385f, 0.215f), new Vector3(0.09f, 0.08f, 0.03f), o.Helmet ?? o.Dark, new Vector3(-18f, 0f, 0f)),
            P(Sphere, new Vector3(0f, 0.3f, 0.19f), new Vector3(0.36f, 0.07f, 0.1f), o.Visor, new Vector3(-10f, 0f, 0f)),
            P(Cylinder, new Vector3(0f, 0.3f, 0f), new Vector3(0.43f, 0.035f, 0.45f), o.Stripe),
        };

        static PartSpec[] HairParts(Outfit o)
        {
            var hair = o.Hair;
            switch (o.HairStyle % 5)
            {
                case 0: // коротка
                    return new[] { P(Sphere, new Vector3(0f, 0.27f, -0.015f), new Vector3(0.36f, 0.24f, 0.34f), hair) };
                case 1: // довге
                    return new[]
                    {
                        P(Sphere, new Vector3(0f, 0.27f, -0.01f), new Vector3(0.37f, 0.25f, 0.35f), hair),
                        P(Sphere, new Vector3(0f, 0.12f, -0.07f), new Vector3(0.36f, 0.38f, 0.24f), hair),
                    };
                case 2: // лисина з бородою
                    return new[]
                    {
                        P(Sphere, new Vector3(0f, 0.08f, 0.09f), new Vector3(0.3f, 0.17f, 0.22f), hair),
                        P(Sphere, new Vector3(0f, 0.19f, -0.06f), new Vector3(0.35f, 0.12f, 0.24f), hair),
                    };
                case 3: // гулька
                    return new[]
                    {
                        P(Sphere, new Vector3(0f, 0.27f, -0.015f), new Vector3(0.36f, 0.24f, 0.34f), hair),
                        P(Sphere, new Vector3(0f, 0.39f, -0.1f), new Vector3(0.15f, 0.14f, 0.15f), hair),
                    };
                default: // кепка
                    return new[]
                    {
                        P(Sphere, new Vector3(0f, 0.29f, 0f), new Vector3(0.37f, 0.2f, 0.35f), o.Jacket ?? o.Top),
                        P(Cylinder, new Vector3(0f, 0.25f, 0.15f), new Vector3(0.3f, 0.025f, 0.2f), o.Jacket ?? o.Top),
                        P(Sphere, new Vector3(0f, 0.2f, -0.12f), new Vector3(0.3f, 0.12f, 0.12f), hair),
                    };
            }
        }

        // ---------- Одяг ----------

        public static Outfit FirefighterOutfit() => new()
        {
            Top = Lit("Player_MenuJacket", new Color(0.78f, 0.2f, 0.14f)),
            Helmet = Lit("Player_MenuJacket", new Color(0.78f, 0.2f, 0.14f)),
            Pants = Lit("Player_Pants", new Color(0.18f, 0.2f, 0.26f)),
            Stripe = Lit("Player_Stripe", new Color(0.85f, 0.95f, 0.2f)),
            Skin = Lit("Player_Skin", new Color(1f, 0.78f, 0.62f)),
            Nose = Lit("Player_Nose", new Color(0.95f, 0.55f, 0.45f)),
            Dark = Lit("Player_Dark", new Color(0.08f, 0.08f, 0.1f)),
            Mustache = Lit("Player_Mustache", new Color(0.35f, 0.2f, 0.1f)),
            Badge = Lit("Player_Badge", new Color(1f, 0.8f, 0.2f)),
            Hands = Lit("Player_Glove", new Color(0.55f, 0.4f, 0.2f)),
            Tank = Lit("Player_Tank", new Color(0.75f, 0.78f, 0.8f)),
            Visor = Lit("Player_Visor", new Color(0.95f, 0.65f, 0.15f), 0.8f),
            EyeWhite = Lit("Player_EyeWhite", new Color(0.97f, 0.97f, 0.95f)),
            Shoes = Lit("Player_Dark", new Color(0.08f, 0.08f, 0.1f)),
            Sole = Lit("Player_Sole", new Color(0.03f, 0.03f, 0.03f)),
            Belt = Lit("Player_Dark", new Color(0.08f, 0.08f, 0.1f)),
            Hair = Lit("Player_Mustache", new Color(0.35f, 0.2f, 0.1f)),
        };

        static readonly Color[] TopColors =
        {
            new(0.2f, 0.45f, 0.85f), new(0.95f, 0.75f, 0.2f), new(0.3f, 0.7f, 0.4f), new(0.85f, 0.35f, 0.55f),
            new(0.55f, 0.3f, 0.75f), new(0.95f, 0.95f, 0.92f), new(0.25f, 0.6f, 0.65f), new(0.95f, 0.5f, 0.25f),
            new(0.45f, 0.45f, 0.5f), new(0.65f, 0.15f, 0.2f),
        };
        static readonly Color[] PantsColors =
        {
            new(0.2f, 0.25f, 0.45f), new(0.15f, 0.15f, 0.17f), new(0.5f, 0.42f, 0.3f), new(0.35f, 0.38f, 0.4f),
            new(0.3f, 0.4f, 0.6f), new(0.4f, 0.25f, 0.2f),
        };
        static readonly Color[] JacketColors =
        {
            new(0.3f, 0.35f, 0.25f), new(0.55f, 0.35f, 0.2f), new(0.15f, 0.18f, 0.25f), new(0.7f, 0.68f, 0.6f),
        };
        static readonly Color[] SkinColors =
        {
            new(1f, 0.8f, 0.65f), new(0.93f, 0.7f, 0.55f), new(0.75f, 0.52f, 0.38f), new(0.55f, 0.36f, 0.25f),
        };
        static readonly Color[] HairColors =
        {
            new(0.15f, 0.1f, 0.07f), new(0.4f, 0.25f, 0.12f), new(0.85f, 0.7f, 0.35f), new(0.6f, 0.6f, 0.6f), new(0.65f, 0.25f, 0.1f),
        };
        static readonly Color[] ShoeColors =
        {
            new(0.95f, 0.95f, 0.95f), new(0.15f, 0.15f, 0.15f), new(0.45f, 0.28f, 0.15f), new(0.8f, 0.2f, 0.2f),
        };

        /// <summary>Одяг цивільного за варіантом (детерміновано) і множник росту.</summary>
        public static Outfit CivilianOutfit(int variant, out float height)
        {
            var random = new System.Random(variant * 7919 + 13);
            int top = random.Next(TopColors.Length), pants = random.Next(PantsColors.Length);
            int jacket = random.Next(JacketColors.Length), skin = random.Next(SkinColors.Length);
            int hair = random.Next(HairColors.Length), shoes = random.Next(ShoeColors.Length);
            height = 0.92f + (float)random.NextDouble() * 0.14f;
            var o = new Outfit
            {
                Top = Lit($"Human_Top{top}", TopColors[top]),
                Pants = Lit($"Human_Pants{pants}", PantsColors[pants]),
                Jacket = Lit($"Human_Jacket{jacket}", JacketColors[jacket]),
                Skin = Lit($"Human_Skin{skin}", SkinColors[skin]),
                Nose = Lit($"Human_Nose{skin}", SkinColors[skin] * new Color(0.95f, 0.8f, 0.78f)),
                Hair = Lit($"Human_Hair{hair}", HairColors[hair]),
                Shoes = Lit($"Human_Shoes{shoes}", ShoeColors[shoes]),
                Sole = Lit("Human_Sole", new Color(0.9f, 0.88f, 0.85f)),
                Belt = Lit("Player_Dark", new Color(0.08f, 0.08f, 0.1f)),
                Dark = Lit("Player_Dark", new Color(0.08f, 0.08f, 0.1f)),
                EyeWhite = Lit("Player_EyeWhite", new Color(0.97f, 0.97f, 0.95f)),
                HairStyle = random.Next(5),
                ShortSleeves = random.NextDouble() < 0.45,
                OpenJacket = random.NextDouble() < 0.35,
                Width = 0.9f + (float)random.NextDouble() * 0.25f,
            };
            o.Hands = o.Skin;
            if (o.OpenJacket) o.ShortSleeves = false;
            o.Sleeve = o.OpenJacket ? o.Jacket : o.Top;
            return o;
        }

        // ---------- Меші й матеріали ----------

        /// <summary>Частина сегмента: меш, позиція, поворот (Euler), масштаб, матеріал.</summary>
        public struct PartSpec
        {
            public Mesh Mesh;
            public Vector3 Position, Euler, Scale;
            public Material Material;
        }

        public static PartSpec P(Mesh mesh, Vector3 position, Vector3 scale, Material material, Vector3 euler = default) =>
            new() { Mesh = mesh, Position = position, Scale = scale, Material = material, Euler = euler };

        /// <summary>
        /// Злити частини в один меш (підмеш на матеріал) з одним <see cref="MeshRenderer"/>. Меш зберігається як
        /// <c>Art/Humans/{meshKey}.asset</c> (перебудова перезаписує той самий asset — посилання не губляться).
        /// </summary>
        public static MeshRenderer Segment(Transform parent, string name, string meshKey, Vector3 localPosition, params PartSpec[] parts)
        {
            var materials = new List<Material>();
            var groups = new List<List<CombineInstance>>();
            foreach (var part in parts)
            {
                if (part.Mesh == null || part.Material == null) continue;
                int index = materials.IndexOf(part.Material);
                if (index < 0)
                {
                    materials.Add(part.Material);
                    groups.Add(new List<CombineInstance>());
                    index = materials.Count - 1;
                }
                groups[index].Add(new CombineInstance
                {
                    mesh = part.Mesh,
                    transform = Matrix4x4.TRS(part.Position, Quaternion.Euler(part.Euler), part.Scale),
                });
            }
            var subMeshes = new CombineInstance[groups.Count];
            var temporary = new List<Mesh>();
            for (int i = 0; i < groups.Count; i++)
            {
                var m = new Mesh();
                m.CombineMeshes(groups[i].ToArray(), true, true);
                temporary.Add(m);
                subMeshes[i] = new CombineInstance { mesh = m, transform = Matrix4x4.identity };
            }
            var combined = new Mesh { name = meshKey };
            combined.CombineMeshes(subMeshes, false, false);
            combined.RecalculateBounds();
            foreach (var m in temporary) Object.DestroyImmediate(m);

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.AddComponent<MeshFilter>().sharedMesh = SaveMesh(combined, meshKey);
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials.ToArray();
            return renderer;
        }

        static Mesh SaveMesh(Mesh mesh, string key)
        {
            EnsureFolder(HumanMeshFolder);
            string path = $"{HumanMeshFolder}/{key}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            EditorUtility.CopySerialized(mesh, existing);
            existing.name = key;
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(mesh);
            return existing;
        }

        public static Transform Node(string name, Transform parent, Vector3 position)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            return go.transform;
        }

        /// <summary>URP Lit-матеріал у <c>Materials/</c> (наявний не змінюється).</summary>
        public static Material Lit(string name, Color color, float smoothness = 0.25f)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            int slash = folder.LastIndexOf('/');
            EnsureFolder(folder.Substring(0, slash));
            AssetDatabase.CreateFolder(folder.Substring(0, slash), folder.Substring(slash + 1));
        }

        /// <summary>Low-poly ікосфера діаметром 1 м (спільна з моделлю гравця).</summary>
        public static Mesh Sphere => LoadOrCreateMesh("LowPolySphere", CreateIcosphere);

        /// <summary>Восьмигранний циліндр діаметром і висотою 1 м (вісь Y).</summary>
        public static Mesh Cylinder => LoadOrCreateMesh("LowPolyCylinder", () => CreateCylinder(8));

        static Mesh LoadOrCreateMesh(string name, System.Func<Mesh> create)
        {
            string path = $"{PlayerMeshFolder}/{name}.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null)
            {
                // Меші, створені до появи UV, — дописати (текстури тканини й шкіри).
                if (mesh.uv.Length == 0)
                {
                    SurfaceTextureBaker.ApplyWorldUv(mesh, Matrix4x4.identity);
                    EditorUtility.SetDirty(mesh);
                }
                return mesh;
            }
            EnsureFolder(PlayerMeshFolder);
            mesh = create();
            mesh.name = name;
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        /// <summary>Ікосфера (1 поділ, 80 граней) діаметром 1 м, плоске затінення.</summary>
        static Mesh CreateIcosphere()
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var v = new List<Vector3>
            {
                new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
                new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
                new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
            };
            int[] f =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
                1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
                4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            var tris = new List<Vector3>();
            for (int i = 0; i < f.Length; i += 3)
            {
                Vector3 a = v[f[i]].normalized, b = v[f[i + 1]].normalized, c = v[f[i + 2]].normalized;
                Vector3 ab = (a + b).normalized, bc = (b + c).normalized, ca = (c + a).normalized;
                tris.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            for (int i = 0; i < tris.Count; i++) tris[i] *= 0.5f;
            return FlatMesh(tris);
        }

        /// <summary>Циліндр діаметром 1 м і висотою 1 м (центр у нулі), плоске затінення.</summary>
        static Mesh CreateCylinder(int sides)
        {
            var tris = new List<Vector3>();
            var top = Vector3.up * 0.5f;
            var bottom = Vector3.down * 0.5f;
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                var p0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * 0.5f;
                var p1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * 0.5f;
                tris.AddRange(new[] { top, top + p1, top + p0 });
                tris.AddRange(new[] { bottom, bottom + p0, bottom + p1 });
                tris.AddRange(new[] { bottom + p0, top + p0, top + p1, bottom + p0, top + p1, bottom + p1 });
            }
            return FlatMesh(tris);
        }

        // Опуклий меш із центром у нулі: кожну грань розвертаємо назовні (Unity — за годинниковою).
        static Mesh FlatMesh(List<Vector3> vertices)
        {
            for (int i = 0; i < vertices.Count; i += 3)
            {
                Vector3 a = vertices[i], b = vertices[i + 1], c = vertices[i + 2];
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f)
                {
                    vertices[i + 1] = c;
                    vertices[i + 2] = b;
                }
            }
            var indices = new int[vertices.Count];
            for (int i = 0; i < indices.Length; i++) indices[i] = i;
            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            // UV у метрах box-проєкцією (грані окремі) — під текстури тканини, шкіри, фарби.
            SurfaceTextureBaker.ApplyWorldUv(mesh, Matrix4x4.identity);
            return mesh;
        }
    }
}

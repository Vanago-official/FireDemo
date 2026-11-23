using UnityEngine;

namespace FireDemo.Avatar
{
    /// <summary>Цілі кінцівок і тіла для пози (у локальних осях людини: +Z уперед, ступні на y = 0).</summary>
    public struct PoseTargets
    {
        public Vector3 HandLeft, HandRight, FootLeft, FootRight;
        /// <summary>Зсув тіла (тулуб, голова) вниз, м.</summary>
        public float Drop;
        /// <summary>Нахил тулуба вперед, ° (від'ємний — назад).</summary>
        public float TorsoPitch;
        /// <summary>Підстрибування тіла, м.</summary>
        public float Bob;
        /// <summary>Чи кінцівки бовтаються з гравітацією (без тями, несуть).</summary>
        public bool Limp;
    }

    /// <summary>
    /// Пози процедурної людини (NPC): чиста логіка. Хода — з <see cref="AvatarRules"/>; пози — зсуви від спокою.
    /// Боки: −1 — ліва, +1 — права.
    /// </summary>
    public static class HumanPoseRules
    {
        /// <summary>Чи поза — «рух ногами» (хода залежить від швидкості).</summary>
        public static bool IsLocomotion(HumanPose pose) =>
            pose == HumanPose.Idle || pose == HumanPose.Walk || pose == HumanPose.Run;

        /// <summary>Поза за швидкістю для Idle / Walk / Run (інші пози не змінює).</summary>
        public static HumanPose ResolveLocomotion(HumanPose requested, float speed, float idleSpeed, float runSpeed)
        {
            if (!IsLocomotion(requested)) return requested;
            if (speed < idleSpeed) return HumanPose.Idle;
            return speed < runSpeed ? HumanPose.Walk : HumanPose.Run;
        }

        /// <summary>Вага удару кулаком 0..1..0 за час від початку (<paramref name="t"/> — частка тривалості).</summary>
        public static float PunchWeight(float t)
        {
            if (t <= 0f || t >= 1f || float.IsNaN(t)) return 0f;
            // Швидко вперед (перша третина), повільніше назад.
            return t < 0.3f ? Mathf.SmoothStep(0f, 1f, t / 0.3f) : Mathf.SmoothStep(1f, 0f, (t - 0.3f) / 0.7f);
        }

        /// <summary>
        /// Цілі пози. <paramref name="phase"/>/<paramref name="swing"/> — хода (<see cref="AvatarRules"/>),
        /// <paramref name="time"/> — для махання, <paramref name="punch"/> — вага удару 0..1.
        /// </summary>
        public static PoseTargets Evaluate(HumanPose pose, float phase, float swing, float time, float punch,
            Vector3 handRest, Vector3 footRest, float stride, float lift, float handSwing, float bob,
            float waveHeight, float waveFrequency, float punchReach)
        {
            var p = new PoseTargets();
            var footL = Mirror(footRest, -1) + AvatarRules.FootOffset(phase, -1, swing, stride, lift);
            var footR = Mirror(footRest, 1) + AvatarRules.FootOffset(phase, 1, swing, stride, lift);
            p.FootLeft = footL;
            p.FootRight = footR;
            p.Bob = AvatarRules.BodyBob(phase, swing, bob);

            switch (pose)
            {
                case HumanPose.Panic:
                {
                    // Руки над головою, махають у протифазі; тіло трохи назад.
                    float w = time * waveFrequency;
                    p.HandLeft = new Vector3(-0.32f + Mathf.Sin(w) * 0.08f, 1.5f + Mathf.Sin(w * 1.3f) * waveHeight, 0.08f);
                    p.HandRight = new Vector3(0.32f + Mathf.Sin(w + 2f) * 0.08f, 1.5f + Mathf.Sin(w * 1.3f + Mathf.PI) * waveHeight, 0.08f);
                    p.TorsoPitch = -6f + swing * 10f;
                    break;
                }
                case HumanPose.Cower:
                    // Присіла, руки біля обличчя, голова вниз.
                    p.Drop = 0.22f;
                    p.HandLeft = new Vector3(-0.13f, 1.12f, 0.24f);
                    p.HandRight = new Vector3(0.13f, 1.12f, 0.24f);
                    p.FootLeft = Mirror(footRest, -1) + new Vector3(-0.04f, 0f, 0.05f);
                    p.FootRight = Mirror(footRest, 1) + new Vector3(0.04f, 0f, -0.03f);
                    p.TorsoPitch = 28f;
                    p.Bob = Mathf.Sin(time * 22f) * 0.006f; // тремтить
                    break;
                case HumanPose.Fight:
                {
                    // Стійка: кулаки перед обличчям, ноги ширше; правий б'є вперед.
                    float sway = Mathf.Sin(time * 5f) * 0.03f;
                    p.Drop = 0.06f;
                    p.HandLeft = new Vector3(-0.16f, 1.08f + sway, 0.3f);
                    p.HandRight = new Vector3(0.17f, 1.04f - sway, 0.24f) + new Vector3(-0.08f, 0.06f, punchReach) * punch;
                    if (swing < 0.05f)
                    {
                        p.FootLeft = new Vector3(-0.2f, footRest.y, 0.12f);
                        p.FootRight = new Vector3(0.2f, footRest.y, -0.1f);
                    }
                    p.TorsoPitch = 8f + punch * 8f;
                    p.Bob += Mathf.Abs(Mathf.Sin(time * 5f)) * 0.02f;
                    break;
                }
                case HumanPose.Wave:
                {
                    float w = Mathf.Sin(time * waveFrequency * 0.7f);
                    p.HandLeft = Mirror(handRest, -1);
                    p.HandRight = new Vector3(0.42f + w * 0.12f, 1.48f, 0.08f);
                    break;
                }
                case HumanPose.KnockedOut:
                case HumanPose.Carried:
                    p.HandLeft = Mirror(handRest, -1);
                    p.HandRight = Mirror(handRest, 1);
                    p.FootLeft = Mirror(footRest, -1);
                    p.FootRight = Mirror(footRest, 1);
                    p.Bob = 0f;
                    p.TorsoPitch = pose == HumanPose.Carried ? 75f : 0f;
                    p.Limp = true;
                    break;
                default:
                {
                    // Idle / Walk / Run: руки махають у протифазі до ніг; на бігу — зігнуті й вище.
                    bool run = pose == HumanPose.Run;
                    var rest = run ? handRest + new Vector3(-0.08f, 0.12f, 0.06f) : handRest;
                    p.HandLeft = Mirror(rest, -1) + AvatarRules.HandOffset(phase, -1, swing, handSwing * (run ? 1.3f : 1f));
                    p.HandRight = Mirror(rest, 1) + AvatarRules.HandOffset(phase, 1, swing, handSwing * (run ? 1.3f : 1f));
                    p.TorsoPitch = run ? 12f : swing * 4f;
                    if (pose == HumanPose.Idle) p.Bob = Mathf.Sin(time * 1.8f) * 0.008f; // дихання
                    break;
                }
            }
            return p;
        }

        static Vector3 Mirror(Vector3 right, int side) => new(right.x * side, right.y, right.z);
    }
}

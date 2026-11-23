using UnityEngine;

namespace FireDemo.Avatar
{
    /// <summary>
    /// Двокісткова IK (плече → лікоть → кисть, стегно → коліно → стопа). Чиста геометрія.
    /// Якщо ціль далі за довжину кінцівки — кінцівка мультяшно розтягується (до <c>maxStretch</c>), далі — не дотягується.
    /// </summary>
    public static class TwoBoneIK
    {
        const float Epsilon = 1e-4f;

        /// <summary>
        /// Розв'язати IK. <paramref name="pole"/> — напрям, куди згинається середній суглоб (лікоть назад, коліно вперед).
        /// </summary>
        /// <param name="mid">Позиція середнього суглоба.</param>
        /// <param name="end">Куди реально дістає кінець (≈ ціль, якщо дотягується).</param>
        /// <param name="stretch">Множник довжини обох кісток (≥ 1).</param>
        public static void Solve(Vector3 root, Vector3 target, Vector3 pole, float upperLength, float lowerLength,
            float maxStretch, out Vector3 mid, out Vector3 end, out float stretch)
        {
            var toTarget = target - root;
            float distance = toTarget.magnitude;
            var direction = distance > Epsilon ? toTarget / distance : Vector3.down;

            float reach = upperLength + lowerLength;
            stretch = 1f;
            if (distance > reach && reach > Epsilon)
                stretch = Mathf.Min(distance / reach, Mathf.Max(1f, maxStretch));
            float a = upperLength * stretch, b = lowerLength * stretch;

            // Відстань — у межах, де трикутник існує (повністю випрямлена / повністю складена кінцівка).
            float minDistance = Mathf.Abs(a - b) + Epsilon;
            float maxDistance = a + b - Epsilon;
            float d = Mathf.Clamp(distance, minDistance, Mathf.Max(minDistance, maxDistance));

            // Проєкція середнього суглоба на вісь root → target і висота над нею (теорема косинусів).
            float along = (a * a - b * b + d * d) / (2f * d);
            float height = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));

            var bend = Vector3.ProjectOnPlane(pole, direction);
            if (bend.sqrMagnitude < Epsilon)
            {
                // Полюс на осі — будь-який перпендикуляр (стабільний).
                bend = Vector3.Cross(direction, Mathf.Abs(direction.y) < 0.9f ? Vector3.up : Vector3.right);
            }
            bend.Normalize();

            mid = root + direction * along + bend * height;
            end = root + direction * d;
        }
    }
}

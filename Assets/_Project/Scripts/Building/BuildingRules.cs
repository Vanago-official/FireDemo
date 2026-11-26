using UnityEngine;

namespace FireDemo.Building
{
    /// <summary>Чиста логіка механік поверхів (тестується в EditMode).</summary>
    public static class BuildingRules
    {
        /// <summary>Чи точка всередині коробки, заданої двома кутами (порядок кутів довільний).</summary>
        public static bool InBox(Vector3 a, Vector3 b, Vector3 point, float margin = 0f)
        {
            var min = Vector3.Min(a, b) - Vector3.one * margin;
            var max = Vector3.Max(a, b) + Vector3.one * margin;
            return point.x >= min.x && point.x <= max.x && point.y >= min.y && point.y <= max.y &&
                   point.z >= min.z && point.z <= max.z;
        }

        /// <summary>
        /// Чи гравець «стоїть у ямі»: ноги над порожнім слотом (<paramref name="slotLocal"/> — у локальних координатах
        /// одиничного куба слота) нижче за підлогу на <paramref name="tolerance"/>, але не глибше <paramref name="depth"/>.
        /// На рівні підлоги (балка коопу, покладена дошка) — ні.
        /// </summary>
        public static bool InOpenHole(Vector3 slotLocal, float feetY, float slotTop, float tolerance, float depth) =>
            Mathf.Abs(slotLocal.x) <= 0.5f && Mathf.Abs(slotLocal.z) <= 0.5f
            && feetY < slotTop - tolerance && feetY > slotTop - depth;

        /// <summary>
        /// Відрізок [min, max] уздовж коридору, що накриває цілі дошки (позиції <paramref name="positions"/>
        /// з половиною товщини <paramref name="halfDepth"/> і запасом), обрізаний до [<paramref name="limitMin"/>,
        /// <paramref name="limitMax"/>]. false — цілих дошок немає.
        /// </summary>
        public static bool FitSpan(System.Collections.Generic.IReadOnlyList<float> positions, float halfDepth, float padding,
            float limitMin, float limitMax, out float min, out float max)
        {
            min = float.MaxValue;
            max = float.MinValue;
            for (int i = 0; i < positions.Count; i++)
            {
                min = Mathf.Min(min, positions[i] - halfDepth - padding);
                max = Mathf.Max(max, positions[i] + halfDepth + padding);
            }
            if (positions.Count == 0) return false;
            min = Mathf.Clamp(min, limitMin, limitMax);
            max = Mathf.Clamp(max, limitMin, limitMax);
            if (max < min) max = min;
            return true;
        }

        /// <summary>
        /// Кооп-варіант поверхів: зі стану місії, якщо він є; інакше — гравців більше одного.
        /// </summary>
        public static bool IsCoop(bool? missionCoop, int connectedPlayers) => missionCoop ?? connectedPlayers > 1;

        /// <summary>
        /// Чи завал можна рубати: соло — завжди; кооп — лише поки хтось тримає балку.
        /// </summary>
        public static bool RubbleHittable(bool coop, bool beamHeld) => !coop || beamHeld;

        /// <summary>
        /// Наступний вільний слот дошки (слоти кладуться по черзі від ближнього краю), або −1 — усі покладені.
        /// </summary>
        public static int NextPlankSlot(int placed, int slotCount) => placed < slotCount ? Mathf.Max(0, placed) : -1;

        /// <summary>Підказка над діркою для дошок.</summary>
        public static string PlankPrompt(int placed, int slotCount, bool holdingPlank) =>
            placed >= slotCount ? string.Empty
            : holdingPlank ? $"Покласти дошку ({placed + 1}/{slotCount})"
            : $"Потрібна дошка ({placed}/{slotCount})";

        /// <summary>
        /// Падіння уламка завалу зі стелі: 0 — у стелі, 1 — лежить. Квадратичне прискорення + невеликий відскок наприкінці.
        /// </summary>
        public static float FallProgress(float sinceCollapse, float duration)
        {
            if (sinceCollapse <= 0f) return 0f;
            if (duration <= 0f) return 1f;
            float t = sinceCollapse / duration;
            if (t >= 1f) return 1f;
            // Падіння за 80% часу, далі — відскок до 0.95 і назад.
            if (t < 0.8f)
            {
                float u = t / 0.8f;
                return u * u;
            }
            float b = (t - 0.8f) / 0.2f;
            return 1f - 0.05f * Mathf.Sin(b * Mathf.PI);
        }

        /// <summary>
        /// Скільки «носить» гравець на балансувальній балці: предмет у руках або щось в інвентарі.
        /// На балці можна лише з порожніми руками й порожнім інвентарем.
        /// </summary>
        public static bool MustDropOnBeam(bool holdingItem, int stowedItems) => holdingItem || stowedItems > 0;
    }
}

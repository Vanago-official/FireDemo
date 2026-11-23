using FireDemo.Core;
using UnityEngine;

namespace FireDemo.Mission
{
    /// <summary>Результат відрізка спуску.</summary>
    public enum SegmentResult : byte
    {
        Pending,
        /// <summary>Усі (гравці й коти) вже на цільовому поверсі або нижче.</summary>
        Reached,
        /// <summary>Час вийшов.</summary>
        Failed,
    }

    /// <summary>Фаза поразки: шахед у поверх → GAME OVER → перемотка → повтор.</summary>
    public enum GameOverPhase : byte
    {
        None,
        Strike,
        Screen,
        Rewind,
        Done,
    }

    /// <summary>Репліки оператора (індекс у <see cref="MissionRules.Lines"/>).</summary>
    public enum MissionLine : byte
    {
        CatFound,
        Shaheds,
        Hurry,
        GameOver,
        AllClear,
    }

    /// <summary>Репліка: звук, хто говорить, субтитр, скільки показувати.</summary>
    public readonly struct VoiceLine
    {
        public readonly SoundId Sound;
        public readonly string Speaker, Text;
        public readonly float Seconds;

        public VoiceLine(SoundId sound, string speaker, string text, float seconds)
        {
            Sound = sound;
            Speaker = speaker;
            Text = text;
            Seconds = seconds;
        }
    }

    /// <summary>Чиста логіка місії: поверх за висотою, відрізки спуску, фази поразки, тексти цілей.</summary>
    public static class MissionRules
    {
        public static readonly VoiceLine[] Lines =
        {
            new(SoundId.VoiceRadioCatFound, "Оператор", "Кіт поранений! Несіть його до швидкої!", 3f),
            new(SoundId.VoiceRadioShaheds, "Оператор", "Увага! Наближаються шахеди! Негайно спускайтеся!", 4f),
            new(SoundId.VoiceRadioHurry, "Оператор", "Шахед на підльоті! Швидше вниз!", 3f),
            new(SoundId.VoiceRadioGameOver, "Оператор", "Бригадо, відповідайте! Бригадо!..", 3f),
            new(SoundId.VoiceRadioAllClear, "Оператор", "Відбій повітряної тривоги. Кіт у безпеці. Гарна робота, бригадо.", 5f),
        };

        public static VoiceLine Line(MissionLine line) => Lines[(int)line];

        // ---------- Поверхи ----------

        /// <summary>
        /// Поверх точки: 0 — поза будинком (вулиця, провулок), 1..<paramref name="roofFloor"/> — поверхи й дах.
        /// Поверх n зараховано, коли точка нижче підлоги поверху n+1 на <paramref name="margin"/> м (на сходах — ближче до низу).
        /// </summary>
        public static int FloorAt(Vector3 point, Rect footprint, float floorHeight, int roofFloor, float margin)
        {
            if (!footprint.Contains(new Vector2(point.x, point.z))) return 0;
            if (floorHeight <= 0f) return 1;
            int floor = Mathf.FloorToInt((point.y + margin) / floorHeight) + 1;
            return Mathf.Clamp(floor, 1, roofFloor);
        }

        // ---------- Спуск ----------

        /// <summary>Кількість відрізків спуску: з даху до вулиці (дах→5 … 1→вулиця).</summary>
        public static int SegmentCount(int roofFloor) => roofFloor;

        /// <summary>Поверх, з якого починається відрізок.</summary>
        public static int FromFloor(int segment, int roofFloor) => roofFloor - segment;

        /// <summary>Поверх, на який треба встигнути (0 — вийти з будинку).</summary>
        public static int TargetFloor(int segment, int roofFloor) => roofFloor - 1 - segment;

        /// <summary>Час на відрізок (масив коротший — береться останнє значення; порожній — 30 с).</summary>
        public static float SegmentTime(float[] times, int segment)
        {
            if (times == null || times.Length == 0) return 30f;
            return Mathf.Max(1f, times[Mathf.Clamp(segment, 0, times.Length - 1)]);
        }

        /// <summary>
        /// Стан відрізка: найвищий поверх серед гравців і котів ≤ цілі — встигли (навіть у мить дедлайну);
        /// інакше після дедлайну — поразка.
        /// </summary>
        public static SegmentResult Evaluate(int highestFloor, int targetFloor, double now, double deadline)
        {
            if (highestFloor <= targetFloor) return SegmentResult.Reached;
            return now >= deadline ? SegmentResult.Failed : SegmentResult.Pending;
        }

        // ---------- Поразка ----------

        public static float GameOverDuration(MissionConfig c) => c.GameOverStrike + c.GameOverScreen + c.GameOverRewind;

        /// <summary>Фаза поразки за часом від її початку; <paramref name="progress"/> — 0..1 у межах фази.</summary>
        public static GameOverPhase GameOverPhaseAt(double elapsed, float strike, float screen, float rewind, out float progress)
        {
            progress = 0f;
            if (elapsed < 0) return GameOverPhase.None;
            if (elapsed < strike)
            {
                progress = (float)(elapsed / strike);
                return GameOverPhase.Strike;
            }
            elapsed -= strike;
            if (elapsed < screen)
            {
                progress = (float)(elapsed / screen);
                return GameOverPhase.Screen;
            }
            elapsed -= screen;
            if (elapsed < rewind)
            {
                progress = (float)(elapsed / rewind);
                return GameOverPhase.Rewind;
            }
            progress = 1f;
            return GameOverPhase.Done;
        }

        // ---------- Катсцени ----------

        /// <summary>
        /// Кадр катсцени за часом від старту: true — кадр <paramref name="shot"/> з прогресом 0..1;
        /// false — катсцена скінчилась (або ще не почалась).
        /// </summary>
        public static bool ShotAt(float[] durations, double elapsed, out int shot, out float progress)
        {
            shot = -1;
            progress = 0f;
            if (durations == null || elapsed < 0) return false;
            double t = elapsed;
            for (int i = 0; i < durations.Length; i++)
            {
                float d = Mathf.Max(0.01f, durations[i]);
                if (t < d)
                {
                    shot = i;
                    progress = (float)(t / d);
                    return true;
                }
                t -= d;
            }
            return false;
        }

        /// <summary>Плавний старт і стоп (0..1 → 0..1).</summary>
        public static float EaseInOut(float k)
        {
            k = Mathf.Clamp01(k);
            return k * k * (3f - 2f * k);
        }

        // ---------- Тексти ----------

        /// <summary>Таймер «00:25» (секунди вгору).</summary>
        public static string FormatTimer(double seconds)
        {
            if (double.IsInfinity(seconds) || double.IsNaN(seconds)) return string.Empty;
            int total = Mathf.Max(0, Mathf.CeilToInt((float)seconds));
            return $"{total / 60:00}:{total % 60:00}";
        }

        /// <summary>Поточна ціль для HUD.</summary>
        public static string Objective(MissionStage stage, int maxFloor, int roofFloor, bool powerCut, bool sprinklers,
            int escapeTarget, bool catsDown)
        {
            switch (stage)
            {
                case MissionStage.Intro:
                    return string.Empty;
                case MissionStage.Escape:
                    if (escapeTarget > 0) return $"Шахеди! Спускайтеся на {escapeTarget}-й поверх";
                    return catsDown ? "Віднесіть кота до швидкої" : "Вибігайте з будинку!";
                case MissionStage.GameOver:
                    return string.Empty;
                case MissionStage.Ending:
                    return "Кіт у безпеці!";
                case MissionStage.Floors:
                    break;
                default:
                    return string.Empty;
            }
            if (maxFloor >= roofFloor) return "Врятуйте кота на даху";
            return maxFloor switch
            {
                <= 1 => "Загасіть перший поверх рукавом від машини або гідранта",
                2 when sprinklers && !powerCut => "Поверх під струмом! Вимкніть щиток у провулку за будинком",
                2 when powerCut && !sprinklers => "Струм вимкнено. Смикніть Ansul біля сходів — або гасіть порошком",
                2 when powerCut => "Другий поверх загашено. Піднімайтеся вище",
                2 => "Гасіть другий поверх: Ansul біля сходів або порошковий вогнегасник. Обережно: дроти!",
                3 => "Завал! Розрубайте дошки сокирою або обійдіть через балкон",
                4 => "Підлоги немає — закладіть дірку дошками",
                _ => "Виламайте двері й витягніть людей",
            };
        }

        /// <summary>Рядок лічильника врятованих (порожньо, якщо NPC немає).</summary>
        public static string RescuedLine(int rescued, int total) =>
            total > 0 ? $"Врятовано людей: {rescued}/{total}" : (rescued > 0 ? $"Врятовано людей: {rescued}" : string.Empty);
    }
}

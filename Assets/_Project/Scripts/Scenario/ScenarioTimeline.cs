using UnityEngine;

namespace FireDemo.Scenario
{
    /// <summary>Фаза вступу раунду.</summary>
    public enum ScenarioPhase : byte
    {
        /// <summary>Раунд не йде (лобі): машин немає, огородження сховані.</summary>
        Idle,
        /// <summary>Раунд почався, гравці керують, вибуху ще не було (наприкінці — підліт шахеда).</summary>
        Calm,
        /// <summary>Вибух: керування заблоковане, камера гравця трясеться.</summary>
        Reaction,
        /// <summary>Катсцена: камера сцени — у кадрах.</summary>
        Cutscene,
        /// <summary>Камера летить назад у голову гравця.</summary>
        Return,
        /// <summary>Вступ скінчився (або пропущений): машини стоять, огородження на місці.</summary>
        Done,
    }

    /// <summary>Стан вступу в момент часу. Однаковий на всіх машинах за однакового часу.</summary>
    public struct ScenarioFrame
    {
        public ScenarioPhase Phase;
        /// <summary>Поточний кадр катсцени (−1 — не катсцена).</summary>
        public int Shot;
        /// <summary>Прогрес кадру 0..1.</summary>
        public float ShotProgress;
        /// <summary>Приїзд машин 0 (ще не виїхали) .. 1 (стоять).</summary>
        public float VehicleProgress;
        /// <summary>Огородження 0 (під землею) .. 1 (на місці).</summary>
        public float BarrierProgress;
        /// <summary>Повернення камери 0..1.</summary>
        public float ReturnProgress;
        /// <summary>Секунд від вибуху (від'ємне — вибуху ще не було).</summary>
        public float SinceExplosion;
        /// <summary>Підліт шахеда 0 (з'явився звук) .. 1 (влучання). До підльоту — 0, після вибуху — 1.</summary>
        public float Approach;
        /// <summary>Шахед зараз летить (між початком підльоту і вибухом).</summary>
        public bool Approaching;

        public bool Exploded => SinceExplosion >= 0f;
        public bool ControlsLocked => Phase == ScenarioPhase.Reaction || Phase == ScenarioPhase.Cutscene || Phase == ScenarioPhase.Return;
        public bool OwnsCamera => Phase == ScenarioPhase.Cutscene || Phase == ScenarioPhase.Return;
    }

    /// <summary>
    /// Розклад вступу раунду: вибух → реакція → кадри катсцени → повернення камери. Чиста логіка:
    /// час (секунди від старту раунду) передається ззовні.
    /// </summary>
    public sealed class ScenarioTimeline
    {
        /// <summary>«Скільки минуло від вибуху», коли вступ пропустили до/під час нього.</summary>
        public const float SkippedSinceExplosion = 30f;

        readonly float[] _shots;
        readonly int _arrivalShot, _barrierShot;

        public float ExplosionTime { get; }
        /// <summary>Коли починається підліт шахеда (звук), с від старту раунду.</summary>
        public float ApproachStart { get; }
        public float CutsceneStart { get; }
        public float CutsceneEnd { get; }
        /// <summary>Кінець вступу (керування повернуто).</summary>
        public float End { get; }
        public int ShotCount => _shots.Length;

        public ScenarioTimeline(float explosionDelay, float reactionDuration, float[] shotDurations,
            float returnDuration, int arrivalShot, int barrierShot, float approachDuration = 0f)
        {
            _shots = shotDurations != null ? (float[])shotDurations.Clone() : new float[0];
            for (int i = 0; i < _shots.Length; i++) _shots[i] = Mathf.Max(0.01f, _shots[i]);
            _arrivalShot = arrivalShot;
            _barrierShot = barrierShot;
            ExplosionTime = Mathf.Max(0f, explosionDelay);
            ApproachStart = Mathf.Max(0f, ExplosionTime - Mathf.Max(0f, approachDuration));
            CutsceneStart = ExplosionTime + Mathf.Max(0f, reactionDuration);
            float total = 0f;
            foreach (float d in _shots) total += d;
            CutsceneEnd = CutsceneStart + total;
            End = CutsceneEnd + Mathf.Max(0.01f, returnDuration);
        }

        public static ScenarioTimeline FromConfig(ScenarioConfig c) =>
            new(c.ExplosionDelay, c.ReactionDuration, c.ShotDurations, c.ReturnDuration, c.ArrivalShot, c.BarrierShot, c.ApproachDuration);

        /// <summary>
        /// Стан на момент <paramref name="elapsed"/> с від старту раунду. Від'ємне чи NaN — раунд не йде (Idle).
        /// <paramref name="skipped"/> — хост пропустив вступ (одразу Done).
        /// </summary>
        public ScenarioFrame Evaluate(double elapsed, bool skipped)
        {
            var frame = new ScenarioFrame { Shot = -1, SinceExplosion = -1f };
            if (double.IsNaN(elapsed) || elapsed < 0)
            {
                frame.Phase = ScenarioPhase.Idle;
                return frame;
            }

            float t = (float)System.Math.Min(elapsed, 1e6);
            frame.SinceExplosion = t - ExplosionTime;
            frame.Approach = t >= ExplosionTime ? 1f
                : t <= ApproachStart ? 0f
                : Mathf.Clamp01((t - ApproachStart) / (ExplosionTime - ApproachStart));
            if (skipped || t >= End)
            {
                frame.Phase = ScenarioPhase.Done;
                frame.Approach = 1f;
                frame.VehicleProgress = frame.BarrierProgress = frame.ReturnProgress = 1f;
                if (skipped) frame.SinceExplosion = Mathf.Max(frame.SinceExplosion, SkippedSinceExplosion);
                return frame;
            }
            if (t < ExplosionTime)
            {
                frame.Phase = ScenarioPhase.Calm;
                frame.Approaching = t >= ApproachStart && ExplosionTime > ApproachStart;
                return frame;
            }
            if (t < CutsceneStart)
            {
                frame.Phase = ScenarioPhase.Reaction;
                return frame;
            }
            if (t < CutsceneEnd)
            {
                frame.Phase = ScenarioPhase.Cutscene;
                float local = t - CutsceneStart;
                int shot = 0;
                while (shot < _shots.Length - 1 && local >= _shots[shot])
                {
                    local -= _shots[shot];
                    shot++;
                }
                frame.Shot = shot;
                frame.ShotProgress = Mathf.Clamp01(local / _shots[shot]);
                frame.VehicleProgress = Progress(shot, frame.ShotProgress, _arrivalShot);
                frame.BarrierProgress = Progress(shot, frame.ShotProgress, _barrierShot);
                return frame;
            }
            frame.Phase = ScenarioPhase.Return;
            frame.ReturnProgress = Mathf.Clamp01((t - CutsceneEnd) / (End - CutsceneEnd));
            frame.VehicleProgress = frame.BarrierProgress = 1f;
            return frame;
        }

        // До свого кадру — 0, у ньому — прогрес кадру, після — 1.
        static float Progress(int shot, float shotProgress, int eventShot) =>
            shot < eventShot ? 0f : shot > eventShot ? 1f : shotProgress;

        /// <summary>Плавний старт і фініш (smoothstep).</summary>
        public static float EaseInOut(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        /// <summary>Гальмування до зупинки (кубічне).</summary>
        public static float EaseOut(float x)
        {
            x = 1f - Mathf.Clamp01(x);
            return 1f - x * x * x;
        }

        /// <summary>Прогрес <paramref name="progress"/>, зсунутий на запізнення <paramref name="lag"/> (0..1) і розтягнутий на решту.</summary>
        public static float Lagged(float progress, float lag)
        {
            lag = Mathf.Clamp(lag, 0f, 0.99f);
            return Mathf.Clamp01((progress - lag) / (1f - lag));
        }
    }
}

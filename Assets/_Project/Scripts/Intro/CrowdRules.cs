using UnityEngine;

namespace FireDemo.Intro
{
    /// <summary>Що зараз робить людина з натовпу вступу.</summary>
    public enum CrowdState : byte
    {
        /// <summary>Гуляє тротуаром.</summary>
        Walk,
        /// <summary>Завмерла й дивиться в небо (помітила ракету).</summary>
        Freeze,
        /// <summary>Тікає в паніці.</summary>
        Run,
        /// <summary>Ще не з'явилась (вибігає з будинку пізніше).</summary>
        Waiting,
        /// <summary>Утекла за межі — не показується.</summary>
        Gone,
    }

    /// <summary>Параметри однієї людини, що гуляє тротуаром.</summary>
    public struct CrowdWalker
    {
        /// <summary>Смуга (x тротуару), м.</summary>
        public float LaneX;
        /// <summary>Межі прогулянки вздовж вулиці, м.</summary>
        public float MinZ, MaxZ;
        /// <summary>Швидкість прогулянки і втечі, м/с.</summary>
        public float WalkSpeed, RunSpeed;
        /// <summary>Зсув фази прогулянки, м (де на маршруті людина на t = 0).</summary>
        public float Phase;
        /// <summary>Скільки стоїть, задерши голову, перед втечею, с.</summary>
        public float Freeze;
    }

    /// <summary>Параметри людини, що вибігає з будинку після вибуху.</summary>
    public struct CrowdRunner
    {
        /// <summary>Звідки вибігає (вихід з будинку).</summary>
        public Vector3 Start;
        /// <summary>Куди біжить від будинку (на вулицю), потім — уздовж вулиці.</summary>
        public Vector3 Waypoint;
        /// <summary>Коли вибігає, с від старту раунду.</summary>
        public float StartTime;
        public float RunSpeed;
    }

    /// <summary>Поза людини в момент часу.</summary>
    public struct CrowdPose
    {
        public CrowdState State;
        public Vector3 Position;
        public Vector3 Velocity;
    }

    /// <summary>
    /// Натовп вступу — чиста логіка: позиція кожної людини за часом від старту раунду, однакова на всіх машинах.
    /// Гуляють «туди-сюди» вздовж тротуару; у мить тривоги завмирають, дивляться в небо й тікають уздовж вулиці
    /// геть від місця влучання; після вибуху з будинку вибігають люди: спершу на вулицю, потім уздовж неї.
    /// </summary>
    public static class CrowdRules
    {
        /// <summary>Позиція на маршруті «туди-сюди» (y = 0) і швидкість.</summary>
        public static Vector3 WalkPosition(in CrowdWalker w, float time, out Vector3 velocity)
        {
            float length = Mathf.Max(0.1f, w.MaxZ - w.MinZ);
            float d = w.Phase + w.WalkSpeed * Mathf.Max(0f, time);
            float m = Mathf.Repeat(d, 2f * length);
            bool forward = m < length;
            float z = forward ? w.MinZ + m : w.MaxZ - (m - length);
            velocity = new Vector3(0f, 0f, forward ? w.WalkSpeed : -w.WalkSpeed);
            return new Vector3(w.LaneX, 0f, z);
        }

        /// <summary>
        /// Людина з натовпу в час <paramref name="time"/>; <paramref name="alertTime"/> — коли натовп помічає ракету
        /// (+∞ — тривоги немає), <paramref name="dangerZ"/> — z місця влучання (тікають геть від нього),
        /// <paramref name="fleeDistance"/> — до якого |z| тікають.
        /// </summary>
        public static CrowdPose Walker(in CrowdWalker w, float time, float alertTime, float dangerZ, float fleeDistance)
        {
            var pose = new CrowdPose();
            if (time < alertTime)
            {
                pose.State = CrowdState.Walk;
                pose.Position = WalkPosition(w, time, out pose.Velocity);
                return pose;
            }
            var stop = WalkPosition(w, alertTime, out _);
            float since = time - alertTime;
            if (since < w.Freeze)
            {
                pose.State = CrowdState.Freeze;
                pose.Position = stop;
                return pose;
            }
            float sign = stop.z >= dangerZ ? 1f : -1f;
            var target = new Vector3(w.LaneX, 0f, sign * fleeDistance);
            return Run(stop, target, (since - w.Freeze) * w.RunSpeed, w.RunSpeed);
        }

        /// <summary>Людина, що вибігає з будинку: Waiting до старту, далі біжить двома відрізками.</summary>
        public static CrowdPose Runner(in CrowdRunner r, float time, float fleeDistance)
        {
            if (time < r.StartTime) return new CrowdPose { State = CrowdState.Waiting, Position = r.Start };
            float distance = (time - r.StartTime) * r.RunSpeed;
            float first = Vector3.Distance(r.Start, r.Waypoint);
            if (distance < first) return Run(r.Start, r.Waypoint, distance, r.RunSpeed);
            float sign = r.Waypoint.z >= r.Start.z ? 1f : -1f;
            if (Mathf.Abs(r.Waypoint.z - r.Start.z) < 0.01f) sign = 1f;
            var target = new Vector3(r.Waypoint.x, r.Waypoint.y, sign * fleeDistance);
            return Run(r.Waypoint, target, distance - first, r.RunSpeed);
        }

        static CrowdPose Run(Vector3 from, Vector3 to, float distance, float speed)
        {
            var delta = to - from;
            float total = delta.magnitude;
            if (distance >= total) return new CrowdPose { State = CrowdState.Gone, Position = to };
            var dir = total > 1e-4f ? delta / total : Vector3.forward;
            return new CrowdPose { State = CrowdState.Run, Position = from + dir * distance, Velocity = dir * speed };
        }
    }
}

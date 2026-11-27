using System.Collections.Generic;
using UnityEngine;

namespace FireDemo.Core
{
    /// <summary>
    /// Один кадр катсцени з точок у рівні: <c>{prefix}_From</c>, <c>{prefix}_Via0..n</c>, <c>{prefix}_To</c> —
    /// плавна крива руху камери; <c>{prefix}_LookAt</c> → <c>{prefix}_LookAtTo</c> — куди дивиться (панорама);
    /// <see cref="ShotLens"/> на From — FOV, нахил, тремтіння. Без Via/LookAtTo/ShotLens — як старий кадр From → To.
    /// </summary>
    public sealed class CinematicShot
    {
        readonly Transform[] _path;
        readonly Transform _from, _to, _lookAt, _lookAtTo;
        readonly ShotLens _lens;
        readonly List<Vector3> _points = new();

        CinematicShot(Transform from, Transform to, IReadOnlyList<Transform> via, Transform lookAt, Transform lookAtTo)
        {
            _from = from;
            _to = to != null ? to : from;
            _lookAt = lookAt;
            _lookAtTo = lookAtTo;
            _lens = from.GetComponent<ShotLens>();
            var path = new List<Transform> { from };
            path.AddRange(via);
            if (to != null) path.Add(to);
            _path = path.ToArray();
        }

        /// <summary>Кадр <c>Shot{index}</c> під <paramref name="parent"/> (null — немає From).</summary>
        public static CinematicShot Find(Transform parent, int index)
        {
            if (parent == null) return null;
            string prefix = $"Shot{index}";
            var from = parent.Find(prefix + "_From");
            return from != null ? Build(parent, prefix, from, parent.Find(prefix + "_To"), parent.Find(prefix + "_LookAt")) : null;
        }

        /// <summary>Кадр із готових From/To/LookAt (Via і LookAtTo шукаються поруч з From за його іменем).</summary>
        public static CinematicShot FromPoints(Transform from, Transform to, Transform lookAt)
        {
            if (from == null) return null;
            string prefix = from.name.EndsWith("_From") ? from.name.Substring(0, from.name.Length - 5) : from.name;
            return Build(from.parent, prefix, from, to, lookAt);
        }

        static CinematicShot Build(Transform parent, string prefix, Transform from, Transform to, Transform lookAt)
        {
            var via = new List<Transform>();
            Transform lookAtTo = null;
            if (parent != null)
            {
                for (int i = 0; ; i++)
                {
                    var point = parent.Find($"{prefix}_Via{i}");
                    if (point == null) break;
                    via.Add(point);
                }
                lookAtTo = parent.Find(prefix + "_LookAtTo");
            }
            return new CinematicShot(from, to, via, lookAt, lookAtTo);
        }

        /// <summary>
        /// Поза камери на прогресі кадру <paramref name="progress"/> (0..1); <paramref name="time"/> — для тремтіння.
        /// <paramref name="fov"/> — потрібний FOV (0 — не чіпати).
        /// </summary>
        public Pose Evaluate(float progress, float time, out float fov)
        {
            var ease = _lens != null ? _lens.Ease : CinematicEase.InOut;
            float k = CinematicMath.Ease(ease, progress);
            _points.Clear();
            foreach (var p in _path) _points.Add(p.position);
            var position = CinematicMath.Path(_points, k);

            Quaternion rotation;
            if (_lookAt != null)
            {
                var target = _lookAt.position;
                if (_lookAtTo != null)
                {
                    float look = CinematicMath.Ease(_lens != null ? _lens.LookEase : CinematicEase.InOut, progress);
                    target = Vector3.Lerp(target, _lookAtTo.position, look);
                }
                var forward = target - position;
                rotation = forward.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(forward, Vector3.up) : _from.rotation;
            }
            else
            {
                rotation = Quaternion.Slerp(_from.rotation, _to.rotation, k);
            }

            fov = 0f;
            if (_lens != null)
            {
                float roll = Mathf.Lerp(_lens.RollFrom, _lens.RollTo, k);
                rotation *= Quaternion.Euler(CinematicMath.Handheld(time, _lens.Handheld)) * Quaternion.Euler(0f, 0f, roll);
                if (_lens.FovFrom > 0f || _lens.FovTo > 0f)
                {
                    float a = _lens.FovFrom > 0f ? _lens.FovFrom : _lens.FovTo;
                    float b = _lens.FovTo > 0f ? _lens.FovTo : _lens.FovFrom;
                    fov = Mathf.Lerp(a, b, k);
                }
            }
            return new Pose(position, rotation);
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Проріз у стіні (двері, вікно) у локальних координатах стіни:
    /// x — відстань від початку стіни, y — висота від підлоги. Метри.
    /// </summary>
    public readonly struct WallOpening
    {
        public readonly float Start;
        public readonly float Width;
        public readonly float Bottom;
        public readonly float Top;

        public WallOpening(float start, float width, float bottom, float top)
        {
            Start = start;
            Width = width;
            Bottom = bottom;
            Top = top;
        }

        public float End => Start + Width;
    }

    /// <summary>
    /// Ділить стіну з прорізами на суцільні прямокутні шматки (кожен стане кубом).
    /// Чиста логіка без сцени — тестується в EditMode.
    /// </summary>
    public static class WallLayout
    {
        const float Epsilon = 1e-4f;

        /// <summary>
        /// Шматки стіни довжиною <paramref name="length"/> і висотою <paramref name="height"/>.
        /// </summary>
        /// <returns>Прямокутники: x — уздовж стіни, y — вгору.</returns>
        /// <exception cref="ArgumentException">Проріз виходить за межі стіни або перекриває інший.</exception>
        public static List<Rect> Split(float length, float height, IReadOnlyList<WallOpening> openings)
        {
            if (length <= 0f || height <= 0f) throw new ArgumentException("Wall size must be positive");

            var sorted = new List<WallOpening>(openings ?? Array.Empty<WallOpening>());
            sorted.Sort((a, b) => a.Start.CompareTo(b.Start));

            var pieces = new List<Rect>();
            float cursor = 0f;
            foreach (var o in sorted)
            {
                if (o.Width <= 0f || o.Start < -Epsilon || o.End > length + Epsilon)
                    throw new ArgumentException($"Opening [{o.Start}..{o.End}] is outside wall of length {length}");
                if (o.Bottom < -Epsilon || o.Top > height + Epsilon || o.Top <= o.Bottom)
                    throw new ArgumentException($"Opening height [{o.Bottom}..{o.Top}] is invalid for wall height {height}");
                if (o.Start < cursor - Epsilon)
                    throw new ArgumentException($"Opening at {o.Start} overlaps previous opening");

                // Суцільна ділянка до прорізу.
                AddPiece(pieces, cursor, o.Start, 0f, height);
                // Під прорізом (підвіконня) і над ним (перемичка).
                AddPiece(pieces, o.Start, o.End, 0f, o.Bottom);
                AddPiece(pieces, o.Start, o.End, o.Top, height);
                cursor = o.End;
            }
            AddPiece(pieces, cursor, length, 0f, height);
            return pieces;
        }

        static void AddPiece(List<Rect> pieces, float xMin, float xMax, float yMin, float yMax)
        {
            if (xMax - xMin < Epsilon || yMax - yMin < Epsilon) return;
            pieces.Add(Rect.MinMaxRect(xMin, yMin, xMax, yMax));
        }
    }
}

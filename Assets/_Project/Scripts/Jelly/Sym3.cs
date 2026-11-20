using UnityEngine;

namespace FireDemo.Jelly
{
    /// <summary>
    /// Симетрична матриця 3×3 — деформація желе (стиснення/розтягнення вздовж довільних осей).
    /// Лише 6 чисел і потрібні операції; Unity-шний <see cref="Matrix4x4"/> не має додавання.
    /// </summary>
    public struct Sym3
    {
        public float XX, YY, ZZ, XY, XZ, YZ;

        public static Sym3 Identity => new() { XX = 1f, YY = 1f, ZZ = 1f };

        /// <summary>Зовнішній добуток n·nᵀ.</summary>
        public static Sym3 Outer(Vector3 n) => new()
        {
            XX = n.x * n.x, YY = n.y * n.y, ZZ = n.z * n.z,
            XY = n.x * n.y, XZ = n.x * n.z, YZ = n.y * n.z,
        };

        public static Sym3 operator +(Sym3 a, Sym3 b) => new()
        {
            XX = a.XX + b.XX, YY = a.YY + b.YY, ZZ = a.ZZ + b.ZZ,
            XY = a.XY + b.XY, XZ = a.XZ + b.XZ, YZ = a.YZ + b.YZ,
        };

        public static Sym3 operator -(Sym3 a, Sym3 b) => a + b * -1f;

        public static Sym3 operator *(Sym3 a, float k) => new()
        {
            XX = a.XX * k, YY = a.YY * k, ZZ = a.ZZ * k,
            XY = a.XY * k, XZ = a.XZ * k, YZ = a.YZ * k,
        };

        /// <summary>Слід (сума діагоналі).</summary>
        public float Trace => XX + YY + ZZ;

        /// <summary>Норма Фробеніуса — «скільки всього деформації».</summary>
        public float Norm => Mathf.Sqrt(XX * XX + YY * YY + ZZ * ZZ + 2f * (XY * XY + XZ * XZ + YZ * YZ));

        public Vector3 Multiply(Vector3 v) => new(
            XX * v.x + XY * v.y + XZ * v.z,
            XY * v.x + YY * v.y + YZ * v.z,
            XZ * v.x + YZ * v.y + ZZ * v.z);
    }
}

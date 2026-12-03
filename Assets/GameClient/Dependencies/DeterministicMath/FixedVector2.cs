using System;

namespace ZZZ.DeterministicMath
{
    /// <summary>由两个定点分量组成的不可变向量，坐标轴由使用方定义。</summary>
    public readonly struct FixedVector2 : IEquatable<FixedVector2>
    {
        public static FixedVector2 Zero => default;

        public Fixed32 X { get; }
        public Fixed32 Y { get; }

        public FixedVector2(Fixed32 x, Fixed32 y)
        {
            X = x;
            Y = y;
        }

        public static FixedVector2 FromRaw(int x, int y) =>
            new FixedVector2(Fixed32.FromRaw(x), Fixed32.FromRaw(y));

        public static FixedVector2 operator +(FixedVector2 left, FixedVector2 right) =>
            new FixedVector2(left.X + right.X, left.Y + right.Y);

        public static FixedVector2 operator -(FixedVector2 left, FixedVector2 right) =>
            new FixedVector2(left.X - right.X, left.Y - right.Y);

        public static FixedVector2 operator *(FixedVector2 vector, Fixed32 scale) =>
            new FixedVector2(vector.X * scale, vector.Y * scale);

        /// <summary>返回距离平方，单位是原始刻度的平方。超出 long 时抛出溢出异常。</summary>
        public long DistanceSquaredRaw(FixedVector2 other)
        {
            long x = (long)X.RawValue - other.X.RawValue;
            long y = (long)Y.RawValue - other.Y.RawValue;
            return checked(x * x + y * y);
        }

        public static bool operator ==(FixedVector2 left, FixedVector2 right) => left.Equals(right);
        public static bool operator !=(FixedVector2 left, FixedVector2 right) => !left.Equals(right);

        public bool Equals(FixedVector2 other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is FixedVector2 other && Equals(other);
        public override int GetHashCode() => unchecked(X.GetHashCode() * 397 ^ Y.GetHashCode());
    }
}

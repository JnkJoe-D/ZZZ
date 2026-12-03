using System;

namespace ZZZ.DeterministicMath
{
    /// <summary>每单位包含 1000 个原始刻度的有符号定点数。</summary>
    public readonly struct Fixed32 : IEquatable<Fixed32>, IComparable<Fixed32>
    {
        public const int Scale = 1000;

        public static Fixed32 Zero => default;
        public static Fixed32 One => FromRaw(Scale);

        public int RawValue { get; }

        private Fixed32(int rawValue) => RawValue = rawValue;

        public static Fixed32 FromRaw(int rawValue) => new Fixed32(rawValue);
        public static Fixed32 FromInt(int value) => FromRaw(checked(value * Scale));

        public static Fixed32 FromRatio(int numerator, int denominator) =>
            FromRaw(DivideRounded((long)numerator * Scale, denominator));

        public static Fixed32 operator +(Fixed32 left, Fixed32 right) =>
            FromRaw(checked(left.RawValue + right.RawValue));

        public static Fixed32 operator -(Fixed32 left, Fixed32 right) =>
            FromRaw(checked(left.RawValue - right.RawValue));

        public static Fixed32 operator -(Fixed32 value) =>
            FromRaw(checked(-value.RawValue));

        public static Fixed32 operator *(Fixed32 left, Fixed32 right) =>
            FromRaw(DivideRounded((long)left.RawValue * right.RawValue, Scale));

        public static Fixed32 operator /(Fixed32 left, Fixed32 right) =>
            FromRaw(DivideRounded((long)left.RawValue * Scale, right.RawValue));

        public static bool operator ==(Fixed32 left, Fixed32 right) => left.Equals(right);
        public static bool operator !=(Fixed32 left, Fixed32 right) => !left.Equals(right);
        public static bool operator <(Fixed32 left, Fixed32 right) => left.RawValue < right.RawValue;
        public static bool operator >(Fixed32 left, Fixed32 right) => left.RawValue > right.RawValue;
        public static bool operator <=(Fixed32 left, Fixed32 right) => left.RawValue <= right.RawValue;
        public static bool operator >=(Fixed32 left, Fixed32 right) => left.RawValue >= right.RawValue;

        public int CompareTo(Fixed32 other) => RawValue.CompareTo(other.RawValue);
        public bool Equals(Fixed32 other) => RawValue == other.RawValue;
        public override bool Equals(object obj) => obj is Fixed32 other && Equals(other);
        public override int GetHashCode() => RawValue;

        private static int DivideRounded(long numerator, long denominator)
        {
            // 分子来自 int 的乘积，符号归一化后仍在 long 范围内。
            if (denominator < 0)
            {
                numerator = -numerator;
                denominator = -denominator;
            }

            long quotient = numerator / denominator;
            long twiceRemainder = Math.Abs(numerator % denominator) * 2;
            // 就近舍入，中点选偶数，正负输入使用同一规则。
            if (twiceRemainder > denominator || twiceRemainder == denominator && (quotient & 1) != 0)
                quotient += numerator < 0 ? -1 : 1;

            return checked((int)quotient);
        }
    }
}

using System;
using ZZZ.DeterministicMath;

internal static class Program
{
    private static int _checks;

    private static void Main()
    {
        CheckExamples();
        CheckArithmeticAgainstDecimal();
        const int ticks = 60_000;
        ulong digest = Replay(ticks);
        Console.WriteLine($"PASS checks={_checks} ticks={ticks} digest={digest:X16}");
    }

    private static void CheckExamples()
    {
        Check(Fixed32.FromInt(2).RawValue == 2000 && Fixed32.Zero == default(Fixed32), "整数与默认值");
        Check(Fixed32.FromRatio(1, 2000).RawValue == 0, "正半单位舍入到偶数零");
        Check(Fixed32.FromRatio(3, 2000).RawValue == 2, "正半单位舍入到偶数二");
        Check(Fixed32.FromRatio(-3, 2000).RawValue == -2, "负半单位舍入到偶数负二");
        Check(Fixed32.FromRatio(5, -2000).RawValue == -2, "负分母与负商");
        Check(Fixed32.FromRatio(int.MinValue, int.MinValue) == Fixed32.One, "最小分母扩宽后取负");
        Check(Fixed32.FromRaw(-3) / Fixed32.FromInt(2) == Fixed32.FromRaw(-2), "负半单位除法");
        Check(Fixed32.FromRaw(3) * Fixed32.FromRaw(500) == Fixed32.FromRaw(2), "正半单位乘法");
        Check(Fixed32.FromRaw(-3) * Fixed32.FromRaw(500) == Fixed32.FromRaw(-2), "负半单位乘法");

        Fixed32 maximum = Fixed32.FromRaw(int.MaxValue);
        Fixed32 minimum = Fixed32.FromRaw(int.MinValue);
        Check(minimum < Fixed32.Zero && maximum > minimum && minimum.CompareTo(maximum) < 0, "原始有符号顺序");
        Check(maximum * Fixed32.One == maximum && minimum / Fixed32.One == minimum, "标量上下界可表示");
        Throws<OverflowException>(() => Fixed32.FromInt(int.MaxValue), "整数转换溢出");
        Throws<OverflowException>(() => maximum + Fixed32.FromRaw(1), "加法溢出");
        Throws<OverflowException>(() => minimum - Fixed32.FromRaw(1), "减法溢出");
        Throws<OverflowException>(() => -minimum, "最小值取负溢出");
        Throws<OverflowException>(() => maximum * maximum, "乘法结果溢出");
        Throws<OverflowException>(() => maximum / Fixed32.FromRaw(1), "除法结果溢出");
        Throws<OverflowException>(() => Fixed32.FromRatio(int.MaxValue, 1), "比例结果溢出");
        Throws<DivideByZeroException>(() => Fixed32.One / Fixed32.Zero, "标量除零");
        Throws<DivideByZeroException>(() => Fixed32.FromRatio(0, 0), "整数比除零");

        var a = FixedVector2.FromRaw(-1_000_000, 1_000_000);
        var b = FixedVector2.FromRaw(1_000_000, -1_000_000);
        Check(a + b == FixedVector2.Zero && a - b == FixedVector2.FromRaw(-2_000_000, 2_000_000), "向量加减");
        Check(a * Fixed32.FromRatio(1, 2) == FixedVector2.FromRaw(-500_000, 500_000), "向量缩放");
        Check(a.DistanceSquaredRaw(b) == 8_000_000_000_000L && b.DistanceSquaredRaw(a) == a.DistanceSquaredRaw(b),
            "二维最远地图坐标的距离平方");
        var largest = FixedVector2.FromRaw(int.MaxValue, int.MaxValue);
        var smallest = FixedVector2.FromRaw(int.MinValue, int.MinValue);
        Throws<OverflowException>(() => { _ = largest.DistanceSquaredRaw(smallest); }, "距离平方单项溢出");
        Throws<OverflowException>(() => { _ = smallest.DistanceSquaredRaw(FixedVector2.Zero); }, "距离平方累加溢出");
    }

    private static void CheckArithmeticAgainstDecimal()
    {
        uint random = 0x971F2B03;
        for (int i = 0; i < 4000; i++)
        {
            int left = unchecked((int)Next(ref random));
            int right = unchecked((int)Next(ref random));
            int boundedRight = right % 4_001;
            var a = Fixed32.FromRaw(left);
            var b = Fixed32.FromRaw(boundedRight);
            // decimal 仅用于独立求期望值，源码运算使用整数。
            CheckRounded(() => a * b, (decimal)left * boundedRight / Fixed32.Scale, "乘法");
            CheckRounded(() => a / b, (decimal)left * Fixed32.Scale / (boundedRight == 0 ? 1 : boundedRight),
                "除法", boundedRight == 0);
            CheckRounded(() => Fixed32.FromRatio(left, right),
                (decimal)left * Fixed32.Scale / (right == 0 ? 1 : right), "整数比", right == 0);
        }
    }

    private static ulong Replay(int ticks)
    {
        var position = FixedVector2.Zero;
        var fraction = Fixed32.FromRatio(3, 2);
        int remainderX = 0, remainderY = 0;
        uint random = 0x5D699F17;
        ulong digest = 14695981039346656037UL;
        for (int tick = 0; tick < ticks; tick++)
        {
            int x = (int)(Next(ref random) % 9) - 4;
            int y = (int)(Next(ref random) % 9) - 4;
            var velocity = FixedVector2.FromRaw(x, y) * fraction;
            var delta = FixedVector2.FromRaw(Step(velocity.X.RawValue, ref remainderX), Step(velocity.Y.RawValue, ref remainderY));
            position += delta;
            digest = Mix(digest, position.X.RawValue);
            digest = Mix(digest, position.Y.RawValue);
            digest = Mix(digest, remainderX);
            digest = Mix(digest, remainderY);
        }

        Check(Math.Abs(remainderX) < 60 && Math.Abs(remainderY) < 60, "每步持续保留带符号余数");
        Check(position != FixedVector2.Zero, "低速运动累计后实际发生位移");
        return digest;
    }

    private static int Step(int rawPerSecond, ref int remainder)
    {
        // 验证用 60 Hz 积分，余数属于对局状态。
        int total = rawPerSecond + remainder;
        remainder = total % 60;
        return total / 60;
    }

    private static uint Next(ref uint state) => state = unchecked(state * 1664525u + 1013904223u);
    private static ulong Mix(ulong digest, int value) => unchecked((digest ^ (uint)value) * 1099511628211UL);

    private static void CheckRounded(Func<Fixed32> operation, decimal expected, string label, bool zeroDivisor = false)
    {
        if (zeroDivisor)
        {
            Throws<DivideByZeroException>(operation, label);
            return;
        }
        decimal rounded = Math.Round(expected, MidpointRounding.ToEven);
        if (rounded < int.MinValue || rounded > int.MaxValue)
        {
            Throws<OverflowException>(operation, label);
            return;
        }
        Check(operation().RawValue == (int)rounded, label);
    }

    private static void Throws<T>(Func<Fixed32> operation, string label) where T : Exception =>
        Throws<T>(() => { _ = operation(); }, label);

    private static void Throws<T>(Action operation, string label) where T : Exception
    {
        try { operation(); }
        catch (T)
        {
            _checks++;
            return;
        }
        throw new InvalidOperationException($"期望 {typeof(T).Name}，检查项为 {label}");
    }

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException(label);
        _checks++;
    }
}

using System.Diagnostics;
using System.Text;

namespace BX.SJ.Tests;

public static class AssertEx
{
    // Interesting that this type is lacking..
    private ref struct RefTuple<T1, T2>(T1 item1, T2 item2)
        where T1 : allows ref struct
        where T2 : allows ref struct
    {
        public T1 Item1 = item1;
        public T2 Item2 = item2;

        public readonly void Deconstruct(out T1 item1, out T2 item2)
        {
            item1 = Item1;
            item2 = Item2;
        }
    }
    private ref struct RefTuple<T1, T2, T3>(T1 item1, T2 item2, T3 item3)
        where T1 : allows ref struct
        where T2 : allows ref struct
        where T3 : allows ref struct
    {
        public T1 Item1 = item1;
        public T2 Item2 = item2;
        public T3 Item3 = item3;

        public readonly void Deconstruct(out T1 item1, out T2 item2, out T3 item3)
        {
            item1 = Item1;
            item2 = Item2;
            item3 = Item3;
        }
    }
    private ref struct RefTuple<T1, T2, T3, T4>(T1 item1, T2 item2, T3 item3, T4 item4)
        where T1 : allows ref struct
        where T2 : allows ref struct
        where T3 : allows ref struct
        where T4 : allows ref struct
    {
        public T1 Item1 = item1;
        public T2 Item2 = item2;
        public T3 Item3 = item3;
        public T4 Item4 = item4;

        public readonly void Deconstruct(out T1 item1, out T2 item2, out T3 item3, out T4 item4)
        {
            item1 = Item1;
            item2 = Item2;
            item3 = Item3;
            item4 = Item4;
        }
    }
    private static RefTuple<T1, T2> CreateTuple<T1, T2>(T1 v1, T2 v2)
        where T1 : allows ref struct
        where T2 : allows ref struct => new(v1, v2);
    private static RefTuple<T1, T2, T3> CreateTuple<T1, T2, T3>(T1 v1, T2 v2, T3 v3)
        where T1 : allows ref struct
        where T2 : allows ref struct
        where T3 : allows ref struct => new(v1, v2, v3);
    private static RefTuple<T1, T2, T3, T4> CreateTuple<T1, T2, T3, T4>(T1 v1, T2 v2, T3 v3, T4 v4)
        where T1 : allows ref struct
        where T2 : allows ref struct
        where T3 : allows ref struct
        where T4 : allows ref struct => new(v1, v2, v3, v4);

    private static string GetMessage<TArgs>(TArgs args, string? message, Func<TArgs, string>? fn)
        where TArgs : allows ref struct
    {
        if (string.IsNullOrEmpty(message)) return fn?.Invoke(args) ?? "<no message>";

        const string Tk = "{0}";
        int fmtIndex = message.IndexOf(Tk);
        if (fmtIndex >= 0)
        {
            return $"{message[0..fmtIndex]}{fn?.Invoke(args)}{message[(fmtIndex + Tk.Length)..]}";
        }

        return message;
    }
    private static string GetMessage(string? message, Func<string>? fn)
    {
        if (string.IsNullOrEmpty(message)) return fn?.Invoke() ?? "<no message>";

        const string Tk = "{0}";
        int fmtIndex = message.IndexOf(Tk);
        if (fmtIndex >= 0)
        {
            return $"{message[0..fmtIndex]}{fn?.Invoke()}{message[(fmtIndex + Tk.Length)..]}";
        }

        return message;
    }
    private static string GetMessage(string? message, string? fn)
    {
        if (string.IsNullOrEmpty(message)) return fn ?? "<no message>";

        const string Tk = "{0}";
        int fmtIndex = message.IndexOf(Tk);
        if (fmtIndex >= 0)
        {
            return $"{message[0..fmtIndex]}{fn}{message[(fmtIndex + Tk.Length)..]}";
        }

        return message;
    }
    public static void IsNullOrEmpty(this Assert _, string? data) => IsNullOrEmpty(_, data, null);
    public static void IsNullOrEmpty(this Assert _, string? data, string? message)
    {
        Assert.IsTrue(string.IsNullOrEmpty(data), message ?? $"Expected string data to be null or empty, got '{data}'");
    }
    public static void IsNotNullOrEmpty(this Assert _, string? data) => IsNotNullOrEmpty(_, data, null);
    public static void IsNotNullOrEmpty(this Assert _, string? data, string? message)
    {
        Assert.IsFalse(string.IsNullOrEmpty(data), message ?? $"Expected string data to be not null or empty, got {(data is null ? "null data" : "empty data")} instead");
    }

    private static void To4DigitHex(char c, int index, ref Span<char> chars)
    {
        Debug.Assert((chars.Length - index) >= 4);
        const string Digits = "0123456789ABCDEF";
        for (int i = 0, j = 12; i < 4; i++, j -= 4)
        {
            chars[i + index] = Digits[(c >> j) & 0xF];
        }
    }
    private static void To4DigitHex(char c, ref Span<char> chars) => To4DigitHex(c, 0, ref chars);
    private static void SelectToCharStrings(StringBuilder to, ReadOnlySpan<char> chars)
    {
        // \u1234
        const int Stride = 6;
        if (to.Length / Stride < chars.Length) throw new ArgumentException("Likely cannot fit char codes to given span", nameof(to));

        Span<char> fmt = stackalloc char[Stride];
        fmt[0] = '\\';
        fmt[1] = 'u';
        for (int i = 0; i < chars.Length; i++)
        {
            char c = chars[i];
            if (c > byte.MaxValue)
            {
                To4DigitHex(chars[i], 2, ref fmt);
                to.Append(fmt);
            }
            else
            {
                to.Append(c);
            }
        }
    }
    private static void SelectToCharString(StringBuilder to, char ch)
    {
        const int Stride = 6;

        // \u1234
        Span<char> fmt = stackalloc char[Stride];
        fmt[0] = '\\';
        fmt[1] = 'u';
        {
            if (ch > byte.MaxValue)
            {
                To4DigitHex(ch, 2, ref fmt);
                to.Append(fmt);
            }
            else
            {
                to.Append(ch);
            }
        }
    }
    public static void AreEqual(this Assert _, ReadOnlySpan<char> expected, ReadOnlySpan<char> actual, string? message = null)
    {
        // New MSTest logger is better. Replicate it's behaviour
        // This makes it harder to use string comparison, but whatever that's either internal to .NET or convoluted.
        bool lengthSame = expected.Length == actual.Length;
        int firstDiff = -1;
        for (int i = 0; i < expected.Length && i < actual.Length; i++)
        {
            if (expected[i] != actual[i])
            {
                firstDiff = i;
                break;
            }
        }
        //                       ↓ Constructor requires specifying all types
        string info = GetMessage(CreateTuple(lengthSame, firstDiff, expected, actual), message, (t) =>
        {
            var (lengthSame, firstDiff, expected, actual) = t;
            StringBuilder mBuilder = new();
            if (!lengthSame) mBuilder.Append($"Length of string data is not equal: (expected) {expected.Length} != (actual) {actual.Length}");
            if (firstDiff >= 0)
            {
                const int D = 4;

                // Lower is inclusive, upper is exclusive.
                mBuilder.Append("Strings differ at ").Append(firstDiff).Append('.')
                    .Append("Expected : "); SelectToCharStrings(mBuilder, expected[Math.Max(0, firstDiff - D)..firstDiff]);
                mBuilder.Append("[["); SelectToCharString(mBuilder, expected[firstDiff]); mBuilder.Append("]]");
                /**/
                SelectToCharStrings(mBuilder, expected[Math.Min(expected.Length - 1, firstDiff + 1)..Math.Min(expected.Length, firstDiff + D)]);

                mBuilder.Append('\n')
                    .Append("Actual : "); SelectToCharStrings(mBuilder, actual[Math.Max(0, firstDiff - D)..firstDiff]);
                mBuilder.Append("[["); SelectToCharString(mBuilder, actual[firstDiff]); mBuilder.Append("]]");
                /**/
                SelectToCharStrings(mBuilder, actual[Math.Min(actual.Length - 1, firstDiff + 1)..Math.Min(actual.Length, firstDiff + D)]);
            }
            return mBuilder.ToString();
        });

        bool passes = lengthSame && firstDiff < 0;
        Assert.IsTrue(passes, $"Expected string data to equal '{expected}', got '{actual}'.\n{info}");
    }

    public static void HasFlag<T>(this Assert _, T @enum, T flag, string? message = null) where T : Enum
    {
        Assert.IsTrue(@enum.HasFlag(flag), GetMessage<(T @enum, T flag)>((@enum, flag), message, (t) => $"Expected enum <{t.@enum}> to have flag(s) <{t.flag}>"));
    }
    private static string GetOrdinalNumber(int n)
    {
        return n switch
        {
            1 => "1st",
            2 => "2nd",
            3 => "3rd",
            _ => $"{n}th"
        };
    }
    private static string GetAllQueryMessage((int i, string? from, string? expected) t) =>
        GetAllQueryMessage(t.i, t.from, t.expected);
    private static string GetAllQueryMessage(int i, string? from, string? expected) =>
        $"{GetOrdinalNumber(i + 1)} element <{from}> did not match expected <{expected}> in collection.";
    public static void AreAll<T>(this Assert _, T value, IEnumerable<T> values,  string? message = null, IEqualityComparer<T>? comparer = null)
    {
        comparer ??= EqualityComparer<T>.Default;
        int i = 0;
        foreach (var v in values)
        {
            if (!comparer.Equals(v, value))
            {
                string? from = ValueResult<string>.Try(v, s => s?.ToString()).TryUnwrap("{error}");
                string? expected = ValueResult<string>.Try(value, s => s?.ToString()).TryUnwrap("{error}");
                Assert.Fail(GetMessage<(int, string?, string?)>((i, from, expected), message, (t) => GetAllQueryMessage(t)));
                return;
            }
            i++;
        }
    }
    public static void AreAll<T>(this Assert _, T value, ReadOnlySpan<T> values, string? message = null, IEqualityComparer<T>? comparer = null)
    {
        comparer ??= EqualityComparer<T>.Default;
        int i = 0;
        foreach (var v in values)
        {
            if (!comparer.Equals(v, value))
            {
                string? @from = ValueResult<string>.Try(v, s => s?.ToString()).TryUnwrap("{error}");
                string? expected = ValueResult<string>.Try(value, s => s?.ToString()).TryUnwrap("{error}");
                Assert.Fail(GetMessage<(int, string?, string?)>((i, from, expected), message, (t) => GetAllQueryMessage(t)));
                return;
            }
            i++;
        }
    }

    // SJ Specific
    // * SJReader uses errors on it's control flow, so we should test that.
    // * It doesn't make much sense to test noexcept in SJWriter, as it does not use errors for it's control flow
    public static void HasError(this Assert _, Action<SJReader> test, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(test);
        var r = new SJReader();
        test(r);
        HasError(_, r, message);
    }
    public static void HasError(this Assert _, Func<SJReader> reader, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        HasError(_, reader(), message);
    }
    public static void HasError(this Assert _, SJReader reader, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        Assert.IsTrue(reader.HasError, GetMessage(message, $"Reader does not have any error (for noexcept test). Error value:<{reader.Error}>"));
    }
    public static void NotHasError(this Assert _, Func<SJReader> reader, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        NotHasError(_, reader(), message);
    }
    public static void NotHasError(this Assert _, SJReader reader, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        Assert.IsFalse(reader.HasError, GetMessage(message, $"Reader does not have any error (for noexcept test). Error value:<{reader.Error}>"));
    }
}

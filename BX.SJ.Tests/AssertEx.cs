using System.Diagnostics;
using System.Text;

namespace BX.SJ.Tests;

public static class AssertEx
{
    private static string GetMessage<TArgs>(TArgs args, string? message, Func<TArgs, string>? fn)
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
            chars[i + index] = Digits[((c >> j) & 0xF)];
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
    public static void AreEqual(this Assert _, ReadOnlySpan<char> expected, ReadOnlySpan<char> actual)
    {
        // New MSTest logger is better. Replicate it's behaviour
        // This makes it harder to use string comparison, but whatever that's either internal to .NET or convoluted.
        StringBuilder message = new();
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
        if (!lengthSame) message.Append($"Length of string data is not equal: (expected) {expected.Length} != (actual) {actual.Length}");
        if (firstDiff >= 0)
        {
            const int D = 4;

            // Lower is inclusive, upper is exclusive.
            message.Append("Strings differ at ").Append(firstDiff).Append('.')
                .Append("Expected : "); SelectToCharStrings(message, expected[Math.Max(0, firstDiff - D)..firstDiff]);
            message.Append("[["); SelectToCharString(message, expected[firstDiff]); message.Append("]]");
            /**/
            SelectToCharStrings(message, expected[Math.Min(expected.Length - 1, firstDiff + 1)..Math.Min(expected.Length, firstDiff + D)]);

            message.Append('\n')
                .Append("Actual : "); SelectToCharStrings(message, actual[Math.Max(0, firstDiff - D)..firstDiff]);
            message.Append("[["); SelectToCharString(message, actual[firstDiff]); message.Append("]]");
            /**/
            SelectToCharStrings(message, actual[Math.Min(actual.Length - 1, firstDiff + 1)..Math.Min(actual.Length, firstDiff + D)]);
        }

        bool passes = lengthSame && firstDiff < 0;
        Assert.IsTrue(passes, $"Expected string data to equal '{expected}', got '{actual}'.\n{message}");
    }

    public static void HasFlag<T>(this Assert _, T @enum, T flag, string? message = null) where T : Enum
    {
        Assert.IsTrue(@enum.HasFlag(flag), message ?? $"Expected enum <{@enum}> to have flag(s) <{flag}>");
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
    private static string GetAllQueryMessage(int i, string? from, string? expected) =>
        $"{GetOrdinalNumber(i + 1)} element <{from}> did not match expected <{expected}> in collection.";
    public static void AreAll<T>(this Assert _, IEnumerable<T> values, T value, string? message = null, IEqualityComparer<T>? comparer = null)
    {
        comparer ??= EqualityComparer<T>.Default;
        int i = 0;
        foreach (var v in values)
        {
            if (!comparer.Equals(v, value))
            {
                string? from = ValueResult<string>.Try(v, s => s?.ToString()).TryUnwrap("{error}");
                string? expected = ValueResult<string>.Try(value, s => s?.ToString()).TryUnwrap("{error}");
                Assert.Fail(GetMessage<(int, string?, string?)>((i, from, expected), message, (t) => GetAllQueryMessage(t.Item1, t.Item2, t.Item3)));
                return;
            }
            i++;
        }
    }
    public static void AreAll<T>(this Assert _, ReadOnlySpan<T> values, T value, string? message = null, IEqualityComparer<T>? comparer = null)
    {
        comparer ??= EqualityComparer<T>.Default;
        int i = 0;
        foreach (var v in values)
        {
            if (!comparer.Equals(v, value))
            {
                string? @from = ValueResult<string>.Try(v, s => s?.ToString()).TryUnwrap("{error}");
                string? expected = ValueResult<string>.Try(value, s => s?.ToString()).TryUnwrap("{error}");
                Assert.Fail(GetMessage<(int, string?, string?)>((i, from, expected), message, (t) => GetAllQueryMessage(t.Item1, t.Item2, t.Item3)));
                return;
            }
            i++;
        }
    }
}

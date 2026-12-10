using System;
using System.Runtime.CompilerServices;

namespace BX.SJ
{
    /// <summary>
    /// Contains constants related to SJ.
    /// </summary>
    public static class SJConstants
    {
        public enum Literal
        {
            None,

            False,
            True,

            Null, // Must be the last literal
        }
        public static string ToToken(this Literal v) => v switch
        {
            Literal.False => "false",
            Literal.True => "true",
            Literal.Null => "null",
            _ => ""
        };

        // Setting constants
        public const int MaxDepth = 128;
        public const int MinBufferCapacity = 64;
        public const int MaxInterBufferSize = 2048;
        public const int MaxWriterPrefixLength = 32;
        public const string NumberFormat = "G";

        // Shh.. Small utilities
        // Get characters noexcept if out of bounds. This should be checked if you are bounds checking.
        // Otherwise, use chars[int index]
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static char At(this ReadOnlySpan<char> chars, int index, char fb = '\0')
        {
            // Generally, only the upper bounds is to be checked
            // This is why you should call "At" in the start, then use AtUpper for the confirmed bounds.
            if (index < 0)             return fb;
            if (index >= chars.Length) return fb;
            return chars[index];
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static char AtUpper(this ReadOnlySpan<char> chars, int index, char fb = '\0')
        {
            if (index >= chars.Length) return fb;
            return chars[index];
        }
        internal enum EndResult
        {
            None, MaxStride, End
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static EndResult NextNonWhiteSpace(this ReadOnlySpan<char> chars, ref int i, int maxStride)
        {
            int c = 0;
            while (
                (maxStride <= 0 || c++ < maxStride) &&
                i < chars.Length && char.IsWhiteSpace(chars[i])
            ) i++;

            if (maxStride > 0 && c >= maxStride) return EndResult.MaxStride;
            if (i >= chars.Length) return EndResult.End;
            return EndResult.None;
        }
    }
}

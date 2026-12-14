#pragma warning disable IDE1006
using BX.SJ.Collections;
using System;
using System.Runtime.CompilerServices;

namespace BX.SJ
{
    /// <summary>
    /// Inferred type of the read data.
    /// <br>Custom types (if a declaration exists) are just given as a slice within <see cref="SJReader.Value"/>.</br>
    /// </summary>
    public enum SJType : ushort
    {
        Error,

        // Values
        Number,
        Key,
        String,
        Bool,
        Null,

        // Structure
        Object,
        Array,
        End,

        // Metadata
        Comment,
        Type,
    }
    /// <summary>
    /// Inferred type variant, containing more information about the value.
    /// </summary>
    public enum SJTypeVariant : ushort
    {
        None,

        // Values
        // TODO : More numbers and more accurate.
        ScientificNumber,
        FloatNumber,
        HexNumber,
        OctalNumber,

        // Only applicable to Key (String), String, Object and Array. Whitespace is not empty.
        // N/A to Types and rest of the entries.
        Empty,

        // Metadata
        MultiComment,
        SingleComment,

        TypeLiteral,
        TypeString,
    }

    /// <summary>
    /// Class for Json compatible BXSJ readers.
    /// </summary>
    public sealed class SJReader
    {
        /// <summary>
        /// Exception thrown on an error case related to the BXSJ reader.
        /// </summary>
        public sealed class ReaderException : Exception
        {
            public ReaderException(SJReader reader) : base($"{reader.Error} at position {reader.S.current}")
            { }
        }
        public struct StateStackScope : IDisposable
        {
            private readonly SJReader reader;
            private readonly bool popOnError;
            private bool disposed;

            public StateStackScope(SJReader reader, bool popOnError)
            {
                this.reader = reader ?? throw new ArgumentNullException(nameof(reader));
                disposed = reader.PushState() < 0;
                this.popOnError = popOnError;
            }

            public void Dispose()
            {
                if (!disposed)
                {
                    if (!popOnError || reader.HasError) reader.PopState();

                    disposed = true;
                }
            }
        }
        [Flags]
        public enum Expect
        {
            None = 0, Key = 1 << 0, Colon = 1 << 1, Comma = 1 << 2, NotType = 1 << 3,
        }
        // It's annoying to repeat the methods for the Value types.
        // Alternative would slow the code down (interfaces), would be ugly (static utility class), or is unfeasible (again, interfaces on ref struct)
        public struct ValueInfo : IEquatable<ValueInfo>
        {
            public SJType type, prevType;
            public SJTypeVariant variant;
            public int start, end;
            /// <summary>
            /// <see cref="State.depth"/> of the <see cref="reader"/> while this Value was being created.
            /// <br>If this is a <see cref="SJType.Object"/> or <see cref="SJType.Array"/>,
            /// this is one higher than the actual depth that this entry was started on.</br>
            /// </summary>
            public ushort depth;

            // Prefer to use ReadOnlyBuffer for System.String literals
            // The other cannot be stored as a "buffer value", even if it's needed to be processed as a Value.
            // Both classes have similar methods
            public readonly Value ToSpanValue(ReadOnlySpan<char> c) =>
                new Value(c, null) { i = this };
            public readonly Value ToValue(SJReadOnlyBuffer b)
            {
                if (!b.IsValid) throw new ArgumentNullException(nameof(b));
                return new Value(b.Data, b) { i = this };
            }
            public readonly BufferValue ToBufferValue(SJReadOnlyBuffer b)
            {
                if (!b.IsValid) throw new ArgumentNullException(nameof(b));
                return new BufferValue(b) { i = this };
            }

            public override readonly string ToString() => (variant, prevType) switch
            {
                (SJTypeVariant.None, SJType.Error) /**/ => $"[SJReader.ValueInfo] type:{type}, start:{start}, end:{end}, depth:{depth}",
                (_, SJType.Error)                  /**/ => $"[SJReader.ValueInfo] type:{type}, variant:{variant}, start:{start}, end:{end}, depth:{depth}",
                (SJTypeVariant.None, _)            /**/ => $"[SJReader.ValueInfo] type:{type}, prevType:{prevType}, start:{start}, end:{end}, depth:{depth}",
                _                                  /**/ => $"[SJReader.ValueInfo] type:{type}, prevType:{prevType}, variant:{variant} start:{start}, end:{end}, depth:{depth}",
            };
            public readonly bool Equals(ValueInfo other)
            {
                return type == other.type && prevType == other.prevType &&
                    variant == other.variant && start == other.start && end == other.end &&
                    depth == other.depth;
            }
        }
        /// <summary>
        /// Result from Read that can be stored in heap.
        /// <br>Use <see cref="Value.ToBufferValue"/> to convert it into one.
        /// That can be only done with <see cref="Value"/>s with a valid buffer assigned.</br>
        /// <br></br>
        /// </summary>
        public struct BufferValue
        {
            private readonly SJReadOnlyBuffer buffer;
            public ValueInfo i;

            public BufferValue(SJReadOnlyBuffer buffer)
            {
                this.buffer = buffer;
                i = default;
                i.type = i.prevType = SJType.Error;
                i.variant = SJTypeVariant.None;
            }

            public readonly int Length
            {
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                get => i.end - i.start;
            }

            public readonly bool TrySlice(out ReadOnlySpan<char> s)
            {
                s = default;
                if (Length < 0 || Length > buffer.Length) return false;
                s = buffer.Slice(i.start, Length);
                return true;
            }
            public readonly ReadOnlySpan<char> TrySlice(ReadOnlySpan<char> fallback)
            {
                if (Length < 0 || Length > buffer.Length) return fallback;
                return buffer.Slice(i.start, Length);
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public readonly ReadOnlySpan<char> TrySlice() => TrySlice(fallback: i.type.ToString());
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public readonly ReadOnlySpan<char> Slice()
            {
                if (Length < 0) throw new InvalidOperationException($"Slicing negative sized entries (type {i.type}) are not supported.");
                return buffer.Slice(i.start, Length);
            }

            public readonly Value ToValue() => i.ToValue(buffer);
            public static explicit operator Value(BufferValue v) => v.ToValue();

            public override readonly string ToString() => i.ToString();
        }
        /// <summary>
        /// Intermediate value result from <see cref="Read"/>.
        /// </summary>
        public ref struct Value
        {
            // On amd64, sizeof(ReadOnlySpan<char>) is 16
            private readonly ReadOnlySpan<char> data;
            // ! : Makes Value > 32 bytes even if
            //     there is no buffer info. Should be a Ref<T> or ref type to the heap.
            // Must profile (ROBuffer as class vs struct) before deciding.
            // Although if the SJReadOnlyBuffer data changes quite a bit (meaning that as class = allocation),
            // it should be pooled (no, because that would mean IDisposable) or idk.
            private readonly SJReadOnlyBuffer buffer; // 44
            public ValueInfo i; // 16

            public Value(ReadOnlySpan<char> data, SJReadOnlyBuffer buffer)
            {
                this.data = data;
                this.buffer = buffer;
                i = default;
                i.type = i.prevType = SJType.Error;
                i.variant = SJTypeVariant.None;
            }
            private Value(SJType stubType)
            {
                data = default;
                buffer = null;
                i = default;
                i.type = i.prevType = stubType;
                i.variant = SJTypeVariant.None;
            }

            public static Value Error => new Value(SJType.Error);
            public static Value Null => new Value(SJType.Null);

            public readonly int Length
            {
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                get => i.end - i.start;
            }

            public readonly bool TrySlice(out ReadOnlySpan<char> s)
            {
                s = default;
                if (Length < 0 || Length > data.Length) return false;
                s = data.Slice(i.start, Length);
                return true;
            }
            public readonly ReadOnlySpan<char> TrySlice(ReadOnlySpan<char> fallback) // Reduce codepaths with this simple trick:
            {
                if (Length < 0 || Length > data.Length) return fallback;
                return data.Slice(i.start, Length);
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public readonly ReadOnlySpan<char> TrySlice() => TrySlice(fallback: i.type.ToString()); // Hope enum ToString is interned
            // ?? : Should the default Slice() be noexcept?
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public readonly ReadOnlySpan<char> Slice()
            {
                if (Length < 0) throw new InvalidOperationException($"Slicing negative sized entries (type {i.type}) are not supported.");
                return data.Slice(i.start, Length);
            }

            public readonly bool HasBuffer => buffer.IsValid;
            public readonly BufferValue ToBufferValue()
            {
                if (!HasBuffer) throw new InvalidOperationException("This is likely a Span-only SJReader value, which cannot be moved to heap besides copying.");
                return i.ToBufferValue(buffer);
            }
            public static explicit operator BufferValue(Value v) => v.ToBufferValue();

            public override readonly string ToString() => i.ToString();
        }
        public struct State
        {
            public struct Stacked
            {
                public readonly SJType type;
                public int count;
                public readonly bool Valid => type switch { SJType.Error => false, SJType.End => false, _ => true } && count >= 0;

                public Stacked(SJType type)
                {
                    this.type = type;
                    count = 0;
                }
                public static implicit operator Stacked(SJType t) => new Stacked(t);
            }

            internal string _error;
            public readonly int depth => stack.Count;
            public int current;
            public ValueInfo lastKey;
            public ValueInfo lastType;

            public uint readValueCount;
            public Expect expect;
            public bool ended;

            public SJValueStack<Stacked> stack;
            public readonly bool HasStackValues => depth > 0;

            public readonly void CopyTo(ref State s)
            {
                var prevStacked = s.stack;
                s = this;
                s.stack = prevStacked;

                s.stack.Clear(false);
                stack.CopyTo(ref s.stack);
            }

            public void Reset()
            {
                stack.Clear(false);
                lastKey = lastType = default;
                ended = false;
                _error = null;
                readValueCount = 0;
                current = 0;
                expect = Expect.None;
            }
            public override readonly string ToString()
            {
                return $"depth={depth}, top={{{stack.PeekValue()}}}";
            }
        }

        // - config
        /// <summary>
        /// Maximum read depth as generally recursion is used to read.
        /// <br>Set to zero to disable any depth checks.</br>
        /// </summary>
        public ushort maxDepth = SJConstants.MaxDepth;
        /// <summary>
        /// Maximum amount of stackable state.
        /// <br>Set to 0 &lt;= to set as infinite.</br>
        /// </summary>
        public int maxStateCount
        {
            get => _stateStack.maxSize;
            set => _stateStack.maxSize = value;
        }
        /// <summary>
        /// Maximum comment length. (Comments <i>are</i> captured, after all)
        /// <br>Set to 0 &lt;= to set as infinite.</br>
        /// </summary>
        public int maxCommentLength = 0;
        /// <summary>
        /// Maximum consecutive whitespace allowed
        /// (If for example your input tries to have too many whitespace)
        /// <br>Set to 0 &lt;= to set as infinite.</br>
        /// </summary>
        /// <remarks>
        /// Not a strict limit, captured + combined tokens or yields
        /// to the next read (after stopping in a whitespace token) may cause double or triple whitespace read of this limit.
        /// </remarks>
        public int maxConsecutiveWhitespaces = 0;
        /// <summary>
        /// Maximum string literal, type and number length. Applies to all string literals and type literals.
        /// <br>Set to 0 &lt;= to set as infinite.</br>
        /// <br>In some cases, whitespace isn't counted.</br>
        /// </summary>
        public int maxDataLength = 0;
        /// <summary>
        /// Maximum entry count within an object or array.
        /// <br>Set to 0 &lt;= to set as infinite.</br>
        /// </summary>
        public int maxEntryCount = 0;
        /// <summary>
        /// <br>Allows comments on BXSJ file : </br><br/>
        /// <br><c>// &lt;-- single line, until \n</c></br>
        /// <br><c>/* &lt;-- until end token, not stacked --&gt; */</c></br>
        /// </summary>
        public bool allowComments = false;
        /// <summary>
        /// Trims any captures of <see cref="SJType.Comment"/>.
        /// </summary>
        public bool trimComments = true;
        /// <summary>
        /// Allows primitive key types (<see cref="SJType.Number"/>, etc.)
        /// <br>Recursive key types such as <see cref="SJType.Object"/> are not supported.</br>
        /// <br></br>
        /// <br><c>{ 1234: "number", 0x1234: "hex number", null: "null", true: "true", false: "false" }</c> is considered valid</br>
        /// <br><c>{ {"a": "b"}: "object", ["a"]: "array" }</c> is <b>not <sup>yet</sup></b> considered valid.</br>
        /// </summary>
        public bool allowOtherKeyTypes = false;
        /// <summary>
        /// Allow trailing comma on last elements of array or objects.
        /// <br></br>
        /// <br><c>{ "k": [1,2,4,], "v": { "a": true, }, }</c> is considered valid.</br>
        /// </summary>
        public bool allowTrailingComma = false;
        /// <summary>
        /// Allow prefix type declarations before a value.
        /// The type declarations do nothing, they are extra metadata to be not confused with other values.
        /// <br>(The alternative would have been to embed these into a <see cref="SJType.String"/>, 
        /// but that can be "confused". Writer will also have tooling for this. This is useful to retain extra information.)</br>
        /// <br>The type declarations are optional, they are not needed for every entry.</br>
        /// <br></br>
        /// <br><c>{ "k": (TypeName)[1, 2, 3], "k2": (0x7463)"TypeCode.Int32", "k3": "aa" }</c></br>
        /// <br>Type literals can be like string. They don't need to be properly escaped (like strings) as SJReader is more tolerant on strings and only matches '"'.</br>
        /// <br><c>{ "k": ("Type name with everythin' including (\")")null, "k2": ("System.Array, System.Private.CoreLib, Version=10.0.0.0, Culture=neutral")[1, 2, 3] }</c></br>
        /// <br>Type literals can exist for the root object.</br>
        /// <br><c>(MyType){ "foo": 42, "bar": ["baz", 2, "fizz"] }</c></br>
        /// </summary>
        public bool allowTypes = false;
        private bool _ThrowOnError = false;
        /// <summary>
        /// When an erroreneous case occurs (or <see cref="Error"/> is set to anything other 
        /// than null/<see cref="string.Empty"/>), setting the <see cref="Error"/> will throw.
        /// <br>Setting this <see langword="true"/> while the <see cref="Error"/> 
        /// is not null will throw the S.currently existing error.</br>
        /// </summary>
        public bool ThrowOnError
        {
            get => _ThrowOnError;
            set
            {
                _ThrowOnError = value;
                if (_ThrowOnError && HasError)
                {
                    ThrowError();
                }
            }
        }

        private SJReadOnlyBuffer _buffer;
        public SJReadOnlyBuffer DataBuffer => _buffer;
        private int _lastBufferVersion;
        public SJReader SetData(SJReadOnlyBuffer buffer)
        {
            // Exact buffers may never equal each other (especially in a reference context)
            // Use IEquatable override instead.
            if (_buffer.Equals(buffer)) return this;

            _buffer = buffer;
            _lastBufferVersion = buffer.Version;
            Reset();
            return this;
        }
        private bool GetBuffer(out ReadOnlySpan<char> r, bool setError = true)
        {
            if (_buffer.IsValid)
            {
                // Check if dirty
                if (_lastBufferVersion != _buffer.Version)
                {
                    switch (S.current)
                    {
                        case 0:
                            _lastBufferVersion = _buffer.Version;
                            break;
                        default:
                            // Replicate IEnumerator behaviour
                            r = default;
                            if (setError) Error = "Buffer was modified while reading.";
                            return false;
                    }
                }

                r = _buffer.Data;
                return true;
            }

            r = ReadOnlySpan<char>.Empty;
            if (setError) Error = "Cannot read from no loaded data. Load data or explicitly pass data when it's to be read.";
            return false;
        }

        // - state
        public State S;
        /// <summary>
        /// The error string detailing why the reader failed.
        /// </summary>
        public string Error
        {
            get => S._error;
            set
            {
                if (string.IsNullOrEmpty(value))
                {
                    S._error = string.Empty;
                    return;
                }

                S._error = value;
                if (_ThrowOnError)
                {
                    ThrowError();
                }
            }
        }
        public bool HasError => !string.IsNullOrEmpty(Error);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private T WithError<T>(in T value, string err)
        {
            Error = err;
            return value;
        }

        /// <summary>
        /// Throws the S.currently stored error. It does not check whether if an error is available.
        /// </summary>
        /// <exception cref="ReaderException"></exception>
        public void ThrowError()
        {
            throw new ReaderException(this);
        }

        public SJReader() { }
        public SJReader(SJReadOnlyBuffer buffer)
        {
            _buffer = buffer;
        }

        /// <summary>
        /// <see cref="SJType.Number"/> continuation check, Note that this reader 
        /// does no validation of the number token so that should be done by external code if needed.
        /// <br>Accepts base 16 (hex) numbers. To store larger bases of integers or data as format, prefer <see cref="SJType.String"/></br>
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsNumberContinuation(char c, out SJTypeVariant foundOn)
        {
            foundOn = SJTypeVariant.None;
            if ((c >= '0' && c <= '9')) return true;
            if ((c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))
            {
                foundOn = c switch
                {
                    'e' => SJTypeVariant.ScientificNumber,
                    'E' => SJTypeVariant.ScientificNumber,
                    _ => SJTypeVariant.HexNumber
                };
                return true;
            }
            switch (c)
            {
                case '-':
                case '+':
                    return true;
                case 'x':
                    foundOn = SJTypeVariant.HexNumber;
                    return true;
                case '.':
                    foundOn = SJTypeVariant.FloatNumber;
                    return true;
                case 'o':
                    foundOn = SJTypeVariant.OctalNumber;
                    return true;

                default:
                    return false;
            }
        }
        /// <summary>
        /// <see cref="SJType.Type"/> as literal (not string) continuation check.
        /// <br>String continuation should be checked similarly to <see cref="SJType.String"/></br>
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsTypeLiteralContinuation(char c) => ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) || c switch
        {
            '-' => true,
            '_' => true,
            '.' => true,
            '=' => true,
            _ => false
        };
        /// <summary>
        /// String inspector for token.
        /// <br>Outputs <paramref name="c"/> as <c>{c}/{(int)c}</c></br>
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static string Tk(char c) => c == 0xFF ? "Any" : (c == '\0' ? "\\0/0" : $"{c}/{(int)c}");

        private SJConstants.Literal GetLiteralType(ReadOnlySpan<char> data)
        {
            var slice = data.Slice(S.current, Math.Min(5, data.Length - S.current));
            if (slice.Length > 0)
            {
                for (var i = SJConstants.Literal.False; i <= SJConstants.Literal.Null; i++)
                {
                    string tk = i.ToToken();
                    if (slice.StartsWith(tk, StringComparison.Ordinal))
                    {
                        S.current += tk.Length;
                        return i;
                    }
                }
            }
            return SJConstants.Literal.None;
        }
        private int GetStringLiteralRange(ReadOnlySpan<char> data, out SJTypeVariant v)
        {
            v = default;
#if DEBUG
            if (data.At(S.current) != '"') return WithError(-1, "Called ValidateStringLiteral without reaching '\"'");
#endif
            // Disallowed chars are any control chars (specifically newlines) and '"'.
            bool escaped = false;

            int l = 0;
            for (; ; l++)
            {
                if (maxDataLength > 0 && l > maxDataLength)
                {
                    return WithError(-1, "Exceeded data length limit per value.");
                }

                if (++S.current >= data.Length)
                {
                    return WithError(-1, "Unclosed type literal string");
                }

                char ch = data[S.current];
                switch (ch)
                {
                    // I'd like to allow certain controls (\t, for example) within my string literals
                    case '\t':
                        break;

                    // Toggle escape
                    case '\\':
                        escaped = !escaped;
                        break;
                    case '"':
                        if (!escaped)
                        {
                            if (l <= 0) v = SJTypeVariant.Empty;
                            return S.current++;
                        }
                        escaped = false;
                        break;

                    default:
                        if (char.IsControl(ch)) return WithError(-1, "Invalid control character inside string literal");
                        escaped = false;
                        break;
                }
            }
        }
        private int GetNumberRange(ReadOnlySpan<char> data, out SJTypeVariant variant)
        {
            char ch = data.At(S.current);
            variant = SJTypeVariant.None;
#if DEBUG
            if (ch != '-' && !char.IsDigit(ch)) return WithError(-1, "Called ValidateStringLiteral without reaching digit or '-'.");
#endif
            bool first = true;
            for (int l = 0; S.current < data.Length; ch = data.AtUpper(S.current), first = false)
            {
                if (maxDataLength > 0 && ++l > maxDataLength)
                {
                    return WithError(-1, "Exceeded data length limit per value.");
                }
                if (!IsNumberContinuation(ch, out var foundOn))
                {
                    break;
                }

                S.current++;
                // Not super accurate in terms of the numbers it accepts, but will do.
                switch (variant)
                {
                    case SJTypeVariant.None:
                        switch (foundOn)
                        {
                            case SJTypeVariant.HexNumber:
                                variant = SJTypeVariant.HexNumber;
                                break;
                            case SJTypeVariant.ScientificNumber:
                                if (first) goto case SJTypeVariant.HexNumber; // E
                                variant = SJTypeVariant.ScientificNumber;     // [0-9]+E
                                break;

                            default:
                                variant = foundOn;
                                break;
                        }
                        break;
                    // If we are on a sci number, but we get hex data, it could be a number like E00F..
                    // Just having 1EEEEEEEEEE will make it a scientific number, in reality it's a hex number
                    // So repeated 'E' is not considered scientific notation.
                    case SJTypeVariant.ScientificNumber:
                        switch (foundOn)
                        {
                            case SJTypeVariant.ScientificNumber:
                            case SJTypeVariant.HexNumber:
                                variant = SJTypeVariant.HexNumber;
                                break;
                        }
                        break;
                }
            }
            return S.current;
        }
        private (int start, int end) GetCommentRange(ReadOnlySpan<char> data, out SJTypeVariant variant)
        {
            int start, end;
            variant = SJTypeVariant.None;

            // (/*|//)
#if DEBUG
            if (data.At(S.current) != '/') return WithError((-1, -1), "Called GetCommentRange without reaching '/'");
#endif
            if (++S.current >= data.Length) return WithError((-1, -1), "Unexpected EOF, expected '/ or *' to start a comment");

            char ch = data[S.current];
            switch (ch)
            {
                case '/':
                    variant = SJTypeVariant.SingleComment;
                    break;
                case '*':
                    variant = SJTypeVariant.MultiComment;
                    break;
                default:
                    return WithError((-1, -1), $"Unexpected comment token '{Tk(ch)}', expected '/ or *' to start a comment.");
            }
            S.current++;

            // \s*(.*)\s*(*/|\n)
            int endState = 0, l = 0;
            start = S.current;
            while (S.current < data.Length)
            {
                ch = data.AtUpper(S.current);
                switch (variant)
                {
                    // Considered token
                    case SJTypeVariant.SingleComment:
                        switch (ch)
                        {
                            case '\n':
                                endState++;
                                goto _BreakOuter;
                            default:
                                break;
                        }
                        break;
                    case SJTypeVariant.MultiComment:
                        switch (ch)
                        {
                            case '*':
                                switch (++endState)
                                {
                                    case 1: // *
                                        goto _MainLoopContinue;
                                }
                                break;
                            case '/':
                                switch (++endState)
                                {
                                    case 2: // */
                                        goto _BreakOuter;
                                }
                                break;
                        }
                        break;
                    default:
                        return WithError((-1, -1), $"Unknown comment variant {variant}");
                }
                endState = 0;

            _MainLoopContinue:
                S.current++;
                if (maxCommentLength > 0 && ++l > maxCommentLength)
                    return WithError((-1, -1), "Exceeded maximum comment data length");
            }
        _BreakOuter:
            // A second iteration is possible now to trim the result.
            end = S.current++;
            switch (variant)
            {
                case SJTypeVariant.SingleComment:
                    if (endState == 1) end -= 1; // Ended with '\n'
                    break;
                case SJTypeVariant.MultiComment:
                    if (endState != 2) return WithError((-1, -1), "Unclosed multi line comment, expected '*/'");
                    end -= 2;
                    break;
            }
            // End has to be inclusive of the last non-ws character.
            if (trimComments)
            {
                while (start != end && start < data.Length && char.IsWhiteSpace(data[start])) start++;
                while (start != end && end > 0 && char.IsWhiteSpace(data[end - 1])) end--;
            }

            return (start, end);
        }
        private (int start, int end) GetTypeRange(ReadOnlySpan<char> data, out SJTypeVariant variant)
        {
            int start; int end;
            variant = SJTypeVariant.None;

#if DEBUG
            if (data.At(S.current) != '(') return WithError((-1, -1), "Called GetTypeRange without reaching '('");
#endif
            S.current++;

            // Skip whitespace
            // Note : Whitespace is limited to non-unicode ones.
            // .. Though there are probably multi byte whitespace.
            // Eh. This isn't too important, we aren't iterating rune / code points.
            switch (data.NextNonWhiteSpace(ref S.current, maxConsecutiveWhitespaces))
            {
                case SJConstants.EndResult.MaxStride: return WithError((-1, -1), "Exceeded whitespace limit");
                default: break;
            }

            // Check for string literal starting with '"'
            if (data.AtUpper(S.current) == '"')
            {
                start = S.current + 1;
                variant = SJTypeVariant.TypeString;
                end = GetStringLiteralRange(data, out _);
                if (end < 0) return (-1, -1);     // An error was already set
            }
            else
            {
                start = S.current;
                variant = SJTypeVariant.TypeLiteral;
                int l = 0;
                while (S.current < data.Length)
                {
                    char c = data[S.current];
                    if (!IsTypeLiteralContinuation(c))
                    {
                        break;
                    }
                    if (maxDataLength > 0 && ++l > maxDataLength)
                    {
                        return WithError((-1, -1), "Type literal exceeded maximum length");
                    }

                    S.current++;
                }
                end = S.current;

                if (S.current == start)
                {
                    return WithError((-1, -1), "Empty type literal");
                }
            }

            // Skip whitespace
            switch (data.NextNonWhiteSpace(ref S.current, maxConsecutiveWhitespaces))
            {
                case SJConstants.EndResult.MaxStride: return WithError((-1, -1), "Exceeded whitespace limit");
                default: break;
            }
            // Must end with ')'
            if (data.AtUpper(S.current++) != ')')
            {
                Error = "Unclosed type literal";
                return (-1, -1);
            }

            return (start, end);
        }

        /// <summary>
        /// Check last <see cref="Stacked"/> on the stack according to the rules.
        /// <br>It also validates <paramref name="v"/> and can mutate that value as well</br>
        /// </summary>
        /// <returns><see langword="true"/> if the state is valid, otherwise you should yield back to top.</returns>
        private bool UpdateState(ref Value v)
        {
            switch (v.i.type)
            {
                case SJType.Comment:
                    return true;
            }

            if (!S.HasStackValues)
            {
                // Any type of root entry
                S.expect |= Expect.NotType;
                return true;
            }

            ref State.Stacked cs = ref S.stack.PeekValue();
            switch (cs.type)
            {
                case SJType.Object:
                    if ((S.expect & Expect.Key) == Expect.Key)
                    {
                        if (v.i.type != SJType.String)
                        {
                            if (allowOtherKeyTypes)
                            {
                                switch (v.i.type)
                                {
                                    case SJType.Array:
                                    case SJType.Object:
                                        return WithError(false, "Recursive key types are not supported");
                                }
                            }
                            else
                            {
                                return WithError(false, "Expected object key as valid Key type");
                            }
                        }
                        // Promote to key
                        v.i.prevType = v.i.type;
                        v.i.type = SJType.Key;
                        S.lastKey = v.i;

                        S.expect &= ~Expect.Key;
                        S.expect |= Expect.Colon | Expect.NotType;
                    }
                    else
                    {
                        cs.count++;
                        if (maxEntryCount > 0 && cs.count > maxEntryCount)
                            return WithError(false, "Exceeded maximum entry count within object");
                        S.expect &= ~Expect.Colon;
                        S.expect |= Expect.Comma | Expect.Key | Expect.NotType;
                    }
                    break;
                case SJType.Array:
                    cs.count++;
                    if (maxEntryCount > 0 && cs.count > maxEntryCount)
                        return WithError(false, "Exceeded maximum entry count within object");
                    S.expect |= Expect.Comma | Expect.NotType;
                    break;
                default:
                    return WithError(false, $"Invalid S.current state type {cs.type}");
            }

            return true;
        }

        private bool dataIsBuffer;
        private readonly struct UsesBufferScope : IDisposable
        {
            private readonly SJReader r;
            public UsesBufferScope(SJReader r)
            {
                this.r = r;
                r.dataIsBuffer = true;
            }
            public void Dispose() => r.dataIsBuffer = false;
        }
        private UsesBufferScope UsesBuffer() => new UsesBufferScope(this);
        public Value Read()
        {
            if (!GetBuffer(out var chars)) return Value.Error;
            using (UsesBuffer()) return Read(chars);
        }
        /// <summary>
        /// Top level reader for a single non-recursive lexable generic value.
        /// </summary>
        /// <param name="data">The data to read from. If this is assigned,
        /// there is assumed to be not a buffer. <b>If you are reading from a loaded heap buffer,
        /// you should omit this parameter.</b></param>
        /// <exception cref="ReaderException"></exception>
        /// <exception cref="InvalidOperationException"></exception>
        public Value Read(ReadOnlySpan<char> data)
        {
            // Cannot keep the last read Span<char> (could keep info, but that would be either unsafe or just Length), so if the data
            // changes while reading there isn't much of a way to prevent footguns. Only the changes on heap data can be noticed.
            var result = new Value(data, dataIsBuffer ? _buffer : default(SJReadOnlyBuffer));
            S.ended = HasError;
        _Top:
            if (HasError)
            {
                result.i.type = SJType.Error;
                result.i.start = result.i.end = 0;
                result.i.depth = 0;
                return result;
            }
            if (maxDepth > 0 && S.depth > maxDepth)
            {
                Error = $"Exceeded maximum depth {maxDepth}";
                goto _Top;
            }
            if (S.current < 0)
            {
                Error = "Current index out of range, Reset the reader";
                goto _Top;
            }
            if (S.current >= data.Length)
            {
                // Reaching end of document is no longer an error, but it should return an empty "error" value.
                if (S.readValueCount <= 0)
                {
                    Error = "Empty data or current index out of range"; // Except when there is no values
                    goto _Top;
                }

                result.i.type = SJType.Error;
                result.i.start = result.i.end = S.current;
                result.i.depth = 0;
                S.ended = true;
                if (S.depth > 0)
                {
                    Error = S.stack.PeekValue().type switch
                    {
                        SJType.Object => "Unclosed object",
                        SJType.Array => "Unclosed array",
                        _ => "Unclosed value with invalid stack type"
                    };
                }
                return result;
            }

            char ch = data[S.current];
            // Skip : White Space
            if (char.IsWhiteSpace(ch))
            {
                // This may end us up in a place where the last token has been consumed.
                // So return whether if we can move next or not alongside the positions moved.
                // Note : This may cause whitespace only documents to be considered valid
                //        This isn't a quirk I want, so count the amount of values captured.
                switch (data.NextNonWhiteSpace(ref S.current, maxConsecutiveWhitespaces))
                {
                    case SJConstants.EndResult.MaxStride:
                        Error = "Exceeded whitespace limit";
                        goto _Top;
                    case SJConstants.EndResult.End:
                        goto _Top;
                    default: break;
                }
                ch = data.At(S.current);
            }
            result.i.start = S.current;

            // Validate / Parse : Comments
            if (ch == '/')
            {
                if (!allowComments)
                {
                    Error = "Unexpected '/', enable comments through 'allowComments'";
                    goto _Top;
                }

                result.i.type = SJType.Comment;
                (result.i.start, result.i.end) = GetCommentRange(data, out result.i.variant);
                if (HasError || result.i.start < 0 || result.i.end <= 0)
                {
                    goto _Top;
                }
            }
            // Validate : Object == KV Colon, Array == Comma
            else if (ch == ':' || ch == ',')
            {
                if (S.HasStackValues)
                {
                    if (ch == ':')
                    {
                        if (S.stack.PeekValue().type != SJType.Object)
                        {
                            Error = "Unexpected ':' in array";
                            goto _Top;
                        }
                        else if ((S.expect & Expect.Colon) != Expect.Colon)
                        {
                            Error = "Unexpected ':', exceeding required or expected key before";
                            goto _Top;
                        }

                        S.expect &= ~(Expect.Colon | Expect.NotType);
                    }
                    else if (ch == ',')
                    {
                        // both Array and Object get commas
                        if ((S.expect & Expect.Comma) != Expect.Comma)
                        {
                            Error = "Unexpected ',', exceeding required or expected value before.";
                            goto _Top;
                        }

                        S.expect &= ~(Expect.Comma | Expect.NotType);
                    }
                    else
                    {
                        // Unreachable
                        Error = $"ch '{Tk(ch)}' was somehow mutated on comma/colon check and no longer fulfills any condition";
                        goto _Top;
                    }
                }
                else
                {
                    Error = "Unexpected ':' or ',' in nothing";
                }

                S.current++;
                goto _Top;
            }
            // Parse: Type (literal or something else). Treated sort of like a comment.
            //        Types should be after colon / comma
            else if (ch == '(')
            {
                if (!allowTypes)
                {
                    Error = "Unexpected '(', enable types through 'allowTypes'";
                    goto _Top;
                }
                if ((S.expect & Expect.NotType) == Expect.NotType)
                {
                    Error = "Not expecting a duplicate type definition start '('";
                    goto _Top;
                }

                result.i.type = SJType.Type;
                (result.i.start, result.i.end) = GetTypeRange(data, out result.i.variant);
                S.expect |= Expect.NotType;
                S.lastType = result.i;
                if (HasError || result.i.start < 0 || result.i.end <= 0)
                {
                    goto _Top;
                }
            }
            else if ((S.expect & Expect.Colon) == Expect.Colon)
            {
                // Colons are strict, they are seperator for key/value
                Error = $"Unexpected '{Tk(ch)}', expected ':'";
                goto _Top;
            }
            // Parse : Array | Object End (must override comma)
            else if (ch == '}' || ch == ']')
            {
                result.i.type = SJType.End;
                // Validate last state and update "topmost S.current state"
                var st = S.stack.PopValue();
                if (S.depth < 0 || st.type != ((ch == '}') ? SJType.Object : SJType.Array))
                {
                    Error = (ch == '}') ? "Stray '}'" : "Stray ']'";
                    goto _Top;
                }
                if (st.count > 0 && (S.expect & Expect.Comma) != Expect.Comma && !allowTrailingComma)
                {
                    Error = "Trailing comma character for the last value before end";
                    goto _Top;
                }
                result.i.end = S.current++;

                // Must update state according to top state as that was implicit.
                var top = S.stack.PeekValue();
                if (top.count > 0) S.expect = Expect.Comma;
                switch (top.type)
                {
                    case SJType.Array:
                        break;
                    case SJType.Object:
                        S.expect |= Expect.Key;
                        break;

                    default:
                        S.expect = Expect.NotType; // end
                        break;
                }
            }
            // Validate: Commas
            else if ((S.expect & Expect.Comma) == Expect.Comma)
            {
                // Commas are more flexible and can be found anywhere else,
                // however they are not required for object declarations,
                // but they are required for literals and object endings.
                Error = $"Unknown token '{Tk(ch)}', expected ','";
                goto _Top;
            }
            // Parse : Array | Object Start
            else if (ch == '{' || ch == '[')
            {
                bool isObject = ch == '{';
                result.i.type = isObject ? SJType.Object : SJType.Array;

                result.i.depth = (ushort)(S.depth + 1);
                S.current++;

                if (!UpdateState(ref result))
                {
                    goto _Top;
                }

                // Push the value and set expectations after checking according to the previous one
                // The expectations will be updated accordingly when the value is popped.
                S.stack.PushValue(result.i.type);
                S.expect = isObject ? Expect.Key : Expect.None;

                // Peek the variant type
                switch (data.NextNonWhiteSpace(ref S.current, maxConsecutiveWhitespaces))
                {
                    case SJConstants.EndResult.MaxStride:
                        Error = "Exceeded whitespace limit";
                        goto _Top;
                    case SJConstants.EndResult.End:
                        goto _Top;
                    default: break;
                }
                if (data[S.current] == (isObject ? '}' : ']')) result.i.variant = SJTypeVariant.Empty;
            }
            // Parse : Number (technically, hex and binary is supported if prefixed with 0x)
            else if (char.IsDigit(ch) || ch == '-')
            {
                result.i.type = SJType.Number;
                result.i.end = GetNumberRange(data, out result.i.variant);

                if (!UpdateState(ref result))
                {
                    goto _Top;
                }
            }
            // Parse : String
            else if (ch == '"')
            {
                result.i.type = SJType.String;
                result.i.start = S.current + 1; // Skip '"'
                result.i.end = GetStringLiteralRange(data, out result.i.variant);
                if (result.i.end < 0) goto _Top;

                if (!UpdateState(ref result))
                {
                    goto _Top;
                }
            }
            // Parse : null | true | false | any supported literal
            else
            {
                switch (GetLiteralType(data))
                {
                    case SJConstants.Literal.True:
                    case SJConstants.Literal.False:
                        result.i.type = SJType.Bool;
                        break;
                    case SJConstants.Literal.Null:
                        result.i.type = SJType.Null;
                        break;

                    default:
                        Error = $"Unknown token '{Tk(ch)}' or truncated literal";
                        goto _Top;

                }

                // Position points to anything or it ended
                result.i.end = S.current;

                if (!UpdateState(ref result))
                {
                    goto _Top;
                }
            }

            // This part is only reached if a valid value is captured.
            S.readValueCount++;
            return result;
        }

        // [!] Do not assign any state value on any below method as it's being inferred on Read() and other state management methods.
        /// <summary>
        /// Moves <see cref="State.depth"/> and <see cref="State.S.current"/> until a depth.
        /// </summary>
        /// <exception cref="ReaderException"></exception>
        /// <exception cref="InvalidOperationException"></exception>
        public void DiscardUntil(ReadOnlySpan<char> data, int depth)
        {
            var value = Value.Null;
            while (!S.ended && S.depth != depth && value.i.type != SJType.Error)
            {
                value = Read(data);
            }
        }
        /// <inheritdoc cref="DiscardUntil(ReadOnlySpan{char}, int)"/>
        public void DiscardUntil(int depth)
        {
            if (!GetBuffer(out var chars)) return;
            using (UsesBuffer()) DiscardUntil(chars, depth);
        }

        /// <summary>
        /// Iterate <see cref="SJType.Array"/> typed <paramref name="value"/> with entry type info.
        /// </summary>
        /// <param name="type">Type of the entry. This is either <see cref="EntryType.Value"/> or <see cref="EntryType.None"/>.</param>
        /// <returns>Whether if more data is available to read from <paramref name="value"/>.</returns>
        /// <exception cref="ReaderException"></exception>
        /// <exception cref="InvalidOperationException"></exception>
        public bool IterateArrayEntries(ReadOnlySpan<char> data, Value value, out Value result)
        {
            if (value.i.type != SJType.Array)
            {
                result = Value.Error;
                return false;
            }

            DiscardUntil(data, value.i.depth);
            result = Read(data);

            if (result.i.type == SJType.Comment)
            {
                return true;
            }

            switch (result.i.type)
            {
                case SJType.Error:
                case SJType.End:
                    result = Value.Error;
                    return false;

                default:
                    return true;
            }
        }
        /// <summary>
        /// Iterate <see cref="SJType.Array"/> typed <paramref name="value"/>.
        /// </summary>
        /// <remarks>
        /// <b>This skips any <see cref="SJType.Comment"/> or <see cref="SJType.Type"/> blocks. If you want to capture those 
        /// while reading an array, use <see cref="IterateArrayEntries(ReadOnlySpan{char}, Value, out Value)"/> instead.</b>
        /// </remarks>
        /// <returns>Whether if more data is available to read from <paramref name="value"/>.</returns>
        /// <exception cref="ReaderException"></exception>
        /// <exception cref="InvalidOperationException"></exception>
        public bool IterateArray(ReadOnlySpan<char> data, Value value, out Value result)
        {
            while (IterateArrayEntries(data, value, out var v))
            {
                switch (v.i.type)
                {
                    case SJType.Comment:
                    case SJType.Type:
                        continue;
                    default:
                        result = v;
                        return true;
                }
            }

            result = Value.Error;
            return false;
        }
        /// <summary>
        /// Iterate <see cref="SJType.Object"/> typed <paramref name="value"/> with entry type info.
        /// </summary>
        /// <returns>Whether if more data is available to read from <paramref name="value"/>.</returns>
        /// <exception cref="ReaderException"></exception>
        /// <exception cref="InvalidOperationException"></exception>
        public bool IterateObjectEntries(ReadOnlySpan<char> data, Value value, out Value result)
        {
            if (value.i.type != SJType.Object)
            {
                result = Value.Error;
                return false;
            }

            DiscardUntil(data, value.i.depth);
            result = Read(data);
            switch (result.i.type)
            {
                case SJType.Error:
                case SJType.End:
                    result = Value.Error;
                    return false;

                default:
                    break;
            }
            return true;
        }
        /// <summary>
        /// Iterate <see cref="SJType.Object"/> typed <paramref name="object"/> value.
        /// </summary>
        /// <remarks>
        /// <b>This skips any <see cref="SJType.Comment"/> or <see cref="SJType.Type"/> blocks. If you want to capture those 
        /// while reading an object, use <see cref="IterateArrayEntries(ReadOnlySpan{char}, Value, out Value)"/> instead.</b>
        /// <br>Calling <see cref="IterateObject(ReadOnlySpan{char}, Value, out Value, out Value)"/> with an existing key 
        /// value will use that key value and poll for it's value, unless the value for that key was already read, 
        /// which in this case, this method will return the next key/value.
        /// Otherwise, this method will return the previous key/next unread value (if exists)</br>
        /// </remarks>
        /// <returns>Whether if more data is available to read from <paramref name="object"/>.</returns>
        /// <exception cref="ReaderException"></exception>
        /// <exception cref="InvalidOperationException"></exception>
        public bool IterateObject(ReadOnlySpan<char> data, Value @object, out Value key, out Value value)
        {
            bool gotKey = false; key = default;
            while (IterateObjectEntries(data, @object, out Value result))
            {
                if (HasError) goto _Fail;

                switch (result.i.type)
                {
                    case SJType.Error:
                    case SJType.End:
                        goto _Fail;

                    // Ignored
                    case SJType.Comment:
                    case SJType.Type:
                        continue;

                    case SJType.Key:
                        key = result;
                        gotKey = true;
                        continue;

                    default:
                        if (!gotKey) key = S.lastKey.ToSpanValue(data);
                        value = result;
                        return true;
                }
            }

        _Fail:
            // did not find next Value, or IterateObject returned error.
            key = value = Value.Error;
            return false;
        }
        /// <summary>
        /// Peeks entry count. You do not have to iterate this method until it ends unlike the other ones.
        /// </summary>
        /// <param name="expectCount">
        /// Count of elements desired to be peeked.
        /// If left 0 or lower, all elements will be peeked.
        /// This does not include <paramref name="other"/> values.
        /// </param>
        /// <param name="v">Value to peek it's entry count.</param>
        /// <param name="values">Count of values seen. If the <paramref name="v"/> type 
        /// is <see cref="SJType.Object"/>, this is equal to the keys count.</param>
        /// <param name="other">Count of other entries (comments) seen.</param>
        /// <returns>
        /// Whether if the peek was successful.
        /// If this returns <see langword="false"/> then either the <paramref name="v"/>
        /// is erroreneous or <paramref name="expectCount"/> is exceeded.
        /// </returns>
        /// <exception cref="ReaderException"></exception>
        /// <exception cref="InvalidOperationException"></exception>
        public bool PeekEntryCount(ReadOnlySpan<char> data, Value v, out int values, out int other, int expectCount = -1, bool popStateEvenIfError = false)
        {
            switch (v.i.type)
            {
                case SJType.Array:
                case SJType.Object:
                    break;
                default:
                    values = other = -1;
                    return false;
            }

            values = other = 0;

            PushState();
            bool result = true;
            try
            {
                DiscardUntil(data, v.i.depth);
                Value innerValue = Read(data);
                for (; innerValue.i.type != SJType.End; DiscardUntil(data, v.i.depth), innerValue = Read(data))
                {
                    switch (innerValue.i.type)
                    {
                        case SJType.Error:
                            return false;

                        case SJType.Type:
                        case SJType.Comment:
                            other++;
                            break;

                        case SJType.Key:
                            // could write expected count, but if SJ is functioning
                            // as intended this should not have any problems.
                            break;
                        default:
                            values++;
                            break;
                    }

                    if (expectCount >= 0 && (values > expectCount))
                    {
                        result = false;
                        break;
                    }
                }
            }
            finally
            {
                if (popStateEvenIfError || !HasError) PopState();
            }

            return result;
        }

        /// <inheritdoc cref="IterateArrayEntries(ReadOnlySpan{char}, Value, out Value)"/>
        public bool IterateArrayEntries(Value value, out Value result)
        {
            if (!GetBuffer(out var b))
            {
                result = default;
                return false;
            }
            using (UsesBuffer()) return IterateArrayEntries(b, value, out result);
        }
        /// <inheritdoc cref="IterateArray(ReadOnlySpan{char}, Value, out Value)"/>
        public bool IterateArray(Value value, out Value result)
        {
            if (!GetBuffer(out var b))
            {
                result = default;
                return false;
            }
            using (UsesBuffer()) return IterateArrayEntries(b, value, out result);
        }
        /// <inheritdoc cref="IterateObjectEntries(ReadOnlySpan{char}, Value, out Value)"/>
        public bool IterateObjectEntries(Value value, out Value result)
        {
            if (!GetBuffer(out var b))
            {
                result = default;
                return false;
            }
            using (UsesBuffer()) return IterateObjectEntries(b, value, out result);
        }
        /// <inheritdoc cref="IterateObject(ReadOnlySpan{char}, Value, out Value, out Value)"/>
        public bool IterateObject(Value @object, out Value key, out Value value)
        {
            if (!GetBuffer(out var b))
            {
                key = value = default;
                return false;
            }
            using (UsesBuffer()) return IterateObject(b, @object, out key, out value);
        }
        /// <inheritdoc cref="PeekEntryCount(ReadOnlySpan{char}, Value, out int, out int, int, bool)"/>
        public bool PeekEntryCount(Value v, out int values, out int other, int expectCount = -1, bool popStateEvenIfError = false)
        {
            if (!GetBuffer(out var b))
            {
                values = other = default;
                return false;
            }
            using (UsesBuffer()) return PeekEntryCount(b, v, out values, out other, expectCount, popStateEvenIfError);
        }

        public static explicit operator bool(SJReader r) => !r.HasError;

        private SJValueStack<State> _stateStack = SJValueStack<State>.CreateWithMaxSize(SJConstants.MaxDepth);
        public int StateCount => _stateStack.Count;
        /// <summary>
        /// Pushes a loadable stacked state.
        /// </summary>
        /// <returns>
        /// The index of the pushed state.
        /// For any other thing with it's own state managing a SJReader, this can be used to write it into it's own index like:
        /// <br><c>result := <see cref="PushState"/>; myStack[result] = otherState;</c></br>
        /// </returns>
        /// <exception cref="ReaderException"></exception>
        /// <exception cref="InvalidOperationException"></exception>
        public int PushState()
        {
            var handle = _stateStack.Push(false);
            if (handle.IsStub) return -1;

            int pos = _stateStack.Count - 1;
            ref var next = ref handle.Value;
            S.CopyTo(ref next); // Copy the data to the entry in stateStack
            return pos;
        }
        /// <summary>
        /// Loads a stacked state.
        /// </summary>
        /// <returns>
        /// The index of the loaded state.
        /// For any other thing with it's own state managing a SJReader, this can be used to read from it's own index like:
        /// <br><c>result := <see cref="PopState"/>; otherState = myStack[result];</c></br>
        /// </returns>
        /// <exception cref="ReaderException"></exception>
        /// <exception cref="InvalidOperationException"></exception>
        public int PopState()
        {
            if (_stateStack.Count <= 0) return -1;
            _stateStack.PopValue().CopyTo(ref S);

            int pos = _stateStack.Count;
            return pos;
        }
        /// <summary>
        /// Starts a <see cref="SJWriter"/> transaction, which will reset if this state is disposed.
        /// </summary>
        /// <exception cref="ReaderException"></exception>
        /// <exception cref="InvalidOperationException"></exception>
        public StateStackScope UseState(bool popIfError = false) => new StateStackScope(this, popIfError);

        /// <summary>
        /// Resets the reader to the default state. This also removes any stacked state if present.
        /// </summary>
        /// <remarks>
        /// <br><b>This shouldn't discard loaded data and only reset the state.</b>
        /// (should have called it flush, but SJReader does not commit any data?)</br>
        /// </remarks>
        /// <exception cref="InvalidOperationException"></exception>
        public void Reset()
        {
            S.Reset();
            _stateStack.Clear();
            _lastBufferVersion = _buffer.Version;
        }

        public override string ToString()
        {
            return $"[SJReader] state=({S}), error={Error}";
        }
    }
}
#pragma warning restore IDE1006

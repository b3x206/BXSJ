// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Buffers;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace BX.SJ
{
    /// <summary>
    /// Stack oriented alternative for <see cref="System.Text.StringBuilder"/>
    /// </summary>
    /// <remarks>
    /// <b>* Always pass this type as <see langword="ref"/> or <see langword="in"/>, otherwise the inner array pool could be freed twice</b> <br/>
    /// <b>* Always dispose this type with <see langword="using"/> or <see cref="Dispose"/> on <see langword="finally"/></b> <br/>
    /// * It is recommended to use the BXUtility counterpart if you aim to use this for general purpose things.
    /// This is the version used with SJ to allow Writer to use <see cref="Span{T}"/>.<br/>
    /// * <see cref="SJWriter"/> <b>will not append to writer</b> if there is no capacity (<see cref="IsEmptyCapacity"/>).
    /// Ensure you initialize this writer with capacity. (by providing an initial buffer)<br/>
    /// </remarks>
    public ref struct SJSpanWriter
    {
        // There isn't any need to write any unit tests for this class, it is literally taken from .NET source code.
        private char[] _arrayToReturnToPool;
        private Span<char> _chars;
        private int _pos;
        internal readonly Span<char> Chars => _chars; // Used for the fastpath of SJEscape.Escape

        public SJSpanWriter(Span<char> initialBuffer)
        {
            _arrayToReturnToPool = null;
            _chars = initialBuffer;
            _pos = 0;
        }

        public int Length
        {
            readonly get => _pos;
            set
            {
                Debug.Assert(value <= _chars.Length);
                _pos = value;
            }
        }
        public readonly int Capacity => _chars.Length;
        public readonly bool IsEmptyCapacity => _chars.Length <= 0;  // Not appended if there isn't any initial capacity.

        public void EnsureCapacity(int capacity)
        {
            if (capacity > _chars.Length)
            {
                Grow(capacity - _chars.Length);
            }
        }

        /// <summary>
        /// Get a pinnable reference to the builder.
        /// </summary>
        /// <param name="terminate">Ensures that the builder has a null char after <see cref="Length"/></param>
        public ref char GetPinnableReference(bool terminate = false)
        {
            if (terminate)
            {
                EnsureCapacity(Length + 1);
                _chars[Length] = '\0';
            }
            return ref MemoryMarshal.GetReference(_chars);
        }

        public ref char this[int index]
        {
            get
            {
                Debug.Assert(index < _pos);
                return ref _chars[index];
            }
        }

        public override readonly string ToString()
        {
            var s = new string(_chars.Slice(0, _pos));
            return s;
        }
        public override readonly int GetHashCode()
        {
            // This won't result in the same string HashCode, if using marvin hashing or a newer .NET.
            // Which apparently is patented (ew), and MemoryExtensions doesn't have a method for it.
            // So use whatever mono was doing
            // https://github.com/mono/mono/blob/0f53e9e151d92944cacab3e24ac359410c606df6/mcs/class/corlib/ReferenceSources/String.cs#L414
            int hash = 5381;
            int hash2 = hash;
            for (int i = 0; i < _pos; i++)
            {
                char c = _chars[i];
                hash = ((hash << 5) + hash) ^ c;
                hash2 = ((hash2 << 5) + hash2) ^ c;
            }

            return hash + (hash2 * 1566083941);
        }

        /// <summary>
        /// Returns a span around the contents of the builder.
        /// </summary>
        /// <param name="terminate">Ensures that the builder has a null char after <see cref="Length"/></param>
        public ReadOnlySpan<char> AsSpan(bool terminate)
        {
            if (terminate)
            {
                EnsureCapacity(Length + 1);
                _chars[Length] = '\0';
            }

            return _chars.Slice(0, _pos);
        }
        public readonly ReadOnlySpan<char> AsSpan() => _chars.Slice(0, _pos);
        public readonly ReadOnlySpan<char> AsSpan(int start) => _chars.Slice(start, _pos - start);
        public readonly ReadOnlySpan<char> AsSpan(int start, int length) => _chars.Slice(start, length);

        public readonly bool TryCopyTo(Span<char> destination, out int charsWritten)
        {
            if (_chars.Slice(0, _pos).TryCopyTo(destination))
            {
                charsWritten = _pos;
                return true;
            }
            else
            {
                charsWritten = 0;
                return false;
            }
        }

        public void Insert(int index, char value, int count)
        {
            if (_pos > _chars.Length - count)
            {
                Grow(count);
            }

            int remaining = _pos - index;
            _chars.Slice(index, remaining).CopyTo(_chars.Slice(index + count));
            _chars.Slice(index, count).Fill(value);
            _pos += count;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Append(char c)
        {
            int pos = _pos;
            if (pos < _chars.Length)
            {
                _chars[pos] = c;
                _pos = pos + 1;
            }
            else
            {
                GrowAndAppend(c);
            }
        }

        internal void Append(SJEscape.SpanWrapper w) => Append(w.span);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Append(string s)
        {
            int pos = _pos;
            if (s.Length == 1 && pos < _chars.Length) // very common case, e.g. appending strings from NumberFormatInfo like separators, percent symbols, etc.
            {
                _chars[pos] = s[0];
                _pos = pos + 1;
            }
            else
            {
                AppendSlow(s);
            }
        }
        private void AppendSlow(string s)
        {
            int pos = _pos;
            if (pos > _chars.Length - s.Length)
            {
                Grow(s.Length);
            }

            s.AsSpan().CopyTo(_chars.Slice(pos));
            _pos += s.Length;
        }

        public void Append(char c, int count)
        {
            if (_pos > _chars.Length - count)
            {
                Grow(count);
            }

            Span<char> dst = _chars.Slice(_pos, count);
            for (int i = 0; i < dst.Length; i++)
            {
                dst[i] = c;
            }
            _pos += count;
        }
        public void Append(ReadOnlySpan<char> value)
        {
            int pos = _pos;
            if (pos > _chars.Length - value.Length)
            {
                Grow(value.Length);
            }

            value.CopyTo(_chars.Slice(_pos));
            _pos += value.Length;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Span<char> AppendSpan(int length)
        {
            int origPos = _pos;
            if (origPos > _chars.Length - length)
            {
                Grow(length);
            }

            _pos = origPos + length;
            return _chars.Slice(origPos, length);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void GrowAndAppend(char c)
        {
            Grow(1);
            Append(c);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void Grow(int requiredAdditionalCapacity)
        {
            Debug.Assert(requiredAdditionalCapacity > 0);

            char[] poolArray = ArrayPool<char>.Shared.Rent(Math.Max(_pos + requiredAdditionalCapacity, _chars.Length * 2));

            _chars.CopyTo(poolArray);

            char[] toReturn = _arrayToReturnToPool;
            _chars = _arrayToReturnToPool = poolArray;
            if (toReturn != null)
            {
                ArrayPool<char>.Shared.Return(toReturn);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose()
        {
            char[] toReturn = _arrayToReturnToPool;
            // for safety, to avoid using pooled array if this instance is erroneously appended to again
            this = default;

            if (toReturn != null)
            {
                ArrayPool<char>.Shared.Return(toReturn);
            }
        }
    }
}

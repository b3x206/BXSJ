using System;
using System.Buffers;
using System.ComponentModel;
using System.IO;
using System.Text;

namespace BX.SJ
{
    // SJBuffer is the solution for having predetermined heap resource targets.
    // It isn't great, but it should be better than packing everything to SJReader/SJWriter
    // It is mainly an optimization, to avoid polymorphism and have concrete targets to call in runtime.
    public sealed class SJBuffer : IDisposable
    {
        // TODO (SJ 4.1 or BX.MultiBuffer)
        // * Add handle based Span<char> borrows (external usability, SJWriter uses any appended span immediately, if any)
        // * More C# buffer destinations, if such things exist. Current values are fine.

        public enum Type
        {
            // These aren't required to be supported by the SJWriter..
            // Implement the following if adding type:
            // * length
            // * sliceable?
            // * append char + ReadOnlySpan<char>
            // * to ReadOnlySpan<char>

            StringBuilder,
            CharArray,
            PooledCharArray,
        }
        public readonly Type type;
        private int _length;
        public int Length
        {
            get
            {
                if (disposed) return -1;

                return type switch
                {
                    Type.StringBuilder => sb.Length,
                    Type.CharArray => _length,
                    Type.PooledCharArray => _length,
                    _ => -1,
                };
            }
            set
            {
                CheckDisposed();

                // Remaining chars must be set '\0'
                // Use "AppendSpan" if you don't care and don't want to fill.
                int l = Length;
                switch (type)
                {
                    default: throw new InvalidOperationException($"Invalid buffer type : {type}");
                    // Truncation is allowed
                    case Type.CharArray:
                    case Type.PooledCharArray:
                        if (value > Capacity) Grow(value);
                        if (value > l) arrData.AsSpan(l, value - l).Fill('\0');
                        _length = value;
                        unchecked { Version++; }
                        break;
                    case Type.StringBuilder:
                        if (value > l)
                        {
                            if (arrData?.Length >= value) arrData.AsSpan(l, value - l).Fill('\0');
                            else invalidSbCache = true; // Should be grown when it's to be string
                        }
                        sb.Length = value;
                        unchecked { Version++; }
                        break;
                }
            }
        }
        /// <remarks>
        /// Set capacity <b>may not be the same</b> if <see cref="type"/> 
        /// is <see cref="Type.PooledCharArray"/>. It can be greater than or equal to.
        /// </remarks>
        public int Capacity
        {
            get
            {
                if (disposed) return -1;

                return type switch
                {
                    Type.StringBuilder => sb.Capacity,
                    Type.CharArray => arrData.Length,
                    Type.PooledCharArray => arrData.Length,
                    _ => -1
                };
            }
            set
            {
                CheckDisposed();
                Grow(value);
            }
        }
        public int Version { get; private set; }

        private readonly int _maxCapacity;
        public int MaxCapacity
        {
            get
            {
                if (disposed) return -1;

                return type switch
                {
                    Type.StringBuilder => sb.MaxCapacity,
                    _ => _maxCapacity
                };
            }
        }

        private char[] arrData;

        private readonly bool pooledSbCache;
        private bool invalidSbCache = true;
        private StringBuilder sb;
        /// <summary>
        /// Prefer to use this property only if you have checked the type and need to unbox it.
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public StringBuilder SB => type switch
        {
            Type.StringBuilder => sb,
            _ => null
        };

        internal bool disposed;
        public bool Sliceable => type switch
        {
            Type.StringBuilder => false,
            Type.CharArray => true,
            Type.PooledCharArray => true,
            _ => false
        };

        // Generic RO data must be supported, even if copying.
        // Note that modifications to cached data could make it null,
        // so just don't modify a buffer that you can't 
        // ---
        // This also gets affected by whether to use rented sb cache buffer
        public ReadOnlySpan<char> Data
        {
            get
            {
                CheckDisposed();

                switch (type)
                {
                    default: throw new InvalidOperationException($"Invalid buffer type : {type}");
                    case Type.StringBuilder:
                        // arrData is cached StringBuilder data.
                        RenewStringBuilderCache();
                        if (arrData is null || arrData.Length <= 0) return ReadOnlySpan<char>.Empty;
                        return arrData.AsSpan(0, sb.Length);
                    case Type.CharArray: return arrData.AsSpan(0, _length);
                    case Type.PooledCharArray: return arrData.AsSpan(0, _length);
                }
            }
        }
        public char this[int i]
        {
            get
            {
                CheckDisposed();
                if (i < 0 || i >= Length)
                    throw new ArgumentOutOfRangeException(nameof(i), i, "Index was out of range");

                return type switch
                {
                    Type.StringBuilder => sb[i],
                    Type.CharArray => arrData[i],
                    Type.PooledCharArray => arrData[i],
                    _ => throw new InvalidOperationException($"Invalid buffer type : {type}")
                };
            }
            set
            {
                CheckDisposed();
                if (i < 0 || i >= Length)
                    throw new ArgumentOutOfRangeException(nameof(i), i, "Index was out of range");

                switch (type)
                {
                    case Type.StringBuilder:
                        sb[i] = value;
                        // Replicate any write to the cache.
                        if (!invalidSbCache)
                        {
                            if ((arrData?.Length ?? 0) < sb.Length) invalidSbCache = true;
                            else arrData[i] = value;
                        }
                        break;
                    case Type.CharArray:
                        arrData[i] = value;
                        break;
                    case Type.PooledCharArray:
                        arrData[i] = value;
                        break;
                    default: throw new InvalidOperationException($"Invalid buffer type : {type}");
                }
                unchecked { Version++; }
            }
        }

        private SJBuffer(Type type, int capacity, int maxCapacity, bool pooledSbCache = false)
        {
            this.type = type;
            if (maxCapacity > 0 && capacity > maxCapacity) throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "Capacity is larger than max capacity.");
            _maxCapacity = maxCapacity;

            switch (type)
            {
                default: throw new ArgumentException($"Invalid buffer type : {type}", nameof(type));
                case Type.StringBuilder:
                    sb = maxCapacity > 0 ?
                        new StringBuilder(capacity: capacity, maxCapacity: maxCapacity) :
                        new StringBuilder(capacity: capacity);
                    this.pooledSbCache = pooledSbCache;
                    break;
                case Type.CharArray:
                    arrData = capacity <= 0 ? Array.Empty<char>() : new char[capacity];
                    break;
                case Type.PooledCharArray:
                    arrData = ArrayPool<char>.Shared.Rent(capacity);
                    break;
            }
        }
        private SJBuffer(StringBuilder sb, bool pooledSbCache)
        {
            if (sb is null) throw new ArgumentNullException(nameof(sb));

            type = Type.StringBuilder;
            _maxCapacity = sb.MaxCapacity;
            this.pooledSbCache = pooledSbCache;
            this.sb = sb;
        }
        private SJBuffer(char[] data, int maxCapacity)
        {
            if (data is null) throw new ArgumentNullException(nameof(data));
            if (maxCapacity > 0 && data.Length > maxCapacity) throw new ArgumentOutOfRangeException(nameof(data), data.Length, "Capacity is larger than max capacity.");

            type = Type.CharArray;
            arrData = data;
            _maxCapacity = maxCapacity;
        }

        /// <param name="pooledSbCache">Use a <see cref="ArrayPool{T}"/>ed cache for 
        /// <see cref="StringBuilder"/>'s contiguous representation.</param>
        public static SJBuffer Builder(int capacity = SJConstants.MinBufferCapacity, int maxCapacity = 0, bool pooledSbCache = false) =>
            new SJBuffer(Type.StringBuilder, capacity, maxCapacity, pooledSbCache);
        public static SJBuffer Pooled(int capacity = SJConstants.MinBufferCapacity, int maxCapacity = 0) =>
            new SJBuffer(Type.PooledCharArray, capacity, maxCapacity);
        public static SJBuffer Allocated(int capacity = SJConstants.MinBufferCapacity, int maxCapacity = 0) =>
            new SJBuffer(Type.CharArray, capacity, maxCapacity);
        // These mutate the parameters according to SJBuffer methods.
        public static SJBuffer FromBuilder(StringBuilder sb, bool pooledSbCache = false) => new SJBuffer(sb, pooledSbCache);
        public static SJBuffer FromArray(char[] chars, int maxCapacity = 0) => new SJBuffer(chars, maxCapacity);

        /// <exception cref="InvalidOperationException"></exception>
        private void CheckDisposed()
        {
            if (disposed) throw new InvalidOperationException("Buffer has been disposed.");
        }
        public void TrimExcess(float percent = 0.9f)
        {
            CheckDisposed();
            percent = Math.Clamp(percent, 0f, 1f);

            // ↓ If you know math beyond primary grade level, please simplify
            int excess = (int)((Capacity - Length) * percent);
            Grow(Capacity - excess);

            // Also trim StringBuilder cache if it exists
            // This generally happens post reset or when Length is changed.
            switch (type)
            {
                case Type.StringBuilder:
                    if (arrData != null && arrData.Length > 0)
                    {
                        int cacheCapacity = arrData.Length;
                        int cacheExcess = (int)((cacheCapacity - Length) * percent);
                        Grow(ref arrData, cacheCapacity - cacheExcess, pooledSbCache);
                    }
                    break;
            }
        }

        private void Allocate(ref char[] buffer, int size, bool rented)
        {
            if (Length < size) throw new ArgumentException("Size cannot be smaller than current length", nameof(size));
            if (MaxCapacity > 0 && size > MaxCapacity) throw new ArgumentException("Size cannot be larger than max capacity", nameof(size));
            if (buffer != null && buffer.Length == size) return;

            if (rented)
            {
                var prev = buffer;
                try
                {
                    buffer = ArrayPool<char>.Shared.Rent(size);
                }
                finally
                {
                    if (prev != null) ArrayPool<char>.Shared.Return(prev);
                }
            }
            else
            {
                buffer = new char[size];
            }
        }
        private int Grow(ref char[] buffer, int size, bool rented)
        {
            if (Length > size) throw new ArgumentException("Size cannot be smaller than current length", nameof(size));
            if (MaxCapacity > 0 && size > MaxCapacity) throw new ArgumentException("Size cannot be larger than max capacity", nameof(size));
            if (buffer.Length == size) return size;

            if (rented)
            {
                var prev = buffer;
                try
                {
                    var @new = ArrayPool<char>.Shared.Rent(size);
                    prev?.AsSpan(0, _length).CopyTo(@new);
                    buffer = @new;
                }
                finally
                {
                    if (prev != null) ArrayPool<char>.Shared.Return(prev);
                }
            }
            else
            {
                Array.Resize(ref buffer, size);
            }

            return size;
        }
        // StringBuilder itself does not cache, even in .NET 10 (Why would it?)
        // SJBuffer does happen to get read through ReadOnlySpan<char>.
        private void RenewStringBuilderCache()
        {
            if (invalidSbCache)
            {
                // Nullable behaves like NaN, rather than zero.
                if ((arrData?.Length ?? 0) < sb.Length) Allocate(ref arrData, sb.Length, pooledSbCache);
                sb.CopyTo(0, arrData, sb.Length);

                invalidSbCache = false;
            }
        }
        private int Grow(int size)
        {
            switch (type)
            {
                default: throw new InvalidOperationException($"Invalid buffer type : {type}");
                case Type.StringBuilder:
                    // This is clamped by the StringBuilder
                    sb.Capacity = size;
                    return size;
                case Type.CharArray:
                    return Grow(ref arrData, size, false);
                case Type.PooledCharArray:
                    return Grow(ref arrData, size, true);
            }
        }

        private int GetNextSize(int size = -1)
        {
            // Grow much more aggressively
            size = Math.Max(Capacity * 4, size);
            if (MaxCapacity > 0) size = Math.Min(MaxCapacity, size);
            return size;
        }
        public void EnsureCapacity(int size)
        {
            CheckDisposed();

            // Check this first
            if (MaxCapacity > 0 && size > MaxCapacity) throw new ArgumentException("Exceeded maximum capacity", nameof(size));
            if (Capacity == size) return;

            switch (type)
            {
                default: throw new InvalidOperationException($"Invalid buffer type : {type}");
                case Type.StringBuilder:
                    if (Capacity < size)
                    {
                        sb.Capacity = GetNextSize(size);
                    }
                    break;
                case Type.CharArray:
                case Type.PooledCharArray:
                    if (Capacity < size)
                    {
                        Grow(GetNextSize(size));
                    }
                    break;
            }
        }

        public void CopyTo(char[] array, int index = 0)
        {
            CheckDisposed();

            if (array is null) throw new ArgumentNullException(nameof(array));
            CopyTo((Span<char>)array, index);
        }
        public void CopyTo(Span<char> array, int index = 0)
        {
            CheckDisposed();

            if (index < 0 || index > array.Length) throw new ArgumentOutOfRangeException(nameof(index), index, "Index out of array range");
            if ((index + Length) > array.Length) throw new ArgumentException("Array is too small to copy to index", nameof(array));
            switch (type)
            {
                default: throw new InvalidOperationException($"Invalid buffer type : {type}");
                case Type.StringBuilder:
                    sb.CopyTo(0, array.Slice(index), Length);
                    break;
                case Type.CharArray:
                case Type.PooledCharArray:
                    Data.CopyTo(array.Slice(index));
                    break;
            }
        }
        public bool TryCopyTo(char[] array, int index = 0)
        {
            CheckDisposed();

            if (array is null) return false;
            return TryCopyTo((Span<char>)array, index);
        }
        public bool TryCopyTo(Span<char> array, int index = 0)
        {
            CheckDisposed();

            if (index < 0 || index > array.Length) return false;
            if ((index + Length) > array.Length) return false;

            switch (type)
            {
                default: return false;
                case Type.StringBuilder:
                    sb.CopyTo(0, array.Slice(index), Length);
                    break;
                case Type.CharArray:
                case Type.PooledCharArray:
                    return Data.TryCopyTo(array.Slice(index));
            }
            return true;
        }

        public void Append(char data)
        {
            CheckDisposed();

            EnsureCapacity(Length + 1);
            switch (type)
            {
                default: throw new InvalidOperationException($"Invalid buffer type : {type}");
                case Type.StringBuilder:
                    invalidSbCache = true;
                    sb.Append(data);
                    break;
                case Type.CharArray:
                case Type.PooledCharArray:
                    arrData[_length++] = data;
                    break;
            }
            unchecked { Version++; }
        }
        public void Append(char data, int count)
        {
            CheckDisposed();

            if (count <= 0) return;
            switch (type)
            {
                default: throw new InvalidOperationException($"Invalid buffer type : {type}");
                // Not sliceable, but this method is faster as it does it's own internal copy.
                case Type.StringBuilder:
                    EnsureCapacity(Length + count);
                    invalidSbCache = true;
                    sb.Append(data, count);
                    unchecked { Version++; }
                    break;
                // Sliceable
                case Type.CharArray:
                case Type.PooledCharArray:
                    AppendSpan(count).Fill(data);
                    break;
            }
        }
        public void Append(ReadOnlySpan<char> data)
        {
            CheckDisposed();

            int dl = data.Length;
            if (dl <= 0) return;
            EnsureCapacity(Length + dl);
            switch (type)
            {
                default: throw new InvalidOperationException($"Invalid buffer type : {type}");
                case Type.StringBuilder:
                    invalidSbCache = true;
                    sb.Append(data);
                    break;
                case Type.CharArray:
                case Type.PooledCharArray:
                    data.CopyTo(arrData.AsSpan(_length));
                    _length += dl;
                    break;
            }

            unchecked { Version++; }
        }
        /// <param name="blockSize">Stack allocated block size for non-sliceable buffer types (StringBuilder, etc.)</param>
        public void Append(StreamReader sr, int blockSize = 16)
        {
            CheckDisposed();

            // Append as much as the capacity allows
            if (Sliceable)
            {
                // This could cause excess size / allocation..
                Span<char> remaining = AppendSpan(Capacity - Length);

                int lastLength = 0;
                for (int l = sr.Read(remaining); l > 0; l = sr.Read(remaining))
                {
                    if (l >= remaining.Length && !sr.EndOfStream)
                    {
                        Grow(GetNextSize(-1));
                        remaining = AppendSpan(Capacity - Length);
                    }
                    lastLength = l; // only valid lengths
                }

                // Unappend the remaining span
                Length -= remaining.Length - lastLength;
            }
            else
            {
                Span<char> block = blockSize > 128 ? new char[blockSize] : stackalloc char[blockSize];
                for (int l = sr.Read(block); l > 0; l = sr.Read(block))
                {
                    Append(block.Slice(0, l));
                }
            }
        }
        /// <summary>
        /// Appends a writeable region of <see cref="Span{char}"/>.
        /// <br>Only supported in array based buffers. (StringBuilder is chunked)</br>
        /// </summary>
        /// <remarks>
        /// The region may point to an invalid array if consequent appends 
        /// to this buffer move it. Use the span as soon as you receive it.
        /// </remarks>
        /// <exception cref="InvalidOperationException"></exception>
        /// <exception cref="NotSupportedException"></exception>
        public Span<char> AppendSpan(int size, bool clear = false)
        {
            CheckDisposed();

            if (size <= 0) return Span<char>.Empty;
            switch (type)
            {
                default: throw new InvalidOperationException($"Invalid buffer type : {type}");
                case Type.StringBuilder:
                    throw new NotSupportedException("Sliceability must be supported to allow buffer reserving");
                case Type.CharArray:
                case Type.PooledCharArray:
                    EnsureCapacity(_length + size);

                    var span = arrData.AsSpan(_length, size);
                    if (clear) span.Fill('\0');

                    _length += size;
                    unchecked { Version++; }

                    return span;
            }
        }
        public void Clear()
        {
            CheckDisposed();

            switch (type)
            {
                default: throw new InvalidOperationException($"Invalid buffer type : {type}");
                case Type.StringBuilder:
                    // Cache doesn't need clearing, it will be sliced by sb length.
                    sb.Clear();
                    break;
                case Type.CharArray:
                case Type.PooledCharArray:
                    _length = 0;
                    break;
            }

            unchecked { Version++; }
        }

        // While a lossy conversion, the logic behind this is that it's similar to a heap ReadOnlySpan<char>
        // (Yes, I could have used Memory for a heap resource within SJReader)
        // (But for SJWriter + consistency, this buffer implementation is better)
        // (Potentially, a Memory<char> backend could be done but whatever I'd doubt I will
        //  read data from unmanaged resources, in general or if really needed, without marshalling to a shared SJBuffer)
        public static implicit operator SJReadOnlyBuffer(SJBuffer b)
        {
            b.CheckDisposed();
            return new SJReadOnlyBuffer(b);
        }

        private void Dispose(bool disposing)
        {
            if (!disposed)
            {
                if (disposing)
                {
                    switch (type)
                    {
                        default: break;
                        case Type.PooledCharArray:
                            if (arrData != null)
                            {
                                try
                                {
                                    ArrayPool<char>.Shared.Return(arrData);
                                }
                                finally
                                {
                                    arrData = null;
                                }
                            }
                            break;
                        case Type.StringBuilder: // Used as a cache
                            if (pooledSbCache) goto case Type.PooledCharArray;
                            break;
                    }
                }
                sb = null;
                arrData = null;

                disposed = true;
            }
        }

        public override string ToString()
        {
            CheckDisposed();
            return $"[SJBuffer] type: <{type}>, length: <{Length}>, capacity: <{Capacity}>, max capacity: <{MaxCapacity}>";
        }
        public void Dispose()
        {
            // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }
    }
}

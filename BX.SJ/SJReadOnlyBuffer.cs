using System;

namespace BX.SJ
{
    public struct SJReadOnlyBuffer : IEquatable<SJReadOnlyBuffer>
    {
        public enum Type
        {
            // This contains types supported only by ReadOnlySpan<char>.
            // SJReader has more bottleneck compared to SJWriter.
            None,
            String,
            CharArray,
            CopiedCharArray,
            Buffer,
            CopiedBuffer,   // CopiedBuffer is never pooled, this is because ROBuffer isn't disposable.
            Memory,
            CopiedMemory,
        }

        public readonly Type type;
        private readonly SJBuffer parent; // The buffer will stay a class anyway, it's meant to be written into.
        private readonly string data;
        // Unless a safe hashing algorithm is used, using mutable resources
        // are slightly dangerous, if your application processes data
        // that can be mutated as if it's being processed. This would also be slow
        // to check as the frequency of Version checking is quite high while borrowing the buffer.
        private readonly char[] arrData;
        private readonly ReadOnlyMemory<char> memory;

        public readonly bool IsValid => type switch
        {
            Type.None => false,
            Type.Buffer => !parent.disposed,
            _ => true
        };
        public readonly bool IsEmpty => Length <= 0;
        /// <summary>
        /// Whether if the underlying value is mutable.
        /// <br>For strings and copied resources, this is <see langword="false"/>,
        /// for referenced data it is <see langword="true"/>.</br>
        /// <br>Revision tracking is only possible for <see cref="Type.Buffer"/>, other 
        /// ones require a whole iteration (they cannot be resized, but be modified).</br>
        /// </summary>
        /// <remarks>
        /// This does not guarantee immutability.
        /// The buffer can still be modified through reflection. If immutability is a "must", 
        /// you should use <see cref="string"/> constructor with <see cref="ReadOnlySpan{char}"/>
        /// </remarks>
        public bool Mutable { get; }
        public readonly int Version
        {
            get
            {
                if (Mutable) // Immutable resources return 0
                {
                    switch (type)
                    {
                        // Which is very, very slow. And lame.
                        // It's best to use SJBuffer instead.
                        case Type.Memory:
                            if (memory.Length <= 0) return 0;
                            else return 1;
                        case Type.CharArray:
                            if (arrData is null) return 0;
                            else return 1;

                        case Type.Buffer:
                            return parent.Version;
                    }
                }

                return 0;
            }
        }
        public readonly int Length => type switch
        {
            Type.String => data?.Length ?? 0,
            Type.CharArray => arrData?.Length ?? 0,
            Type.CopiedCharArray => arrData?.Length ?? 0,
            Type.Buffer => parent.Length,
            Type.CopiedBuffer => arrData?.Length ?? 0,
            Type.Memory => memory.Length,
            Type.CopiedMemory => arrData?.Length ?? 0,
            _ => -1
        };
        public readonly ReadOnlySpan<char> Data => type switch
        {
            Type.String => data,
            Type.CharArray => arrData,
            Type.CopiedCharArray => arrData,
            Type.Buffer => parent.Data,
            Type.CopiedBuffer => arrData,   // Copies to locally allocated value. This is generally never a pool.
            Type.Memory => memory.Span,
            Type.CopiedMemory => arrData,
            _ => ReadOnlySpan<char>.Empty
        };

        public readonly ReadOnlySpan<char> Slice(int start) => Data.Slice(start);
        public readonly ReadOnlySpan<char> Slice(int start, int length) => Data.Slice(start, length);

        public readonly bool Equals(SJReadOnlyBuffer other)
        {
            if (type != other.type) return false;
            switch (type)
            {
                case Type.String:
                    return ReferenceEquals(data, other.data);
                case Type.Memory:
                    return memory.Equals(other.memory);
                case Type.CharArray:
                case Type.CopiedMemory:
                case Type.CopiedCharArray:
                case Type.CopiedBuffer:
                    return ReferenceEquals(arrData, other.arrData);
                case Type.Buffer:
                    return ReferenceEquals(parent, other.parent);
                default:
                    return true;
            }
        }
        /// <param name="copy">Copying buffer will not use a pool (because ROBuffer 
        /// is not disposable) and instead allocates a new array.
        /// <br>It is faster to not copy and use <see cref="Version"/> to check whether if the 
        /// resource has mutated since last acquisition.</br></param>
        public SJReadOnlyBuffer(SJBuffer other, bool copy = false)
        {
            this = default;
            if (other is null) throw new ArgumentNullException(nameof(other));
            if (!copy)
            {
                type = Type.Buffer;
                Mutable = true;
                parent = other;
            }
            else
            {
                type = Type.CopiedBuffer;
                Mutable = false;
                if (other.Length <= 0)
                {
                    arrData = Array.Empty<char>();
                }
                else
                {
                    arrData = new char[other.Length];
                    other.CopyTo(arrData);
                }
            }
        }
        public SJReadOnlyBuffer(char[] data, bool copy = true)
        {
            this = default;
            if ((data?.Length ?? 0) <= 0)
            {
                type = Type.CopiedCharArray;
                arrData = Array.Empty<char>();
                Mutable = false;
            }
            else
            {
                if (!copy)
                {
                    type = Type.CharArray;
                    arrData = data;
                    Mutable = true;
                }
                else
                {
                    type = Type.CopiedCharArray;
                    arrData = new char[data.Length];
                    MemoryExtensions.CopyTo(data, (Span<char>)arrData);
                    Mutable = false; // Assumed to be not mutable if this buffer owns the only copy
                                     // (can be violated through Reflection)
                }
            }
        }
        public SJReadOnlyBuffer(ReadOnlyMemory<char> memory, bool copy = false)
        {
            this = default;
            if (copy)
            {
                type = Type.CopiedMemory;
                if (memory.Length <= 0)
                {
                    arrData = Array.Empty<char>();
                }
                else
                {
                    arrData = new char[memory.Length];
                    memory.CopyTo(arrData);
                }
                Mutable = false;
            }
            else
            {
                type = Type.Memory;
                this.memory = memory;
                Mutable = true;
            }
        }
        public SJReadOnlyBuffer(string data)
        {
            this = default;
            type = Type.String;
            Mutable = false;
            this.data = data;
        }

        public static implicit operator SJReadOnlyBuffer(string s) => new SJReadOnlyBuffer(s);
        public static explicit operator SJReadOnlyBuffer(char[] c) => new SJReadOnlyBuffer(c, true);
    }
}

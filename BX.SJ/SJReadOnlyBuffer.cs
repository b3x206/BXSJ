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
            Memory,
            CharArray,
            CopiedCharArray,
            Buffer,
            CopiedBuffer    // CopiedBuffer is never pooled, this is because ROBuffer isn't disposable.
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
            _ => true
        };
        public readonly bool IsEmpty => type switch
        {
            Type.None => true,
            Type.String => string.IsNullOrEmpty(data),
            Type.Memory => memory.IsEmpty,
            Type.CharArray => (arrData?.Length ?? 0) <= 0,
            Type.CopiedCharArray => (arrData?.Length ?? 0) <= 0,
            Type.Buffer => (parent?.Length ?? 0) <= 0,
            Type.CopiedBuffer => (arrData?.Length ?? 0) <= 0,
            _ => true
        };

        public readonly int Version
        {
            get
            {
                if (!Mutable) return 0; // Non-mutable resources
                switch (type)
                {
                    default: return -1;
                    // Updates of char[] are unknown, and HashCode requires iteration.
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
        }
        public bool Mutable { get; }
        public readonly int Length => type switch
        {
            Type.String => data?.Length ?? 0,
            Type.CharArray => arrData?.Length ?? 0,
            Type.CopiedCharArray => arrData?.Length ?? 0,
            Type.Buffer => parent.Length,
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
                case Type.CopiedCharArray:
                case Type.CopiedBuffer:
                    return ReferenceEquals(arrData, other.arrData);
                case Type.Buffer:
                    return ReferenceEquals(parent, other.parent);
                default:
                    return true;
            }
        }

        public SJReadOnlyBuffer(SJBuffer other, bool copy = false)
        {
            this = default;
            type = Type.Buffer;
            if (other is null) throw new ArgumentNullException(nameof(other));
            if (copy)
            {
                type = Type.CopiedBuffer;
                Mutable = false;
                arrData = new char[other.Length];
                other.CopyTo(arrData);
            }
            else
            {
                Mutable = true;
                parent = other;
            }
        }
        public SJReadOnlyBuffer(char[] data, bool copy = true)
        {
            this = default;
            if (data.Length <= 0)
            {
                type = Type.CopiedCharArray;
                arrData = Array.Empty<char>();
                Mutable = false;
            }
            else
            {
                // r*st would have solved this with either by requiring move, copy or immutable ref
                // c#? everything ref and mutable wow
                if (copy)
                {
                    type = Type.CopiedCharArray;
                    arrData = new char[data.Length];
                    MemoryExtensions.CopyTo(data, (Span<char>)arrData);
                    Mutable = false; // Assumed to be not mutable if this buffer owns the only copy
                                     // (can be violated through Reflection)
                }
                else
                {
                    type = Type.CharArray;
                    arrData = data;
                    Mutable = true;
                }
            }
        }
        public SJReadOnlyBuffer(Memory<char> memory)
        {
            this = default;
            type = Type.Memory;
            Mutable = true;
            this.memory = memory;
        }
        public SJReadOnlyBuffer(ReadOnlyMemory<char> memory)
        {
            this = default;
            type = Type.Memory;
            Mutable = true;
            this.memory = memory;
        }
        public SJReadOnlyBuffer(string data)
        {
            this = default;
            type = Type.String;
            Mutable = false;
            this.data = data;
        }

        public static implicit operator SJReadOnlyBuffer(string s) => new SJReadOnlyBuffer(s);
        // Use the SJBuffer based operator instead
        // static implicit operator SJReadOnlyBuffer(SJBuffer s) => new SJReadOnlyBuffer(s);
        public static explicit operator SJReadOnlyBuffer(char[] c) => new SJReadOnlyBuffer(c, true);
    }
}

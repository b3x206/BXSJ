using System;

namespace BX.SJ
{
    public sealed class SJReadOnlyBuffer
    {
        public enum Type
        {
            // This contains types supported only by ReadOnlySpan<char>
            // I'd like to contain more (chunked, etc.), but contiguous array is wanted for ROSpan
            // Iterating those through a generic interface is slow. Which is my main problem.
            // Whatever, just load it into memory.
            String, CharArray, OtherBuffer
        }

        public readonly Type type;
        private readonly SJBuffer _parent;
        private readonly string data;
        // Unless a safe hashing algorithm is used, using mutable resources
        // are slightly dangerous, if your application processes data
        // that can be mutated as if it's being processed. This would also be slow.
        private readonly char[] arrData;

        public int Version
        {
            get
            {
                if (!Mutable) return 0; // Non-mutable resources
                switch (type)
                {
                    default: return -1;
                    // Updates of char[] are unknown, and HashCode requires iteration.
                    // Which is very, very slow. And lame.
                    case Type.CharArray:
                        if (arrData is null) return 0;
                        else return 1;
                    case Type.OtherBuffer:
                        return _parent.Version;
                }
            }
        }
        public bool Mutable => type switch
        {
            Type.CharArray => true,
            Type.OtherBuffer => true,
            _ => false
        };
        public int Length => type switch
        {
            Type.String => data?.Length ?? 0,
            Type.CharArray => arrData?.Length ?? 0,
            Type.OtherBuffer => _parent.Length,
            _ => -1
        };
        public ReadOnlySpan<char> Data => type switch
        {
            Type.String => data,
            Type.CharArray => arrData,
            Type.OtherBuffer => _parent.Data,
            _ => ReadOnlySpan<char>.Empty
        };

        public SJReadOnlyBuffer(SJBuffer other)
        {
            type = Type.OtherBuffer;
            _parent = other ?? throw new ArgumentNullException(nameof(other));
        }
        public SJReadOnlyBuffer(string data)
        {
            type = Type.String;
            this.data = data;
        }
        public SJReadOnlyBuffer(char[] data)
        {
            type = Type.CharArray;
            arrData = data;
        }
    }
}

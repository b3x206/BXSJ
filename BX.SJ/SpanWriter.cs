using System;

namespace BX.SJ
{
    /// <summary>
    /// Sort of like ValueStringBuilder of .NET, except does not 
    /// have the capability of reserving from other buffers and throws instead.
    /// </summary>
    internal ref struct SpanWriter
    {
        private Span<char> _data;
        private int _l;
        public int Length
        {
            readonly get => _l;
            set
            {
                if (_l > _data.Length) throw new ArgumentException("Length cannot be larger than the space to write into.", nameof(value));
                _l = value;
            }
        }
        public readonly bool IsEmpty => _data.IsEmpty;

        public bool TryAppend(char data)
        {
            if (_l >= _data.Length) return false;
            _data[_l++] = data;
            return true;
        }
        public bool TryAppend(ReadOnlySpan<char> c)
        {
            if ((_l + c.Length) > _data.Length) return false;
            if (!c.TryCopyTo(_data.Slice(_l)))
            {
                return false;
            }
            _l += c.Length;
            return true;
        }

        public void Append(char data)
        {
            if (!TryAppend(data)) throw new InvalidOperationException("Length exceeded");
        }
        public void Append(ReadOnlySpan<char> c)
        {
            if (!TryAppend(c)) throw new InvalidOperationException("Length exceeded");
        }

        public SpanWriter(Span<char> data)
        {
            _data = data;
            _l = 0;
        }
    }
}

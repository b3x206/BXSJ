//using System;
//using System.IO;
//using System.Text;

// No. Bad.
//namespace BX.SJ
//{
//    internal sealed class 

//    /// <summary>
//    /// Value type that contains any heap buffer for SJReader/SJWriter to use.
//    /// <br>This can have writable string buffers that can be managed 
//    /// or rented, or can be read from a string.</br>
//    /// <br>This isn't a read-only buffer, so it cannot be created 
//    /// from a string without allocation.</br>
//    /// </summary>
//    public struct SJBuffer : IDisposable
//    {
//        private enum Type
//        {
//            None,        // Error type
//            Linear,
//            StringBuilder,
//            Stream,      // Replicates Stream contents to memory and replicates any writes to
//        }
//        private readonly Type type;
//        public readonly bool isRented;
//        public int maxSize;

//        // Could be unioned. Too bad you either
//        // have to have it casted as object.
//        // Polymorphism slow? Just don't polymorphism >4head
//        private char[] chars;
//        private StringBuilder sb;

//        public readonly bool DataSupported => type switch
//        {
//            Type.Linear => true,
//            _ => false
//        };
//        public readonly Span<char> Data => type switch
//        {
//            Type.Linear => chars,
//            _ => Span<char>.Empty
//        };
//        public readonly bool CanReadData => true;
//        public readonly string ReadData()
//        {

//        }

//        private void CheckValidType()
//        {

//        }
//        private void EnsureRemainingFor(int count)
//        {
//            switch (type)
//            {
//                case Type.None:
//                    throw new NotSupportedException("");
//                case Type.Linear:
//                case Type.Stream:
//                    {
//                        if (isRented)
//                        {

//                        }

//                        break;
//                    }
//                case Type.StringBuilder:
//                    sb.EnsureCapacity(1);
//                    break;
//            }
//        }

//        public void Flush()
//        {

//        }
//        public void Append(char c)
//        {
//            EnsureRemainingFor(1);
//        }
//        public static SJBuffer Rented()
//        {

//        }
//        public static SJBuffer Allocated()
//        {

//        }
//        public static SJBuffer From(char[] sb)
//        {

//        }
//        public static SJBuffer From(StringBuilder sb)
//        {

//        }
//        public static SJBuffer From(Stream s)
//        {
//            // Seekable stream is required
//        }

//        public void Dispose()
//        {
//            throw new NotImplementedException();
//        }
//    }

//    /// <summary>
//    /// Value type that contains any SJ related buffer.
//    /// </summary>
//    public struct SJReadOnlyBuffer
//    {
//        // This should be convertible to ReadOnlySpan<char>
//        // Since SJBuffer can be implicitly SJReadOnlyBuffer, we must make the allocations a little lighter
//        // Newer .NET would have allowed for much better things, but whatever..
//        internal enum Type
//        {
//            None,
//            CharArray,
//            StringBuilder, // Converted to a 
//            String,
//            Stream,        // Contents are copied
//        }
//        private Type type;
//        public readonly bool isRented;


//    }
//}

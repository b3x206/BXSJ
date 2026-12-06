using System.Reflection;
using System.Text;

namespace BX.SJ.Tests;

[TestClass]
public sealed class BufferUnitTests
{
    private static IEnumerable<SJBuffer> CreateAllBufferTypes(int capacity = SJConstants.MinBufferCapacity, int maxCapacity = 0)
    {
        // Add here
        return [
            SJBuffer.Allocated(capacity, maxCapacity),
            SJBuffer.Pooled(capacity, maxCapacity),
            SJBuffer.Builder(capacity, maxCapacity),
            SJBuffer.FromArray(new char[capacity], maxCapacity),
            SJBuffer.FromBuilder(maxCapacity > 0 ? new StringBuilder(capacity, maxCapacity) : new StringBuilder(capacity)),
        ];
    }

    // * General buffer tests (append / remove etc.)
    // * Large data writing
    public static IEnumerable<string[]> BufferStringTestDatas
    {
        get
        {
            yield return [""];
            yield return ["Hello world!"];
            foreach (var s in TestData.BxsjDatas) yield return s;
            foreach (var s in TestData.JsonDatas) yield return s;
            foreach (var s in TestData.StringDatas) yield return s;
        }
    }
    public static string? StringDatasDisplayName(MethodInfo _, object[] arg)
    {
        // Emoji spam crashes visual studio
        if (arg.Length <= 0) return "";
        if (arg[0] is string s)
        {
            return s.Length >= 256 ? $"{s[..255]}…" : s;
        }
        return string.Join(", ", arg);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(16)]
    [DataRow(1024)]
    [DataRow(4096)]
    public void WriteCharData(int count)
    {
        const char Data = 'a';
        foreach (var buffer in CreateAllBufferTypes()) using (buffer)
        {
            for (int i = 0; i < count; i++) buffer.Append(Data);
            var data = buffer.Data;
            Assert.AreSequenceEqual(Enumerable.Repeat(Data, count).ToArray(), data, $"{buffer.type}");
        }
    }
    [TestMethod]
    [DataRow(1)]
    [DataRow(16)]
    [DataRow(1024)]
    [DataRow(4096)]
    public void WriteMultipleCharData(int count)
    {
        const char Data = 'a';
        foreach (var buffer in CreateAllBufferTypes()) using (buffer)
        {
            buffer.Append(Data, count);
            var data = buffer.Data;
            Assert.AreSequenceEqual(Enumerable.Repeat(Data, count).ToArray(), data, $"{buffer.type}");
        }
    }
    [TestMethod]
    [DynamicData(nameof(BufferStringTestDatas), DynamicDataDisplayName = nameof(StringDatasDisplayName))]
    public void WriteSpanData(string data)
    {
        foreach (var buffer in CreateAllBufferTypes()) using (buffer)
        {
            buffer.Append(data);
            Assert.AreEqual(data, new string(buffer.Data), $"{buffer.type}");
        }
    }
    [TestMethod]
    [DynamicData(nameof(BufferStringTestDatas), DynamicDataDisplayName = nameof(StringDatasDisplayName))]
    public void WriteToReservedSpanData(string data)
    {
        foreach (var buffer in CreateAllBufferTypes()) using (buffer)
        {
            if (!buffer.Sliceable)
            {
                Console.WriteLine($"Cannot append to buffer with type {buffer.type}, testing whether if it throws instead.");
                Assert.Throws<NotSupportedException>(() => buffer.AppendSpan(data.Length));

                continue;
            }

            Span<char> span = buffer.AppendSpan(data.Length);
            Assert.HasCount(data.Length, span, $"{buffer.type}");
            data.CopyTo(span);
            Assert.AreEqual(data, new string(buffer.Data), $"{buffer.type}");
        }
    }
    [TestMethod]
    [DataRow(1)]
    [DataRow(16)]
    [DataRow(1024)]
    [DataRow(4096)]
    public void ClearData(int dataLength)
    {
        foreach (var buffer in CreateAllBufferTypes()) using (buffer)
        {
            for (int i = 0; i < dataLength; i++) buffer.Append('a');
            buffer.Clear();
            Assert.IsEmpty(buffer.Data, $"{buffer.type}");
            Assert.AreEqual(0, buffer.Length, $"{buffer.type}");
        }
    }

    static void AssertCapacity(int capacity, SJBuffer buffer, string? message = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        switch (buffer.type)
        {
            // > ArrayPool does not return / represent exact capacity. It must be greater or equal
            case SJBuffer.Type.PooledCharArray:
                Assert.IsGreaterThanOrEqualTo(capacity, buffer.Capacity, message ?? $"{buffer.type} | Capacity must match or be greater");
                break;
            default:
                Assert.AreEqual(capacity, buffer.Capacity, message ?? $"{buffer.type} | Capacity must match");
                break;
        }
    }
    static void AssertCapacityGreaterThan(int capacity, SJBuffer buffer, string? message = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        switch (buffer.type)
        {
            // > ArrayPool does not return / represent exact capacity. It must be greater or equal
            case SJBuffer.Type.PooledCharArray:
                Assert.IsGreaterThanOrEqualTo(capacity, buffer.Capacity, message ?? $"{buffer.type} | Capacity must match or be greater");
                break;
            default:
                Assert.IsGreaterThan(capacity, buffer.Capacity, message ?? $"{buffer.type} | Capacity must match");
                break;
        }
    }
    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    [DataRow(1024)]
    [DataRow(4096)]
    public void SetCapacity(int capacity)
    {
        foreach (var buffer in CreateAllBufferTypes(capacity: capacity, maxCapacity: -1)) using (buffer)
        {
            AssertCapacity(capacity, buffer);
        }
    }
    [TestMethod]
    [DataRow(1, 4)]
    [DataRow(4, 16)]
    [DataRow(1024, 4096)]
    [DataRow(4096, 16384)]
    public void CapacityGrows(int startCapacity, int count)
    {
        if (startCapacity >= count) throw new ArgumentException("Start capacity greater or equal to count");

        foreach (var buffer in CreateAllBufferTypes(capacity: startCapacity, maxCapacity: -1)) using (buffer)
        {
            AssertCapacity(startCapacity, buffer);
            for (int i = 0; i < count; i++) buffer.Append('a');
            Assert.IsGreaterThan(startCapacity, buffer.Capacity, $"{buffer.type}");
        }
    }
    [TestMethod]
    [DataRow(1, 4)]
    [DataRow(4, 16)]
    [DataRow(1024, 4096)]
    [DataRow(4096, 16384)]
    public void EnsureCapacity(int startCapacity, int count)
    {
        if (startCapacity >= count) throw new ArgumentException("Start capacity greater or equal to count");

        foreach (var buffer in CreateAllBufferTypes(capacity: startCapacity, maxCapacity: -1)) using (buffer)
        {
            AssertCapacity(startCapacity, buffer);
            buffer.EnsureCapacity(count);
            // Count may be greater from the start for the pooled type
            AssertCapacityGreaterThan(startCapacity, buffer, $"{buffer.type} | Reserved capacity must resize as it's lower.");

            int ensuredCapacity = buffer.Capacity;
            buffer.Append('a', count);
            Assert.AreEqual(ensuredCapacity, buffer.Capacity, $"{buffer.type} | Ensured capacity was exceeded which means it wasn't ensured.");
        }
    }
    [TestMethod]
    [DynamicData(nameof(BufferStringTestDatas), DynamicDataDisplayName = nameof(StringDatasDisplayName))]
    public void Clear(string data)
    {
        foreach (var buffer in CreateAllBufferTypes()) using (buffer)
        {
            buffer.Append(data);
            int b4Length = buffer.Length, b4Capacity = buffer.Capacity;
            buffer.Clear();

            Assert.AreEqual(0, buffer.Length, "Length must be zero");
            if (!string.IsNullOrEmpty(data))
            {
                Assert.AreNotEqual(b4Length, buffer.Length, "Lengths must not match to the previous count (if data is not empty)");
            }
            // Capacity should be retained
            Assert.AreEqual(b4Capacity, buffer.Capacity, "Capacity isn't retained after clear");
        }
    }

    [TestMethod]
    [DynamicData(nameof(BufferStringTestDatas), DynamicDataDisplayName = nameof(StringDatasDisplayName))]
    public void CopyTo(string data)
    {
        foreach (var buffer in CreateAllBufferTypes()) using (buffer)
        {
            const int ValidOffset = 16;
            const int OutOfRangeOffset = ValidOffset + 1;
            const int InvalidOffset = -1;

            buffer.Append(data);
            char[] dest = new char[buffer.Length + ValidOffset];

            buffer.CopyTo(dest);
            Assert.AreSequenceEqual(buffer.Data, dest.AsSpan(0, buffer.Length));

            buffer.CopyTo(dest, ValidOffset);
            Assert.AreSequenceEqual(buffer.Data, dest.AsSpan(ValidOffset, buffer.Length));

            Assert.Throws<ArgumentNullException>(() => buffer.CopyTo(null));
            Assert.Throws<ArgumentOutOfRangeException>(() => buffer.CopyTo(dest, InvalidOffset));
            Assert.Throws<ArgumentException>(() => buffer.CopyTo(dest, OutOfRangeOffset));
            if (!string.IsNullOrEmpty(data))
            {
                Assert.Throws<ArgumentException>(() => buffer.CopyTo([]));
            }
            else
            {
                buffer.CopyTo([]);
            }
        }
    }
    [TestMethod]
    [DynamicData(nameof(BufferStringTestDatas), DynamicDataDisplayName = nameof(StringDatasDisplayName))]
    public void TryCopyTo(string data)
    {
        foreach (var buffer in CreateAllBufferTypes()) using (buffer)
        {
            const int ValidOffset = 16;
            const int OutOfRangeOffset = ValidOffset + 1;
            const int InvalidOffset = -1;

            buffer.Append(data);
            char[] dest = new char[buffer.Length + ValidOffset];

            Assert.IsTrue(buffer.TryCopyTo(dest));
            Assert.AreSequenceEqual(buffer.Data, dest.AsSpan(0, buffer.Length));

            Assert.IsTrue(buffer.TryCopyTo(dest, ValidOffset));
            Assert.AreSequenceEqual(buffer.Data, dest.AsSpan(ValidOffset, buffer.Length));

            Assert.IsFalse(buffer.TryCopyTo(null));
            Assert.IsFalse(buffer.TryCopyTo(dest, InvalidOffset));
            Assert.IsFalse(buffer.TryCopyTo(dest, OutOfRangeOffset));
            if (!string.IsNullOrEmpty(data))
            {
                Assert.IsFalse(buffer.TryCopyTo([]));
            }
            else
            {
                Assert.IsTrue(buffer.TryCopyTo([]));
            }
        }
    }

    [TestMethod]
    public void EnsureCapacity() => throw new NotImplementedException();
    [TestMethod]
    public void Length() => throw new NotImplementedException();
    // (Technically Length())
    // * Specific cases for StringBuilder (pooled string buffer or not) / FromArray
    [TestMethod]
    [DataRow(false, DisplayName = "No pooled cache (allocated)")]
    [DataRow(true, DisplayName = "Pooled cache")]
    public void StringBuilderCache(bool pooledCache)
    {
        // Cache is used for the readonly "buffer.Data"
        foreach (var data in BufferStringTestDatas.Select(v => v[0]))
        {
            using var buffer = SJBuffer.Builder(pooledSbCache: pooledCache);
            buffer.Append(data);
            buffer.Length = 1;  // Must be truncated to the last char
            Assert.AreEqual(data[0..buffer.Length], new string(buffer.Data));
            buffer.Length = 32; // Growing must reset the cache
            Assert.AreEqual(data[0..buffer.Length], new string(buffer.Data));
        }
    }
    // General check to see whether if it throws or not on different buffer states.
    [TestMethod]
    public void TestToString() => throw new NotImplementedException();
    [TestMethod]
    public void TrimExcess() => throw new NotImplementedException();

    [TestMethod]
    public void ThrowsAfterDispose()
    {
        // Add any method / property that throws here after dispose
        // ! : Parameters must be valid
        Action<SJBuffer>[] throws = [
            static (b) => b.Append('\0'),
            static (b) => b.Append('\0', 4),
            static (b) => b.Append("0"),
            static (b) => b.AppendSpan(1),
            static (b) => b.Capacity = 4,
            // static (b) => _ = b.Capacity,
            static (b) => b.Clear(),
            static (b) => b.CopyTo([]),
            static (b) => b.TryCopyTo([]),
            static (b) => _ = b.Data,
            static (b) => b.EnsureCapacity(4),
            static (b) => b.Length = 1, // Read only length/capacity after dispose does not throw and returns -1
            // static (b) => _ = b.MaxCapacity,
            // static (b) => _ = b.SB
            // static (b) => _ = b.Sliceable
            static (b) => b.ToString(),
            static (b) => b.TrimExcess(),
            // // static (b) => _ = b.type // is a field, so it never throws
            // static (b) => _ = b.Version
        ];

        foreach (var buffer in CreateAllBufferTypes())
        {
            buffer.Dispose();

            for (int i = 0; i < throws.Length; i++)
            {
                Assert.Throws<InvalidOperationException>(() => throws[i](buffer), $"Action at '{i}' did not throw the expected exception.");
            }
        }
    }
}

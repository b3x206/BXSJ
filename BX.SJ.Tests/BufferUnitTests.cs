using System.Reflection;
using System.Text;

namespace BX.SJ.Tests;

[TestClass]
public sealed class BufferUnitTests
{
    private static IEnumerable<SJBuffer> CreateAllBufferTypes(int capacity = SJConstants.MinBufferCapacity, int maxCapacity = 0)
    {
        return [
            SJBuffer.Allocated(capacity, maxCapacity),
            SJBuffer.Pooled(capacity, maxCapacity),
            SJBuffer.Builder(capacity, maxCapacity),
            SJBuffer.FromArray(new char[capacity], maxCapacity),
            SJBuffer.FromBuilder(maxCapacity > 0 ? new StringBuilder(capacity, maxCapacity) : new StringBuilder(capacity)),
        ];
    }

    // TODO:
    // * Specific cases for StringBuilder (pooled string buffer or not) / FromArray
    // * General buffer tests (append / remove etc.)
    // * Large data writing

    public static IEnumerable<string[]> BufferStringTestDatas
    {
        get
        {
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
            return s.Length > 256 ? $"{s[..255]}…" : s;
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
    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    [DataRow(1024)]
    [DataRow(4096)]
    public void SetCapacity(int capacity)
    {
        foreach (var buffer in CreateAllBufferTypes(capacity: capacity, maxCapacity: -1)) using (buffer)
        {
            Assert.AreEqual(capacity, buffer.Capacity, $"{buffer.type}");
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
            Assert.AreEqual(startCapacity, buffer.Capacity, $"{buffer.type}");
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
            Assert.AreEqual(startCapacity, buffer.Capacity, $"{buffer.type} Starting allocated capacity must match");
            buffer.EnsureCapacity(count);
            Assert.IsGreaterThan(startCapacity, buffer.Capacity, $"{buffer.type} Reserved capacity must resize as it's lower.");

            int ensuredCapacity = buffer.Capacity;
            for (int i = 0; i < count; i++) buffer.Append('a');
            Assert.AreEqual(ensuredCapacity, buffer.Capacity, $"{buffer.type} Ensured capacity was exceeded which means it wasn't ensured.");
        }
    }


    [TestMethod]
    public void ThrowsAfterDispose()
    {
        // Add any method that throws here
        Action<SJBuffer>[] throws = [
            static (b) => b.Append('\0'),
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
            // static (b) => b.SB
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

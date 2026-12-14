using System.Reflection;
using System.Text;

namespace BX.SJ.Tests;

[TestClass]
public sealed class BufferUnitTests
{
    private static IEnumerable<(SJBuffer.Type type, Result<SJBuffer> buffer)> TryCreateBuffersWithTypes(
        int capacity = SJConstants.MinBufferCapacity, int maxCapacity = 0
    )
    {
        // Add any new types here, alongside the expected SJBuffer type (for testing)
        // Make sure to use the Result try, so that we can check for constructor tests
        // SJBuffer is "RAII", meaning nothing should be allocated if the constructor throws
        // ↑ TODO : Can be tested with a WeakReference
        return [
            (SJBuffer.Type.CharArray,       /**/ Result<SJBuffer>.Try(() =>
                SJBuffer.Allocated(capacity, maxCapacity))
            ),
            (SJBuffer.Type.PooledCharArray, /**/ Result<SJBuffer>.Try(() =>
                SJBuffer.Pooled(capacity, maxCapacity))
            ),
            (SJBuffer.Type.StringBuilder,   /**/ Result<SJBuffer>.Try(() =>
                SJBuffer.Builder(capacity, maxCapacity))
            ),
            (SJBuffer.Type.CharArray,       /**/ Result<SJBuffer>.Try(() =>
                SJBuffer.FromArray(new char[capacity], maxCapacity))
            ),
            (SJBuffer.Type.StringBuilder,   /**/ Result<SJBuffer>.Try(() =>
                SJBuffer.FromBuilder(maxCapacity > 0 ?
                    new StringBuilder(capacity, maxCapacity) :
                    new StringBuilder(capacity)))
            ),
        ];
    }
    [TestMethod]
    public void CreateFromInvalid()
    {
        // Add any special invalid constructor tests
        Assert.Throws<ArgumentNullException>(() => SJBuffer.FromArray(null));
        Assert.Throws<ArgumentNullException>(() => SJBuffer.FromBuilder(null));
    }
    private static IEnumerable<(SJBuffer.Type type, SJBuffer buffer)> CreateBuffersWithTypes(int capacity = SJConstants.MinBufferCapacity, int maxCapacity = 0) =>
        TryCreateBuffersWithTypes(capacity, maxCapacity).Select(bkv => (bkv.type, bkv.buffer.Unwrap()!));
    //private static IEnumerable<ValueResult<SJBuffer>> TryCreateAllBuffers(int capacity = SJConstants.MinBufferCapacity, int maxCapacity = 0) =>
    //    TryCreateBuffersWithTypes(capacity, maxCapacity).Select(bkv => bkv.buffer);
    private static IEnumerable<SJBuffer> CreateAllBuffers(int capacity = SJConstants.MinBufferCapacity, int maxCapacity = 0) =>
        TryCreateBuffersWithTypes(capacity, maxCapacity).Select(bkv => bkv.buffer.Unwrap()!);

    // * General buffer tests (append / remove etc.)
    // * Large data writing
    public static IEnumerable<string[]> BufferStringTestDatas
    {
        get
        {
            yield return [""];
            yield return ["Hello world!"];
            yield return [new string('A', SJConstants.MinBufferCapacity)];
            yield return [new string('A', 16)];
            foreach (var s in TestData.BxsjDatas) yield return s;
            foreach (var s in TestData.JsonDatas) yield return s;
            foreach (var s in TestData.StringDatas) yield return s;
        }
    }
    public static IEnumerable<string[]> LiteBufferStringTestDatas
    {
        get
        {
            yield return [""];
            yield return ["Hello world!"];
            yield return [new string('A', SJConstants.MinBufferCapacity)];
            yield return [new string('A', 16)];
            yield return [TestData.AZaz09];
            yield return [TestData.DataEmojis];
            foreach (var s in TestData.BxsjDatas) yield return s;
            foreach (var s in TestData.JsonDatas) { if (!ReferenceEquals(s, TestData.JsonDataFireSpam)) yield return s; }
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
        const char WriteChar = 'a';
        foreach (var buffer in CreateAllBuffers()) using (buffer)
        {
            for (int i = 0; i < count; i++) buffer.Append(WriteChar);
            var data = buffer.Data;
            Assert.AreSequenceEqual(Enumerable.Repeat(WriteChar, count).ToArray(), data, $"{buffer.type}");
        }
    }
    [TestMethod]
    [DataRow(1)]
    [DataRow(16)]
    [DataRow(1024)]
    [DataRow(4096)]
    public void WriteMultipleCharData(int count)
    {
        const char WriteChar = 'a';
        foreach (var buffer in CreateAllBuffers()) using (buffer)
        {
            buffer.Append(WriteChar, count);
            var data = buffer.Data;

            Assert.AreEqual(data.Length, buffer.Length, $"{buffer.type}");
            Assert.That.AreAll(WriteChar, data, $"{buffer.type} | {{0}}");
        }
    }
    [TestMethod]
    [DynamicData(nameof(BufferStringTestDatas), DynamicDataDisplayName = nameof(StringDatasDisplayName))]
    public void WriteSpanData(string data)
    {
        foreach (var buffer in CreateAllBuffers()) using (buffer)
        {
            buffer.Append(data);
            Assert.AreEqual(data.Length, buffer.Length, $"{buffer.type}");
            Assert.AreEqual(data, new string(buffer.Data), $"{buffer.type}");
        }
    }
    [TestMethod]
    [DynamicData(nameof(LiteBufferStringTestDatas), DynamicDataDisplayName = nameof(StringDatasDisplayName))]
    public void WriteToReservedSpanData(string data)
    {
        foreach (var buffer in CreateAllBuffers()) using (buffer)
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
    [DynamicData(nameof(BufferStringTestDatas), DynamicDataDisplayName = nameof(StringDatasDisplayName))]
    public void WriteStreamReaderData(string data)
    {
        Encoding enc = Encoding.UTF8;
        byte[] u8Bytes = enc.GetBytes(data);
        foreach (var buffer in CreateAllBuffers()) using (buffer)
        {
            using (new StopwatchScope($"{buffer.type}"))
            {
                using MemoryStream ms = new(u8Bytes, false);
                using StreamReader sr = new(ms, enc, false);

                buffer.Append(sr);
                Assert.AreEqual(data.Length, buffer.Length, $"{buffer.type}");
                Assert.AreEqual(data, new string(buffer.Data), $"{buffer.type}");
            }
        }
    }
    [TestMethod]
    [DataRow(1)]
    [DataRow(16)]
    [DataRow(1024)]
    [DataRow(4096)]
    public void ClearData(int dataLength)
    {
        foreach (var buffer in CreateAllBuffers()) using (buffer)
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
    static void AssertCapacityLessThan(int capacity, SJBuffer buffer, string? message = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        switch (buffer.type)
        {
            // > ArrayPool does not return / represent exact capacity. It must be less than or equal
            case SJBuffer.Type.PooledCharArray:
                Assert.IsLessThanOrEqualTo(capacity, buffer.Capacity, message ?? $"{buffer.type} | Capacity must match or be greater");
                break;
            default:
                Assert.IsLessThan(capacity, buffer.Capacity, message ?? $"{buffer.type} | Capacity must match");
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
        foreach (var buffer in CreateAllBuffers(capacity: capacity, maxCapacity: -1)) using (buffer)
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

        foreach (var buffer in CreateAllBuffers(capacity: startCapacity, maxCapacity: -1)) using (buffer)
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

        foreach (var buffer in CreateAllBuffers(capacity: startCapacity, maxCapacity: -1)) using (buffer)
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
    [DataRow(2, 1)]
    [DataRow(4, 1)]
    [DataRow(4, 3)]
    [DataRow(16, 1)]
    [DataRow(16, 15)]
    [DataRow(64, 1)]
    [DataRow(64, 63)]
    public void ExceedingMaxCapacityThrows(int count, int max)
    {
        if (count <= max) throw new ArgumentException("Count must be larger than max", nameof(count));

        // Create with invalid size
        foreach (var (t, buffer) in TryCreateBuffersWithTypes(capacity: count, maxCapacity: max))
        {
            Assert.IsFalse(buffer.IsOk, $"{t} | Must have error (!IsOk)");
            Assert.IsTrue(buffer.GetError(out var err), $"{t} | Must have error (GetError)");
            Assert.IsInstanceOfType<ArgumentException>(err, $"{t} | Error must be ArgumentException");
        }
        foreach (var buffer in CreateAllBuffers(capacity: max, maxCapacity: max)) using (buffer)
        {
            // PooledCharArray doesn't allocate the exact requested capacity
            // (it can be > max), but maxCapacity must be respected
            Assert.Throws<ArgumentException>(() => buffer.Append('a', count), $"{buffer.type}");
        }
    }

    [TestMethod]
    [DynamicData(nameof(LiteBufferStringTestDatas), DynamicDataDisplayName = nameof(StringDatasDisplayName))]
    public void Clear(string data)
    {
        foreach (var buffer in CreateAllBuffers()) using (buffer)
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
    [DynamicData(nameof(LiteBufferStringTestDatas), DynamicDataDisplayName = nameof(StringDatasDisplayName))]
    public void CopyTo(string data)
    {
        foreach (var buffer in CreateAllBuffers()) using (buffer)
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
    [DynamicData(nameof(LiteBufferStringTestDatas), DynamicDataDisplayName = nameof(StringDatasDisplayName))]
    public void TryCopyTo(string data)
    {
        foreach (var buffer in CreateAllBuffers()) using (buffer)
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
    static void TestLengthWith(SJBuffer buffer, string data)
    {
        // Data
        buffer.Append(data);
        buffer.Length = 1;    // Must be truncated to the last char, or resize
        Assert.AreEqual(data.At(0, '\0'), buffer[0], $"{buffer.type} | [0]");
        Assert.AreEqual(data.At(0, '\0'), buffer.Data[0], $"{buffer.type} | Data[0]");

        buffer.Length = 32;   // Growing must reset the cache. Also sets to '\0'
        Assert.AreEqual(data.At(0, '\0'), buffer[0], $"{buffer.type} | [0]");
        Assert.AreEqual(data.At(0, '\0'), buffer.Data[0], $"{buffer.type} | Data[0]");
        Assert.That.AreAll('\0', buffer.Data[1..], $"{buffer.type} | [1..] {{0}}");

        // Indexer
        const char Home = '\u2302'; // Home
        buffer[1] = Home;           // Home
        // Indexing buffer directly does not use the cache..
        Assert.AreEqual(Home, buffer.Data[1], "Home");
    }
    [TestMethod]
    [DynamicData(nameof(BufferStringTestDatas), DynamicDataDisplayName = nameof(StringDatasDisplayName))]
    public void Length(string data)
    {
        foreach (var buffer in CreateAllBuffers()) using (buffer)
        {
            TestLengthWith(buffer, data);
        }
    }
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
            // Try from / not from StringBuilder
            foreach (var sb in new StringBuilder?[] { null, new() })
            {
                using SJBuffer buffer = sb != null ?
                    SJBuffer.FromBuilder(sb, pooledSbCache: pooledCache) :
                    SJBuffer.Builder(pooledSbCache: pooledCache);
                TestLengthWith(buffer, data);
            }
        }
    }
    [TestMethod]
    [DataRow(false, DisplayName = "No pooled cache (allocated)")]
    [DataRow(true, DisplayName = "Pooled cache")]
    public void StringBuilderWithLength(bool pooledCache)
    {
        foreach (var data in BufferStringTestDatas.Select(v => v[0]))
        {
            if (string.IsNullOrEmpty(data)) continue; // Does not work because we reduce the length.

            var sb = new StringBuilder().Append(data);
            using SJBuffer buffer = SJBuffer.FromBuilder(sb, pooledSbCache: pooledCache);
            Assert.That.AreEqual(sb.ToString(), buffer.Data);

            // Must update the buffer, even though the buffer is unaware :(
            buffer.Length--;
            Assert.That.AreEqual(sb.ToString(), buffer.Data);
        }
    }

    [TestMethod]
    [DataRow(TestData.AZaz09)]
    [DataRow(TestData.JsonData1)]
    [DataRow(TestData.DataEmojis)]
    [DataRow(TestData.JsonDataStringContent)]
    public void Indexer(string d)
    {
        foreach (var buffer in CreateAllBuffers()) using (buffer)
        {
            // get
            buffer.Append(d);
            for (int i = 0; i < d.Length; i++)
            {
                Assert.AreEqual(d[i], buffer[i], $"{buffer.type} | at {i}");
            }
            buffer.Clear();

            // set
            buffer.Length = d.Length;
            for (int i = 0; i < d.Length; i++) buffer[i] = d[i];

            // OOB
            Assert.Throws<ArgumentOutOfRangeException>(() => buffer[-1]);
            Assert.Throws<ArgumentOutOfRangeException>(() => buffer[buffer.Length]);
        }
    }

    // General check to see whether if it throws or not on different buffer states.
    [TestMethod]
    public void TestToString()
    {
        const string Data = "Hello world!";
        foreach (var buffer in CreateAllBuffers()) using (buffer)
        {
            buffer.Append(Data);
            Assert.IsNotNull(buffer.ToString(), "Ideally, buffer.ToString shouldn't return null.");
        }
    }
    [TestMethod]
    [DataRow(0.9f, DisplayName = "Most excess (90%)")]
    [DataRow(0.5f, DisplayName = "Half excess (50%)")]
    [DataRow(0f, DisplayName = "No excess (0%)")]
    [DataRow(1f, DisplayName = "All excess (100%)")]
    [DataRow(-12442f, DisplayName = "No excess, out of range (-0%)")]
    [DataRow(34343f, DisplayName = "All excess, out of range (+100%)")]
    [DataRow(float.NaN, DisplayName = "NaN (0%, Math ops return 0)")]
    public void TrimExcess(float percent)
    {
        const string Data = "Hello world!";
        const int StartingCapacity = 512;   // Should be much larger than Data
        foreach (var buffer in CreateAllBuffers(capacity: StartingCapacity)) using (buffer)
        {
            // !! : It likely isn't guaranteed that the excess size formula could stay the same
            //      Deterministic output is only expected for 0% and 100% (incl. out of range)
            buffer.Append(Data);
            int oldCapacity = buffer.Capacity;
            buffer.TrimExcess(percent);
            if (percent >= 1f)
            {
                AssertCapacity(Data.Length, buffer, $"{buffer.type} | Must equal to exact length if trimming"); // Must equal
            }
            else if (percent <= 0f || float.IsNaN(percent))
            {
                // Must not modify capacity. Also applies to pooled.
                Assert.AreEqual(oldCapacity, buffer.Capacity, $"{buffer.type} | Must not modify capacity if no trim.");
            }
            else
            {
                AssertCapacityLessThan(oldCapacity, buffer, $"{buffer.type} | Must shrink capacity to some extent (pooled values exempt)");
            }
        }
    }
    [TestMethod]
    public void TypeMatches()
    {
        // Test whether if they have valid type
        foreach (var (type, buffer) in CreateBuffersWithTypes()) using (buffer)
        {
            Assert.AreEqual(type, buffer.type);
        }
    }
    [TestMethod]
    public void VersionDoesNotIncrementAfter()
    {
        Action<SJBuffer>[] notModifies = [
            // Resizing _does_ move any borrowed span, but does not update ver.
            static (b) => b.Capacity = 4,
            static (b) => b.CopyTo(new char[b.Length]),
            static (b) => b.TryCopyTo(new char[b.Length]),
            static (b) => _ = b.Data,
            static (b) => b.EnsureCapacity(b.Capacity + 1),
            static (b) => _ = b.GetHashCode(),
            static (b) => _ = b.Length,
            static (b) => _ = b.MaxCapacity,
            static (b) => _ = b.SB,
            static (b) => _ = b.Sliceable,
            static (b) => _ = b[0],       // Has length prerequiste
            static (b) => b.TrimExcess(), // Resizing
            static (b) => _ = b.type,
            static (b) => _ = b.Version
        ];

        foreach (var buffer in CreateAllBuffers()) using (buffer)
        {
            buffer.Length = 1;            // Fullfill the length prerequiste.
            for (int i = 0; i < notModifies.Length; i++)
            {
                Action<SJBuffer> notModify = notModifies[i];
                int ver = buffer.Version;
                notModify(buffer);
                Assert.AreEqual(ver, buffer.Version, $"Version must not change at action '{i + 1}'");
            }
        }
    }
    [TestMethod]
    public void VersionIncrementsAfter()
    {
        // TODO : Add empty write tests. Shouldn't modify version.
        Action<SJBuffer>[] modifies = [
            static (b) => b.Append('\0'),
            static (b) => b.Append('\0', 4),
            static (b) => b.Append("0"),
            static (b) => {
                using var ms = new MemoryStream();
                ms.Write("waow utf8"u8);
                ms.Flush();
                ms.Position = 0;

                using var sr = new StreamReader(ms);
                b.Append(sr);
            },
            static (b) => { if (b.Sliceable) { b.AppendSpan(1, true); } else { b.Append('\0'); } },
            // Resizing _does_ move any borrowed span, but does not update ver.
            // // static (b) => b.Capacity = 4,
            static (b) => b.Clear(),
            static (b) => b.Length = 8,
            static (b) => b[0] = '0',   // Has a length prerequiste.
        ];

        foreach (var buffer in CreateAllBuffers()) using (buffer)
        {
            buffer.Length = 1;          // Fullfill the length prerequiste.
            for (int i = 0; i < modifies.Length; i++)
            {
                Action<SJBuffer> modify = modifies[i];
                int ver = buffer.Version;
                modify(buffer);
                Assert.IsGreaterThan(ver, buffer.Version, $"Version must increment at action '{i + 1}'");
            }
        }
    }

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
            static (b) => b.Clear(),
            static (b) => b.CopyTo([]),
            static (b) => b.TryCopyTo([]),
            static (b) => _ = b.Data,
            static (b) => b.EnsureCapacity(4),
            static (b) => b.Length = 1, // Read only length/capacity after dispose does not throw and returns -1
            static (b) => _ = b[0],     // Indexers do require a length. But they throw the dispose error first
            static (b) => b[0] = '\0',
            static (b) => b.ToString(),
            static (b) => b.TrimExcess(),
        ];

        foreach (var buffer in CreateAllBuffers())
        {
            buffer.Dispose();

            for (int i = 0; i < throws.Length; i++)
            {
                Action<SJBuffer> @throw = throws[i];
                Assert.Throws<InvalidOperationException>(
                    () => @throw(buffer),
                    $"Action at '{i + 1}' did not throw the expected exception."
                );
            }
        }
    }

    [TestMethod]
    public void DoesNotThrowAfterDispose()
    {
        // Add any method / property that doesn't throw after dispose
        // ! : Parameters must be valid
        Action<SJBuffer>[] notThrows = [
            static (b) => _ = b.Capacity,
            static (b) => _ = b.Length,
            static (b) => _ = b.MaxCapacity,
            static (b) => _ = b.SB,
            static (b) => _ = b.Sliceable,
            static (b) => _ = b.type,   // is a field, so it never throws
            static (b) => _ = b.Version
        ];

        foreach (var buffer in CreateAllBuffers())
        {
            buffer.Length = 1;
            buffer.Dispose();

            for (int i = 0; i < notThrows.Length; i++)
            {
                notThrows[i](buffer);
            }
        }
    }
}

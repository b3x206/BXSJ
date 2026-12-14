using System.Reflection;

namespace BX.SJ.Tests;

[TestClass]
public sealed class ReadOnlyBufferUnitTests
{
    // This class is noticeably simpler, although has more footguns
    private static IEnumerable<SJReadOnlyBuffer> CreateAllBuffers(string? data, out SJBuffer parent)
    {
        parent = SJBuffer.Allocated(data?.Length ?? 0); // Use the one without any disposable resource
        parent.Append(data);

        return [
            // All of these are valid ones
            new SJReadOnlyBuffer(data),          // Does not throw on null
            new SJReadOnlyBuffer(data?.AsMemory() ?? Memory<char>.Empty, true),
            new SJReadOnlyBuffer(data?.AsMemory() ?? Memory<char>.Empty, false),
            new SJReadOnlyBuffer(data is null ? null : [.. data], true),
            new SJReadOnlyBuffer(data is null ? null : [.. data], false),

            new SJReadOnlyBuffer(parent, false), // Throws on null
            new SJReadOnlyBuffer(parent, true),
        ];
    }
    [TestMethod]
    public void CreateFromInvalid()
    {
        // Add any special invalid constructor tests
        Assert.Throws<ArgumentNullException>(() => new SJReadOnlyBuffer((SJBuffer?)null, false));
        Assert.Throws<ArgumentNullException>(() => new SJReadOnlyBuffer((SJBuffer?)null, true));
    }
    private static IEnumerable<SJReadOnlyBuffer> CreateAllBuffers(string? data) => CreateAllBuffers(data, out _);

    public static IEnumerable<string[]> BufferStringTestDatas
    {
        get
        {
            foreach (var lb in LiteBufferStringTestDatas) yield return lb;
            foreach (var s in TestData.BxsjDatas) yield return s;
            foreach (var s in TestData.JsonDatas) { if (!ReferenceEquals(s, TestData.JsonData1)) yield return s; }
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
            yield return [TestData.JsonData1];
            yield return [TestData.EscapeContent];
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
    [DynamicData(nameof(BufferStringTestDatas), DynamicDataDisplayName = nameof(StringDatasDisplayName))]
    public void ReadData(string data)
    {
        foreach (SJReadOnlyBuffer buffer in CreateAllBuffers(data))
        {
            Assert.That.AreEqual(data, buffer.Data, $"{buffer.type} | {{0}}");
        }

        Assert.IsEmpty(new SJReadOnlyBuffer().Data);
    }

    [TestMethod]
    [DynamicData(nameof(LiteBufferStringTestDatas), DynamicDataDisplayName = nameof(StringDatasDisplayName))]
    public void IsValidPostDispose(string data)
    {
        foreach (SJReadOnlyBuffer buffer in CreateAllBuffers(data, out var p))
        {
            switch (buffer.type)
            {
                default:
                    Assert.IsTrue(buffer.IsValid, $"{buffer.type}");
                    break;

                // Copied buffer is evaluated and is not a reference.
                // Disposing underlying buffer makes it invalid
                case SJReadOnlyBuffer.Type.Buffer:
                    p.Dispose();
                    Assert.IsFalse(buffer.IsValid, $"{buffer.type}");
                    break;
                // It does not make Copy buffer invalid
                case SJReadOnlyBuffer.Type.CopiedBuffer:
                    p.Dispose();
                    Assert.IsTrue(buffer.IsValid, $"{buffer.type}");
                    break;
            }
        }

        // Creating invalid buffer is invalid
        Assert.IsFalse(new SJReadOnlyBuffer().IsValid);
        Assert.IsFalse(default(SJReadOnlyBuffer).IsValid);
    }

    [TestMethod]
    [DataRow("", true)]
    [DataRow(null, true)]
    [DataRow("   ", false)]
    public void IsEmpty(string? data, bool isEmpty)
    {
        foreach (var buffer in CreateAllBuffers(data))
        {
            Assert.AreEqual(isEmpty, buffer.IsEmpty, $"{buffer.type}");
        }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(null)]
    [DataRow("A")]
    [DataRow("Hello world!")]
    public void Mutable(string data)
    {
        foreach (var buffer in CreateAllBuffers(data))
        {
            switch (buffer.type)
            {
                default:
                case SJReadOnlyBuffer.Type.None:
                case SJReadOnlyBuffer.Type.String:
                case SJReadOnlyBuffer.Type.CopiedCharArray:
                case SJReadOnlyBuffer.Type.CopiedBuffer:
                case SJReadOnlyBuffer.Type.CopiedMemory:
                    Assert.IsFalse(buffer.Mutable, $"{buffer.type}");
                    break;
                case SJReadOnlyBuffer.Type.CharArray:
                case SJReadOnlyBuffer.Type.Buffer:
                case SJReadOnlyBuffer.Type.Memory:
                    Assert.IsTrue(buffer.Mutable, $"{buffer.type}");
                    break;
            }
        }
    }
    [TestMethod]
    [DataRow("")]
    [DataRow(null)]
    [DataRow("A")]
    [DataRow("Hello world!")]
    public void Version(string? data)
    {
        // Only tracked in Buffer backed version, rest should return a constant value
        foreach (var buffer in Enumerable.Concat(CreateAllBuffers(data, out var parentBuf), [new SJReadOnlyBuffer()]))
        {
            switch (buffer.type)
            {
                // Invalid types must be 0, as they are immutable
                default:
                case SJReadOnlyBuffer.Type.None:
                    Assert.AreEqual(0, buffer.Version);
                    break;

                // Immutable. Version value can be anything as long as it's constant.
                case SJReadOnlyBuffer.Type.String:
                    Assert.AreEqual(new SJReadOnlyBuffer(data).Version, buffer.Version, $"{buffer.type}");
                    break;
                case SJReadOnlyBuffer.Type.CopiedCharArray:
                    Assert.AreEqual(new SJReadOnlyBuffer(data is null ? null : [.. data], true).Version, buffer.Version, $"{buffer.type}");
                    break;
                case SJReadOnlyBuffer.Type.CopiedBuffer:
                    {
                        var b = SJBuffer.Allocated();
                        b.Append(data);         // Modify this buffer's version
                        parentBuf.Append(data); // Modify parent if it's potentially being referred into
                        Assert.AreEqual(new SJReadOnlyBuffer(b, true).Version, buffer.Version, $"{buffer.type}");
                        break;
                    }
                case SJReadOnlyBuffer.Type.CopiedMemory:
                    Assert.AreEqual(new SJReadOnlyBuffer(data?.AsMemory() ?? Memory<char>.Empty, true).Version, buffer.Version, $"{buffer.type}");
                    break;

                // Mutable :shrug:
                case SJReadOnlyBuffer.Type.CharArray:
                    Assert.AreEqual(new SJReadOnlyBuffer(data is null ? null : [.. data], false).Version, buffer.Version, $"{buffer.type}");
                    break;
                case SJReadOnlyBuffer.Type.Buffer:
                    {
                        // Parent's version is tested. Only test this reference
                        int v = parentBuf.Version;
                        parentBuf.Append(data);
                        Assert.IsGreaterThan(v, buffer.Version, $"{buffer.type}");
                        break;
                    }
                case SJReadOnlyBuffer.Type.Memory:
                    Assert.AreEqual(new SJReadOnlyBuffer(data?.AsMemory() ?? Memory<char>.Empty, false).Version, buffer.Version, $"{buffer.type}");
                    break;
            }
        }
    }

    [TestMethod]
    [DynamicData(nameof(BufferStringTestDatas), DynamicDataDisplayName = nameof(StringDatasDisplayName))]
    public void Length(string? data)
    {
        foreach (SJReadOnlyBuffer buffer in CreateAllBuffers(data, out var parentBuf))
        {
            Assert.AreEqual(data?.Length ?? 0, buffer.Length);
            switch (buffer.type)
            {
                // Referenced buffer is affected
                case SJReadOnlyBuffer.Type.Buffer:
                    parentBuf.Append('a');
                    Assert.AreEqual((data?.Length ?? 0) + 1, buffer.Length, $"{buffer.type}");
                    break;

                // Copied buffer must be unaffected
                case SJReadOnlyBuffer.Type.CopiedBuffer:
                    parentBuf.Append('a');
                    Assert.AreEqual((data?.Length ?? 0), buffer.Length, $"{buffer.type}");
                    break;
            }
        }
    }

    [TestMethod]
    [DataRow("a")]
    [DataRow("aaaaaaaaaaaaaaaaaa")]
    [DataRow(TestData.AZaz09)]
    public void Slice(string data)
    {
        ArgumentException.ThrowIfNullOrEmpty(data);
        foreach (SJReadOnlyBuffer buffer in CreateAllBuffers(data, out var parentBuf))
        {
            // Basic slices
            Assert.That.AreEqual(data, buffer.Slice(0), $"{buffer.type} | {{0}}");
            Assert.That.AreEqual([], buffer.Slice(buffer.Length), $"{buffer.type} | {{0}}");
            Assert.That.AreEqual(
                data is null ? [] : data.AsSpan(buffer.Length / 2),
                buffer.Slice(buffer.Length / 2), $"{buffer.type} | {{0}}"
            );
            Assert.That.AreEqual(
                data is null ? [] : data.AsSpan(buffer.Length / 2, 1),
                buffer.Slice(buffer.Length / 2, 1), $"{buffer.type} | {{0}}"
            );

            // Invalid slices (must throw)
            Assert.Throws<ArgumentOutOfRangeException>(() => buffer.Slice(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => buffer.Slice(buffer.Length + 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => buffer.Slice(0, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => buffer.Slice(0, buffer.Length + 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => buffer.Slice(-1, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => buffer.Slice(buffer.Length, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => buffer.Slice(1, buffer.Length));
        }
    }

    [TestMethod]
    [DynamicData(nameof(LiteBufferStringTestDatas), DynamicDataDisplayName = nameof(StringDatasDisplayName))]
    public void Equals(string? data)
    {
        foreach (var buffer in CreateAllBuffers(data))
        {
            Assert.IsTrue(buffer.Equals(buffer), $"{buffer.type}");
            foreach (var other in CreateAllBuffers("\0"))
            {
                // string.Empty is interned, so use '\0' in the buffer
                Assert.IsFalse(buffer.Equals(other), $"{buffer.type}");
            }
        }
    }
}

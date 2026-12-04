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

    [TestMethod]
    public void Test()
    {
        const string Data = "Hello world!";
        foreach (var buffer in CreateAllBufferTypes()) using (buffer)
        {
            buffer.Append(Data);
            Assert.AreEqual(Data, new string(buffer.Data));
        }
    }
}

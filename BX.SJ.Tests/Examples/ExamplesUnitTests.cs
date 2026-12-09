using static BX.SJ.Tests.TestData;
using BX.SJ.Examples;

namespace BX.SJ.Tests.Examples;

[TestClass]
public sealed class ExamplesUnitTests
{
    public static IEnumerable<string[]> TestDataProcessors => [
        [JsonData1],
        [JsonData2],
        [JsonDataFireSpam],
        [JsonDataDiscard],
        [JsonDataNull],
        [JsonDataNumber],
        [JsonDataBoolFalse],
        [JsonDataBoolTrue],
        [JsonDataString],
        [DataEmpty],
    ];
    public static IEnumerable<string[]> JscTestDataProcessors => [
        [BxsjCommentData],
    ];

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void TestReader()
    {
        Reader.TMain([]);
    }
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void TestReaderJSC()
    {
        ReaderJSC.TMain([]);
    }
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void TestReaderEx()
    {
        ReaderEx.TMain([]);
    }
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DynamicData(nameof(TestDataProcessors))]
    public void TestPrinter(string data)
    {
        if (string.IsNullOrEmpty(data))
        {
            Printer.TMain([AppDomain.CurrentDomain.FriendlyName]);
        }
        else
        {
            Printer.TMain([AppDomain.CurrentDomain.FriendlyName, data]);
        }
    }
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void TestWriter()
    {
        Writer.TMain([]);
    }
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void TestWriterEx()
    {
        WriterEx.TMain([]);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DynamicData(nameof(TestDataProcessors))]
    public void TestTreeFrom(string data)
    {
        if (string.IsNullOrEmpty(data))
        {
            return;
        }

        var reader = new SJReader() { ThrowOnError = true };
        reader.SetData(data);
        var tree = SJTree.FromJSON(reader);

        Console.WriteLine($"Parsed Tree : {tree}");
    }
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DynamicData(nameof(TestDataProcessors))]
    public void TestTreeTo(string data)
    {
        if (string.IsNullOrEmpty(data))
        {
            return;
        }

        var reader = new SJReader() { ThrowOnError = true };
        reader.SetData(data);
        var tree = SJTree.FromJSON(reader);

        Console.WriteLine($"Tree as JSON : {SJTree.ToJSON(tree)}");
    }
}

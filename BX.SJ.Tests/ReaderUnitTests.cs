using static BX.SJ.Tests.TestData;
using static BX.SJ.Tests.ReaderTester;
using System.Text;
using System.Reflection;
using System.Globalization;
using System.Runtime.InteropServices;

namespace BX.SJ.Tests;

/// <summary>
/// Base unit tests for a <see cref="SJReader"/> that must pass.
/// </summary>
/// <typeparam name="TReader">Data reader type for the target <see cref="SJReader"/>.</typeparam>
[TestClass]
public sealed class ReaderUnitTests
{
    // -- Config
    // ! : This technically _also_ tests buffer.
    //     Latest version will just do this:
    static SJReader FromString(string data) => new SJReader().SetData(data);
    static SJReader FromStream(Stream data, Encoding? enc)
    {
        using var sr = new StreamReader(data, enc);
        return new SJReader().SetData(sr.ReadToEnd());
    }
    static SJReader FromStringWithEncoding(string data, Encoding enc)
    {
        var ms = new MemoryStream(enc.GetBytes(data));
        return FromStream(ms, enc);
    }

    private static string CreateMaxRecursiveString(string tks, int maxDepth)
    {
        if (string.IsNullOrEmpty(tks))
        {
            throw new ArgumentException($"'{nameof(tks)}' cannot be null or empty.", nameof(tks));
        }
        if (tks.Length != 2)
        {
            throw new ArgumentException($"'{nameof(tks)}' must exactly have two characters, one for opening and one for closing.", nameof(tks));
        }

        if (tks[0] == '{')
        {
            // keys are needed for nesting object, with the exception of the last object
            // {"a":{"a":...
            return string.Concat(tks[0],
                string.Join("", Enumerable.Repeat($"\"a\":{tks[0]}", maxDepth)),
                string.Join("", Enumerable.Repeat(tks[1], maxDepth + 1))
            );
        }
        else
        {
            // [[[...
            return string.Concat(
                string.Join("", Enumerable.Repeat(tks[0], maxDepth + 1)),
                string.Join("", Enumerable.Repeat(tks[1], maxDepth + 1))
            );
        }
    }
    [ThreadStatic]
    private static Random? r;
    private static string CreateWithNEntries(SJType type, int count, int entryLength = 4)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(entryLength);

        r ??= new Random();
        // Using SJWriter here would assume that SJWriter works.
        // Just create with a StringBuilder.
        const int GapSize = 1;
        List<char> chars = new(2 + (count * (GapSize + (type switch
        {
            SJType.Object => entryLength * 2 + 6, // "el":"el",
            SJType.Array => entryLength + 3,      // "el",
            _ => int.MinValue
        }))));
        switch (type)
        {
            default: throw new ArgumentException($"Invalid type {type}, must be Object or Array", nameof(type));
            case SJType.Object:
                {
                    Span<char> entries = entryLength <= 64 ? stackalloc char[entryLength * 2] : new char[entryLength * 2];
                    chars.Add('{');
                    for (int i = 0; i < count; i++)
                    {
                        r.GetItems(AZaz09, entries);

                        chars.Add('"');
                        chars.AddRange(entries[..entryLength]);
                        chars.Add('"');
                        chars.Add(':');
                        chars.Add('"');
                        chars.AddRange(entries[entryLength..]);
                        chars.Add('"');
                        if (i < (count - 1))
                        {
                            chars.Add(',');
                            for (int j = 0; j < GapSize; j++) chars.Add(' ');
                        }
                    }
                    chars.Add('}');
                    break;
                }
            case SJType.Array:
                {
                    Span<char> entries = entryLength <= 128 ? stackalloc char[entryLength] : new char[entryLength];
                    chars.Add('[');
                    for (int i = 0; i < count; i++)
                    {
                        r.GetItems(AZaz09, entries);

                        chars.Add('"');
                        chars.AddRange(entries);
                        chars.Add('"');
                        if (i < (count - 1))
                        {
                            chars.Add(',');
                            for (int j = 0; j < GapSize; j++) chars.Add(' ');
                        }
                    }
                    chars.Add(']');
                    break;

                }
        }

        // Won't be modified / have any other reference, so it's safe (+ new string ALWAYS copies)
        return new string(CollectionsMarshal.AsSpan(chars));
    }

    // - Processors
    /// <summary>
    /// Processors for the encoding parameter in the tests.
    /// Only unicode compatible encodings are allowed, even though theoretically SJ can work fine with just ascii.
    /// <br>This is because the test tests emojis and other stuff.</br>
    /// </summary>
    public static IEnumerable<Encoding[]> EncodedStringProcessors =>
        [[Encoding.UTF8], [Encoding.Unicode], [Encoding.BigEndianUnicode], [Encoding.UTF32]];
    public static string GetEncodedTestName(MethodInfo info, object[] data)
    {
        var data0 = data[0];
        if (ReferenceEquals(data0, Encoding.Unicode))
        {
            return $"{info.Name}_UnicodeEncoding";
        }
        if (ReferenceEquals(data0, Encoding.BigEndianUnicode))
        {
            return $"{info.Name}_BigEndianUnicodeEncoding";
        }
        return $"{info.Name}_{data0}";
    }

    // - Tests
    // SJReader
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DynamicData(nameof(JsonRootDatas), typeof(TestData))]
    public void RootLiterals(string data, string _) =>
        // Since the empty builder for the sample code is simple but matching, it must equal.
        Assert.AreEqual(data, ReadWithTokens(FromString(data)).ToString());
    [TestMethod]
    [DynamicData(nameof(JsonRootDatas), typeof(TestData))]
    public void RootLiteralsAsSpan(string data, string expected)
    {
        var r = new SJReader();
        Assert.That.AreEqual(expected, r.Read(data).TrySlice("")); // Object and Array roots cannot be sliced
    }

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DynamicData(nameof(JsonTruncatedRootDatas), typeof(TestData))]
    public void TruncatedRootLiterals(string data)
    {
        Assert.That.HasError(() =>
        {
            var r = FromString(data);
            ReadWithTokens(r, throwError: false);
            return r;
        });
        Assert.Throws<SJReader.ReaderException>(() => ReadWithTokens(FromString(data)));
    }
    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("    ")]
    [DataRow("    \t\r\n\v")]
    [Timeout(TestTimeouts.Short)]
    public void EmptyOrWhitespace(string data)
    {
        // No except
        Assert.That.HasError(() =>
        {
            var r = FromString(data);
            ReadWithTokens(r, throwError: false);
            return r;
        });
        // Except
        Assert.Throws<SJReader.ReaderException>(() => ReadWithTokens(FromString(data), throwError: true));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DynamicData(nameof(BxsjRootDatas), typeof(TestData))]
    public void BXSJRootLiterals(string data, string expected) =>
        Assert.AreEqual(expected, ReadBXSJ(FromString(data)).ToString());
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DynamicData(nameof(BxsjTruncatedRootDatas), typeof(TestData))]
    public void TruncatedBXSJRootLiterals(string data)
    {
        Assert.That.HasError(() =>
        {
            var r = FromString(data);
            ReadWithTokens(r, throwError: false);
            return r;
        });
        Assert.Throws<SJReader.ReaderException>(() => ReadWithTokens(FromString(data)));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DynamicData(nameof(JsonRootDatas), typeof(TestData))]
    public void RootWithComments(string data, string _)
    {
        const string ContentLeft = "// This is a comment!";
        const string ContentRight1 = "// Dear god..";
        const string ContentRight2 = "/* There's more! No. */";
        string CommentLeft = $"{ContentLeft}" + Environment.NewLine;
        string CommentRight = $"{ContentRight1}" + Environment.NewLine + $"{ContentRight2}";

        Assert.AreEqual(data, ReadJSCWithTokens(FromString(data), jsc: true).ToString());
        // One with valid formatting and one that the reader outputs.
        string readerData = $"{CommentLeft}{data}{CommentRight}";
        Assert.AreEqual(readerData, ReadJSCWithTokens(FromString(readerData), jsc: true).ToString());
    }
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DynamicData(nameof(JsonRootDatas), typeof(TestData))]
    public void RootWithTypes(string data, string _)
    {
        Assert.AreEqual(data, ReadBXSJWithTokens(FromString(data)).ToString());
        foreach (string type in BxsjTypeDatas.Select(v => v[0]))
        {
            string readerData = $"{type}{data}"; // Read with tokens ignores whitespace
            Console.WriteLine($"Expected : {readerData}");

            string result = ReadBXSJWithTokens(FromString(readerData)).ToString();
            Assert.AreEqual(readerData, result);
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DynamicData(nameof(JsonDatas), typeof(TestData))]
    public void JsonDatas(string d) => ReadWithTokens(FromString(d));
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DynamicData(nameof(InvalidJsonDatas), typeof(TestData))]
    public void InvalidJsonDatas(string d)
    {
        Assert.That.HasError(() =>
        {
            var r = FromString(d);
            ReadWithTokens(r, throwError: false);
            return r;
        });
        Assert.Throws<SJReader.ReaderException>(() => ReadWithTokens(FromString(d)));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DynamicData(nameof(BxsjDatas), typeof(TestData))]
    public void BXSJDatas(string d) => ReadBXSJWithTokens(FromString(d));
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DynamicData(nameof(InvalidBxsjDatas), typeof(TestData))]
    public void InvalidBXSJDatas(string d)
    {
        Assert.That.HasError(() =>
        {
            var r = FromString(d);
            ReadBXSJWithTokens(r, throwError: false);
            return r;
        });
        Assert.Throws<SJReader.ReaderException>(() => ReadBXSJWithTokens(FromString(d)));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Mid)]
    [DynamicData(nameof(EncodedStringProcessors), DynamicDataDisplayName = nameof(GetEncodedTestName))]
    public void EmojiSpam(Encoding enc)
    {
        SJReader reader = FromStringWithEncoding(JsonDataFireSpam, enc);
        var root = reader.Read();
        Assert.AreEqual(SJType.Object, root.i.type, $"Expected root to be object, it is instead this : {root.i}");
        while (reader.IterateObject(root, out SJReader.Value k, out SJReader.Value v))
        {
            Assert.AreEqual(FireSpamKey, new string(k.Slice()), "Keys must be equal");
            Assert.AreEqual(SJType.Key, k.i.type);
            Assert.AreEqual(FireSpamValue, new string(v.Slice()), "Values must be equal");
            Assert.AreEqual(SJType.String, v.i.type);
        }
    }
    [TestMethod]
    [Timeout(TestTimeouts.Mid)]
    [DynamicData(nameof(EncodedStringProcessors), DynamicDataDisplayName = nameof(GetEncodedTestName))]
    public void EmojiSpamLiteral(Encoding enc)
    {
        // Buffered readers / writers (such as stream based ones) can struggle with this with invalidly truncated read from the resources with other encodings.
        // As of 4.x, this test is irrelevant. But it will stay :shrug:
        SJReader reader = FromStringWithEncoding($"\"{DataEmojiSpam}\"", enc);
        var root = reader.Read();
        Assert.AreEqual(SJType.String, root.i.type);
        Assert.IsTrue(root.Slice().SequenceEqual(DataEmojiSpam), "Sliced value must equal the string inside the literal.");
    }

    // Tricky conditions on the comma/colon state / Stacking
    [TestMethod]
    [DataRow("[]", SJConstants.MaxDepth - 1)]
    [DataRow("{}", SJConstants.MaxDepth - 1)]
    [Timeout(TestTimeouts.Short)]
    public void ValidDepth(string tks, int depth) => ReadWithTokens(FromString(CreateMaxRecursiveString(tks, depth)));
    [TestMethod]
    [DataRow("[]", SJConstants.MaxDepth)]
    [DataRow("{}", SJConstants.MaxDepth)]
    [Timeout(TestTimeouts.Short)]
    public void InvalidDepth(string tks, int depth)
    {
        Assert.That.HasError(() =>
        {
            var r = FromString(CreateMaxRecursiveString(tks, depth));
            ReadWithTokens(r, throwError: false);  // Must unwind the stack correctly.
            return r;
        });
        Assert.Throws<SJReader.ReaderException>(() => ReadWithTokens(FromString(CreateMaxRecursiveString(tks, depth))));
    }
    [TestMethod]
    [DataRow(@"[""hello"" 1 2 3 4 5]")]
    [DataRow(@"{""hello"": 124 ""world!"": ""world: yo"" ""look"": ""no comma! waow bradar please JSON code make no mistakes""}")]
    [DataRow(@"{""hello"" 124, ""gurt"" ""yo"", ""yogurt"" ""yes""}")]
    public void CommaColonState(string data)
    {
        Assert.That.HasError(() =>
        {
            var r = FromString(data);
            ReadWithTokens(r, throwError: false);
            return r;
        });
        Assert.Throws<SJReader.ReaderException>(() => ReadWithTokens(FromString(data)));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DataRow(@"{ ""numbers"": {
""normal"": 123124.214124,
""nNormal"": -123124.214124,
""hex"": 0xDEADBEEF,
""sci"": 1e+17,
""octal"": 0o22447,
""binary"": 0b11010011101,
""notVeryValidButAccepted"": 01oo3o5x070e0e00
}}")]
    public void AcceptedNumbers(string s) => ReadWithTokens(FromString(s));

    // Invalid Json with settings
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DataRow(@"{ ""a"": ""b"", ""c"": [""d"", ""e"", true, false, 23, { ""c"": false, },], ""ss"": true, }")]
    public void TrailingCommas(string s)
    {
        var r = new SJReader().SetData(s);
        r.allowTrailingComma = true;
        ReadWithTokens(r);
    }
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DataRow(@"{ ""a"": ""b"", 1235: [""d"", ""e"", true, false, 23, { null: false, true: true }], 0x3589: true }")]
    public void OtherKeyTypes(string s)
    {
        SJReader r = new SJReader().SetData(s);
        r.allowOtherKeyTypes = true;
        ReadWithTokens(r);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DataRow(@"{ ""a"": ""b"", 1235: [""d"", ""e"", true, false, 23, { null: false, true: true, },], 0x3589: true, }")]
    public void AllTolerance(string s)
    {
        SJReader r = new SJReader().SetData(s);
        r.allowTrailingComma = true;
        r.allowOtherKeyTypes = true;
        ReadWithTokens(r);
    }

    // BXSJ
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DataRow(@"{ ""key"" /* inline */ : ""value"" }")]
    [DataRow(@"{ ""key"" : /* inline */ ""value"" }")]
    [DataRow(@"{ ""key"" : ""value"" /* trailing */ , ""key2"": ""value2"" }")]
    [DataRow(@"[ 1, 2, 3 /* trailing array */, 4, 5]")]
    [DataRow(@"[ 1, 2, 3 /* trailing array */]")]
    public void TrickyComments(string data) => ReadJSCWithTokens(FromString(data), jsc: true);

    // Validation
    [TestMethod]
    public void PickInvalidBuffer()
    {
        var bufferless = new SJReader() { ThrowOnError = false };
        bufferless.Read();
        Assert.That.HasError(bufferless);
        bufferless.Reset();

        bufferless.ThrowOnError = true;
        Assert.Throws<SJReader.ReaderException>(() => bufferless.Read());
    }
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void ResetRetainsData()
    {
        // Validate whether if JsonData1 is loaded correctly.
        SJReader reader = new SJReader().SetData(JsonData1);
        ReadWithTokens(reader);
        // Position is off by one if all chars are exhausted, which is generally the case.
        Assert.AreEqual(JsonData1.Length, reader.S.current);

        // Read again with test
        reader.Reset();
        ReadWithTokens(reader);
        Assert.AreEqual(JsonData1.Length, reader.S.current);
    }
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DynamicData(nameof(BxsjValidatedDatas), typeof(TestData))]
    public void StateValidatedData(string s)
    {
        // Validator fetches any value entry that is contained on the target type through reflection.
        static bool AssertValidation(SJReader reader, SJReader.Value v)
        {
            Assert.AreEqual(SJType.Comment, v.i.type);

            const string start = "assert=";
            const string sep = "=";
            const string stackable = "top.";
            const char asSep = '&';

            // RegExp's are to make it more understandable and are not 100% accurate.
            // Pass 1:
            // @"(.+)\s*&\s*"g
            ReadOnlySpan<char> comment = v.Slice();
            int assertionsCount = comment.Count(asSep) + 1;
            Span<Range> slices = assertionsCount > 16 ? new Range[assertionsCount] : stackalloc Range[assertionsCount];
            comment.Split(slices, asSep, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

            // Pass 2:
            //   ├─ Declaration
            //   │          ├─ Use State's State.Stacked top
            //   │          │     ├─ Name of the field
            //   │          │     │        ├─ Value expected from it's ToString
            // @"(assert=\s*(top.)?([^=]+)=(.*))"g
            bool anyAssertions = false;
            foreach (Range slice in slices)
            {
                ReadOnlySpan<char> s = comment[slice];
                if (!s.StartsWith(start)) continue; // Not an assertion
                s = s[start.Length..];
                anyAssertions = true;

                int sepIdx = s.IndexOf(sep);
                ReadOnlySpan<char> sMemberName = s[..sepIdx];
                int stackedIndex = sMemberName.IndexOf(stackable);

                Type type = typeof(SJReader.State);
                object state = reader.S;

                switch (stackedIndex)
                {
                    // Must be prefix, but is ignored if not..
                    case 0:
                        sMemberName = sMemberName[stackable.Length..];
                        type = typeof(SJReader.State.Stacked);
                        state = reader.S.stack.PeekValue();
                        break;
                }

                string memberName = new(sMemberName.Trim());
                ReadOnlySpan<char> value = s[(sepIdx + sep.Length)..].Trim();

                // We can compare ToString representation (invariant one)
                CultureInfo prevCulture = CultureInfo.CurrentCulture;
                try
                {
                    CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                    const BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                    do
                    {
                        var f = type.GetField(memberName, bf);
                        if (f is not null)
                        {
                            Assert.That.AreEqual(value, f.GetValue(state)?.ToString());
                            break;
                        }
                        var p = type.GetProperty(memberName, bf);
                        if (p is not null)
                        {
                            Assert.That.AreEqual(value, p.GetValue(state)?.ToString());
                            break;
                        }

                        string fieldsAndProperties = "";
                        try
                        {
                            var members = type.GetMembers(bf);
                            fieldsAndProperties = string.Join(", ",
                                members
                                    .Where(v => v is FieldInfo)
                                    .Select(v => $"{(v as FieldInfo)?.FieldType} {v.Name}")
                                .Concat(
                                members
                                    .Where(v => v is PropertyInfo)
                                    .Select(v => $"{(v as PropertyInfo)?.PropertyType} {v.Name}"))
                            );
                        }
                        catch
                        {
                            fieldsAndProperties = "";
                        }

                        Assert.Fail(@$"Field or Property to assert '{memberName}' does not exist on type '{type}'
Fields + Properties available : {fieldsAndProperties}");
                        return false;
                    }
                    while (false);
                }
                finally
                {
                    CultureInfo.CurrentCulture = prevCulture;
                }
            }
            return anyAssertions;
        }

        var r = FromString(s);
        r.allowComments = true;

        ReadWithHandler(r, (self, v) =>
        {
            if (v.i.type == SJType.Comment)
            {
                if (!AssertValidation(self, v)) Console.WriteLine($"Comment with content <{v.Slice()}> does not have an assertion.");
            }
            return true;
        });
    }
    [TestMethod]
    [DataRow(1)]
    [DataRow(16)]
    [DataRow(64)]
    public void LengthLimits(int limit)
    {
        // This will test all limits
        var reader = new SJReader();
        static void TestWith(SJReader reader, IEnumerable<string> datas)
        {
            foreach (string data in datas)
            {
                reader.ThrowOnError = false;
                // Reader itself recurses into any structure to validate it while discarding the value.
                while (!reader.S.ended) reader.Read(data);
                Assert.That.HasError(reader);
                reader.Reset();

                reader.ThrowOnError = true;
                Assert.Throws<SJReader.ReaderException>(() => { while (!reader.S.ended) reader.Read(data); });
                reader.Reset();
            }

            reader.Reset();
        }

        try
        {
            // comment length only includes the inner comment data, not the comment tokens.
            reader.allowComments = true;
            reader.maxCommentLength = limit;
            TestWith(reader, [
                $"//{new string('A', limit + 1)}",
                $"/*{new string('A', limit + 1)}*/"
            ]);
        }
        finally
        {
            reader.allowComments = false;
            reader.maxCommentLength = 0;
        }
        try
        {
            // includes anything whitespace
            reader.maxConsecutiveWhitespaces = limit;
            IEnumerable<string> datas =
                // Prefix
                JsonRootDatas.Select(v => $"{new string(' ', limit + 1)}{v}").Concat(
                // Postfix
                JsonRootDatas.Select(v => $"{v}{new string(' ', limit + 1)}")
            );
            TestWith(reader, datas);
        }
        finally
        {
            reader.maxConsecutiveWhitespaces = 0;
        }
        try
        {
            reader.maxEntryCount = limit;

            TestWith(reader, [
                CreateWithNEntries(SJType.Array, limit + 1),
                CreateWithNEntries(SJType.Object, limit + 1)
            ]);
        }
        finally
        {
            reader.maxEntryCount = 0;
        }
        try
        {
            reader.maxDataLength = limit;
            reader.allowTypes = true;

            // Root datas
            string[] datas = [
                // SJType.Number
                new string('1', limit + 1),
                // SJType.String
                $"\"{new string('a', limit + 1)}\"", // Key is equalivent to this
                // Literals are not subject to limit.
                // Object and Array are subject to other limit.
                // SJType.Type
                $"({new string('a', limit + 1)})null",
                $"(\"{new string('a', limit + 1)}\")null",
            ];

            TestWith(reader, datas);
        }
        finally
        {
            reader.maxDataLength = 0;
            reader.allowTypes = false;
        }
    }
    [TestMethod]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    [DataRow(int.MaxValue - 1)]
    public void StartingFromInvalid(int from)
    {
        var reader = new SJReader(JsonData1) { ThrowOnError = false };

        reader.S.current = from;
        while (!reader.S.ended) reader.Read();
        Assert.That.HasError(reader);
        reader.Reset();

        reader.ThrowOnError = true;
        reader.S.current = from;
        Assert.Throws<SJReader.ReaderException>(() => { while (!reader.S.ended) reader.Read(); });
        reader.Reset();
    }
    [TestMethod]
    public void ModifyBufferWhileReading()
    {
        using var buffer = SJBuffer.Pooled();
        buffer.Append(JsonData1);

        var reader = new SJReader(buffer) { ThrowOnError = false };
        reader.Read();
        buffer.Append(' ');

        reader.Read();
        Assert.That.HasError(reader);
        reader.Reset();

        reader.ThrowOnError = true;
        reader.Read();
        buffer.Append(' ');
        Assert.Throws<SJReader.ReaderException>(() => reader.Read());
    }

    // Reader no longer disposes
    //[TestMethod]
    //[Timeout(TestTimeouts.Short)]
    //[DataRow(1)]
    //[DataRow(4)]
    //public void DisposeTimes(int n)
    //{
    //    // Disposing multiple times shouldn't error.
    //    SJReader reader = new SJReader().SetData(JsonData1);
    //    Read(reader);
    //    for (int i = 0; i < n; i++) reader.Dispose();
    //}
    //[TestMethod]
    //[Timeout(TestTimeouts.Short)]
    //public void AfterDispose()
    //{
    //    // Data itself is also disposable, but it's assumed that it has all the resources freed up.
    //    SJReader reader = new SJReader().SetData(JsonData1);
    //    Action<SJReader>[] acts = [
    //        // Anything that must throw is here (since Action does not match these methods exactly this is done)
    //        static (r) => r.Read(),
    //        static (r) => r.Reset(),
    //        (r) => { r.PushState(); },
    //        (r) => { r.PopState(); },
    //        static (r) => r.SetData(null), // Will throw InvalidOperationException when disposed
    //    ];
    //    SJReader.BufferValue lastValue = default;
    //    Action<SJReader.Value>[] valActs = [
    //        static (v) => v.Slice(),
    //        static (v) => { if (!v.TrySlice(out _)) throw new InvalidOperationException(); },
    //    ];

    //    // JsonData1 should have more than 4 elements
    //    ReadWithHandler(reader, (r, v) =>
    //    {
    //        lastValue = v.ToBufferValue();
    //        return r.S.readValueCount <= 4;
    //    });
    //    reader.Dispose();

    //    // SJReader
    //    for (int i = 0; i < acts.Length; i++)
    //    {
    //        Action<SJReader> mustThrow = acts[i];
    //        Assert.Throws<InvalidOperationException>(() => mustThrow(reader), $"Action {i + 1} does not throw InvalidOperationException on disposed reader.");
    //    }
    //    // SJReader.Value
    //    for (int i = 0; i < valActs.Length; i++)
    //    {
    //        Action<SJReader.Value> mustThrow = valActs[i];
    //        Assert.Throws<InvalidOperationException>(() => mustThrow(lastValue.ToValue()), $"Action for Value {i + 1} does not throw InvalidOperationException on disposed reader.");
    //    }
    //    for (int i = 0; i < valActs.Length; i++)
    //    {
    //        Action<SJReader.Value> mustThrow = valActs[i];
    //        Assert.Throws<InvalidOperationException>(() => mustThrow(default), $"Action for Value {i + 1} does not throw InvalidOperationException on disposed reader.");
    //    }
    //}

    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void ResetClearsState()
    {
        static void ValidateResetState(SJReader r)
        {
            Assert.That.IsNullOrEmpty(r.Error, "Error state must reset on Reset");
            Assert.AreEqual(0, r.S.current, "Reader position must be zero after reset");
            Assert.AreEqual(0, r.S.depth, "Reader depth must be zero after reset");
            Assert.AreEqual(0U, r.S.readValueCount, "Total value count must be zero after reset");
            Assert.AreEqual(SJReader.Expect.None, r.S.expect, "Reader expectation must be none for root");
            Assert.IsFalse(r.S.ended, "Reader finish state must be false");
            Assert.IsFalse(r.S.HasStackValues, "Reader must not have any stack values after reset");
        }

        SJReader reader = new SJReader().SetData(JsonDataInvalid);
        ReadWithTokens(reader, throwError: false);
        reader.S.expect = SJReader.Expect.Key;      // The invalid state may not set this.

        reader.Reset();
        ValidateResetState(reader);
    }

    // Other functionality
    // Stacking
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void StateStacking()
    {
        const int PushOn = 1, PopOn = 2;
        const string TestData = $@"{{
    ""a"": true,
    ""b"": [1, 2, 3, 4, {{ ""test"": true }}],
    ""c"": false
}}";

        var r = FromString(TestData);
        string? expectedKey = null;

        // Pop after second key entry and expect second key again.
        var v = r.Read();
        Assert.AreEqual(SJType.Object, v.i.type);

        for (int i = 0; i < PopOn && r.IterateObject(v, out var ok, out var ov); i++)
        {
            if (i == PushOn)
            {
                Assert.AreEqual(0, r.StateCount, "Expected no state to exist");
                Assert.AreEqual(0, r.PushState(), "Expected state to be pushed in 0");
                Assert.AreEqual(1, r.StateCount, "Expected one state to exist");
                // For the next iteration, we expect the next key.
                // (Could add PeekNextEntry [until certain type])
                r.DiscardUntil(v.i.depth);                    // Discards until End with same depth of v.
                expectedKey = new string(r.Read().Slice()); // IterateObject will get the last read key for the next iteration.
            }
            Console.WriteLine($"<{ok.TrySlice()}> = <{ov.TrySlice()}>");
        }

        Assert.AreEqual(1, r.StateCount);
        Assert.AreEqual(0, r.PopState());
        Assert.AreEqual(0, r.StateCount);

        // Iterate the rest of the objects
        for (int i = 0; r.IterateObject(v, out var ok, out var ov); i++)
        {
            if (i == 0) Assert.That.AreEqual(expectedKey, ok.Slice());
            Console.WriteLine($"<{ok.TrySlice()}> = <{ov.TrySlice()}>");
        }
    }
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void ScopedStateStacking()
    {
        const string TestData = @"[1, 2, 3, 4]";
        const string ErroredTestData = @"[1, 2, 3, asd, 4]";
        (string s, bool hasError)[] testList = [
            (TestData, false), (ErroredTestData, true)
        ];

        // Should reset to start
        var r = new SJReader()
        {
            ThrowOnError = false
        };
        // Pop regardless
        foreach (var (s, hasErr) in testList)
        {
            r.SetData(s);
            using (r.UseState())
            {
                while (!r.S.ended) r.Read();
                Assert.AreEqual(hasErr, r.HasError);
            }
            // Resetted
            Assert.That.NotHasError(r);
            Assert.IsFalse(r.S.ended);
        }
        // Pop if error
        foreach (var (s, hasErr) in testList)
        {
            r.SetData(s);
            using (r.UseState(true))
            {
                while (!r.S.ended) r.Read();
                Assert.AreEqual(hasErr, r.HasError);
            }

            Assert.That.NotHasError(r);          // Error one gets reset
            Assert.AreEqual(!hasErr, r.S.ended); // Non-error one ends
        }
    }
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DataRow(16)]
    [DataRow(SJConstants.MaxDepth)]
    public void MaxStateStacking(int count)
    {
        var r = FromString(CreateMaxRecursiveString("{}", count - 1));
        r.maxDepth = 0;
        r.maxStateCount = count;

        // Pop after second key entry and expect second key again.
        var root = r.Read();
        switch (root.i.type)
        {
            default:
                Assert.Fail($"Did not expect type {root.i.type}");
                return;

            // We realistically can't reach "End" now
            case SJType.Object:
                // Assuming parameter evaluation in C# is deterministic and is left to right (so that the StateCount is the previous value, which is the pushed index)
                // https://stackoverflow.com/a/7360045
                Assert.AreEqual(r.StateCount, r.PushState(), "");     // depth = 1
                while (r.IterateObject(root, out _, out var ov))
                {
                    Assert.AreEqual(r.StateCount, r.PushState(), "Expected push to be valid"); // depth = ..count
                    root = ov;                                                                 // to move into reading the next value

                    // Last object '{}' is ended immediately when IterateObject is called and
                    // the depth decrements then increments by one, so catch that by comparing the depth
                    // ... I told you, claude would have done comparatively less testing slop.
                    if (r.S.depth >= count) break;
                }
                break;
        }

        while (r.StateCount > 0)
        {
            // Off by one, this is because we start pushing state while inside the object.
            // Correct behaviour is that it should decrement, some object related semantics that has required me to make this test slop.
            int sc = r.StateCount;
            Assert.AreEqual(Math.Min(count, sc + 1), r.S.depth, "Depth does not match while popping.");
            Assert.AreEqual(sc - 1, r.PopState(), "Index does not match to the popped value id.");
        }
    }
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DataRow(1)]
    [DataRow(16)]
    [DataRow(SJConstants.MaxDepth)]
    public void InvalidStateStacking(int count)
    {
        var r = FromString("0");
        r.maxStateCount = count;

        // Stacking does not set error.
        for (int i = 0; i < count; i++) r.PushState();
        Assert.AreNotEqual(count, r.PushState(), "Expected to return an error value that isn't equal to the next expected value.");

        for (int i = 0; i < count; i++) r.PopState();
        Assert.AreNotEqual(0, r.PopState(), "Expected to return an error value that isn't equal to the next expected value.");
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("0")]
    [DataRow("[1, 2, 3]")]
    [DataRow(@"{""1"":1,""2"":2,""3"":3}")]
    public void RecursiveMethodsFailOnInvalidValue(string data)
    {
        var r = FromString(data);
        SJType[] vs = Enum.GetValues<SJType>();
        if (!string.IsNullOrEmpty(data)) r.Read();    // Prime the reader so that the root is whatever. This isn't required.

        // These methods do not throw, but return error values. They do not return any error cased Reader.
        SJReader.Value d = default;
        foreach (SJType t in vs.Where(v => v switch { SJType.Array => false, _ => true }))
        {
            d.i.type = t; // Do a little trickery
            Assert.IsFalse(r.IterateArray(d, out var err1));
            Assert.AreEqual(SJType.Error, err1.i.type);

            Assert.IsFalse(r.IterateArrayEntries(d, out var err2));
            Assert.AreEqual(SJType.Error, err2.i.type);
        }

        foreach (SJType t in vs.Where(v => v switch { SJType.Object => false, _ => true }))
        {
            d.i.type = t;
            Assert.IsFalse(r.IterateObject(d, out var err1, out var err2));
            Assert.AreEqual(SJType.Error, err1.i.type);
            Assert.AreEqual(SJType.Error, err2.i.type);

            Assert.IsFalse(r.IterateObjectEntries(d, out var err3));
            Assert.AreEqual(SJType.Error, err3.i.type);
        }

        // both array and object are valid for this one
        foreach (SJType t in vs.Where(v => v switch { SJType.Array or SJType.Object => false, _ => true }))
        {
            d.i.type = t;
            Assert.IsFalse(r.PeekEntryCount(d, out _, out _));
        }
    }

    // Peek + Peek comments / other entries
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    [DataRow(@"[]", null, 0, 0)]
    [DataRow(@"{}", null, 0, 0)]
    [DataRow(@"[1]", null, 1, 0)]
    [DataRow(@"{ ""1"":1 }", null, 1, 0)]
    [DataRow(@"[1, 2, 3]", null, 3, 0)]
    [DataRow(@"[1,{""v"":0,""o"":{}},3]", null, 3, 0)]
    [DataRow(@"[1,{""v"":0,""o"": /*m*/{""a"":24,""b"":[/* bla */],""c"":true/* blu */} }, 3, {}, {}, [[],[]]]", "m", 3, 1)]                      // Only first layer entries are peeked
    [DataRow(@"[1,{""v"":0,""o"": /*m*/{(KeyType)""a"":24,""b"":(Type)[/* bla */],""c"":(Bool)true/* blu */} }, 3, {}, {}, [[],[]]]", "m", 3, 4)] // ↑
    public void PeekEntryCount(string data, string marker, int values, int others)
    {
        // TODO : Test can be simplified
        var r = FromString(data);
        r.ThrowOnError = true;
        r.allowTypes = true;

        if (!string.IsNullOrEmpty(marker)) r.allowComments = true;

        bool validatedMarker = false;
        void Validate(SJReader.Value v)
        {
            switch (v.i.type)
            {
                case SJType.Comment:
                    break;
                case SJType.Array:
                case SJType.Object:
                    {
                        Assert.IsTrue(r.PeekEntryCount(v, out int vc, out int oc), "Peek must succeed on recursive root values.");
                        Assert.AreEqual(values, vc, "Value count mismatch, check arguments or code");
                        Assert.AreEqual(others, oc, "Others count mismatch, check arguments or code");

                        validatedMarker = true;
                        break;
                    }
                default:
                    {
                        Assert.IsFalse(r.PeekEntryCount(v, out int _, out int _), "Peek must fail on non recursive root values.");

                        validatedMarker = true;
                        break;
                    }
            }
        }
        // Should read the rest to ensure that the state was reset correctly after peek.
        void ReadWithMarker(SJReader r, SJReader.Value v, string m)
        {
            // Peek all elements if no marker.
            bool nextMarker = string.IsNullOrEmpty(m);

            switch (v.i.type)
            {
                default:
                case SJType.Error:
                    Assert.Fail($"Error or invalid type = '{v.i.type}'");
                    break;
                case SJType.End:
                    break;
                case SJType.Type:
                case SJType.Null:
                case SJType.String:
                case SJType.Number:
                case SJType.Key:
                case SJType.Bool:
                    if (!string.IsNullOrEmpty(m) && nextMarker && !validatedMarker)
                    {
                        Validate(v);
                        // nextMarker = false;
                    }
                    break;
                case SJType.Object:
                    if (nextMarker && !validatedMarker)
                    {
                        Validate(v);
                        nextMarker = false;
                    }
                    while (r.IterateObjectEntries(v, out var oe))
                    {
                        ReadWithMarker(r, oe, m);
                    }
                    break;
                case SJType.Array:
                    if (nextMarker && !validatedMarker)
                    {
                        Validate(v);
                        nextMarker = false;
                    }
                    while (r.IterateArrayEntries(v, out var ae))
                    {
                        ReadWithMarker(r, ae, m);
                    }
                    break;
                case SJType.Comment:
                    if (nextMarker || validatedMarker)
                    {
                        break;
                    }

                    if (v.Slice().Trim().SequenceEqual(m))
                    {
                        // Next value will be the one to validate. It must be recursive.
                        // nextMarker = true;
                    }
                    break;
            }
        }

        for (var v = r.Read(); !r.S.ended; v = r.Read())
        {
            if (v.i.type == SJType.Comment) continue; // Comments outside of the root value is ignored

            ReadWithMarker(r, v, marker);
        }
    }

    // Discarding
    static void TestDiscard(SJReader reader, string discardKey = JsonDataDiscardKey, bool throwOnError = true)
    {
        // Manual reading
        ArgumentNullException.ThrowIfNull(reader);
        reader.ThrowOnError = throwOnError;

        var root = reader.Read();
        while (reader.IterateObject(root, out SJReader.Value k, out SJReader.Value v))
        {
            if (k.Slice().Equals(discardKey, StringComparison.Ordinal))
            {
                Console.WriteLine($"Skipping very secret key '{k.Slice()}'");
                continue;
            }

            switch (v.i.type)
            {
                default:
                    Console.WriteLine($"{k.Slice()} : {v.Slice()}");
                    break;

                case SJType.Object:
                    Console.WriteLine($"{k.Slice()} :");
                    while (reader.IterateObject(v, out SJReader.Value k2, out SJReader.Value v2))
                    {
                        Console.WriteLine($"  {k2.Slice()} : {v2.Slice()}");
                    }
                    break;
                case SJType.Array:
                    Console.WriteLine($"{k.Slice()} :");
                    while (reader.IterateArray(v, out SJReader.Value av))
                    {
                        Console.WriteLine($"  {av.Slice()}");
                    }
                    break;
            }
        }
    }
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void Discard() => TestDiscard(new SJReader().SetData(JsonDataDiscard));
    [TestMethod]
    [Timeout(TestTimeouts.Short)]
    public void DiscardInvalid()
    {
        Assert.That.HasError(() =>
        {
            var r = new SJReader(JsonDataDiscardInvalid);
            TestDiscard(r, throwOnError: false);
            return r;
        });
        Assert.Throws<SJReader.ReaderException>(() => TestDiscard(new SJReader(JsonDataDiscardInvalid)));
    }

    // File tests
    public static readonly Encoding JsonFileEncoding = Encoding.UTF8;
    [TestMethod]
    [Timeout(TestTimeouts.Mid)]
    [DataRow(JsonFileValidName)]
    public void FromFile(string name) => ReadWithTokens(FromStream(LoadAsmFile(name), JsonFileEncoding));
    [TestMethod]
    [Timeout(TestTimeouts.Long)]
    [DataRow(JsonFileLargeName)]
    [DataRow(JsonFileLargeMinName)]
    public void FromVeryLargeFile(string name) => ReadWithTokens(FromStream(LoadAsmFile(name), JsonFileEncoding));
    [TestMethod]
    [Timeout(TestTimeouts.Mid)]
    [DataRow(JsonFileInvalidBinary)]
    [DataRow(JsonFileInvalidNoColon)]
    [DataRow(JsonFileInvalidUnterminated)]
    public void FromInvalidFile(string name)
    {
        // Most time loading in this case here is the stream.
        // So load once and reset (this assumes Reset() works)
        var r = FromStream(LoadAsmFile(name), JsonFileEncoding);
        ReadWithTokens(r, throwError: false);
        Assert.That.HasError(r);
        r.Reset();

        Assert.Throws<SJReader.ReaderException>(() => ReadWithTokens(r, true));
    }

    // SJReader.Value*
    public static IEnumerable<object[]> ValueTestDatas => [
        ["1234", SJType.Number],
        ["\"AAAAAA\"", SJType.String],
        ["/* hhh */", SJType.Comment],
        ["/* hhh */", SJType.Error],
    ];
    [TestMethod]
    [DynamicData(nameof(ValueTestDatas))]
    public void ValueInfoToOthers(string data, SJType type)
    {
        SJReader.ValueInfo vi = new()
        {
            depth = 0,
            type = type,
            start = 0,
            end = data.Length,
        };

        var bufferValue = vi.ToBufferValue(data);
        Assert.That.AreEqual(data, bufferValue.Slice());
        Assert.AreEqual(vi, bufferValue.i);
        Assert.AreEqual(data.Length, bufferValue.Length);

        var stdValue = vi.ToValue(data);
        Assert.That.AreEqual(data, stdValue.Slice());
        Assert.AreEqual(vi, stdValue.i);
        Assert.AreEqual(data.Length, bufferValue.Length);
    }
    [TestMethod]
    [DynamicData(nameof(ValueTestDatas))]
    public void BufferValueConversions(string data, SJType type)
    {
        SJReader.BufferValue bufValue1 = new(data)
        {
            i = new()
            {
                depth = 0,
                type = type,
                start = 0,
                end = data.Length,
            }
        };
        Assert.That.AreEqual(data, bufValue1.Slice());

        var stdValue = bufValue1.ToValue();
        Assert.IsTrue(stdValue.HasBuffer);
        Assert.That.AreEqual(data, stdValue.Slice());
        Assert.AreEqual(bufValue1.i, stdValue.i);

        var bufValue2 = stdValue.ToBufferValue();
        Assert.That.AreEqual(data, bufValue2.Slice());
        Assert.AreEqual(bufValue1.i, bufValue2.i);
    }
    [TestMethod]
    [DynamicData(nameof(ValueTestDatas))]
    public void StandardValueConversions(string data, SJType type)
    {
        bool[] hasBuffers = [true, false];
        foreach (bool hasBuffer in hasBuffers)
        {
            // TODO : This is sort of a footgun, you should specify ROBuffer to get None.
            SJReader.Value value = new(data, hasBuffer ? data : default(SJReadOnlyBuffer))
            {
                i = new()
                {
                    depth = 0,
                    type = type,
                    start = 0,
                    end = data.Length,
                }
            };
            Assert.That.AreEqual(data, value.Slice());

            Assert.AreEqual(hasBuffer, value.HasBuffer);
            if (hasBuffer)
            {
                var bv = value.ToBufferValue();
                Assert.That.AreEqual(data, bv.Slice());
                Assert.AreEqual(value.i, bv.i);
            }
            else
            {
                Assert.That.Throws<InvalidOperationException, SJReader.Value>(value, static v => v.ToBufferValue());
            }
        }
    }

    [TestMethod]
    [DynamicData(nameof(ValueTestDatas))]
    public void NegativeRangedDoesNotSlice(string data, SJType type)
    {
        SJReader.ValueInfo vi = new()
        {
            depth = 0,
            type = type,
            start = 1,
            end = 0,
        };

        const string Fallback = "<Invalid>";
        var bufferValue = vi.ToBufferValue(data);
        Assert.AreEqual(vi, bufferValue.i);
        Assert.Throws<InvalidOperationException>(() => bufferValue.Slice());
        Assert.That.AreEqual(Fallback, bufferValue.TrySlice(Fallback));
        Assert.IsFalse(bufferValue.TrySlice(out _));

        var stdValue = vi.ToSpanValue(data);
        Assert.AreEqual(vi, stdValue.i);
        Assert.That.Throws<InvalidOperationException, SJReader.Value>(stdValue, v => v.Slice());
        Assert.That.AreEqual(Fallback, stdValue.TrySlice(Fallback));
        Assert.IsFalse(stdValue.TrySlice(out _));
    }

    [TestMethod]
    [DynamicData(nameof(ValueTestDatas))]
    public void ValueToStringsConsistent(string data, SJType type)
    {
        // Eh. Joining DynamicData is possible (with another property).
        bool[] withPrevTypes = [true, false];
        SJTypeVariant[] variants = [SJTypeVariant.None, SJTypeVariant.MultiComment];

        foreach (bool withPrevType in withPrevTypes)
        {
            foreach (SJTypeVariant variant in variants)
            {
                SJReader.ValueInfo vi = new()
                {
                    depth = 0,
                    type = type,
                    start = 0,
                    end = data.Length,
                    prevType = withPrevType ? type : default,
                    variant = variant
                };

                // Preferably, ValueInfo.ToString should contain information
                string? viString = vi.ToString();
                Assert.That.IsNotNullOrEmpty(viString);

                Assert.AreEqual(viString, vi.ToBufferValue(data).ToString());
                // ↓ Not much difference, both correspond to the same type. One just has a buffer.
                Assert.AreEqual(viString, vi.ToSpanValue(data).ToString());
                Assert.AreEqual(viString, vi.ToValue(data).ToString());
            }
        }
    }
}

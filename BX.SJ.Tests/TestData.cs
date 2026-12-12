using System.Reflection;

namespace BX.SJ.Tests;

/// <summary>
/// Contains JSON data to test against.
/// </summary>
public static class TestData
{
    // JSON Data
    // - Root Data
    public const string
        // JSON compatible root data
        JsonDataStringContent = "Hello world!",
        JsonDataEmptyObject = @"{}", JsonDataEmptyArray = @"[]", JsonDataString = $@"""{JsonDataStringContent}""",
        JsonDataNumber = @"42.42", JsonDataBoolFalse = @"false", JsonDataBoolTrue = @"true", JsonDataNull = @"null",
        // Special Bxsj data
        BxsjDataType = $@"(HelloWorld)", BxsjDataRootStringType = $@"(""{JsonDataStringContent} () \"""")",
        BxsjDataSingleComment = $@"// {JsonDataStringContent}", BxsjDataNewlineSingleComment = $"// {JsonDataStringContent}\r\n",
        BxsjDataMultiComment = $@"/* {JsonDataStringContent} */",
        // Other
        DataEmpty = "";
    public static IEnumerable<string[]> JsonRootDatas => [
        // Data, ExpectedCapture (if not using the tokenized output that gives Bxsj-adjacent output)
        [JsonDataEmptyObject, ""], [JsonDataEmptyArray, ""],
        [JsonDataString, JsonDataStringContent], [JsonDataNumber, JsonDataNumber],
        [JsonDataBoolFalse, JsonDataBoolFalse], [JsonDataBoolTrue, JsonDataBoolTrue],
        [JsonDataNull, JsonDataNull]
    ];
    public static IEnumerable<string[]> JsonTruncatedRootDatas() => TestEx.CreateTruncatedStringData(
        JsonRootDatas.Where(v => v.Length > 0 && v[0] != JsonDataNumber),
        argc: 1
    );
    // Bxsj root data assumes all tolerances are allowed.
    public static IEnumerable<string[]> BxsjRootDatas => [
        // Data, ExpectedCapture
        [BxsjDataType, BxsjDataType.Trim('(', ')')], [BxsjDataRootStringType, BxsjDataRootStringType.Trim('(', ')').Trim()[1..^1]],
        [BxsjDataSingleComment, BxsjDataSingleComment.TrimStart('/').Trim()], [BxsjDataNewlineSingleComment, BxsjDataNewlineSingleComment.TrimStart('/').Trim()],
        [BxsjDataMultiComment, BxsjDataMultiComment.Trim('/', '*', ' ')],
    ];
    public static IEnumerable<string[]> BxsjTruncatedRootDatas() => TestEx.CreateTruncatedStringData(
        BxsjRootDatas.Where(v => v.Length > 0),
        argc: 1
    );
    public static IEnumerable<string[]> BxsjTypeDatas => [
        // Literals
        ["(Foo)"], ["(Bar)"], ["(Interesting_Type)"], [$"({AZaz09})"], ["(-_.=)"], ["(IsValid-Wow_Yep.ItReallyIs=Valid)"],
        // Strings
        ["(\"Spaces wow \")"], ["(\"String () wow\")"], ["(\"\\\"\\\"\\\" Quotes wow\")"], ["(\")(\\\"\\\"\\\"\")"],
        ["(\"🔥\")"], ["(\" <-- fire respect \")"], ["(\"\t\t\t\")"], ["(\"._-*0>£#$½{[]}\")"],
    ];

    // ---
    // String-only entries
    public const string AsciiUppercase = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    public const string AsciiLowercase = "abcdefghijklmnopqrstuvwxyz";
    public const string AsciiDigits = "0123456789";
    public const string HexDigits = "0123456789ABCDEFabcdef";
    public const string AZaz09 = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
    public const string DataEmojis = "🔴🟡🟢😭";
    // Creates 1MB of UTF-16 string. Quite wholesome.
    public static readonly string DataEmojiSpam = string.Concat(Enumerable.Repeat("🅱️🅱️🅱️🍄‍🍕🍕🍕🍄‍🍄‍🍕🍄‍🍕🍕🍕🍕🍄‍🍕🍄‍", 10240));
    public const string FireSpamKey = "YoThisDataIsFire";
    public static readonly string FireSpamValue = string.Concat(Enumerable.Repeat("🔥", 32768));
    public const string DepthMaxxKey = "depthMaxx";
    public const string ObjectTwisterKey = "objectTwister";
    public const string SciNumsKey = "sciNum";
    public const string JsonDataDiscardKey = "secretInfo";
    // - Escape Data
    public const string EscapeContent = "Quote: \", Backslash: \\, Tab: \t, Newline: \n, Pizza: \uD83C\uDF55, The 🅱 variant: \uD83C\uDD71\uFE0F";
    public const string InvalidEscapesData = "Oh wow, I'm escaping things I shouldn't! : \\a\\b\\c\\d\\e\\f\\g\\h\\i\\j\\k\\l\\m\\n\\o\\p\\q\\r\\s\\t\\u\\v\\w\\x\\y\\z\\A\\B\\C\\D\\E\\F\\G\\H\\I\\J\\K\\L\\M\\N\\O\\P\\Q\\R\\S\\T\\U\\V\\W\\X\\Y\\Z'";
    public const string EscapeInvalidTrailingBackslash = "Text 1 \\ Some text 2 \\ Third text \\";
    public const string EscapeInvalidSurrogate = "Hello!\uDF55\uD83C\uDD71\uD83C\uFE0F In C++, surrogate escape you!";
    public static readonly string EscapeContentAsciiSequence = string.Join("", Enumerable.Range(0, 255).Select(Convert.ToChar));
    public static readonly string EscapeContentEmojiTest = string.Join('\n', Enumerable.Range(0x2700, 0xBF).Select((v, i) =>
        string.Concat(char.ToString((char)v), ((i & 1) == 0) ? "ABCDEFGHIJKLMNOPQRSTUVWXYZ" : "abcdefghijklmnopqrstuvwxyz"))
    );
    public static IEnumerable<string[]> EscapeDatas => [
        [EscapeContent], [EscapeInvalidSurrogate], [EscapeContentAsciiSequence], [InvalidEscapesData]
    ];
    public static IEnumerable<string[]> TruncatedEscapeDatas => TestEx.CreateTruncatedStringData(EscapeDatas);
    public static IEnumerable<string[]> InvalidUnescapeDatas => [
        [InvalidEscapesData], [EscapeInvalidTrailingBackslash],
        ["Some text \\u🔥😂©️🟢"], ["\\uGHIJ"], ["\\uG012"], ["\\u0/12"], ["\\"],
    ];

    public const string JsonData1 = @"{
        ""num"":42,
        ""num2"":-42,
        ""t"":true,
        ""f"":false,
        ""n"":null,
        """":"""",
        ""foo"":[""bar"",""baz""],
        ""mango"":{""6"":7}
}";
    public const string JsonData2 = @"{
    ""numbers"": [0, -1, 1.23, 1.0e-5, 1000000],
    ""strings"": {
        ""basic"": ""Hello World"",
        ""escaped"": ""Quote: \"", Backslash: \\, Tab: \t, Newline: \n"",
        ""unicode_BMP"": ""Euro: \u20AC"",
        ""emoji_surrogate"": ""Pizza: \uD83C\uDF55"",
        ""emoji_with_variant"": ""The 🅱 variant: \uD83C\uDD71\uFE0F"",
        ""raw_emoji"": ""🍕"",
        ""non_ascii_literal"": ""你好, ¡Hola!, Grüße""
    },
    ""nesting"": [{
        ""depth_1"": [
            { ""depth_2"": ""We're deep now"" }
        ]
    }],
    ""logic"": [true, false, null],
    ""empty"": { ""obj"": {}, ""arr"": [] }
}";
    public static readonly string JsonDataFireSpam = $@"{{
    ""{FireSpamKey}"": ""{FireSpamValue}""
}}";
    public const string JsonDataDiscard = $@"{{
    ""userName"": ""gamer"",
    ""password"": ""password"",
    ""{JsonDataDiscardKey}"": {{
        ""cardNumber"": 1234123412341234,
        ""hondaCivic"": 676,
        ""expiry"": ""6/7"",
        ""valid"": false,
        ""transactions"": [{{ ""date"": 453461254869, ""id"": ""jorjor well"" }}, {{ ""date"": 0, ""id"": null }}]
    }},
    ""stats"": {{
        ""score"": 99999999999,
        ""moneysWasted"": ""9000.24 USD"",
        ""lifetime"": 12000,
        ""skill"": 21498124
    }},
    ""badAtThisGame"": true
}}";

    public const string BxsjCommentData = @"/* Let's start our ""invalid"" JSON journey! */
// Also some more lines.
{
        // I like annotating my JSON, but it gets deleted when it's serialized :(
        /* wen eta fix this? */
        ""Array"": [1,2,3,4,5,6,7,8, /* oops convenient comment */ 9,10,11],
        ""Objects"": /* OH NO */ { ""Yes"": true, ""No"": false, ""Empty??"": null, ""Whatever"": ""/* Not really a comment. */"" } // I like putting comments where inconvenient
} // Our line ends with */";
    // Validations available are anything inside S.
    // Flag syntax is not yet parsed beyond ToString, which is whitespace sensitive..
    public const string BxsjCommentDataWithValidations1 = $@"{{
    ""{DepthMaxxKey}"": [[[[[[[/* assert=depth=8 */]]]]]]],
    ""{ObjectTwisterKey}"": {{ ""[0]"": [{{}}, 8, [], {{}}, [], [], {{}}, [], {{ ""[0][8][0]"": [{{}}, [], [], []/* assert=top.count=4 */] }}], ""[1]"": 41 }},
    ""{SciNumsKey}"": [-24, 24, -24.24, 24.24, -1e+206, 1e+206, -1e-206, 1e+206]
}}";
    public const string BxsjCommentDataWithValidations2 = @"{
    ""DepthMaxx2"": {""a"":{""b"":{""c"":{""d"":{""e"":{""f"":{/* assert=depth=8 & assert=top.count=0 */}}}}}}},
    // Keys are not considered towards value count
    ""Hmm"": { ""[0]"": [{}, [], null, true, false, { ""[0][5][0]"": {
        ""xxccd"":                                     /* assert=top.count=0 */ {
            ""locate"": ""cu"", ""resultSchema"": {""found"": ""bool""}
        },                                                                          /* assert=top.count=1 */
        ""ahhh i'm turning into palm knee"":           /* assert=top.count=1 */ [], /* assert=top.count=2 */
        ""why am i so hell bent on not using claude"": /* assert=top.count=2 */ []  /* assert=top.count=3 */,
        ""ts why i stay unemployed xd"":               /* assert=top.count=3 */ []  /* assert=top.count=4 */
    }}, null, ""string"" ], ""[1]"": 41 },
    ""WeCouldTechnicallyQueryPrevValue"": [""mov %eax, 0xB0B"", ""mov %ebx, 0x2345678c"", ""int 0x80"", ""larp""]
}";

    public static IEnumerable<string[]> JsonDatas => [
        [JsonData1], [JsonData2], [JsonDataFireSpam], [JsonDataDiscard]
    ];
    public static IEnumerable<string[]> BxsjDatas => [
        [BxsjCommentData], [BxsjCommentDataWithValidations1]
    ];
    public static IEnumerable<string[]> BxsjValidatedDatas => [
        [BxsjCommentDataWithValidations1], [BxsjCommentDataWithValidations2]
    ];

    // Invalid
    public const string JsonDataInvalid = @"{
        ""num"": not,
        ""foo"": {""bar"", ""baz""],
        ""id]"":,[123]
// Are comments valid? No
}";
    public const string JsonDataInvalidStacking = @"{
    ""key"": { ""another key"": [{]}, ]
}";
    public const string JsonDataDiscardInvalid = $@"{{
    ""userName"": ""gamer"",
    ""password"": ""password"",
    ""{JsonDataDiscardKey}"": {{
        ""cardNumber"": 1234123412341234,
        ""hondaCivic"": 676,
        ""transactions"": [1.4, {{ 67984gjkdsngjkfhn ewrg,,jkhgku.jshf.h ""addawdws"" ,,:: // }}]
    }},
    ""stats"": {{
        ""score"": 99999999999,
        ""moneysWasted"": ""9000.24 USD"",
        ""lifetime"": 12000,
        ""skill"": 21498124
    }},
    ""badAtThisGame"": true
}}";

    public const string BxsjCommentDataInvalid = @"/* Let's start our invalid JSON journey! */
// Also some more lines.
{
        // I like annotating my JSON, but it gets deleted when it's serialized :(
        /* wen eta fix this?
} // Our line ends with */";

    public static IEnumerable<string[]> InvalidJsonDatas => [
        [JsonDataInvalid], [JsonDataInvalidStacking], [JsonDataDiscardInvalid]
    ];
    public static IEnumerable<string[]> InvalidBxsjDatas => [
        [BxsjCommentDataInvalid]
    ];

    /// <summary>
    /// Provides basic strings to use with <see cref="DynamicDataAttribute"/>.
    /// <br>Contains <see cref="string.Empty"/>.</br>
    /// </summary>
    public static IEnumerable<string[]> StringDatas => [
        [DataEmojiSpam], [DataEmojis], [FireSpamKey], [JsonData1], [DepthMaxxKey],
        [ObjectTwisterKey], [SciNumsKey], [JsonDataEmptyArray], [JsonDataBoolFalse],
        [JsonDataBoolTrue], [JsonDataNumber], [JsonDataNull], [DataEmpty], ["Hello. Your data will be shortly processed, \u0004 = Ö. Thank you for your patience. ✅"]
    ];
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

    // - File Data
    // * "valid.json" is from some random website.
    // * JSON data sets are from https://microsoftedge.github.io/Demos/json-dummy-data/
    // * These must be loaded from assembly now
    public const string JsonFileValidName = "valid.json",
        JsonFileLargeName = "5mb.json",
        JsonFileLargeMinName = "5mb.min.json",
        JsonFileInvalidUnterminated = "unterminated.json",
        JsonFileInvalidNoColon = "missing_colon.json",
        JsonFileInvalidBinary = "binary.json";
    public static Stream LoadAsmFile(string jsonFile)
    {
        var asm = typeof(TestData).Assembly;
        var stream = asm.GetManifestResourceStream(jsonFile);
        Assert.IsNotNull(stream, $"Failed to load embedded JSON file stream from assembly with name '{jsonFile}'");

        return stream;
    }
}

# BX.SJ

JSON **compatible** parser (lexer) + formatted writer for C#.

Loosely based on [sj.h](https://github.com/rxi/sj.h).

This branch (`devel`) is where development is done, before getting packed into "two files". Development of the repository is done by using `git worktree` on seperate directories. This branch can have incomplete code pushed into it, so use with caution! Only the `devel` commits that I tag are considered "completed".

## Notes

1. This will likely _never be_ a **"100% correct" parser**, also what it does with the data (outside of the JSON tokens) ultimately depends on what you read from the parsed chunks. <br>
  It also _may fail_ on correct or _may not fail_ on wrong sequences. **Use at your own risk.** <br>
  It has **non standard** extensions to the JSON, so it is happy with reading or writing non-standard data.

2.  "Stable" SJ releases are the ones that are tagged with semver. You will generally see major releases as I generally refactor things and don't backport bugfixes (if there are bugfixes). <br>
_(all tests pass, benchmarks are consistent, slightly worse or slightly improved and it doesn't regress too much)_ <br>

## TODO
* [X] ~~Exclusively~~ use `ReadOnlySpan<char>` for `SJReader`.
  * [X] Require `ReadOnlySpan<char>` for `Read()`
  * [X] Turn `SJReader.Value` into a `ref struct` containing reference to the written value
* [X] Add maximum contiguous token length to `SJReader` (for everything, capture size cannot exceed a certain size)
* [X] `SJReader` : Exclusively use provided `Span<char>` buffer (better if stored in the heap or using a shared buffer..) for `SJWriter`.
  * [X] If the `Span<char>` that is to be provided is a heap buffer, we can use `SetData` or a generic heap resource that is Span-like (`Memory<char>`, but that has low performance and could be non-contiguous).
  * [X] ~~OR Including the data source for every call isn't exactly a nice design. Perhaps `SJWriter` can have it's own "StringBuilder", or data is queued and must be flushed into the span..~~
* [ ] Unit tests for
  * [X] `SJBuffer` / `SJReadOnlyBuffer`
  * [ ] Span reading
  * [ ] `SJReader` variants
  * [X] ~~Span writing~~
## Examples

### Reader

Use the [`SJStringReader`](./SJ/SJStringReader.cs) class to get started.

```cs
// A basic object deserialization example, non-recursive.
using BX.SJ;
using System;
using System.Numerics;
using System.Globalization;

static Vector3 ReadVector3(SJReader reader, SJReader.Value root)
{
    Vector3 result = Vector3.Zero;

    // If the data schema is "known", you can just read like this:
    if (root.type != SJType.Object) throw new ArgumentException("Vector3 node type must be object", nameof(root));
    while (reader.IterateObject(root, out SJReader.Value key, out SJReader.Value value))
    {
        switch (char.ToLower(key.Slice()[0]))
        {
            // CultureInfo stuff is if your country seperates decimals with ',' instead of '.'
            case 'x': result.X = float.Parse(value.Slice(), CultureInfo.InvariantCulture); break;
            case 'y': result.Y = float.Parse(value.Slice(), CultureInfo.InvariantCulture); break;
            case 'z': result.Z = float.Parse(value.Slice(), CultureInfo.InvariantCulture); break;
            default: throw new Exception($"Invalid Vector3 key : {key}");
        }
    }
    return result;
}

const string data = @"{ ""x"": 42.0, ""y"": -42.0, ""z"": 0.0 }";
var reader = new SJReader(data);

for (SJReader.Value root = reader.Read(); !reader.S.ended; root = reader.Read())
{
    // Can conditionally skip the irrelevant values here if it exists.
    Console.WriteLine($"Saved Position : {ReadVector3(reader, root)}");
}
```
---

Unlike the original SJ, there is also a string escaping implementation if desired:

```cs
const string source = "Hello world! Back slash: \\, Quote: \"";
string escape = SJEscape.Escape(source);
string result = SJEscape.Unescape(escape); // Equalivent to "source"
Console.WriteLine($"Escaped: <{escape}>, Unescaped: <{result}>");
```

This is used as the default string escape for the Writer.

### Writer

Use the [`SJStringWriter`](SJ/SJStringWriter.cs) class to get started. This allows structured writing with validations.

```cs
using BX.SJ;
using System;
using System.Numerics;
using System.Globalization;

static Vector3 ReadVector3(SJReader reader, SJReader.Value root) { /*...*/ } // Copy the method from above Vector3 reader

// Serialize an arbitrary Vector3
var initialPosition = new Vector3(1f, 2f, 3f);
var position = initialPosition;

using var writer = new SJWriter(SJBuffer.Pooled()) // If you are borrowing from ArrayPool<char>, this is needed.
{
    // Enable pretty printing
    indentSize = 4,
};
using (writer.Object())
{
    writer.WriteKey("X").Write(position.X);
    writer.WriteKey("Y").Write(position.Y);
    writer.WriteKey("Z").Write(position.Z);
}

// Now deserialize it
position = Vector3.Zero;

SJBuffer buffer = writer.Data;
var reader = new SJReader(buffer);
position = ReadVector3(reader, reader.Read());

// Use ReadData to read the resulting string.
Console.WriteLine($"Saved Position : {data}, Read Position : {position}, Equals : {initialPosition == position}");
```

<!--
3.x is a minor, intermediate update with few changes.

## Migration 2.x -> 4.x
Note: 4.x simplifies and makes the library less extensible.
If extensibility is required, it is recommended to update to 3.0 instead. (will be RC and may have API breakage, I will try to fix those)

1. Classes are no longer extensible. This means you cannot inherit `SJReader`, `SJWriter` or any of `SJBuffer`.
2. All data is read through either `ReadOnlySpan<char>` `SJReadOnlyBuffer`. You must initialize your data like this:
```cs
var reader = new SJStringReader(@"[1, 2, 3]");     // ❌
var reader = new SJReader().SetData(@"[1, 2, 3]"); // ✅
// or new SJReader(@"[1, 2, 3]")
```
3. All data is written to `SJSpanWriter` (`Span<char>`) or `SJBuffer`. You must initialize your data like this:
```cs
// It is recommended to reuse the buffer instead of disposing it..
// By default, SJWriter won't reserve a buffer. You can use ArrayPool buffer like this:
using var writer = new SJWriter().SetData(SJBuffer.Pooled());
```
4. 4.x has a MIT license, compared to 2.0 and 3.x's unlicense.
-->

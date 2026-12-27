# C# strings

## UTF-8 literals

Use `u8` literals for byte data such as front-matter lines, headers, and
test payloads. A `u8` literal is a `ReadOnlySpan<byte>` over static data, so
it avoids both `Encoding.UTF8.GetBytes` and a heap array.

```csharp
ReadOnlySpan<byte> fence = "---\n"u8;
repository.Append (uuid, "alice", "raw bytes\n"u8);
```

## Raw and interpolated strings

Use raw string literals (`"""..."""`) for multi-line text, headers, and
expected file contents. They preserve newlines, quotes, and indentation
without escape noise. Use interpolated strings for values inside text, and
raw interpolated strings when the text also contains braces.

Prefer interpolation and raw literals over `+` concatenation: `+` chains
allocate intermediate strings and hide the shape of the result.

```csharp
string expected = $"omm://{repository_id}/s/{id}";
string front_matter = """
  ---
  id: 550e8400-e29b-41d4-a716-446655440000
  ---
  """;
```

## String and display representations

Use `StringComparison.Ordinal` for string comparisons and
`StringComparer.Ordinal` for maps, sets, and key lookup. This applies to
`Equals`, `StartsWith`, `EndsWith`, `Contains`, `IndexOf`, and other string
search APIs, including front-matter field names and other machine-format
keys. Match names exactly as written; do not fold case, and do not use
culture-sensitive comparisons. A span `SequenceEqual` check compares code
units directly and agrees with `Ordinal`. Format validation can still
require exact characters; for example, UUID parsing accepts lowercase hex
only.

`ToString` is for display, such as PowerShell output and debugging. Make it
human-readable and unambiguous for the type. Do not call `ToString` inside
the library or tests to produce paths, keys, wire formats, hashes, or
parseable values; provide an explicit formatting method for each
machine-readable form and parse through that contract. Do not parse a
`ToString` result.

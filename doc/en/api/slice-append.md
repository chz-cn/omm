# Slice append

English | [中文](../../zh/api/slice-append.md)

Namespace: `Omm.Slices`.

## SliceAppend

`: sbyte` enum describing how appended content is marked. `0` is unused
and means no append style.

- `None = 1` — appended content gets no marker suffix; the front matter
  name is `None`. Appended bytes end immediately after the content.
- `Divider = 2` — appended content is followed by the horizontal rule
  suffix `\n\n---`; the front matter name is `divider`.
- `Timestamp = 3` — appended content is followed by a suffix with a UTC
  quote line and a rule (`\n\n> <timestamp>\n\n---`); the front matter
  name is `timestamp`.

## SliceAppendText

`static class` that formats and parses append style names and suffixes.

- `const int MaxLength = 9` — maximum byte length of a style name
  (`timestamp` is 9 bytes).
- `const int MaxSuffixLength = 29` — maximum suffix length in bytes,
  `4 + Timestamp.Size + 5`.
- `static ReadOnlySpan<byte> Separator` — the `"\n\n"` bytes written
  before appended content.
- `static bool IsDefined (SliceAppend append)` — true only for `None`,
  `Divider`, and `Timestamp`; false for `default` (0) and unknown
  values.
- `static SliceAppend TryParse (ReadOnlySpan<byte> text)` — accepts
  exactly `None`, `divider`, or `timestamp` (case-sensitive UTF-8
  bytes) and returns the matching member; any other text, including
  empty input, returns `default` (0), not `SliceAppend.None`.
- `static int TryFormatTo (SliceAppend append, Span<byte> destination)`
  — writes the style name (`None`, `divider`, or `timestamp`) and
  returns its byte length, or `0` for an undefined value or a buffer
  shorter than the name.
- `static int TryFormatSuffix (SliceAppend append, DateTime timestamp,
  Span<byte> destination)` — writes the suffix for appended content.
  `None` writes nothing and returns `0` (success, not failure).
  `Divider` requires 5 bytes, writes `\n\n---`, and returns 5.
  `Timestamp` requires at least `MaxSuffixLength` bytes, writes
  `\n\n> `, the formatted `timestamp`, and `\n\n---`, and returns 29.
  Returns `0` on a short buffer, a default timestamp, or an undefined
  style; callers distinguish `None` by the `append` value.

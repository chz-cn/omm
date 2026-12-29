# YAML parser types

English | [中文](../../zh/api/yaml.md)

Namespace: `Omm.Yaml`.

Low-level incremental parser protocol types used by `Omm.Format` and
`Omm.Configuration`. They are public for building other byte-level
parsers; normal callers do not need them.

## LineRange

`readonly struct` for a half-open byte range.

- `LineRange (uint start, uint end)` — `start` is inclusive, `end` is
  exclusive; no validation is done.
- `uint Start { get; }`, `uint End { get; }` — the range ends.
- `bool IsEmpty { get; }` — true when `Start == End`.

## LineTracker

`struct` that tracks byte position and line starts while reading.

- `uint Position { get; }` — bytes consumed so far.
- `uint LineStart { get; }` — byte offset where the current line begins.
- `void Advance ()` — increments `Position` by one.
- `void StartNewLine ()` — marks the next `BeginLine` call as starting a
  new line.
- `void BeginLine ()` — when a line start is pending, sets `LineStart` to
  `Position` and clears the pending mark; otherwise does nothing.
- `LineRange LineRange (uint end_exclusive)` — returns
  `new LineRange (LineStart, end_exclusive)`.

## Utf8FeedStatus

`: sbyte` enum returned by `Utf8Decoder.Feed`.

- `Ascii = 1` — the byte was below `0x80` and completed a single-byte
  character; `codepoint` is the byte value.
- `Codepoint = 2` — the byte completed a multi-byte sequence; `codepoint`
  is the decoded scalar value.
- `NeedMore = 3` — the byte began or continued a valid but incomplete
  multi-byte sequence; no code point completed and `IsPending` is true.
- `Invalid = 4` — the byte is not valid at the current position
  (invalid lead, out-of-range continuation, overlong form, surrogate, or
  value above `U+10FFFF`); `codepoint` is 0.

## Utf8Decoder

`struct` that decodes UTF-8 bytes strictly into code points. It rejects
overlong forms, surrogates, invalid leads, and values above `U+10FFFF`.

- `bool IsPending { get; }` — true while a multi-byte sequence is
  incomplete.
- `static bool IsInvalidLead (byte value)` — true for bytes `0x80` to
  `0xC1` and `0xF5` to `0xFF`.
- `Utf8FeedStatus Feed (byte value, out int codepoint)` — consumes one
  byte and returns the decoder state. `codepoint` receives the decoded
  value on `Ascii` (`0x00` to `0x7F`) and `Codepoint`; it is 0 otherwise.
  An `Invalid` result does not reset an in-progress sequence; stop
  feeding and discard the input after `Invalid`.

## KeyFeedOutcome

`: sbyte` enum returned by `KeyParser.Feed`.

- `Continue = 1` — the key is incomplete; feed more units.
- `Complete = 2` — a non-empty key was completed by a mapping colon
  followed by a space or newline; that terminating space or newline is
  not part of the key.
- `BlankLine = 3` — a newline arrived while no key characters had been
  seen (leading spaces are ignored); the line is blank.
- `Malformed = 4` — the input is not a valid key: control characters,
  disallowed indicators or delimiters, a leading reserved indicator
  followed by whitespace, `#` after a space, an empty key before a colon,
  or a non-empty line without a mapping colon.

## KeyParser

`ref struct` that incrementally parses a YAML key up to its mapping
colon. The mapping colon is a `:` followed by a space or newline; a `:`
elsewhere is part of the key. Trailing spaces before the colon and
leading spaces are not part of the captured key.

- `KeyParser (Span<byte> capture)` — captures ASCII key bytes into
  `capture`. A key that contains a non-ASCII unit or exceeds the buffer
  is still parsed, but its bytes are not captured.
- `uint KeyLength { get; }` — number of key units parsed so far
  (Unicode scalar values fed to `Feed`).
- `void Reset ()` — resets the parser for the next key.
- `KeyFeedOutcome Feed (int unit)` — consumes one Unicode scalar value
  and returns the state after it.
- `bool TryGetKey (out ReadOnlySpan<byte> key)` — returns true with the
  captured ASCII key bytes when the key is non-empty, entirely ASCII,
  and fit in the capture buffer; otherwise returns false with a default
  span.

## ValueParser

`ref struct` that incrementally captures a YAML scalar value.

- `ValueParser (Span<byte> capture)` — captures ASCII value bytes into
  `capture`.
- `bool IsOverflowed { get; }` — true once the value contained a
  non-ASCII unit or exceeded the capture buffer; stays true until
  `Reset`.
- `ReadOnlySpan<byte> Value { get; }` — the captured bytes so far.
  Leading and trailing spaces are trimmed; internal spaces are kept.
  When `IsOverflowed` is true, `Value` may contain only the prefix that
  fit.
- `void Reset ()` — resets the parser for the next value.
- `bool Feed (int unit)` — consumes one character unit and returns true
  when `unit` is `\n` (end of line); returns false otherwise. A
  newline ends the line even after overflow.

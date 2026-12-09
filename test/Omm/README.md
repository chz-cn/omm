# Omm Tests

This test project checks the behavior of the Omm library.

Coverage follows the library types: each test file mirrors the library file
it covers, so `SessionWriter.cs` is tested by `SessionWriterTests.cs`.

Two supporting types make the tests independent:

- `MemoryRoot` creates a throwaway directory to act as the memory root and
  deletes it on dispose.
- Tests that exercise the configuration set the `OMM_CONFIG` environment
  variable, then restore its previous value in a `finally` block.

The reference implementation is a PowerShell module; behavior is compared
against it rather than invented. That means a session file written by these
tests is expected to match, byte for byte, the file that module writes for
the same sequence of operations.

## Test policy: no back doors

`InternalsVisibleTo` must not be added. Every behavior has to be reachable
through the public API.

This was not a formality. The first version had five wrapper types
(`SessionStore`, `SessionReader`, `SessionWriter`, `SessionEditor`,
`StatusReporter`) that each held one field and forwarded to the next. Tests
needed internals to check the file format, so `InternalsVisibleTo` was
added. Removing it forced the wrappers to be merged into `OmmSession`,
which is both a smaller surface and one less indirection per call. If a
test needs an internal type, the API is missing a seam.

## Working method: think first, ask when surprised

Read the surrounding code before changing it. A rule that looks like it
applies everywhere usually has an exception the existing code already
encodes.

Do not hard-code a value that the caller or the file should supply. A magic
string in a helper is a decision nobody can find later.

When something behaves differently from what you expected, say so instead of
compiling around it. Twice in this repository a "fix" was written before the
surprise was reported, and both times the fix was wrong:

- `Root` was converted to an auto-property to satisfy a Roslynator rule,
  which silently broke the `default` case and failed two tests.
- A case-insensitive section map was replaced with a span comparison before
  checking what the reference implementation did, which would have changed
  behavior rather than made it consistent.

Use the question tool when a change has two defensible answers and the code
does not decide between them. A formatting nit is not worth a question; a
semantic change to the on-disk format or the public API is.

## Working method: do not script edits

Batch string replacement with `pwsh` is how 94 compile errors were
introduced: `SessionStore store = new (...)` became `var store = new (...)`
after a blind `Replace`, and `new` lost its target type.

The `edit` tool fails loudly when text does not match. Use it for every
source change. Reserve `pwsh` for building, testing, formatting, and git.

Weaker but real: `Set-Content` also rewrites encoding and line endings,
while `edit` does not.

## Analyzer settings

`test/Omm/.editorconfig` relaxes `CA2007`, `CS1591`, `CA1515`, `IDE0045`,
and `IDE0046` for tests. Add a suppression there only for a test-specific
diagnostic; keep the comment explaining why.

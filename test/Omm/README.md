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

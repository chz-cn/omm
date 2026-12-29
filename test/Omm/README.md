# Omm Tests

This project tests the `Omm` library. It is a Microsoft Testing Platform
executable using xUnit v3 and references the library project. Run the
suite from the repository root with `dotnet test Omm.slnx`.

## Organization

Test folders group the library areas they cover:

- `Configuration/` — `ConfigFileTests`.
- `Format/` — `SliceFrontMatterTests` and `SliceFrontMatterFieldsTests`.
- `Slices/` — `SliceAppendTests`, `SliceIdTests`, and `SliceMetaTests`.
- `Storage/` — `AtomicTests`, `RepositoryIoTests`, `RepositoryMapTests`,
  `RepositoryTests`, and `RepositoryWriteTests`.

The library's `Paths/` and `Yaml/` folders have no dedicated test
folders. Tests use real temporary directories and do not mock the file
system.

## Support types

Three files at the project root support the tests:

- `SliceTestContext` creates a temporary folder with a `repo/` folder and
  a `config.yml` path, opens repositories with `Repository.TryOpen`, and
  deletes the folder on dispose. Helpers add identities, seed slice files,
  compute slice, lock, and temp paths, count slice files, and read or
  write slice bytes.
- `FilePermissionScope.TryDenyDirectoryWrite (path)` denies write access
  to a directory for the current user while the scope lives and restores
  it on dispose. It uses Windows ACL deny rules or Unix permission bits
  and returns `null` when the process is privileged on Unix.
- `TestAssembly` defines the `Environment` collection with
  `DisableParallelization = true`. `ConfigFileTests` belongs to that
  collection and saves and restores the `OMM_CONFIG` environment variable
  in `finally` blocks.

## Test policy: no back doors

`InternalsVisibleTo` must not be added. Every behavior must be reachable
through the public API; if a test needs an internal type, the public API
is missing a seam.

## Analyzer settings

`test/Omm/.editorconfig` relaxes rules that do not fit tests: `CA2007`
(xUnit synchronization context), `CS1591` (no XML docs), and `CA1515` (all
public). Add a suppression there only for a test-specific diagnostic and
keep the comment explaining why. `IDE0045` and `IDE0046` are not
suppressed; rewrite conditional if/else code as `switch` expressions or
statements instead.

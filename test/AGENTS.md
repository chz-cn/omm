# Test Agent Guide

## Directory map

- `Omm/x.csproj` builds the Microsoft Testing Platform test executable, sets `OutputType` to `Exe`, and references the library project.
- `Omm/` holds the test sources; namespace `Test` maps to this folder.
- Test files mirror the name of the library file they cover.

## Coordination

- None

## Working rules

- Reference the library through a `ProjectReference`; never copy library sources into the test project.
- Keep the test project an executable; the `global.json` test runner setting depends on it.

## Special file standards

- `Omm/.editorconfig` relaxes rules that only make sense for production code (`CA2007`, `CS1591`, `CA1515`); add a suppression there only for test-specific diagnostics.

## Common tasks

- Targeted test: `dotnet test test/Omm/x.csproj --no-restore --filter-class Test.SessionWriterTests`
- Full test suite: `dotnet test test/Omm/x.csproj --no-restore`
- Discover tests: `dotnet test test/Omm/x.csproj --list-tests`

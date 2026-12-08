# Agent Notes

Lessons from building this repository. Read `AGENTS.md` at the root and in
each directory for the rules; this file records the mistakes that produced
them, so a new agent does not repeat them.

## Style decisions that are not obvious

These deviate from default .NET guidance. They are deliberate.

### Value types by default

Every type that carries data is a struct, and services are structs holding
only the root path. A class is the default in most .NET code; here it is
the exception.

`OmmConfiguration` and `OmmTimestamp` stay static classes because they hold
no instance state. Everything else is a struct.

### No interfaces on data

`Sections` implements no collection interface. A struct that implements an
interface gets boxed on every interface call, and the box is a **copy**,
so a mutation through it silently detaches from the original.

Reads return the concrete `List<T>`, not `IReadOnlyList<T>`, so callers
index without a dispatch. `CA1002` is suppressed for this reason in
`src/Omm/.editorconfig`.

### Conditionals stay statements

Do not fold a guard clause or an if/else assignment into a `?:`. The
ternary is for short arms only. `IDE0045` and `IDE0046` are suppressed
because the IDE pushes the opposite way.

### No exceptions

Nothing in `src/Omm` throws. The first version followed .NET convention:
guard clauses threw `ArgumentException`, a missing session threw
`InvalidOperationException`, and the `Sections` indexer threw
`KeyNotFoundException`. The user rejected all of it.

The rule that replaced it:

- An operation that returns a session returns `(SessionResult, OmmError)`,
  and the result also carries the error in its `Error` property so either
  reading style works.
- An operation that returns a scalar returns `(T, OmmError)`.
- An operation with a single outcome and no value uses `TryX (out T)` and
  returns `OmmError`.
- A lookup that can simply miss returns `bool`, or `null` such as the
  `Sections` indexer.
- `IOException` and `UnauthorizedAccessException` are caught at the file
  system boundary and mapped to `OmmError.IoFailure`.

`OmmError` members carry explicit numeric values because Roslynator
RCS1161 requires it, and callers branch on the member rather than on a
message string.

The payoff is that a caller cannot be surprised, and error handling is
visible at the call site instead of hidden in a `catch`.

### `default` bypasses the constructor

`OmmSession` keeps `Root` as `this._root ?? ""` rather than an
auto-property, even though RCS1085 asks for the latter. `default` skips
the constructor, so an auto-property would hand back `null` while every
other path guarantees `""`, and the unbound checks would become
`NullReferenceException` instead of `OmmError.Unbound`. Two tests caught
exactly this.

The same trap applies to `Sections`: its backing fields initialize lazily,
so a mutation reached through a property that *copies* the struct is
discarded. `SessionDocument.Sections` is therefore a `ref` property.

### Wrapping rule

When an argument list or parameter list breaks after the opening
parenthesis, the closing parenthesis goes on its own line:

```csharp
public SessionResult Create (
  string title,
  string identity,
  string? section,
  string content
) {
```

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

## Working method: do not script edits

Batch string replacement with `pwsh` is how 94 compile errors were
introduced: `SessionStore store = new (...)` became `var store = new (...)`
after a blind `Replace`, and `new` lost its target type.

The `edit` tool fails loudly when text does not match. Use it for every
source change. Reserve `pwsh` for building, testing, formatting, and git.

Weaker but real: `Set-Content` also rewrites encoding and line endings,
while `edit` does not.

## Environment trap

In this session, every `pwsh` call failed under the default
`workspace-write` sandbox with:

```
SetNamedSecurityInfoW failed (Win32 5): grantWrite(D:\code\omm)
```

That is the DSH sandbox failing to grant write access, not a command
error. Pass `danger-full-access` and a justification on every call. If the
user wants it fixed properly, the `diagnose-windows-sandbox-acl` skill
inspects and repairs the ACL.

## Verification gates

All four must pass before committing:

```shell
dotnet build
dotnet test test/Omm/x.csproj --no-build
dotnet format Omm.slnx --verify-no-changes --no-restore --severity info
docfx docfx/docfx.json
```

The format gate defaults to warning severity; `--severity info` is
stricter and catches `IDE0007` (`var`), `IDE0005` (unused using), and
`IDE2006` (blank line after an arrow). All three have bitten this
repository.

**The format gate does not check line length.** `max_line_length = 80` in
`.editorconfig` is a declaration the Roslyn formatter does not act on, so
a 110-column line passes `dotnet format` cleanly. It caught nothing until
the lines were measured by hand. Scan for them separately:

```powershell
Get-ChildItem src/Omm/*.cs, test/Omm/*.cs | ForEach-Object {
  $n = 0
  Get-Content $_.FullName | ForEach-Object {
    $n++
    if ($_.Length -gt 80) { "$($_.Name):$n $($_.Length)" }
  }
}
```

`AnalysisMode=All` plus Roslynator plus Sonar runs on every build. Fix the
code rather than suppressing; when a suppression is genuinely right, put
it in the nearest `.editorconfig` with a comment explaining why, following
the pattern in `src/Omm/.editorconfig`.

## Format fidelity

The on-disk format is the contract. Before changing anything that affects
written bytes, compare against the reference implementation.

The check that caught real problems: run the same operations through both
implementations, normalize the timestamps with a regex, and compare byte
for byte. Equal length and equal final byte are both worth asserting.

## DocFX pitfall

`docfx.json` scans `**/*.{md,yml}` relative to `docfx/`, so any `AGENTS.md`
or `README.md` placed there becomes a published page and enters site
search. The `exclude` list prevents this.

Do not exclude `api/**`: the generated metadata enters the site through
the same content glob, so excluding it removes the whole API reference.

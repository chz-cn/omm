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

`Section` implements no collection interface. A struct that implements an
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
`InvalidOperationException`, and the `Section` indexer threw
`KeyNotFoundException`. The user rejected all of it.

The rule that replaced it:

- An operation that returns a session returns `(SessionResult, OmmError)`,
  and the result also carries the error in its `Error` property so either
  reading style works.
- An operation that returns a scalar returns `(T, OmmError)`.
- An operation with a single outcome and no value uses `TryX (out T)` and
  returns `OmmError`.
- A lookup that can simply miss returns `bool`, or `null` such as the
  `Section` indexer.
- `IOException` and `UnauthorizedAccessException` are caught at the file
  system boundary and mapped to `OmmError.IoFailure`.

`OmmError` members carry explicit numeric values because Roslynator
RCS1161 requires it, and callers branch on the member rather than on a
message string.

The payoff is that a caller cannot be surprised, and error handling is
visible at the call site instead of hidden in a `catch`.

### No operator overloads

Do not write `operator ==` or `operator !=` for a value type. The user
dislikes operator overloads on principle: `a == b` hides which method runs,
and a reader has to know the type to know whether it means value equality or
reference identity. The named `.Equals` call says so at the call site.

Three structs lost their operators for this reason (`SessionId`,
`SessionMeta`, `SessionStatus`). All three kept `IEquatable<T>.Equals`,
which is what the callers and the equality-based assertion helpers use.

Removing them triggers `CA2231`, which asks for the operator back. It is
suppressed in `src/Omm/.editorconfig` next to `CA1815`, with the reason.

### `SequenceEqual` is the equality to write

Prefer `a.AsSpan ().SequenceEqual (b)` over
`string.Equals (a, b, StringComparison.Ordinal)`. Two non-null strings give
the same answer either way, and a span comparison says "these are the same
characters" without a comparison-culture argument to read past.

The one behavioural difference, measured rather than assumed: a `null`
string has an empty span, so `SequenceEqual` reports `null` and `""` as
equal while `Ordinal` reports them as different. This library accepts that,
because it treats "no text" as one state rather than two. If a distinction
ever matters, compare lengths as well.

`SequenceEqual` has no case-insensitive overload. Where case folding is
needed, `string.Equals (..., StringComparison.OrdinalIgnoreCase)` and the
`OrdinalIgnoreCase` comparer stay.

### Section names are case sensitive

`Section` compares names with an ordinal comparer, so `Notes` and `notes`
are two sections. This deviates from the PowerShell reference, which used
`-eq` and therefore folded case.

The deviation is deliberate. A file holding two headings that differ only
in case reads like one section while behaving like two, which is a silent
trap; rejecting the ambiguity is cheaper than documenting it.

### The library does not decide what a session contains

`OmmSession` has no `DefaultSections`, and `SessionDocument.Create` takes
no default list. A new session holds a title and nothing else; the caller
names each section through `Append` or `SetSection`, which create one when
it is absent.

This is the same rule as refusing to default the identity: a convenience
list of sections the library chose on the caller's behalf is a hidden
dependency on a state the caller cannot see. It also made the written file
dependent on the library version rather than on the call.

The side effect worth knowing: section order is now the write order, not a
fixed sequence, and the output is shorter than the reference
implementation's for the same calls because the reference emitted four
empty headings. Both differences are intended.

### `Section` is the map; `Omm.Sections` is everything else

The `Omm` namespace holds exactly one type, `Section`. Every other type
lives in `Omm.Sections`, in the `Sections/` directory.

The split keeps the type a caller names most often free of a namespace
import of its own, and it matches the shape the spec describes: a result
carries `{ Meta, Section }`.

`dotnet_style_namespace_match_folder` ties the namespace to the folder name,
so a file move and a namespace edit are one change, never two.

### No `IReadOnlyList`

Return the concrete `List<T>`, not `IReadOnlyList<T>`. An interface wrapper
adds a dispatch for no benefit when the caller is going to index the
result anyway, and it hides the fact that the returned object is mutable.
`CA1002` is suppressed for this reason.

### Give a container a capacity

Construct a `List` or `Dictionary` with an estimated capacity when one is
known, so growth does not reallocate. `Section` uses a small constant for
its initial allocations.

### `default` bypasses the constructor

`OmmSession` keeps `Root` as `this._root ?? ""` rather than an
auto-property, even though RCS1085 asks for the latter. `default` skips
the constructor, so an auto-property would hand back `null` while every
other path guarantees `""`, and the unbound checks would become
`NullReferenceException` instead of `OmmError.Unbound`. Two tests caught
exactly this.

The same trap applies to `Section`: its backing fields initialize lazily,
so a mutation reached through a property that *copies* the struct is
discarded. `SessionDocument.Sections` is therefore a `ref` property.

### Wrapping rule

When an argument list or parameter list breaks after the opening
parenthesis, the closing parenthesis goes on its own line. This applies to
every parenthesised construct, not just a method declaration: calls, `new`,
lambdas, and nested calls.

```csharp
public SessionResult Create (
  string title,
  string identity,
  string? section,
  string content
) {
```

A nested call that breaks keeps the same shape, so the inner closing
parenthesis ends its own line before the outer one:

```csharp
string profile = Environment.GetFolderPath (
  Environment.SpecialFolder.UserProfile
);
```

`.editorconfig` has no option for this, so the format gate will not catch a
violation. Scan for it by hand; see the scan in "Verification gates".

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
Get-ChildItem src/Omm/*.cs, src/Omm/Sections/*.cs, test/Omm/*.cs | ForEach-Object {
  $n = 0
  Get-Content $_.FullName | ForEach-Object {
    $n++
    if ($_.Length -gt 80) { "$($_.Name):$n $($_.Length)" }
  }
}
```

**List every source directory in the glob.** `src/Omm/*.cs` does not recurse,
so the `Sections/` subfolder is skipped entirely; a scan that names only the
top folder reports a clean tree while ten files go unmeasured. Add each new
source directory to the glob.

The scan catches over-long lines but not a misplaced closing parenthesis.
Check that separately, by walking each line that ends in `(` and confirming
the matching `)` begins its own line:

```powershell
Get-ChildItem src/Omm/*.cs, src/Omm/Sections/*.cs, test/Omm/*.cs | ForEach-Object {
  $lines = Get-Content $_.FullName
  for ($i = 0; $i -lt $lines.Count; $i++) {
    if ($lines[$i] -match '\(\s*$') {
      $depth = 0; $j = $i; $found = $false
      while ($j -lt $lines.Count) {
        foreach ($ch in $lines[$j].ToCharArray()) {
          if ($ch -eq '(') { $depth++ }
          elseif ($ch -eq ')') { $depth--; if ($depth -eq 0) { $found = $true; break } }
        }
        if ($found) { break }
        $j++
      }
      if ($found -and $j -gt $i -and $lines[$j].Trim() -notmatch '^\)') {
        "$($_.Name):$($i + 1) -> $($lines[$j].Trim())"
      }
    }
  }
}
```

The test is "the line starts with `)`", not "the line is only `)`". Matching
`^\)[;,]?$` reports twelve false positives, because a method declaration ends
`) {` and a chained expression can end `) is >= 0`. Both satisfy the rule.
This was written wrong once and flagged the entire codebase; keep the loose
`^\)` anchor.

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

One comparison no longer holds, and that is expected. The reference created
four empty sections on every new session; this library creates none. For
the same calls the reference therefore emits `## 意图` and `## 边界` and
fixes the heading order, while this library writes only the sections the
caller named, in write order, and the files differ.

To compare the format itself rather than the default-list decision, make
the reference's defaults explicit on both sides: create the session, then
set each of the four sections by name through both implementations. With
that, the bytes match after timestamp normalization.

## DocFX pitfall

`docfx.json` scans `**/*.{md,yml}` relative to `docfx/`, so any `AGENTS.md`
or `README.md` placed there becomes a published page and enters site
search. The `exclude` list prevents this.

Do not exclude `api/**`: the generated metadata enters the site through
the same content glob, so excluding it removes the whole API reference.

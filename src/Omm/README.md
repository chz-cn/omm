# Omm Library

This page covers the public APIs and the style decisions behind the
implementation. Usage and vocabulary are introduced in
[`doc/usage.md`](../doc/usage.md); start there if you have not.

## Namespaces

- `Omm` holds one type, `Section`, the map from section name to body.
- `Omm.Sections` holds everything else: the session entry point, the value
  types it returns, and the error vocabulary.

## Common APIs

- `OmmSession.TryOpen (out session)` reads `~/.config/omm/config.json`, or
  the file named by `OMM_CONFIG`, and binds to the root it names.
  `OmmSession.TryOpen (root, out session)` binds to a directory directly.
  Both return `OmmError`.
- `OmmSession.Create` and `OmmSession.Append` add a session and section
  content. A new session starts with no sections; name one to add it.
- `OmmSession.Get` and `OmmSession.List` read one session or all session
  metadata, returning `(result, OmmError)`.
- `OmmSession.Retitle`, `OmmSession.SetArchived`,
  `OmmSession.SetSection`, and `OmmSession.RemoveSection` modify an
  existing session.
- `OmmSession.TryGetStatus (out status)` reports the root and the session
  counts.
- `Section` is the ordered, exact-name map from section name to body
  returned by the readers. It is a struct, so read it in place.
- `OmmConfiguration.GetConfigPath` and `OmmConfiguration.TryLoadRoot`
  expose the configuration lookup on their own.

## Example

```csharp
using Omm;
using Omm.Sections;

if (OmmSession.TryOpen (out var session) != OmmError.None) {
  return;
}

var (created, err) = session.Create (
  "设计", "me", "意图", "跨 harness 迁移"
);

if (err != OmmError.None) {
  return;
}

_ = session.Append (created.Meta.Id, "进展", "跑通第一轮");

var (result, error) = session.Get (created.Meta.Id);

if (error != OmmError.None) {
  return;
}

foreach (string name in result.Sections.Keys) {
  Console.WriteLine ($"{name}: {result.Sections[name]}");
}
```

## Notes

- Every write replaces the file through a temporary file and a rename. The
  files under the session root are never modified in place, which is what
  makes hard-link snapshots of that directory safe.
- Identifiers are lowercase UUIDv4 only, and the parsers reject anything
  else rather than guessing.
- Section names match exactly, so `Notes` and `notes` are two sections.
- An archived session accepts no further changes; clearing the archive is
  the only way back.

## Style decisions

These decisions deviate from default .NET guidance. They are deliberate;
the reasons are recorded here so they are not undone.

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
index without a dispatch. `CA1002` is suppressed for this in
`.editorconfig`.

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
suppressed in `.editorconfig` next to `CA1815`, with the reason.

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
lives in `Omm.Sections`, in the `src/Omm/Sections/` directory.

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

## Format fidelity

The on-disk format is the contract. Before changing anything that affects
written bytes, compare against the reference implementation as described in
`doc/usage.md`.

# C# format

The `.editorconfig` files and the Roslyn, Roslynator, Sonar, and CA analyzers
are the source of truth. This page records the decisions a reader would not
infer from the configured rules, plus the checks the formatter does not run.

## Line length and parentheses

- Keep lines at or under 80 columns. `max_line_length = 80` is declared in
  `.editorconfig` but the Roslyn formatter does not act on it, so a
  longer line passes `dotnet format` cleanly. Measure by hand.
- When an argument or parameter list breaks after the opening parenthesis,
  put the closing parenthesis on its own line. This applies to calls, `new`,
  lambdas, and nested calls, not just declarations:

```csharp
public SessionResult Create (
  string title,
  string identity,
  string? section,
  string content
) {
```

- A nested break keeps its own closing parenthesis on a line before the
  outer one:

```csharp
string profile = Environment.GetFolderPath (
  Environment.SpecialFolder.UserProfile
);
```

- The same rule applies to multi-line collection expressions and generic
  argument lists.

## Value types and data

- Make every type that carries data a struct. Services are structs holding
  only the root path. A class is the exception; `OmmConfiguration` and
  `OmmTimestamp` stay static classes because they hold no instance state.
- Do not implement a collection interface on a data struct. A boxed
  interface call mutates a copy and silently detaches from the original.
- Return the concrete `List<T>` from reads rather than `IReadOnlyList<T>`,
  so callers index without a dispatch. `CA1002` is suppressed for this in
  `src/Omm/.editorconfig`.
- Give a `List` or `Dictionary` an estimated capacity when the size is
  known, so growth does not reallocate.
- Remember that `default` bypasses the constructor. `OmmSession.Root` is
  `this._root ?? ""`, not an auto-property, so an unbound session reports
  `OmmError.Unbound` instead of throwing `NullReferenceException`.
- `Section` backs its storage with lazily initialized fields, so a mutation
  reached through a property that copies the struct is discarded. Use
  `SessionDocument.Sections`, which is a `ref` property, for in-place
  edits.

## Conditionals, errors, and operators

- Keep conditionals as statements. Do not fold a guard clause or an
  if/else assignment into a `?:` expression. `IDE0045` and `IDE0046` are
  suppressed because the IDE pushes the opposite way.
- Nothing in `src/Omm` throws. An operation returning a session returns
  `(SessionResult, OmmError)` and also carries the error in its `Error`
  property; a scalar operation returns `(T, OmmError)`; a single-outcome
  operation uses `TryX (out T)` and returns `OmmError`; a lookup that can
  simply miss returns `bool` or `null`, as the `Section` indexer does.
  Catch `IOException` and `UnauthorizedAccessException` at the file system
  boundary and map them to `OmmError.IoFailure`.
- Give `OmmError` members explicit numeric values; Roslynator RCS1161
  requires it and callers branch on the member rather than a message string.
- Do not write `operator ==` or `operator !=` for a value type. Keep
  `IEquatable<T>.Equals` for callers and equality assertions. CA2231,
  which asks for the operators back, is suppressed with CA1815 in
  `src/Omm/.editorconfig`.

## Comparisons, names, and namespaces

- Prefer `a.AsSpan ().SequenceEqual (b)` over
  `string.Equals (a, b, StringComparison.Ordinal)`, with a space before the
  empty-argument parentheses. A null string has an empty span, so the two
  compare equal to `""`; the library accepts that as one "no text" state.
  When the distinction matters, compare lengths as well.
- Use `string.Equals (..., StringComparison.OrdinalIgnoreCase)` and the
  `OrdinalIgnoreCase` comparer where case folding is actually needed.
- Section names are case sensitive and compared ordinally, so `Notes` and
  `notes` are two sections.
- The `Omm` namespace holds exactly one type, `Section`. Every other type
  lives in `Omm.Sections` under `src/Omm/Sections/`.
- Keep a file's namespace in step with its folder;
  `dotnet_style_namespace_match_folder` makes a move and a rename one change.
- `SessionDocument.Create` takes no default section list, and `OmmSession`
  has no `DefaultSections`. A new session has a title and nothing else; the
  caller names each section through `Append` or `SetSection`.

## Suppressions

- Fix code rather than suppressing a diagnostic. When a suppression is
  genuinely right, put it in the nearest `.editorconfig` with a comment
  explaining why, following `src/Omm/.editorconfig`.
- `src/Omm/.editorconfig` suppresses CA1815, CA2231, CA1002, CA1711,
  IDE0045, and IDE0046 for the reasons above. `test/Omm/.editorconfig`
  relaxes CA2007, CS1591, CA1515, IDE0045, and IDE0046 for tests. Do not
  add `InternalsVisibleTo`; every behavior must be reachable through the
  public API.

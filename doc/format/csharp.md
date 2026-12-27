# C# formatting conventions

These conventions cover source formatting and naming. Follow `.editorconfig`
and project analyzers for automated rules. For XML documentation comments,
follow [documentation.md](documentation.md). For design and implementation
practices, see [type design](../practice/csharp/type-design.md),
[collections](../practice/csharp/collections.md),
[strings](../practice/csharp/strings.md), and
[API boundaries](../practice/csharp/api-boundaries.md).

## Line length and parentheses

C# source lines must not exceed 80 columns. The formatter does not enforce
this limit.

Put a space before method-call and method-declaration parentheses. When an
argument or parameter list breaks after the opening parenthesis, put the
closing parenthesis on its own line. This applies to calls, `new`, lambdas,
nested calls, collection expressions, and generic argument lists:

```csharp
public void Create (
  string title,
  string identity
) {
```

Keep the closing parenthesis for each nested call on its own line:

```csharp
string profile = Environment.GetFolderPath (
  Environment.SpecialFolder.UserProfile
);
```

## Trailing commas

Put a trailing comma after the last element of any comma-separated list that
is expanded across lines: collection expressions, array initializers, object
initializers, switch expression arms, and similar element lists. The last
property is no exception: keep the comma after the final property of an
object initializer even though nothing follows it. Single-line lists stay
without one.

```csharp
ReadOnlySpan<string> valid_ids = [
  "project",
  "a-b.c:d",
];

Entry entry = new () {
  Title = title,
  Identity = identity,
};

Status status = code switch {
  Code.Ok => Status.Ready,
  Code.Busy => Status.Waiting,
  _ => default,
};

ReadOnlySpan<string> single = ["project", "a-b.c:d"];
```

## Naming and declarations

Use the configured `var` preferences: infer types when the type is apparent
or is not a built-in type; spell built-in types explicitly for local
variables, parameters, and members.

Use the configured naming rules. Private non-constant fields, properties,
and events use `_snake_case`; local variables and parameters use `snake_case`
without a leading underscore; public members and constants use PascalCase.

Place `using` directives outside the namespace, with `System` directives
first and separate from other groups. Use file-scoped namespaces.

Follow `.editorconfig` for automated formatting and naming. Understand the
project rule before adding an analyzer suppression; put justified
suppressions in the nearest `.editorconfig` and explain the reason there.

## Control-flow style

Keep guard clauses and clear `if`/`else` statements for early exits. Use
`switch` for conditional values and multi-branch decisions; do not use
ternary (`?:`) expressions. A ternary grows easily and reversed branches are
hard to spot in review, while a switch states every branch plainly.
`IDE0045` and `IDE0046` are suppressed because the IDE pushes conditional
expressions against this rule.

Always expand a switch expression, including the boolean `true`/`false`
form: keep the opening `{` on the line of the switched value, put each arm
on its own line, and end with a trailing comma. Do not compress it onto one
line such as `exists switch { true => name, false => fallback }`.

```csharp
string owner = exists switch {
  true => name,
  false => fallback,
};
```

## Pattern expressions

Use `is` and `is not` for constant, null, type, and range patterns:
`is 0`, `is not 0`, `is not null`, `is SomeType`, `is Enum.Member`, and
`is >= low and <= high` (or `is < low or > high` for the outside of a
range). Keep single relational comparisons bare (`value > 23`, `index < 0`);
adding `is` there carries no information.

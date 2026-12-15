# C# project conventions

This guide records formatting conventions that are not clear from the code.
`.editorconfig`, project configuration, and analyzers define the automated
rules. Follow the documentation rules in `documentation.md` for XML comments.

## Types and values

Use a struct for every type that carries data. Static classes are the
exception when a type has no instance state. Do not change a type's
semantics only to satisfy a formatting or analyzer preference.

Remember that `default` bypasses a struct constructor. Define and preserve
the behavior of default values, and do not rely on a constructor having run.

A data struct must not implement collection interfaces: an interface call
boxes a copy, so mutations can be lost. Mutate a struct through the original
value or a `ref` property.

Use the concrete `List<T>` type as a return type when callers need the
collection directly. Give a `List` or `Dictionary` an estimated capacity
when the size is known.

## Errors and equality

Do not throw exceptions for expected failures. Return an error value beside
the result, and catch file-system exceptions at the I/O boundary.

Give enum members explicit numeric values. Roslynator RCS1161 requires this,
and callers branch on the member rather than on a message string.

Compare string names ordinally and case-sensitively. Do not add equality
operators to value types; use `IEquatable<T>` and named equality methods when
value equality is part of the type's contract.

Prefer `a.AsSpan ().SequenceEqual (b)` over
`string.Equals (a, b, StringComparison.Ordinal)`. A null string has an empty
span, so the two compare equal to `""`; when the distinction matters, compare
lengths as well. Use `string.Equals (..., StringComparison.OrdinalIgnoreCase)`
and the `OrdinalIgnoreCase` comparer where case folding is needed.

## Namespaces and visibility

Keep namespaces aligned with folders; `dotnet_style_namespace_match_folder`
treats a move and a rename as one change.

Do not add `InternalsVisibleTo`. Every behavior must be reachable through the
public API.

## Formatting and naming

Follow `.editorconfig` for automated formatting and naming. C# source lines
must not exceed 80 columns; the formatter does not enforce this limit.

Put a space before method-call and method-declaration parentheses. When an
argument or parameter list breaks after the opening parenthesis, put the
closing parenthesis on its own line. This applies to calls, `new`, lambdas,
nested calls, collection expressions, and generic argument lists, not just
declarations:

```csharp
public void Create (
  string title,
  string identity
) {
```

A nested call that breaks keeps the same shape, so the inner closing
parenthesis ends its own line before the outer one:

```csharp
string profile = Environment.GetFolderPath (
  Environment.SpecialFolder.UserProfile
);
```

Use the configured `var` preferences: infer types when the type is apparent
or not a built-in type; spell built-in types explicitly for local variables,
parameters, and members.

Keep guard clauses and clear `if`/`else` statements when they are easier to
read than a conditional expression. `IDE0045` and `IDE0046` are suppressed
because the IDE pushes the opposite way.

Use the configured naming rules. Private non-constant fields use
`_snake_case`; public members and constants use PascalCase.

Place `using` directives outside the namespace, with `System` directives
first and separate from other groups. Use file-scoped namespaces.

Place justified analyzer suppressions in the nearest `.editorconfig` and
explain the reason there. Do not add a suppression only to silence a
diagnostic without understanding the project rule.

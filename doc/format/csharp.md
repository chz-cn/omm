---
title: C# formatting conventions
---

These conventions cover source formatting and naming. Follow `.editorconfig`
and project analyzers for automated rules. For XML documentation comments,
follow [documentation.md](documentation.md). For design and implementation
practices, see [type design](../practice/csharp/type-design.md),
[collections](../practice/csharp/collections.md),
[strings](../practice/csharp/strings.md), and
[API boundaries](../practice/csharp/api-boundaries.md).

## Line length and parentheses

C# source lines must not exceed 79 columns. The formatter does not enforce
this limit.

Put a space before method-call and method-declaration parentheses. Keep a
parameter or argument list on one line when it fits within 79 columns. When
it does not fit, expand it completely: every parameter or argument goes on
its own line, never two on one line and never only part of the list. This
applies to every list — method declarations, calls, constructor calls,
`new`, lambdas, nested calls, collection expressions, and generic argument
lists. When a list breaks after the opening parenthesis, put the closing
parenthesis on its own line:

```csharp
public void Create (
  string title,
  string identity
) {
```

Keep the closing parenthesis for each nested call on its own line:

```csharp
var handle = File.OpenHandle (
  this._path,
  FileMode.Open,
  FileAccess.Read,
  FileShare.Read
);
```

Do not leave closing brackets ragged or hard to pair with their opening
bracket. Every multi-line bracketed construct — parameter and argument
lists, grouping parentheses, list and pattern brackets such as `[]`, nested
calls — follows the same shape: the closing `)` or `]` starts its own line,
never attached to the last element or operator. Do not write `]) {` or
`&& x) {`, with the closing bracket crammed against what precedes it. Do
not write:

```csharp
if (count > 0 && Matches (
  buffer,
  pattern)) {
  Consume (buffer);
}
```

Write:

```csharp
bool matched = Matches (
  buffer,
  pattern
);

if (count > 0 && matched) {
  Consume (buffer);
}
```

## Method declarations

Keep a method's modifiers, return type, and method name on one line, up to
the opening parenthesis. Only the parameter list may wrap. The header —
scope, return type, and method name — stays on one line even when the
parameter list wraps; never split it around the parameter list.

```csharp
using Outcome = Some.Namespace.LongOutcomeType;

public Outcome Compute (
  string title,
  string identity
) {
```

Do not split the header like this:

```csharp
private static (
  string path,
  int limit
) Compute (
  string title,
  string identity
) {
```

If a long return type pushes the declaration past 79 columns, shorten it
with a `using` alias. If the method name pushes the line past 79 columns,
the name is too long; choose a shorter one.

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

string message = error switch {
  Error.None => "done",
  Error.IoFailure => "i/o failure",
  _ => "unknown",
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
`IDE0045` and `IDE0046` suggest conditional expressions for if/else
assignments and returns; write a `switch` statement instead of suppressing
them.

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

Keep early-exit guards as `if` statements: an `if` that returns an error
before the rest of the method runs is a guard, not a conditional value.
When the tail of a method chooses between return values, such as a final
`if (cond) return X;` followed by `return Y;`, or a chain of early returns
that all end in a final `return`, write it as a `switch` expression or
`switch` statement instead of stacked `if`/`return` statements.

```csharp
public string Describe (int count) {
  if (count is 0) {
    return "empty";
  }

  return "filled";
}
```

Write:

```csharp
public string Describe (int count) => count switch {
  0 => "empty",
  _ => "filled",
};
```

When a method body is a single `return` — a plain value, a `switch`
expression, or a conditional return — use an expression body (`=> ...`).

## Complex conditions

An `if` header and its condition must stay on one line, within 79 columns.
Never wrap an `if` condition across lines. When a condition does not fit on
one line, assign it to a clearly named `bool` variable first, then test the
variable: prefer `if (!all_done)` or `if (all_done)` over a long condition
chain inside the `if`. A condition that fits on one line may keep several
`&&` or `||` operators inline.

```csharp
bool all_done = TryWrite (handle, header, ref position)
  && TryWrite (handle, separator, ref position)
  && TryFlush (handle);

if (!all_done) {
  return Error.IoFailure;
}
```

In a boolean expression that spans lines, every `&&` and `||` starts a new
line (leading operator). Never leave an operator at the end of a line or
inline between operands. A boolean expression that fits on one line is not
subject to this rule.

## Using statements

When a resource `using` statement already has a variable holding the
resource, bind it to a short local name in the declaration instead of
passing the variable alone. Write `using (var handle = temp_handle)` rather
than `using (temp_handle)`: the short name states the scope and simplifies
references inside the block.

```csharp
using (var handle = temp_handle) {
  Write (handle, buffer);
}
```

## Increment and decrement

Use `+= 1` and `-= 1` instead of the `++` and `--` operators: for loop
iterators and standalone updates alike. Increase or decrease a value in place
rather than relying on the result of the update expression; when the old value
is needed in a larger expression, write the update as its own statement.

```csharp
for (int index = 0; index < count; index += 1) {
  total += items[index];
}

buffer[offset] = value[index];
offset += 1;
```

## Pattern expressions

Use `is` and `is not` for constant, null, type, and range patterns:
`is 0`, `is not 0`, `is not null`, `is SomeType`, `is Enum.Member`, and
`is >= low and <= high` (or `is < low or > high` for the outside of a
range). Keep single relational comparisons bare (`value > 23`, `index < 0`);
adding `is` there carries no information.

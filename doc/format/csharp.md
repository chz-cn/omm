# C# project conventions

This guide records formatting conventions that are not clear from the code.
`.editorconfig`, project configuration, and analyzers define the automated
rules. Follow the documentation rules in `documentation.md` for XML comments.

## Types and values

Default to `struct`. Use a `class` only for a concrete reason: the
instance must have shared reference identity, it is large and mutated
through aliases, it needs inheritance or a finalizer, or a framework
requires a class. "A class is the usual C# choice" or "it is easier to
write" is not a reason. If a struct can carry the data and behavior, use
the struct.

Do not create a class just to group helpers. A static class is allowed
only for a cohesive set of stateless functions with no natural owning type.
A class that only wraps one value or one operation is an unnecessary class.
When a class really is required, make it `sealed` unless inheritance is
part of its design. Do not change a type's semantics only to satisfy a
formatting or analyzer preference.

For a struct, ignore the possibility of `default` construction. Establish
non-null state in the constructor, declare reference members non-nullable,
and do not add null fallbacks or define behavior for the uninitialized
state only to cover `default`.

Prefer a constructor over `init` accessors to establish state. An `init`
property without `required` is optional by construction: the compiler
accepts an instance that never set it, so the type cannot enforce its own
invariants the way a constructor can. `required` only moves the check to
the call site and still lets an object initializer supply members in any
order. These small, focused structs have no members that are legitimately
left unset; take every member in a constructor and assign it there. Use
`init` only when a member is genuinely optional and its unset value is a
valid state, and do not reach for `init` just to enable `with` expressions
or object initializers.

A data struct must not implement collection interfaces: an interface call
boxes a copy, so mutations can be lost. Mutate a struct through the original
value or a `ref` property.

Use the concrete `List<T>` type as a return type when callers need the
collection directly. Give a `List` or `Dictionary` an estimated capacity
when the size is known. Use `FrozenDictionary<TKey, TValue>` (and
`FrozenSet<T>` where applicable) for lookup data that is immutable after
construction. Keep `Dictionary` only for maps that continue to change.

## Nullability

Use `?` only when null is a meaningful, handled state. Do not mark fields,
properties, parameters, or return values nullable out of caution, and do
not use `!` to silence warnings on paths the type contract says are
non-null. For a struct, ignore `default` construction: reference members
are non-nullable, and they do not get `?` or `??` fallbacks merely because
`default` exists. A reference that can be absent is declared nullable and
checked before use; a reference that must exist is non-nullable from
construction.

## Errors and equality

Do not throw exceptions for expected failures. Return an error value beside
the result, and catch file-system exceptions at the I/O boundary.

Give enum members explicit numeric values. Roslynator RCS1161 requires this,
and callers branch on the member rather than on a message string.

Do not add equality operators to value types; use `IEquatable<T>` and named
equality methods when value equality is part of the type's contract.

List every known enum member or finite state explicitly in a `switch`. Do
not use `_` or `default` to absorb known members or to map them to a
normal fallback. After all known members are listed, a final `_` may only
report an invalid runtime value as an error; it must never silently return
a normal result.

Use `StringComparison.OrdinalIgnoreCase` for string comparisons and
`StringComparer.OrdinalIgnoreCase` for maps, sets, and key lookup. This
applies to `Equals`, `StartsWith`, `EndsWith`, `Contains`, `IndexOf`, and
other string search APIs. This includes front-matter field names and other
machine-format keys; matching is case-insensitive even when writers emit a
canonical spelling. Do not use culture-sensitive comparisons or
case-sensitive `Ordinal` comparisons for string values. A span
`SequenceEqual` check is case-sensitive and is not the default string
equality check. Format validation can still require exact characters; for
example, UUID parsing accepts lowercase hex only even though ordinary string
comparison uses `OrdinalIgnoreCase`.

## Namespaces and visibility

Keep namespaces aligned with folders; `dotnet_style_namespace_match_folder`
treats a move and a rename as one change.

Do not repeat a namespace segment in a type name. A type in namespace `Omm`
must not be named `OmmRepository`, `OmmPath`, or `OmmConfiguration`; drop
the prefix or move the type into a subnamespace that describes its
responsibility. Organize source files into folders by responsibility, with
one namespace matching each folder path. Do not put every type in the root
namespace; use the narrowest namespace that describes the type's role.

Prefer `public` over `internal`. Do not use `internal` by default or only to
share implementation across files. Use `private` for implementation details.
A helper that serves one file can be a `file`-scoped class or member. Reserve
`internal` for the rare case where multiple types in the assembly need
something that cannot be part of the public API.

Public API types, result structs, error enums, and their constructors are
public. Callers may construct them freely; do not hide a constructor as
`internal` just because the library currently creates every instance or
because a caller could build a value the API does not accept as input.

Do not add `InternalsVisibleTo`. Tests use the same public API as every other
caller. A test that needs an internal method or reflection is evidence of a
public API design problem, not a request for a back door. Either the public
API is missing an operation, or the behavior is an implementation detail that
should not be tested directly. Do not change visibility solely to let a test
reach an implementation detail, add test-only hooks, or use reflection as a
workaround.

Do not use reflection to access non-public types or members. Never call a
private or internal method, read or write private state, set a private hook,
or use `BindingFlags.NonPublic`. This applies to production code and tests
alike; "it is only a test" is not an exception.

Reflection is reserved for code whose job is runtime type inspection, such as
serialization or plugin discovery. Tests do not inspect API shape through
reflection; a test states its expectation with ordinary calls to the public
API. Reflection must not replace a behavioral test or bypass visibility.

## No LINQ

Do not use `System.Linq`. This bans query syntax and every extension
method, including `Where`, `Select`, `Any`, `All`, `First`, `FirstOrDefault`,
`Single`, `OrderBy`, `SelectMany`, `GroupBy`, `Aggregate`, `Count`,
`Distinct`, `ToList`, `ToArray`, `ToDictionary`, and their siblings. Do not
import `System.Linq`, alias its methods, or add a helper that only wraps an
`Enumerable` call. The rule applies to production code and tests alike.
`ToFrozenDictionary` and `ToFrozenSet` belong to
`System.Collections.Frozen`, not `System.Linq`; they are allowed and are the
normal way to construct frozen collections.

LINQ code itself is not the main problem; the delegate overhead is. Every
predicate, selector, and accumulator is a delegate: a capturing lambda
allocates a closure, and each element pays an indirect call through the
delegate. Chained operators also allocate enumerators and turn one visible
loop into several hidden ones. `ToArray`, `ToList`, and `ToDictionary` then
allocate again at the end.

Most operations here are small, direct loops over a concrete `List<T>`,
array, or `Span<T>`. Write the loop so the condition is inline, captures no
state, and creates no delegate object. A shorter expression is not
automatically clearer or cheaper.

Write the loop. Test a condition with `if`, accumulate into a `List<T>` with
an estimated capacity, and return a failure value instead of using
`FirstOrDefault` or `SingleOrDefault`. To test for presence, loop and break;
to transform, loop and add; to sort, use `List<T>.Sort` with an explicit
comparison; to count, keep a counter. `List<T>.Exists`, `Find`, and
`RemoveAll` are allowed when they state the intent directly, but do not use
them to rebuild a predicate pipeline.

Do not use `IEnumerable<T>` as a lazy pipeline or as a convenience return
type to avoid choosing a concrete collection. Returning a concrete `List<T>`
or array makes ownership explicit. If a method only iterates, accept the
concrete collection or a `ReadOnlySpan<T>`.

This is not a license to replace one clever abstraction with another. If
the search, grouping, or ordering is genuinely complex, put it in a named
method with ordinary loops and explicit state instead of inventing a
custom mini-LINQ layer.

## Lambdas and delegates

Do not use a lambda or anonymous method for ordinary logic. A lambda is a
delegate: a capturing lambda allocates a closure and a delegate object, and
every call through it is an indirect call. A non-capturing lambda still has
to be converted to a delegate at each use unless the compiler can cache it.
That cost is easy to miss when the lambda only occupies one line.

Use a named method or a static local function and call it directly. When an
existing API requires a delegate (a comparison, a callback, an event
handler, or a test stub), use a static method group or a static local
function instead of a capturing lambda. Mark any lambda that must exist as
`static` so it cannot capture state. Do not capture loop variables or
`this` in a lambda stored in a field, and do not create a lambda inside a
loop or per element; hoist it out or write the loop directly.

In hot paths, do not add a delegate parameter to save a few lines. Call the
operation directly, inline the condition in the loop, or use a generic
constrained callback. A delegate parameter is a design choice with a
per-call cost, not a default.

## Sync and async

Keep synchronous APIs synchronous. Do not block on an asynchronous call
with `Task.Delay (...).GetAwaiter ().GetResult ()`, `.Result`, or `.Wait ()`;
that is fake async and adds thread-pool and deadlock risk for no benefit.
When a synchronous operation must wait, use a blocking primitive such as
`Thread.Sleep` and keep the delay logic explicit. Add `async` or `Task`
signatures only when the whole call chain can await them.

## Interfaces and boxing

Do not use an interface as a convenience type for a concrete collection.
`IReadOnlyList<T>`, `IList<T>`, `ICollection<T>`, and `IEnumerable<T>` erase
the concrete type, and that erasure costs: assigning, passing, returning, or
storing a struct through an interface-typed variable, argument, return
value, array element, or collection entry boxes a copy. Every call through
the interface is then an interface dispatch.

Accept and return the concrete type instead: `List<T>`, `T[]`,
`ReadOnlySpan<T>`, or `Span<T>`. A method that only reads a list takes
`List<T>` or a span, not `IReadOnlyList<T>`. A data struct must not
implement a collection interface.

If a method genuinely must accept any implementation of an interface, make
it generic and constrain the type parameter, for example
`where T : IReadOnlyList<T>` or `where T : IXxx`. Calling a member on the
constrained `T` uses a constrained call and does not box. Do not accept the
interface parameter itself, and do not cast to it to satisfy a generic
constraint.

## Allocation

Do not allocate just to satisfy a code shape. Avoid `ToArray`, `ToList`,
`ToDictionary`, and similar materialization when the caller can read the
existing collection or span. Copying a collection into a new array is a
heap allocation plus a full copy, and the copy usually serves no lifetime
or ownership purpose. Use the original `List<T>`, array, or span.

Create an array only when an API requires an array, ownership must transfer,
or a fixed-size buffer is the result. Allocate it once at the exact needed
size; do not materialize an intermediate array and copy it again. Give a
`List` or `Dictionary` an estimated capacity before filling it.

Do not return a fresh array from every method out of habit. A caller that
only iterates should receive the concrete collection or a span. When data
must outlive mutable storage or cross a boundary, copy once at that boundary
and make the ownership reason clear.

## Streaming and memory

Do not read an entire external or user-controlled file into memory with
`ReadAllBytes`, `ReadToEnd`, or a full-buffer copy. File size is untrusted
input; a multi-gigabyte file must not cause memory use proportional to its
size. Stream the file in bounded chunks with a reused stack or pooled
buffer, and stop as soon as the operation has the bytes it needs.

A metadata read stops at the end of the front-matter delimiter and never
reads or decodes the body. A rewrite or append streams the old bytes to the
new file in chunks instead of loading the whole file first. Use `stackalloc`
for small fixed-size page buffers when lifetime permits, and do not
allocate a new buffer for every page.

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

`ToString` is for display, such as PowerShell output and debugging. Make it
human-readable and unambiguous for the type. Do not call `ToString` inside
the library or tests to produce paths, keys, wire formats, hashes, or
parseable values; provide an explicit formatting method for each
machine-readable form and parse through that contract. Do not parse a
`ToString` result.

Use the configured `var` preferences: infer types when the type is apparent
or not a built-in type; spell built-in types explicitly for local variables,
parameters, and members.

Keep guard clauses and clear `if`/`else` statements when they are easier to
read than a conditional expression. `IDE0045` and `IDE0046` are suppressed
because the IDE pushes the opposite way.

Use the configured naming rules. Private non-constant fields, properties,
and events use `_snake_case`, local variables and parameters use
`snake_case` without a leading underscore, and public members and
constants use PascalCase. Do not use `camelCase` for private fields,
local variables, or parameters; it is harder to read at a glance.

Place `using` directives outside the namespace, with `System` directives
first and separate from other groups. Use file-scoped namespaces.

Place justified analyzer suppressions in the nearest `.editorconfig` and
explain the reason there. Do not add a suppression only to silence a
diagnostic without understanding the project rule.

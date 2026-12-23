# C# type design

## Types and values

Default to `struct`. Use a `class` only for a concrete reason: the instance
must have shared reference identity, it is large and mutated through aliases,
it needs inheritance or a finalizer, or a framework requires a class. "A
class is the usual C# choice" or "it is easier to write" is not a reason. If
a struct can carry the data and behavior, use the struct.

Do not create a class just to group helpers. A static class is allowed only
for a cohesive set of stateless functions with no natural owning type. A
class that only wraps one value or one operation is an unnecessary class.
When a class really is required, make it `sealed` unless inheritance is part
of its design. Do not change a type's semantics only to satisfy a formatting
or analyzer preference.

For a struct, ignore the possibility of `default` construction. Establish
non-null state in the constructor, declare reference members non-nullable,
and do not add null fallbacks or define behavior for the uninitialized state
only to cover `default`.

Prefer a constructor over `init` accessors to establish state. An `init`
property without `required` is optional by construction: the compiler
accepts an instance that never set it, so the type cannot enforce its own
invariants the way a constructor can. `required` only moves the check to the
call site and still lets an object initializer supply members in any order.
These small, focused structs have no members that are legitimately left
unset; take every member in a constructor and assign it there. Use `init`
only when a member is genuinely optional and its unset value is a valid
state, and do not reach for `init` just to enable `with` expressions or
object initializers.

## Nullability

Use `?` only when null is a meaningful, handled state. Do not mark fields,
properties, parameters, or return values nullable out of caution, and do not
use `!` to silence warnings on paths the type contract says are non-null.
For a struct, ignore `default` construction: reference members are
non-nullable, and they do not get `?` or `??` fallbacks merely because
`default` exists. A reference that can be absent is declared nullable and
checked before use; a reference that must exist is non-nullable from
construction.

## Absent state

Represent an absent or unset value with the value's own zero state or a
dedicated value type rather than a parallel `_has_*` flag. A boolean flag
beside a value can drift out of sync with it; a zero state cannot. Where a
framework type has no true empty value, define a small specialized struct
whose `default` is empty, or reject the colliding input at the parse
boundary. For example, `default(DateTime)` equals a valid
`0001-01-01T00:00:00Z` timestamp, so a timestamp parser must either reject
that instant or use a dedicated `Timestamp` value type.

## Fields, constructors, and extensions

Expose public fields directly on data structs (`public T Field;` or
`public readonly T Field;` in a `readonly struct`) when callers need `ref`
access to mutate or inspect the value in place; a property returns a copy
and cannot be passed by `ref`. Keep properties for types with invariants to
protect.

Use primary constructors for short, direct initialization. Use C# 14
`extension (T value) { ... }` blocks for extension methods instead of a
static class that only groups `this` parameters.

## Static functions

Mark methods and local functions `static` when they do not use instance
state. Static functions make the absence of hidden state explicit and avoid
carrying `this` through calls. A class whose members are all static is itself
`static`; see [test practices](../tests.md) for how this applies to test
classes.

## Interfaces

A data struct must not implement collection interfaces: an interface call
boxes a copy, so mutations can be lost. Mutate a struct through the original
value or a `ref` property.

Do not use an interface as a convenience type for a concrete collection.
`IReadOnlyList<T>`, `IList<T>`, `ICollection<T>`, and `IEnumerable<T>` erase
the concrete type, and that erasure costs: assigning, passing, returning, or
storing a struct through an interface-typed variable, argument, return
value, array element, or collection entry boxes a copy. Every call through
the interface is then an interface dispatch.

If a method genuinely must accept any implementation of an interface, make
it generic and constrain the type parameter, for example
`where T : IReadOnlyList<T>` or `where T : IXxx`. Calling a member on the
constrained `T` uses a constrained call and does not box. Do not accept the
interface parameter itself, and do not cast to it to satisfy a generic
constraint.

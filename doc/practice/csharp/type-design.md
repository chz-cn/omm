---
title: C# type design
---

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
non-null state in the constructor or required initializer, declare
reference members non-nullable, and do not add null fallbacks or define
behavior for the uninitialized state only to cover `default`.

## Initialization

Choose the initialization style from the shape of the type rather than
from habit:

- A small, pure-data struct with four or more fields and no construction
  logic reads most clearly with `required` + `init` properties and an
  object initializer. Named initialization makes every call site
  self-describing, does not depend on parameter order, and makes adding or
  reordering fields cheap; positional constructors with several fields of
  the same type are easy to call with values swapped.
- A type with only two or three fields is clearer with a plain
  constructor. Do not wrap two fields in a shell struct just to pass them
  as one argument; use two parameters or an existing pair type.
- Use a constructor when construction needs validation, normalization,
  conversion, or any other logic. `required` proves only that a caller
  supplied a value; it cannot reject a bad value or enforce an invariant,
  and it does not control the order in which members are initialized. A
  constructor that validates or derives state keeps the invariant in one
  place.
- Never mark an optional member `required`. Give it a valid default or
  zero state and let callers omit it. `init` without `required` is fine
  for genuinely optional members; do not use it for a mandatory field
  that a constructor should establish.
- A result type with an error enum uses a dedicated constructor per
  outcome (success and each failure shape) instead of one constructor
  with unused slots or a flag. Each constructor sets only the members
  meaningful for its outcome and leaves the others at `default` or
  `null`.
- Do not keep two members for the same value, such as a property that
  mirrors a stored field or a second alias for the same value. One
  authoritative member avoids drift.

Do not reach for `init` or `required` just to enable `with` expressions or
object initializers, and do not ban them either: use them when the shape
above calls for them.

## Nullability

Use `?` only when null is a meaningful, handled state. Do not mark fields,
properties, parameters, or return values nullable out of caution, and do not
use `!` to silence warnings on paths the type contract says are non-null.
For a struct, ignore `default` construction: reference members are
non-nullable, and they do not get `?` or `??` fallbacks merely because
`default` exists. A reference that can be absent is declared nullable and
checked before use; a reference that must exist is non-nullable from
construction or required initialization.

## Absent state

Represent absence with the value's own zero state or a dedicated sentinel.
A zero state cannot drift out of sync with its payload, unlike a parallel
`_has_*` flag. Make that guarantee explicit at the parse boundary by
rejecting the colliding input, as a timestamp parser does when it rejects
`default(DateTime)`, which is `0001-01-01T00:00:00Z`. Where a framework
type has no true empty value, define a small specialized struct whose
`default` is empty, or reject the colliding value.

Keep an explicit `_has_*` presence flag only when the zero value cannot
stand for absence: either zero is also a valid payload value and cannot
be distinguished from absent, or the component must record presence
independently of the stored value (for example, a builder that tracks
which keys appeared before converting them). In that case the flag is
authoritative and must be set and cleared together with the payload. Do
not add a flag whose only job is to duplicate a zero state that already
unambiguously means absent.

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

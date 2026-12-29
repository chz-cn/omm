---
title: C# errors and equality
---

## Errors without exceptions

Do not throw exceptions for expected failures. Return a public error enum
beside the result so callers branch on a member rather than on an exception
or a message string. Catch file-system exceptions only at the I/O boundary
and convert them into the corresponding error enum value.

## Tuple returns

When a method returns result slots beside a public error enum, the error
enum is authoritative. Read the result slots only when `Error` is `None`;
any other value means the call failed, and callers must not use those
slots.

On failure, fill a reference-type slot with `null!` and a value-type or
struct slot with `default`. Do not substitute an empty string or a
temporarily constructed empty value just to keep the slot populated.

```csharp
return (null!, Error.Missing);
return (default, Error.Missing);
```

## Public enums

Give every public enum an explicit signed byte underlying type (`: sbyte`)
and an explicit numeric value for every member. Roslynator RCS1161 requires
explicit values, and callers branch on the member rather than on a message
string. `sbyte` is CLS-compliant and keeps the signed `-1` sentinel
available; unsigned underlying types are incompatible with it.

Leave 0 unassigned on every public enum. The zero value is the natural
default of an uninitialized enum or struct field, so it means "not set"
for an optional field or state: keep such a field at `default` (0) when
the value is absent. Do not use a cast such as `(EnumType)(-1)` to store
an absent value; the `-1` marker belongs only to switch dispatch (see
below).

`None` is useful for a real success ("no error") state on error enums and
for a real domain value on value enums; give it a non-zero value. On a
classification enum that has no matching value, leave 0 unassigned and let
0 (`default`) mean "no match" instead of adding a `None` member. Callers
test that 0 result directly when they need to handle "no match"; a switch
that follows lists every known member and reserves its catch-all arm for
unknown values that should never occur.

## Exhaustive switches

List every known enum member or finite state explicitly in a `switch`, and
include a final `_` (or `default`) arm. The catch-all arm handles 0 and any
other unknown value as unhandled. When a `switch` dispatches on or maps an
enum value and the method returns that enum type, the catch-all arm must
propagate `(EnumType)(-1)`; never return `default` from that arm. `default`
is 0, the "not set" value, so an unknown input would look unset instead of
unhandled. When the method returns another type, use that type's own
failure channel (`null!`, `false`, or an error value carrying `-1`).

This rule covers `switch` dispatch or mapping over an enum value. It does
not apply to `TryParse`-style helpers that parse external text: they
return `default` (0) to mean "invalid or not recognized", and callers
treat `default` as failure or absence. That parse failure is a separate
convention, not a `switch` catch-all for an unknown enum value.

The two values have separate roles: 0 is the unset default stored in data
fields and the failure result of `TryParse`-style helpers, while `-1` is
the unhandled marker produced by a switch arm for an unknown enum value
and propagated up the call chain until a caller reports it as an error.
Tests can assert that `-1` never leaks out as a normal result, which
exposes any `switch` that missed a newly added enum member. The C#
compiler only warns (CS8509) on
non-exhaustive switch expressions and does not check switch statements, so
keep the tree clean with
`dotnet format Omm.slnx --severity info --verify-no-changes` (see
[.NET CLI practices](../dotnet-cli.md)).

## Equality

Do not add equality operators to value types; use `IEquatable<T>` and named
equality methods when value equality is part of the type's contract.

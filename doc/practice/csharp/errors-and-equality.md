# C# errors and equality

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
default of an uninitialized enum or struct field, so it serves as an
uninitialized diagnostic: use `default` (0) for an unset enum state instead
of casting an out-of-range value such as `(EnumType)(-1)`.

`None` is useful for a real success ("no error") state on error enums and
for a real domain value on value enums; give it a non-zero value. On a
classification enum such as `StandardField`, leave 0 unassigned and return
0 (`default`) for "no match" instead of adding a `None` member. Downstream
switches can then list every known member and reserve `_` strictly for
unknown values, rather than folding "no match" and "unknown" into one arm.

## Exhaustive switches

List every known enum member or finite state explicitly in a `switch`, and
include a final `_` or `default` arm. The `_` arm treats 0 and any other
unknown value as unhandled: a function returning an enum propagates it as
`(EnumType)(-1)` upward, while a function returning another type uses its
own failure channel (`null`, `false`, or an error enum carrying `-1`).

The two sentinels have distinct meanings: 0 is the unset default that
identifies an uninitialized value, and `-1` is the unhandled marker that
travels up the call chain until a caller reports it as an error. Tests can
assert that `-1` never leaks out as a normal result, which exposes any
`switch` that missed a newly added enum member. The C# compiler only warns
(CS8509) on non-exhaustive switch expressions and does not check switch
statements, so keep the tree clean with
`dotnet format Omm.slnx --severity info --verify-no-changes` (see
[.NET CLI practices](../dotnet-cli.md)).

## Equality

Do not add equality operators to value types; use `IEquatable<T>` and named
equality methods when value equality is part of the type's contract.

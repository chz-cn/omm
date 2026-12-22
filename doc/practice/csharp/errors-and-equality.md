# C# errors and equality

Do not throw exceptions for expected failures. Return an error value beside
the result, and catch file-system exceptions at the I/O boundary.

Give enum members explicit numeric values. Roslynator RCS1161 requires this,
and callers branch on the member rather than on a message string.

Do not add equality operators to value types; use `IEquatable<T>` and named
equality methods when value equality is part of the type's contract.

List every known enum member or finite state explicitly in a `switch`. Do
not use `_` or `default` to absorb known members or to map them to a normal
fallback. After all known members are listed, a final `_` may only report an
invalid runtime value as an error; it must never silently return a normal
result.

---
title: C# API boundaries
---

## Namespaces and visibility

Keep namespaces aligned with folders; `dotnet_style_namespace_match_folder`
treats a move and a rename as one change.

Do not repeat a namespace segment in a type name. A type in namespace `Omm`
must not be named `OmmRepository`, `OmmPath`, or `OmmConfiguration`; drop the
prefix or move the type into a subnamespace that describes its responsibility.
Organize source files into folders by responsibility, with one namespace
matching each folder path. Do not put every type in the root namespace;
use the narrowest namespace that describes the type's role.

Prefer `public` over `internal`. Use `private` for implementation details
inside a type. For a helper that serves one file, prefer a `file` top-level
type (`file class`, `file struct`, `file ref struct`, `file enum`,
`file record`) over a private nested type or an `internal` type: `file`
restricts visibility to the declaring file, whereas `internal` exposes the
helper across the assembly and a private nested type can only be reached as
a member of its parent. `file` applies only to top-level types, not nested
types or members. Reserve `internal` for the rare case where multiple
types in the assembly need something that cannot be part of the public
API.

Public API value types, result structs, and error enums are public, and
constructors that simply establish a value are public so callers can build
that value directly. A constructor cannot return an error, and this codebase
does not throw for expected failures. When construction validates input or
touches the file system, make the constructor private and expose public
static factory methods (for example `TryCreate` or `TryOpen`) that validate
arguments and return a `(value, error)` tuple instead. Callers obtain such
a type only through its factory; do not add a public constructor that can
only throw or that leaves an invalid instance. Do not hide a safe value
constructor as `internal` merely because the library currently creates
every instance or because a caller could build a value the API does not
accept as input.

Do not add `InternalsVisibleTo`. Tests use the same public API as every other
caller. A test that needs an internal method or reflection is evidence of a
public API design problem, not a request for a back door. Either the public
API is missing an operation, or the behavior is an implementation detail
that should not be tested directly. Do not change visibility solely to let a
test reach an implementation detail, add test-only hooks, or use reflection
as a workaround.

Do not use reflection to access non-public types or members. Never call a
private or internal method, read or write private state, set a private hook,
or use `BindingFlags.NonPublic`. This applies to production code and tests
alike; "it is only a test" is not an exception.

Reflection is reserved for code whose job is runtime type inspection, such
as serialization or plugin discovery. Tests do not inspect API shape through
reflection; a test states its expectation with ordinary calls to the public
API. Reflection must not replace a behavioral test or bypass visibility.

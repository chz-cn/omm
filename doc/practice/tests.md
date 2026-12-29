---
title: Test practices
---

## Static test classes

Mark test methods `static` when they hold no instance state. When every
method in a test class is static, make the class `static` as well. xUnit
creates one instance of a non-static test class per test method; a static
class removes those allocations entirely.

## Allocation and type discipline

Tests follow the same low-allocation rules as the library. Prefer
`ReadOnlySpan<T>` with collection expressions and `u8` literals over
temporary arrays and `Encoding.UTF8.GetBytes` (see
[collections](csharp/collections.md) and [strings](csharp/strings.md)), and
prefer `struct` helpers over `class` helpers (see
[type design](csharp/type-design.md)). A non-static test class with real
instance state is the exception, not the default.

## Enum sentinels

Assert that public results never carry the unhandled marker
`(EnumType)(-1)`, and that unset enum fields in structs stay at `default`
(0) rather than an out-of-range cast. Adding a member to a public enum then
surfaces as a failing test wherever a `switch` was not updated (see
[errors and equality](csharp/errors-and-equality.md)).

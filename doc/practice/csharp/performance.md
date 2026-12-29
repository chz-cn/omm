---
title: C# performance and memory
---

## No LINQ

Do not use `System.Linq`. This bans query syntax and every extension method,
including `Where`, `Select`, `Any`, `All`, `First`, `FirstOrDefault`,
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

Write the loop. Test a condition with `if`, accumulate into a `List<T>`,
and return a failure value instead of using `FirstOrDefault` or
`SingleOrDefault`. To test for presence, loop and break;
to transform, loop and add; to sort, use `List<T>.Sort` with an explicit
comparison; to count, keep a counter. `List<T>.Exists`, `Find`, and
`RemoveAll` are allowed when they state the intent directly, but do not use
them to rebuild a predicate pipeline.

This is not a license to replace one clever abstraction with another. If the
search, grouping, or ordering is genuinely complex, put it in a named
method with ordinary loops and explicit state instead of inventing a custom
mini-LINQ layer.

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
`static` so it cannot capture state. Do not capture loop variables or `this`
in a lambda stored in a field, and do not create a lambda inside a loop or
per element; hoist it out or write the loop directly.

In hot paths, do not add a delegate parameter to save a few lines. Call the
operation directly, inline the condition in the loop, or use a generic
constrained callback. A delegate parameter is a design choice with a
per-call cost, not a default.

## Allocations

Do not allocate just to satisfy a code shape. Avoid `ToArray`, `ToList`,
`ToDictionary`, and similar materialization when the caller can read the
existing collection or span. Copying a collection into a new array is a
heap allocation plus a full copy, and the copy usually serves no lifetime
or ownership purpose. Use the original `List<T>`, array, or span.

Create an array only when an API requires an array, ownership must transfer,
or a fixed-size buffer is the result. Allocate it once at the exact needed
size; do not materialize an intermediate array and copy it again. Give a
`List` or `Dictionary` an estimated capacity before filling it.

Do not return a fresh array from every method out of habit. Copy data only
when it must outlive mutable storage or cross a boundary, once at that
boundary, and make the ownership reason clear.

## Streaming and memory

Do not read an entire external or user-controlled file into memory with
`ReadAllBytes`, `ReadToEnd`, or a full-buffer copy. File size is untrusted
input; a multi-gigabyte file must not cause memory use proportional to its
size. Stream the file in bounded chunks with a reused stack or pooled
buffer, and stop as soon as the operation has the bytes it needs.

A metadata read stops at the end of the front-matter delimiter and never
decodes the body; the final chunk read may contain bytes after the
delimiter, but they are ignored. A rewrite or append streams the old bytes
to the new file through file copies or bounded chunks instead of loading
the whole file first. Use `stackalloc` for small fixed-size page buffers
when lifetime permits, and do not allocate a new buffer for every page.

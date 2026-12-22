# C# collections

Use concrete collection types in signatures and return values: `List<T>`,
`T[]`, `ReadOnlySpan<T>`, or `Span<T>`. When callers need the collection
directly, return `List<T>` or `T[]` rather than `IEnumerable<T>`; when they
only read or iterate, take `List<T>` or a `ReadOnlySpan<T>`. Keep iteration
eager instead of building lazy pipelines.

Use `FrozenDictionary<TKey, TValue>` (and `FrozenSet<T>` where applicable)
for lookup data that is immutable after construction, and keep `Dictionary`
only for maps that continue to change.

## Spans and temporary sequences

Use `Span<T>` or `ReadOnlySpan<T>` for temporary, read-only, and
pass-through sequences, especially in tests. Initialize them with collection
expressions so short-lived data stays off the heap:

```csharp
ReadOnlySpan<byte> content = [0xFF, (byte)'A', 0x0A];
repository.Append (uuid, "alice", content);
```

Pass a collection expression directly to a span parameter when the data is
used once. Keep `T[]` or `List<T>` for values that must outlive the call, be
returned, or be stored on the heap.

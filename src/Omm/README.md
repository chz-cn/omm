# Omm Library

The `Omm` assembly is a session memory manager. It keeps sessions as
Markdown files under a configurable root and offers typed access to them.

Sessions are the source of truth, not Omm. Anything Omm can read, a plain
text search over the memory root can read too.

Every type that carries data is a value type, so reading a session does not
allocate. The one entry point, `OmmSession`, is itself a value holding only
the root path.

Nothing in the library throws. Every failure comes back as an `OmmError`
value beside the result, so a caller sees what went wrong at the call site.

## Namespaces

- `Omm` holds one type, `Section`, the map from section name to body.
- `Omm.Sections` holds everything else: the session entry point, the value
  types it returns, and the error vocabulary.

## Common APIs

- `OmmSession.TryOpen (out session)` reads `~/.config/omm/config.json`, or
  the file named by `OMM_CONFIG`, and binds to the root it names.
  `OmmSession.TryOpen (root, out session)` binds to a directory directly.
  Both return `OmmError`.
- `OmmSession.Create` and `OmmSession.Append` add a session and section
  content. A new session starts with no sections; name one to add it.
- `OmmSession.Get` and `OmmSession.List` read one session or all session
  metadata, returning `(result, OmmError)`.
- `OmmSession.Retitle`, `OmmSession.SetArchived`,
  `OmmSession.SetSection`, and `OmmSession.RemoveSection` modify an
  existing session.
- `OmmSession.TryGetStatus (out status)` reports the root and the session
  counts.
- `Section` is the ordered, exact-name map from section name to body
  returned by the readers. It is a struct, so read it in place.
- `OmmConfiguration.GetConfigPath` and `OmmConfiguration.TryLoadRoot`
  expose the configuration lookup on their own.

## Example

```csharp
using Omm;
using Omm.Sections;

if (OmmSession.TryOpen (out var session) != OmmError.None) {
  return;
}

var (created, createError) = session.Create ("设计", "me", "意图", "跨 harness 迁移");

if (createError != OmmError.None) {
  return;
}

_ = session.Append (created.Meta.Id, "进展", "跑通第一轮");

var (result, readError) = session.Get (created.Meta.Id);

if (readError != OmmError.None) {
  return;
}

foreach (string name in result.Sections.Keys) {
  Console.WriteLine ($"{name}: {result.Sections[name]}");
}
```

## Notes

- Every write replaces the file through a temporary file and a rename. The
  files under the session root are never modified in place, which is what
  makes hard-link snapshots of that directory safe.
- Identifiers are lowercase UUIDv4 only, and the parsers reject anything
  else rather than guessing.
- Section names match exactly, so `Notes` and `notes` are two sections.
- An archived session accepts no further changes; clearing the archive is
  the only way back.

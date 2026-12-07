# Omm Library

The `Omm` assembly is a session memory manager. It keeps sessions as
Markdown files under a configurable root and offers typed access to them.

Sessions are the source of truth, not Omm. Anything Omm can read, a plain
text search over the memory root can read too.

Every type that carries data is a value type, so reading a session does not
allocate. The one entry point, `OmmSession`, is itself a value holding only
the root path.

## Common APIs

- `OmmSession.Open` reads `~/.config/omm/config.json`, or the file named by
  `OMM_CONFIG`, and binds to the root it names. `OmmSession.Open(root)`
  binds to a directory directly.
- `OmmSession.Create` and `OmmSession.Append` add a session and section
  content.
- `OmmSession.Get` and `OmmSession.List` read one session or all session
  metadata.
- `OmmSession.Retitle`, `OmmSession.SetArchived`,
  `OmmSession.SetSection`, and `OmmSession.RemoveSection` modify an
  existing session.
- `OmmSession.GetStatus` reports the root and the session counts.
- `Sections` is the ordered, case-insensitive map from section name to body
  returned by the readers. It is a struct, so read it in place.
- `OmmConfiguration.GetConfigPath` and `OmmConfiguration.LoadRoot` expose
  the configuration lookup on their own.

## Example

```csharp
using Omm;

var session = OmmSession.Open ();

var created = session.Create ("设计", "me", "意图", "跨 harness 迁移");
_ = session.Append (created.Meta.Id, "进展", "跑通第一轮");

var result = session.Get (created.Meta.Id);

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
- An archived session accepts no further changes; clearing the archive is
  the only way back.

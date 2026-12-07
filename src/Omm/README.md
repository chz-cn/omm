# Omm Library

The `Omm` assembly is a session memory manager. It keeps sessions as
Markdown files under a configurable root and offers typed access to them.

Sessions are the source of truth, not Omm. Anything Omm can read, a plain
text search over the memory root can read too.

## Common APIs

- `OmmConfiguration.Load` reads `~/.config/omm/config.json`, or the file
  named by `OMM_CONFIG`, and resolves the memory root.
- `OmmSession` groups every operation. `OmmSession.Open` loads the
  configuration and binds to it in one step.
- `SessionWriter.Create` and `SessionWriter.Append` add sessions and
  section content.
- `SessionReader.Get` and `SessionReader.List` read one session or all
  session metadata.
- `SessionEditor.Retitle`, `SessionEditor.SetArchived`,
  `SessionEditor.SetSection` and `SessionEditor.RemoveSection` modify an
  existing session.
- `OmmSession.GetStatus` reports the root, the configuration path, and the
  session counts.
- `SectionCollection` is the ordered, case-insensitive map from section
  name to body returned by the readers.

## Example

```csharp
using Omm;

var session = OmmSession.Open ();

var created = session.Writer.Create ("设计", "me", "意图", "跨 harness 迁移");
session.Writer.Append (created.Meta.Id, "进展", "跑通第一轮");

var result = session.Reader.Get (created.Meta.Id);

foreach (var name in result.Sections.Keys) {
  Console.WriteLine ($"{name}: {result.Sections[name]}");
}
```

## Notes

- Every write replaces the file through a temporary file and a rename. The
  files under the session root are never modified in place, which is what
  makes hard-link snapshots of that directory safe.
- Identifiers are lowercase UUIDv4 only, and the parsers reject anything
  else rather than guessing.

# Omm

Omm is a session memory manager for .NET 10. Sessions are Markdown files;
Omm reads and writes them, and never becomes the source of truth itself.

The design rule is that a plain `read` or `grep` over the memory root can
recover everything Omm knows. Omm only makes that faster and safer.

**No method throws.** Every operation reports failure through an
`OmmError` value, so a caller decides what to do instead of unwinding
through code that did not expect an exception.

## Quick start

Create a configuration file that names the memory root, at
`~/.config/omm/config.json`:

```json
{ "root": "C:/Users/you/.agents" }
```

Point at a different file with the `OMM_CONFIG` environment variable. Then
open the root:

```csharp
using Omm;
using Omm.Sections;

if (OmmSession.TryOpen (out var session) != OmmError.None) {
  return;
}

var (created, error) = session.Create (
  "记忆系统设计", "deepseek-v4-flash", "意图", "跨 harness 的会话记忆"
);

if (error != OmmError.None) {
  Console.WriteLine (error);
}
```

`Section` lives in `Omm`, and everything else in `Omm.Sections`, so a
consumer imports both.

A new session starts with no sections. Omm does not decide what a session
should contain: pass a section name and body when creating, or add sections
afterwards with `Append` or `SetSection`, which create one on demand.

Append to a section, then read it back:

```csharp
_ = session.Append (created.Meta.Id, "进展", "跑通第一轮");

var (reopened, readError) = session.Get (created.Meta.Id, "进展");

Console.WriteLine (reopened.Sections["进展"]);
```

An indexer lookup returns `null` for a missing section rather than throwing,
so a read never needs a guard.

## Content cannot contain headings

A section is a line starting with `##`. A body that held such a line would
become another section when the file was read back, or merge into one that
already existed. `Create`, `Append`, and `SetSection` reject that content
with `OmmError.ContentHasHeading` instead of writing it. Use `###` or deeper
for structure inside a section.

## How sessions are stored

Every session lives in one shared pool, bucketed by the first two
characters of its identifier:

```
<root>/sessions/<first two>/<rest>.md
```

Ownership is recorded in the front-matter, not in the path, so several
identities can hold sessions in the same tree. Identifiers are lowercase
UUIDv4 only.

A session file looks like this:

```markdown
---
identity: deepseek-v4-flash
created: 2026-12-07T05:43:14Z
updated: 2026-12-07T05:43:14Z
---

# 记忆系统设计

## 意图

## 进展
```

Only the sections the caller named appear, in the order they were written.

The title appears only in the H1 and the identifier only in the file name,
so neither is duplicated in the front-matter.

## Archiving freezes a session

An archived session accepts no further changes. Clearing the archive is the
only way back. Reading still works, because archiving is a freeze rather
than a delete. Changing an archived session returns
`OmmError.SessionArchived`.

```csharp
_ = session.SetArchived (created.Meta.Id, true);
_ = session.SetArchived (created.Meta.Id, false);
```

## Where to next

- See the guide for a walkthrough of every operation.
- See the API reference for every public type.


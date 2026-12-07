# Omm

Omm is a session memory manager for .NET 10. Sessions are Markdown files;
Omm reads and writes them, and never becomes the source of truth itself.

The design rule is that a plain `read` or `grep` over the memory root can
recover everything Omm knows. Omm only makes that faster and safer.

## Quick start

Create a configuration file that names the memory root, at
`~/.config/omm/config.json`:

```json
{ "root": "C:/Users/you/.agents" }
```

Point at a different file with the `OMM_CONFIG` environment variable.

Create a session:

```csharp
using Omm;

var configuration = OmmConfiguration.Load ();
var session = new OmmSession (configuration);

var created = session.Writer.Create (
  "记忆系统设计", "deepseek-v4-flash", "意图", "跨 harness 的会话记忆");
```

Append to a section, then read it back:

```csharp
session.Writer.Append (created.Meta.Id, "进展", "跑通第一轮");

var reopened = session.Reader.Get (created.Meta.Id, "进展");

Console.WriteLine (reopened.Sections["进展"]);
```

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

## 决策

## 边界

## 进展
```

The title appears only in the H1 and the identifier only in the file name,
so neither is duplicated in the front-matter.

## Archiving freezes a session

An archived session accepts no further changes. Clearing the archive is the
only way back. Reading still works, because archiving is a freeze rather
than a delete.

```csharp
session.Editor.SetArchived (created.Meta.Id, true);
session.Editor.SetArchived (created.Meta.Id, false);
```

## Where to next

- See the guide for a walkthrough of the four operation groups.
- See the API reference for every public type.

# Getting started

Omm stores one Markdown file per session and gives you typed access to it.
Everything goes through one value type, `OmmSession`.

## Configure the memory root

Omm needs to know where sessions live. Create
`~/.config/omm/config.json`:

```json
{ "root": "C:/Users/you/.agents" }
```

Set `OMM_CONFIG` to read a different file. Omm refuses to guess: a missing,
empty, or malformed configuration raises an error, and so does a `root` that
does not exist.

Then open the root:

```csharp
using Omm;

var session = OmmSession.Open ();
```

To skip the configuration file, pass the directory directly:

```csharp
var session = OmmSession.Open ("C:/Users/you/.agents");
```

## Create a session

A new session starts with four empty sections: `意图`, `决策`, `边界`, and
`进展`. Supply a title and an identity; the identity is never inferred from
configuration.

```csharp
var created = session.Create ("记忆系统设计", "deepseek-v4-flash");
```

To fill a section as part of creation, pass its name and body:

```csharp
var created = session.Create (
  "记忆系统设计", "deepseek-v4-flash", "意图", "跨 harness 的会话记忆");
```

## Append and replace

`Append` adds to the end of a section and creates the section when it does
not exist. Use it for running notes.

```csharp
_ = session.Append (created.Meta.Id, "进展", "跑通第一轮");
_ = session.Append (created.Meta.Id, "进展", "跑通第二轮");
```

`SetSection` replaces the whole body. Use it for state that has only one
correct current value.

```csharp
_ = session.SetSection (created.Meta.Id, "决策", "用 C# 重写");
```

Passing an empty string keeps the heading and clears the body. To drop the
section and its heading entirely, use `RemoveSection`:

```csharp
_ = session.RemoveSection (created.Meta.Id, "边界");
```

## Read

Listing returns metadata only:

```csharp
foreach (var meta in session.List ()) {
  Console.WriteLine ($"{meta.Id}  {meta.Title}  archived={meta.IsArchived}");
}
```

Reading one session returns the metadata and every section:

```csharp
var result = session.Get (created.Meta.Id);

foreach (string name in result.Sections.Keys) {
  Console.WriteLine ($"## {name}");
  Console.WriteLine (result.Sections[name]);
}
```

Restrict the read to one section when you only need it:

```csharp
var only = session.Get (created.Meta.Id, "进展");
```

Section lookup ignores case, and the stored spelling keeps whatever was
last written.

## Archive

Archiving freezes a session. Afterwards, appends, title changes, section
edits, and a second archive all raise an error. Only clearing the archive
is allowed:

```csharp
_ = session.SetArchived (created.Meta.Id, true);

// ... later
_ = session.SetArchived (created.Meta.Id, false);
```

Reading an archived session still works. Archiving is a freeze, not a
delete.

## Check the setup

```csharp
var status = session.GetStatus ();

Console.WriteLine (status.Root);
Console.WriteLine ($"{status.Active} active of {status.Total}");
```

## Value types

Every type that carries data is a struct, so reading does not allocate.
`Sections` owns its backing storage, so do not copy it out and mutate the
copy; call `OmmSession.SetSection` instead, which writes through to disk.

## Next

- The API reference lists every public type.
- The repository README explains the file layout and the storage rules.
